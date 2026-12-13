using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class NativeBackgroundMusicOutputSmokeTest
    {
        private static bool oldEnabled, stopping;
        private static EnterPlayModeOptions oldOptions;
        private static string output, failure;
        private static double deadline;
        private static int previousFrame;
        private static IEnumerator running;
        private static GameObject root;
        private static readonly List<string> passed = new List<string>();
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        // Owns PlayMode and exit; neither -quit nor -nographics.
        public static void RunFromCommandLine() => Run(false);
        public static void RunEnvelopeFromCommandLine() => Run(true);

        private static bool testStartEnvelope;
        private static void Run(bool envelope)
        {
            testStartEnvelope = envelope;
            envelopeSamples.Clear();
            output = Path.GetFullPath((envelope ? "build/audio-envelope-20261031/output-" : "build/bgm-native-20261031/output-") + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            oldEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            stopping = false; failure = null; passed.Clear();
            EditorApplication.playModeStateChanged += StateChanged; EditorApplication.isPlaying = true;
        }
        private static void StateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                Application.logMessageReceived += OnLog; previousFrame = -1;
                deadline = EditorApplication.timeSinceStartup + 90; running = testStartEnvelope ? VerifyStartEnvelope() : Verify(); EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= StateChanged; Application.logMessageReceived -= OnLog;
                EditorSettings.enterPlayModeOptionsEnabled = oldEnabled; EditorSettings.enterPlayModeOptions = oldOptions;
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
                    {
                        passed = failure == null, failure, cases = passed, testStartEnvelope, envelopeSamples,
                        runtime_sha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(typeof(ScenarioRuntime).Assembly.Location))).Replace("-", "").ToLowerInvariant(),
                        scope = testStartEnvelope ? StartEnvelopeScope : "Isolated scene; actual BGM, packed voices7520/24284/2932/31181/59348, native9/12/15/1066/8/20/23/24, muted output clocks, same-song keep, live target/query, duck/gap/restore, general-handle isolation, natural end, stop/replacement/reset, saved-name resolution, per-VM dynamic/theme selection and Process raw-background BGM/environment output with user gain and200ms retirement; no save/prefs or device."
                    }, Formatting.Indented));
                Debug.Log((testStartEnvelope ? "LOVEPLUS_NATIVE_ENVELOPE_OUTPUT_" : "LOVEPLUS_NATIVE_BGM_OUTPUT_") +
                    (failure == null ? "OK: " : "FAILED: ") + output);
                EditorApplication.Exit(failure == null ? 0 : 1);
            }
        }
        private static void Tick()
        {
            try
            {
                Need(failure == null, failure); Need(EditorApplication.timeSinceStartup < deadline, "BGM output exceeded 90 seconds.");
                if (previousFrame == Time.frameCount) return; previousFrame = Time.frameCount;
                if (running.MoveNext()) return;
            }
            catch (Exception error) { failure = error.ToString(); }
            (running as IDisposable)?.Dispose(); running = null; EditorApplication.update -= Tick;
            if (root != null) UnityEngine.Object.Destroy(root);
            stopping = true; EditorApplication.isPlaying = false;
        }
        public static uint Query(ScenarioRuntime runtime)
        {
            Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1066))) == ScenarioRuntimeStatus.Completed, "BGM query failed.");
            return ((Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(runtime))[0];
        }

        private static IEnumerator Verify()
        {
            root = new GameObject("Native BGM rendered output QA"); root.AddComponent<AudioListener>();
            var template = root.AddComponent<AudioSource>(); template.playOnAwake = false; template.mute = true;
            var sink = root.AddComponent<UnityScenarioAudioSink>(); var document = NativeAudioVolumeSmokeTest.Document(); sink.Initialize(document, template);
            var presentation = root.AddComponent<UnityScenarioPresentationSink>(); presentation.Initialize(template, null, null, null, null);
            root.AddComponent<LovePlus.Demo.LovePlusExternalScenarioVoiceLoader>().Initialize(presentation);
            Mute(sink); sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .4f);
            var commands = LovePlusNativeCommands.CreateDefault(presentation, audio: sink);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            void Call(int native, params uint[] args) => NativeAudioVolumeSmokeTest.Call(runtime, native, args);
            object[] Groups() => NativeAudioVolumeSmokeTest.Groups(sink);
            bool Playing(object group) => NativeAudioVolumeSmokeTest.Sources(group).Any(s => s != null && s.isPlaying);
            var firstId = 0x010001eeu; var secondId = 0x010001efu;
            Call(9, firstId); var first = Groups().Single();
            var until = Time.realtimeSinceStartupAsDouble + 15;
            while (!Playing(first) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Playing(first) && Query(runtime) == 127, "Actual BGM did not start with its own original target.");
            Call(9, 11, 999, firstId);
            Need(Groups().Length == 1 && Groups()[0] == first, "Same-song native9 restarted actual output.");
            Call(15, 11, 500, 64); var start = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - start < .2) yield return null;
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .6f);
            Need(Query(runtime) == 64 && !sink.IsFading, "BGM volume ramp changed arity/query or became a presentation wait.");
            while (Time.realtimeSinceStartupAsDouble - start < .7) yield return null;
            CheckGain(first, .6f, 64 * .007874016f);
            passed.Add("actual-start-keep-volume-ramp-user-product-and-query");

            // Keep the general loop in a different original SoundPlayer. A
            // second BGM asset would replace first in capacity-one player0.
            const uint generalSelector = 0x01000339;
            Need(LovePlusSoundArchivePlayerRules.TryGet(firstId, out var bgmPlayer) &&
                LovePlusSoundArchivePlayerRules.TryGet(generalSelector, out var generalPlayer) &&
                bgmPlayer.Player != generalPlayer.Player, "BGM isolation fixture shares an archive player.");
            Call(10, generalSelector); var general = Groups().Single(g => NativeAudioVolumeSmokeTest.Selector(g) == generalSelector);
            Call(15, 96); Call(8, 7520); Call(8, 500, 24284);
            Need(sink.BackgroundMusic.Ducked && Query(runtime) == 96 && NativeAudioVolumeSmokeTest.Volume(general) == 1,
                "Actual voice start did not duck only the current BGM handle.");
            template.volume = .37f; yield return null;
            Need(presentation.ActiveVoiceSource != null && presentation.ActiveVoiceSource.isPlaying &&
                Math.Abs(presentation.ActiveVoiceSource.volume - .37f) < .0001f,
                "Changing user voice volume did not reach an existing packed voice handle.");
            template.volume = 1; yield return null;
            Need(presentation.ActiveVoiceSource != null && Math.Abs(presentation.ActiveVoiceSource.volume - 1) < .0001f,
                "Restoring user voice volume lost its existing packed voice handle.");
            Call(15, 64);
            Need(unchecked((uint)BitConverter.SingleToInt32Bits(NativeAudioVolumeSmokeTest.Volume(first))) == 1052869382 && Query(runtime) == 64,
                "Native15 during actual voice lost target/duck separation.");
            var waiter = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(waiter.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(20, 17, 19))) == ScenarioRuntimeStatus.Suspended,
                "Real voice chain did not own its native20 wait.");
            var ticket = waiter.PendingTicket; var sawGap = false; var sawSecondDuck = false;
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (presentation.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < until)
            {
                if (!sink.BackgroundMusic.Ducked && presentation.VoicePlayback.Queue.Slots.Any(s => s.Selector == 24284 && s.Handle == -1))
                {
                    sawGap = true; Need(Query(runtime) == 64 && !sink.IsComplete(ticket), "BGM gap restore prematurely consumed the pending voice wait.");
                    Need(NativeAudioVolumeSmokeTest.Volume(first) == 64 * .007874016f, "Actual silent gap did not restore stored BGM target.");
                }
                if (sawGap && sink.BackgroundMusic.Ducked) sawSecondDuck = true;
                yield return null;
            }
            Need(!presentation.IsVoiceSequencePlaying && sawGap && sawSecondDuck && !sink.BackgroundMusic.Ducked && Query(runtime) == 64,
                "Actual queued voices lost gap/second duck/end restoration.");
            Need(sink.IsComplete(ticket) && !sink.IsComplete(ticket), "Actual voice wait was not consumed once."); waiter.Resume(ticket, 999);
            start = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - start < .2) yield return null;
            CheckGain(first, .6f, 64 * .007874016f);
            passed.Add("real-packed-voices-duck-pending-gap-second-duck-and-restore");

            var oldSources = NativeAudioVolumeSmokeTest.Sources(first);
            Call(12); Need(Query(runtime) == 0 && !sink.BackgroundMusic.HasHandle, "Explicit BGM stop did not clear query immediately.");
            Call(15, 127); Need(Query(runtime) == 0, "Setter without BGM changed the stored target.");
            Call(9, secondId); var replacement = Groups().Single(g => NativeAudioVolumeSmokeTest.Selector(g) == secondId &&
                (ScenarioAudioBus)g.GetType().GetField("RequestedBus").GetValue(g) == ScenarioAudioBus.BackgroundMusic &&
                !(bool)g.GetType().GetField("Stopped").GetValue(g));
            Call(15, 32); Need(Query(runtime) == 32 && NativeAudioVolumeSmokeTest.Volume(general) == 1, "New BGM target leaked into a general handle.");
            until = Time.realtimeSinceStartupAsDouble + 5;
            while (!Playing(replacement) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            start = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble - start < .7) yield return null;
            Need(oldSources.All(s => s == null) && Playing(replacement), "Stopped BGM survived its release or replacement never played.");
            CheckGain(replacement, .6f, 32 * .007874016f);
            passed.Add("stop-clears-query-replacement-has-own-target-general-sound-isolated");

            var shot = document.entries.Where(e => e.playback_status == "rendered" && e.layers.Length > 0)
                .Where(e => e.layers.SelectMany(l => l.assets).All(a => a.role == "one_shot"))
                .First(e => e.layers.SelectMany(l => l.assets).Max(a => a.duration_seconds) >= 1 && e.layers.SelectMany(l => l.assets).Max(a => a.duration_seconds) <= 3);
            Call(9, shot.selector); Call(15, 64); var ending = Groups().Single(g => NativeAudioVolumeSmokeTest.Selector(g) == shot.selector);
            until = Time.realtimeSinceStartupAsDouble + 8; var played = false;
            while (sink.BackgroundMusic.HasHandle && Time.realtimeSinceStartupAsDouble < until) { played |= Playing(ending); yield return null; }
            Need(played && !sink.BackgroundMusic.HasHandle && Query(runtime) == 64, "Natural BGM end incorrectly cleared its retained target.");
            Call(12); Call(15, 127); Need(Query(runtime) == 64, "Idle stop/setter after natural end changed original target.");
            passed.Add("actual-natural-end-differs-from-stop");

            sink.ResetAtPortableBoundary(); sink.Initialize(document, template); Mute(sink);
            Call(9, firstId); Call(8, 7520);
            Need(sink.BackgroundMusic.Ducked && Query(runtime) == 127, "Rebound voice owner lost actual ducking.");
            Call(12, 1500); sink.ResetAtPortableBoundary();
            yield return null; yield return null;
            Need(Groups().Length == 0 && root.GetComponentsInChildren<AudioSource>().Length == 1 && Query(runtime) == 0,
                "Retirement retained BGM/voice sources, current target or pending release.");
            passed.Add("rebind-and-retirement-during-voice-and-release");

            //Actual reserved native8 resolution, then the same decoder/queue
            //and BGM duck signals used by ordinary packed dialogue.
            var nameState = new ScenarioGameState();
            var nameOwner = NativeNameVoiceSmokeTest.NewNameOwner(nameState);
            presentation.SpecialVoiceResolver = nameOwner.ResolveNativeVoice;
            var nameClip = presentation.VoiceResolver(2932);
            Need(nameClip != null && nameClip.length > .1, "Resolved packed name voice2932 is unavailable.");
            Call(9, firstId);
            Call(8, 65535, 64, 100, 0xffff0000);
            Need(presentation.VoicePlayback.Queue.Slots.Any(s => s.Selector == 2932 && s.Tag == -1 && s.Volume == 127),
                "Reserved native8 did not produce the resolved full-volume name handle.");
            until = Time.realtimeSinceStartupAsDouble + nameClip.length + 5;
            var namePlayed = false; var nameDucked = false;
            while (presentation.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < until)
            {
                var current = presentation.ActiveVoiceSource;
                namePlayed |= current != null && current.isPlaying && current.clip == nameClip && current.timeSamples > 0;
                nameDucked |= sink.BackgroundMusic.Ducked;
                yield return null;
            }
            yield return null; yield return null;
            Need(namePlayed && nameDucked && !presentation.IsVoiceSequencePlaying && !sink.BackgroundMusic.Ducked,
                "Actual name voice did not play, finish or restore BGM.");
            sink.ResetAtPortableBoundary(); presentation.SpecialVoiceResolver = null;
            passed.Add("actual-reserved-name-voice-decoder-queue-duck-and-completion");
            presentation.SpecialVoiceResolver = nameOwner.ResolveNativeDateVoice;
            for (var girl = 0; girl < 3; girl++)
            {
                var selector = LovePlusNativeNameVoice.Lookup(0xb77, girl).Value;
                var introClip = presentation.VoiceResolver(selector);
                Need(introClip != null && introClip.length > .1, "Original introduction fallback voice is unavailable.");
                Call(9, firstId); Call(8, 17, 1, 100, 0xffff0010u + (uint)girl);
                Need(presentation.VoicePlayback.Queue.Slots.Any(s => s.Selector == selector && s.Tag == 17 && s.Volume == 127),
                    "Actual introduction voice retained supplied volume or lost tag.");
                until = Time.realtimeSinceStartupAsDouble + introClip.length + 5;
                var introPlayed = false;
                while (presentation.IsVoiceSequencePlaying && Time.realtimeSinceStartupAsDouble < until)
                {
                    var current = presentation.ActiveVoiceSource;
                    introPlayed |= current != null && current.clip == introClip && current.isPlaying && current.timeSamples > 0;
                    yield return null;
                }
                Need(introPlayed && !presentation.IsVoiceSequencePlaying, "Actual introduction packed voice failed to play or complete.");
                sink.ResetAtPortableBoundary();
            }
            presentation.SpecialVoiceResolver = null;
            passed.Add("actual-three-girls-absent-introduction-voices-and-completion");

            //Keep the seven existing output cases above. These use the same
            //real decoder/AudioSource factory with one bound ScriptProcess.
            sink.Initialize(document, template); Mute(sink);
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .43f);
            sink.SetUserVolume(ScenarioAudioBus.Environment, .62f);
            var processClock = new DateTime(2026, 7, 18, 12, 0, 0);
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                2026, 7, 18, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship(0).SetCharacterType(2);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var processRuntime = new ScenarioRuntime(new ScenarioGameState(), commands)
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(contextClockMode: 0, launchResourceSelector: 2)
            };
            processRuntime.BindScriptClock(processClock);
            var contextMode = 0;
            LovePlusAudioProcessCommands.Bind(processRuntime, new LovePlusAudioProcessCommands.Inputs
            {
                Document = document,
                ContextMode = () => contextMode,
                Relationship = progression.LoverMode,
                Clock = () => processClock,
                ScheduleClock = () => processClock,
                ScheduleContext = _ => new LovePlusSpotScheduleContext(-1, 3)
            });
            var oldGirlProviderReads = 0; var oldSpotProviderReads = 0;
            sink.ConfigureGirlBgmRelationshipProvider(_ => { oldGirlProviderReads++; return 3; });
            sink.ConfigureSpotBgmContextProvider(() =>
            {
                oldSpotProviderReads++;
                return new LovePlusSpotBgmContext(10419, new DateTime(2041, 1, 1), 1,
                    new LovePlusSpotScheduleContext(301, 0));
            });
            void ProcessCall(int native, params uint[] args) => NativeAudioVolumeSmokeTest.Call(processRuntime, native, args);
            bool Sampled(object group) => NativeAudioVolumeSmokeTest.Sources(group).Any(source =>
                source != null && source.isPlaying && source.timeSamples > 0);

            ProcessCall(23, 9000, 1);
            var otherGirl = ActiveProcessOutput(sink, ScenarioAudioBus.BackgroundMusic, 0x010001f5);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!Sampled(otherGirl) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Sampled(otherGirl), "Bound native23's unmatched-girl default did not actually play.");
            CheckGain(otherGirl, .43f, 1);
            ProcessCall(9, 1001);
            var actualGirl = ActiveProcessOutput(sink, ScenarioAudioBus.BackgroundMusic, 0x010001f4);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!Sampled(actualGirl) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Sampled(actualGirl) && sink.BackgroundMusic.Selector == 0x010001f4 && oldGirlProviderReads == 0,
                "Dynamic1001 borrowed the preceding native23 girl or did not reach a playing actual-partner source.");
            CheckGain(actualGirl, .43f, 1);
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .37f); yield return null;
            CheckGain(actualGirl, .37f, 1);
            passed.Add("actual-process-dynamic-bgm-after-other-girl-theme-and-user-gain");

            ProcessCall(23, 0);
            var matching = ActiveProcessOutput(sink, ScenarioAudioBus.BackgroundMusic, 0x010001f1);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!Sampled(matching) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Sampled(matching), "Process+e4=0 matching relationship theme did not actually play.");
            CheckGain(matching, .37f, 1);
            contextMode = 1;
            ProcessCall(23, 0);
            var defaultTheme = ActiveProcessOutput(sink, ScenarioAudioBus.BackgroundMusic, 0x010001ef);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!Sampled(defaultTheme) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Sampled(defaultTheme) && oldGirlProviderReads == 0,
                "Nonzero Process+e4 did not play the original default theme independently of the old sink provider.");
            CheckGain(defaultTheme, .37f, 1);
            passed.Add("actual-process-matching-type-and-nonzero-context-default-themes");

            contextMode = 0;
            LovePlusReviewedStateQueryCommands.ObserveBackground(processRuntime, 10027, 10419);
            ProcessCall(24, 9000, 7);
            var spotBgm = ActiveProcessOutput(sink, ScenarioAudioBus.BackgroundMusic, 0x0100022b);
            var spotEnvironment = ActiveProcessOutput(sink, ScenarioAudioBus.Environment, 0x010003df);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while ((!Sampled(spotBgm) || !Sampled(spotEnvironment)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(Sampled(spotBgm) && Sampled(spotEnvironment) && oldSpotProviderReads == 0 &&
                sink.LastSpotBgmResolution.RawSpotId == 10027 && sink.LastSpotBgmResolution.ResolverSpotId == 2,
                "Native24 did not play both raw10027 outputs independently of its override and old sink provider.");
            CheckGain(spotBgm, .37f, 1); CheckGain(spotEnvironment, .62f, 1);
            sink.SetUserVolume(ScenarioAudioBus.Environment, .31f); yield return null;
            CheckGain(spotEnvironment, .31f, 1); CheckGain(spotBgm, .37f, 1);
            var spotMusicSources = NativeAudioVolumeSmokeTest.Sources(spotBgm);
            var spotEnvironmentSources = NativeAudioVolumeSmokeTest.Sources(spotEnvironment);
            LovePlusReviewedStateQueryCommands.ObserveBackground(processRuntime, -1, 10027);
            ProcessCall(24);
            Need(sink.LastSpotBgmResolution.StopBgm && sink.LastSpotBgmResolution.StopAmbience &&
                !sink.BackgroundMusic.HasHandle && sink.SoundEffectPool.Slots.All(slot => slot.State != 2) &&
                Envelope(spotBgm).Frames == 12 && Envelope(spotEnvironment).Frames == 12 &&
                Math.Abs(EnvelopeField<double>(spotBgm, "StopReleaseDsp") - EnvelopeDsp(spotBgm) - .2) < .00001 &&
                Math.Abs(EnvelopeField<double>(spotEnvironment, "StopReleaseDsp") - EnvelopeDsp(spotEnvironment) - .2) < .00001 &&
                spotMusicSources.Any(source => source != null && source.isPlaying) &&
                spotEnvironmentSources.Any(source => source != null && source.isPlaying),
                "Raw-1 did not retire both actual outputs over the original200ms release.");
            until = Time.realtimeSinceStartupAsDouble + 3;
            while ((spotMusicSources.Any(source => source != null) || spotEnvironmentSources.Any(source => source != null)) &&
                Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(spotMusicSources.All(source => source == null) && spotEnvironmentSources.All(source => source == null) &&
                oldGirlProviderReads == 0 && oldSpotProviderReads == 0,
                "Process location retirement left a late/playing source or read a previous host's provider.");
            sink.ResetAtPortableBoundary(); yield return null; yield return null;
            Need(root.GetComponentsInChildren<AudioSource>().Length == 1,
                "Process audio output cases retained a source outside their retired owner.");
            passed.Add("actual-process-raw-location-bgm-environment-user-gains-and-two-200ms-stops");
        }
        private static object ActiveProcessOutput(UnityScenarioAudioSink sink, ScenarioAudioBus bus, uint selector)
        {
            var group = NativeAudioVolumeSmokeTest.Groups(sink).LastOrDefault(value =>
                NativeAudioVolumeSmokeTest.Selector(value) == selector &&
                (ScenarioAudioBus)value.GetType().GetField("RequestedBus").GetValue(value) == bus &&
                !(bool)value.GetType().GetField("Stopped").GetValue(value));
            Need(group != null, "Bound audio command did not create output0x" + selector.ToString("x8") + " on " + bus);
            return group;
        }
        private static void CheckGain(object group, float user, float native)
        {
            var archive = (float)group.GetType().GetField("ArchiveGain").GetValue(group);
            foreach (var source in NativeAudioVolumeSmokeTest.Sources(group))
                if (source != null) Need(Math.Abs(source.volume - archive * user * native) < .0001f, "Actual BGM source lost archive/user/native gain product.");
        }
        private static void Mute(UnityScenarioAudioSink sink)
        { foreach (ScenarioAudioBus bus in Enum.GetValues(typeof(ScenarioAudioBus))) sink.SetModeMuted(bus, true); }
        private static void OnLog(string text, string stack, LogType type)
        { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) failure = failure ?? text + "\n" + stack; }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
