using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeNameVoiceSmokeTest
    {
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            LoverDateTextSmokeTest.RunFromCommandLine();
            LoverPlayerNameSmokeTest.RunFromCommandLine();
            LoverHerNameSmokeTest.RunFromCommandLine();
            LoverHomeSecondarySmokeTest.RunFromCommandLine();
            NativeBackgroundMusicSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_NAME_VOICE_REGRESSIONS_OK");
        }

        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/name_voice_native.json"));
            using (var bytes = new MemoryStream())
            {
                using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, true))
                    for (var girl = 0; girl < 3; girl++)
                        for (var code = 0; code < 65536; code++) writer.Write(LovePlusNativeNameVoice.Lookup((ushort)code, girl) ?? uint.MaxValue);
                using (var sha = SHA256.Create())
                    Need(BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-", "").ToLowerInvariant() == (string)data["lookup_sha256"],
                        "Original complete196608 pronunciation/voice matrix differs.");
            }
            foreach (var row in data["dispatch"])
            {
                var texts = new JArray();
                var codes = row["codes"].Values<ushort>().ToArray();
                var selectedGirl = (int)row["girl"];
                var resolved = LovePlusNativeNameVoice.Resolve(0xffff0000 + (uint)row["offset"], girl =>
                {
                    var kind = girl == selectedGirl && !(bool)row["forced"] ? (int)row["kind"] : 0;
                    texts.Add(new JObject { ["slot"] = 4, ["kind"] = kind, ["code"] = codes[kind], ["girl"] = girl });
                    return codes[kind];
                }, () =>
                {
                    if (row["proposed"].Type == JTokenType.Null) return null;
                    var kind = (int)row["proposed"][0]; var code = (int)row["proposed"][1];
                    texts.Add(new JObject { ["slot"] = 5, ["kind"] = kind, ["code"] = unchecked((uint)code), ["girl"] = selectedGirl });
                    return unchecked((uint)kind) < 2 ? codes[kind] : unchecked((ushort)code);
                }, girl =>
                {
                    texts.Add(new JObject { ["slot"] = 30, ["text"] = LovePlusNativeNameVoice.MissingIntroductionText });
                    return null;
                });
                Need(resolved == (uint?)row["slots"].FirstOrDefault()?["selector"] && JToken.DeepEquals(texts, row["texts"]),
                    "Original reserved-name dispatch or text side effects differ: " + row);
            }
            CheckLiveBindings();
            CheckArchivedNames();
            Debug.Log("LOVEPLUS_NATIVE_NAME_VOICE_OK matrix=196608 dispatch=573 live-state/default-native8/SceneData/missing-owner/absent-introduction");
        }

        public static void VerifyBoundSceneNameOwner(UnityScenarioPresentationSink sink, ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var owner = FindSceneNameOwner(sink?.SpecialVoiceResolver);
            Need(owner != null && ReferenceEquals(typeof(LovePlusLoverPlayerNameSession).GetField("state", flags).GetValue(owner), state) &&
                ReferenceEquals(typeof(LovePlusLoverPlayerNameSession).GetField("lover", flags).GetValue(owner), lover) &&
                ReferenceEquals(typeof(LovePlusLoverPlayerNameSession).GetField("profile", flags).GetValue(owner), profile),
                "Actual scene name resolver borrowed another scene/current save's state, relationship or profile.");
        }

        //A naming candidate wrapper may temporarily override proposal voices,
        //then delegate to the scene's existing saved-name resolver. Verify that
        //actual fallback owner rather than requiring a particular Target shape.
        private static LovePlusLoverPlayerNameSession FindSceneNameOwner(Func<uint, uint?> resolver)
        {
            var seen = new HashSet<object>();
            LovePlusLoverPlayerNameSession Visit(Delegate value)
            {
                var target = value?.Target;
                if (target is LovePlusLoverPlayerNameSession names) return names;
                if (target == null || !seen.Add(target)) return null;
                foreach (var field in target.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    if (field.GetValue(target) is Func<uint, uint?> previous)
                    {
                        var found = Visit(previous);
                        if (found != null) return found;
                    }
                return null;
            }
            return Visit(resolver);
        }

        public static void VerifySceneScriptText(LovePlusDialogueTextResolver resolver, ScenarioGameState state,
            LovePlusLoverModeState lover, LovePlusPlayerProfile profile, DateTime clock, bool checkAppointmentClock = true,
            LovePlusScriptTextBank retainedText = null)
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var expected = new Dictionary<int, string>();
            LovePlusLoverScriptNameText.Initialize(state, lover, profile, text,
                (slot, value) => expected[slot] = value, slot => expected[slot] = null, true);
            // Original 3f144c does not write candidate slot5. A verified same
            // Process bank can retain an actual observation; fresh scopes still
            // require the unknown candidate to mask Profile defaults.
            if (retainedText != null && retainedText.TryRead(5, out var proposal)) expected[5] = proposal;
            foreach (var slot in new[] { 5, 6, 7, 8, 9 })
            {
                var resolved = resolver.Resolve(text.Resolve(0x200, slot), false);
                Need(expected[slot] == null ? !resolved.IsFullyResolved :
                    resolved.IsFullyResolved && resolved.Text == (expected[slot].Length == 0 ? text.Resolve(0x200, slot) : expected[slot]),
                    "Scene text borrowed a default or another activity's calling name: slot " + slot);
            }
            foreach (var offset in new[] { 0, 4 })
            {
                if (offset == 0 && !checkAppointmentClock) continue;
                var values = new[] { text.Resolve(0x103, clock.Month - 1), text.Resolve(0x102, clock.Day - 1),
                    text.Resolve(0x104, (int)clock.DayOfWeek), text.Resolve(0x101, clock.Hour) };
                for (var index = 0; index < values.Length; index++)
                {
                    var resolved = resolver.Resolve(text.Resolve(0x200, 10 + offset + index), false);
                    Need(resolved.IsFullyResolved && resolved.Text == values[index],
                        "Scene text used another activity's clock: slot " + (10 + offset + index));
                }
            }
        }

        public sealed class SceneNameBindingProbe
        {
            private readonly LovePlusDialogueTextResolver resolver;
            private readonly object owner;

            public SceneNameBindingProbe(UnityScenarioPresentationSink sink, LovePlusDialogueTextResolver resolver,
                ScenarioGameState state, LovePlusLoverModeState lover, LovePlusPlayerProfile profile,
                DateTime clock, bool checkAppointmentClock = true, LovePlusScriptTextBank retainedText = null)
            {
                VerifyBoundSceneNameOwner(sink, state, lover, profile);
                VerifySceneScriptText(resolver, state, lover, profile, clock, checkAppointmentClock, retainedText);
                this.resolver = resolver;
                owner = sink.SpecialVoiceResolver;
            }

            public void VerifyReleased(UnityScenarioPresentationSink sink)
            {
                Need(!ReferenceEquals(sink.SpecialVoiceResolver, owner), "Exited scene retained its name voice owner.");
                Need(!resolver.Resolve("▲現在時刻▲", false).IsFullyResolved, "Exited scene retained its dynamic text bindings.");
            }
        }

        private static void CheckArchivedNames()
        {
            var method = typeof(LoverDiaryReplayContextSmokeTest).GetMethod("Create", BindingFlags.Static | BindingFlags.NonPublic);
            var fixtures = JObject.Parse(File.ReadAllText("tools/data/lover_diary_replay_context_native.json"));
            var cases = 0;
            foreach (var row in fixtures["rows"])
            {
                var args = new object[] { row, null, null, null, null };
                method.Invoke(null, args);
                var entry = (LovePlusLoverArchiveSummaryState.Entry)args[1];
                var source = (ScenarioGameState)args[2]; var progression = (LovePlusProgressionState)args[3];
                var profile = (LovePlusPlayerProfile)args[4];
                var baseline = Newtonsoft.Json.JsonConvert.SerializeObject(source.CaptureSnapshot());
                using (var applied = LovePlusLoverDiaryReplayContext.Apply(entry, source, progression, profile))
                {
                    var names = LovePlusLoverPlayerNameSession.CaptureArchive(applied.State);
                    var owner = new LovePlusLoverPlayerNameSession(applied.State, applied.Progression.LoverMode, applied.ReplayProfile, null);
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(applied.State.CaptureSnapshot());
                    for (var girl = 0; girl < 3; girl++)
                    {
                        var kind = girl == applied.Progression.LoverMode.GirlId && names.daily[4] == 0 ? (int)names.kind.Value : 0;
                        Need(owner.ResolveNativeVoice(0xffff0000u + (uint)girl) == LovePlusNativeNameVoice.Lookup(unchecked((ushort)names.codes[kind]), girl),
                            "Name voice used latest names instead of applied original archive.");
                        cases++;
                    }
                    Need(before == Newtonsoft.Json.JsonConvert.SerializeObject(applied.State.CaptureSnapshot()), "Reading archived name voices changed archive state/RNG.");
                }
                Need(baseline == Newtonsoft.Json.JsonConvert.SerializeObject(source.CaptureSnapshot()), "Archived name voices changed the real source save.");
            }
            Debug.Log("LOVEPLUS_ARCHIVED_NAME_VOICE_OK cases=" + cases);
        }

        public static LovePlusLoverPlayerNameSession NewNameOwner(ScenarioGameState state, Action<int, string> setText = null)
        {
            var profile = new LovePlusPlayerProfile("相川", "亘", "あいかわ", "わたる", "亘", 4, 14,
                LovePlusBloodType.A, "東京都", 0xb77, 1000);
            LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
            var date = new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id);
            var progression = new LovePlusProgressionState(originalDate: date);
            var lover = progression.LoverMode;
            lover.CompleteConfession(0, progression.Relationship(0), date);
            return new LovePlusLoverPlayerNameSession(state, lover, profile, null, setText);
        }

        private static void CheckLiveBindings()
        {
            var root = new GameObject("Native name voice actual bindings QA");
            var clip = AudioClip.Create("Resolved name voice controlled clip", 1600, 1, 16000, false);
            try
            {
                var source = root.AddComponent<AudioSource>(); source.playOnAwake = false;
                var sink = root.AddComponent<UnityScenarioPresentationSink>(); sink.Initialize(source, null, null, null, null);
                var state = new ScenarioGameState(); var texts = new Dictionary<int, string>();
                var owner = NewNameOwner(state, (id, value) => texts[id] = value);
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
                var requested = new List<uint>(); sink.VoiceRequested += requested.Add;
                sink.SpecialVoiceResolver = owner.ResolveNativeVoice;
                sink.VoiceResolver = id => id == 2932 || id == 31181 || id == 59348 ? clip : null;
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                var runtime = new ScenarioRuntime(state, commands);
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(8, 65535, 64, 500, 0xffff0000))) == ScenarioRuntimeStatus.Completed,
                    "Actual native8 did not resolve the saved name: " + runtime.Error);
                var slot = sink.VoicePlayback.Queue.Slots.Single(s => s.Selector != uint.MaxValue);
                Need(slot.Selector == 2932 && slot.Tag == -1 && slot.Volume == 127 && slot.DelayMilliseconds == 500 && requested.SequenceEqual(new uint[] { 2932 }),
                    "Resolved name voice lost tag/delay, kept wrong volume or requested the placeholder clip.");
                sink.RetireVoicePlayback();
                var cue = new SceneVoiceCue();
                typeof(SceneVoiceCue).GetProperty("VoiceId").SetValue(cue, 0xffff0000u);
                typeof(SceneVoiceCue).GetProperty("TimingValue").SetValue(cue, 10L);
                sink.PlayVoiceSequence(new[] { cue });
                Need(sink.VoicePlayback.Queue.Slots.Single(s => s.Selector != uint.MaxValue).Selector == 2932,
                    "SceneData/cache sequence bypassed the same name resolver.");
                Need(Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Reading a current name voice changed saved name state.");
                owner.Configure(commands, _ => ScenarioCommandResult.Completed());
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(334, 0, 0),
                    LoverDateScriptSmokeTest.Call(337))) == ScenarioRuntimeStatus.Completed, "Original name proposal commands did not produce a new current kind.");
                Need(owner.ResolveNativeVoice(0xffff0000) == 1000, "Actual334/337 writes did not reach the active girl's name voice query.");
                sink.RetireVoicePlayback(); sink.SpecialVoiceResolver = null;
                try { sink.PlayVoice(0xffff0000); throw new InvalidOperationException("Unbound reserved voice invented its owner."); }
                catch (NotSupportedException) { }
                var unknown = new LovePlusLoverPlayerNameSession(new ScenarioGameState(), new LovePlusLoverModeState(), LovePlusPlayerProfile.CreateDefault(), null);
                try { unknown.ResolveNativeVoice(0xffff0000); throw new InvalidOperationException("Missing saved names were fabricated."); }
                catch (NotSupportedException) { }
                try { owner.ResolveNativeVoice(0xffff0010); throw new InvalidOperationException("Unknown process+c8 owner was guessed."); }
                catch (NotSupportedException) { }
                sink.SpecialVoiceResolver = owner.ResolveNativeDateVoice;
                for (uint girl = 0; girl < 3; girl++)
                {
                    sink.RetireVoicePlayback();
                    Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(8, 17, 3, 500, 0xffff0010 + girl))) == ScenarioRuntimeStatus.Completed,
                        "Date's proven absent introduction failed in actual native8: " + runtime.Error);
                    var actual = sink.VoicePlayback.Queue.Slots.Single(s => s.Selector != uint.MaxValue);
                    Need(actual.Selector == LovePlusNativeNameVoice.Lookup(0xb77, (int)girl) && actual.Tag == 17 && actual.Volume == 127 &&
                        actual.DelayMilliseconds == 500 && texts[30] == LovePlusNativeNameVoice.MissingIntroductionText,
                        "Absent introduction lost default text, girl identity or original queue arguments.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(clip); }
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
