using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeAudioProcessCommandSmokeTest
    {
        private static readonly DateTime July = new DateTime(2026, 7, 18, 12, 0, 0);
        private static int checks;

        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            //Audio and its actual wait consumers; the broad historical chain
            //also launches unrelated embedded-model resource acceptance.
            NativeBackgroundMusicSmokeTest.RunModeDispatchFromCommandLine();
            NativeBackgroundMusicSmokeTest.RunFromCommandLine();
            NativeBackgroundMusicSmokeTest.RunSinkFromCommandLine();
            NativeAudioVolumeSmokeTest.RunFromCommandLine();
            NativeVoiceQueueSmokeTest.RunFromCommandLine();
            NativeVoiceQueueSmokeTest.RunSinkFromCommandLine();
            NativeSoundEffectPoolSmokeTest.RunFromCommandLine();
            NativeSoundEffectPoolSmokeTest.RunSinkFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusRegisteredAllWaitSmokeTest", "RunFromCommandLine");
            NativeSoundEnvelopeSmokeTest.RunFromCommandLine();
            SoundArchivePlayerSmokeTest.RunFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusFashionDisplayReplayHostSmokeTest", "RunFromCommandLine");
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusReplaySelectSkipHostSmokeTest", "RunFromCommandLine");
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusExamCorrectHostSmokeTest", "RunFromCommandLine");
            LoverDateMediaSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_AUDIO_PROCESS_REGRESSIONS_OK");
        }

        public static void RunOriginalCorpusFromCommandLine() => Run(false);

        public static void RunFromCommandLine() => Run(true);

        private static void Run(bool includeOwnerChecks)
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/audio_process_context_native.json")));
            Need((string)proof["schema"] == "loveplus-audio-process-context-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Audio Process oracle has a different source identity.");
            var document = NativeAudioVolumeSmokeTest.Document();
            var root = new GameObject("Native audio Process command QA");
            try
            {
                var sink = root.AddComponent<UnityScenarioAudioSink>();
                var selected = 0;
                var unsupportedRawOwners = 0;
                foreach (JObject row in proof["selectors"])
                {
                    //Use the original Friend projection for normal mode1;
                    //do not manufacture illegal girl/type saved records for
                    //the ARM fixture's raw owner-memory boundary rows.
                    if ((bool)row["relationship"] && ((uint)row["girl"] >= 3 || (uint)row["character"] >= 4))
                    {
                        unsupportedRawOwners++;
                        continue;
                    }
                    CheckOracleRow(document, sink, row, false);
                    selected++;
                }
                foreach (JObject row in proof["resolver"])
                    CheckOracleRow(document, sink, row, true);
                foreach (JObject row in proof["mood"])
                    CheckOracleRow(document, sink, row, true);
                //The present-Process context rows intentionally intercept the
                //original resolver. Only its actually absent-Process rows are
                //complete output observations.
                foreach (JObject row in proof["context"].Where(row => !(bool)row["process"]))
                    CheckOracleRow(document, sink, row, false);
                Debug.Log("LOVEPLUS_NATIVE_AUDIO_PROCESS_CORPUS_OK checks=" + checks + " selectors=" + selected +
                    " resolver=" + proof["resolver"].Count() + " mood=" + proof["mood"].Count() + " rawOwnerBoundaries=" + unsupportedRawOwners);
                CheckNativeWeeks(proof);
                if (includeOwnerChecks)
                {
                    CheckRelationshipAndLifetime(document, sink);
                    CheckClockLifetime(document, sink, (JArray)proof["resolver"]);
                    CheckRawBackground(document, sink);
                    CheckMapReader();
                    Debug.Log("LOVEPLUS_NATIVE_AUDIO_PROCESS_OK checks=" + checks + " selectors=" + selected +
                    " resolver=" + proof["resolver"].Count() + " rawOwnerBoundaries=" + unsupportedRawOwners +
                    " actual VM/sink, per-Process relationship/raw background, Today/Process/RTC, retirement and Map source");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckNativeWeeks(JObject proof)
        {
            var resolver = typeof(LovePlusAudioDocument).Assembly.GetType("LovePlus.Scenario.LovePlusSpotBgmResolver");
            var method = resolver.GetMethod("WeekCycleIndex", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            foreach (var row in proof["week_cycle"]["samples"])
            {
                var token = row["date"];
                var date = token.Type == JTokenType.Date ? token.Value<DateTime>() :
                    DateTime.ParseExact((string)token, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                var index = (int)method.Invoke(null, new object[] { date });
                var native = LovePlusAudioWeekCycleTable.Get(index);
                Need(index == (int)row["native_index"] && native.BgmA == (int)row["bgm_a"] && native.BgmB == (int)row["bgm_b"],
                    "Date-to-native-week lookup borrowed the old dummy0 resource row or omitted native52.");
            }
        }

        private sealed class BoundVm
        {
            public readonly NativeCommandRegistry Commands;
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusAudioProcessCommands.Inputs Inputs;
            public DateTime Clock = July;
            public DateTime Rtc = July;
            public int? Mode = 0;
            public bool Valid = true;
            public int ClockReads, ValidationReads, MapReads;
            public readonly List<DateTime> RtcSamples = new List<DateTime>();
            public LovePlusSpotScheduleContext Map = new LovePlusSpotScheduleContext(-1, 3);

            public BoundVm(LovePlusAudioDocument document, UnityScenarioAudioSink sink,
                LovePlusLoverModeState relationship = null, bool processPresent = true, byte replay = 0,
                IScenarioAudioSink commandSink = null)
            {
                Commands = LovePlusNativeCommands.CreateDefault(null, audio: commandSink ?? sink);
                Runtime = new ScenarioRuntime(new ScenarioGameState(), Commands)
                {
                    LoverScriptProcess = processPresent ? new LovePlusLoverScriptProcessState(replay,
                        contextClockMode: 0, launchResourceSelector: 2) : null,
                    RealTimeClock = () => throw new InvalidOperationException("Audio borrowed the unrelated runtime RTC.")
                };
                //The observed Process provider must win over an unrelated
                //runtime fallback and the sink's previous presentation state.
                Runtime.BindScriptClock(new DateTime(2042, 2, 2, 2, 0, 0));
                Inputs = new LovePlusAudioProcessCommands.Inputs
                {
                    ProcessPresent = processPresent,
                    Document = document,
                    ContextMode = () => Mode,
                    Relationship = relationship,
                    Clock = () => { ClockReads++; return Clock; },
                    ScheduleClock = () => { RtcSamples.Add(Rtc); return Rtc; },
                    ScheduleContext = _ => { MapReads++; return Map; },
                    Validate = () =>
                    {
                        ValidationReads++;
                        if (!Valid) throw new InvalidOperationException("Retired controlled host.");
                    }
                };
                LovePlusAudioProcessCommands.Bind(Runtime, Inputs);
                Runtime.NativeCommandExecuted += (command, result) =>
                {
                    if (command.Operation.function_id is not (9 or 23 or 24)) return;
                    Need(result.ReturnValue == command.Arguments.Count && result.Ticket == null &&
                        command.CompatibilityFallback == null,
                        "Actual audio selection changed arity, suspended or entered the generic fallback.");
                };
            }

            public void Call(int native, params uint[] arguments) => Run(CallOperation(native, arguments));
            public void Run(params ScenarioOperation[] operations) => Need(Runtime.Start(
                NativeAsyncRegistrationSmokeTest.Program(operations)) == ScenarioRuntimeStatus.Completed,
                "Actual audio Process command failed: " + Runtime.Error);
        }

        private static LovePlusLoverModeState Relationship(int girl, int type, int mode = 2)
        {
            if (mode == 1)
            {
                //Invoke the production no-record mode1 constructor, rather
                //than force a mode1 value into an invalid persisted snapshot.
                var factory = typeof(LovePlusLoverModeState).GetMethod("CreateEventGalleryProjection",
                    BindingFlags.NonPublic | BindingFlags.Static);
                var friend = (LovePlusLoverModeState)factory.Invoke(null, new object[]
                    { girl, LovePlusNativePersonalityState.CreateFriend((uint)girl), true });
                Need(friend.NativeMode == 1 && !friend.HasNativeRecord && friend.GirlId == -1,
                    "Actual Friend projection invented a retained Lover record.");
                return friend;
            }
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2026, 7, 18, LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship((uint)girl).SetCharacterType(type);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                progression.Calendar.OriginalDate);
            if (mode == 3) progression.LoverMode.SuspendForFriendReplay();
            return progression.LoverMode;
        }

        private static DateTime Date(JToken token) => token.Type == JTokenType.Date
            ? token.Value<DateTime>()
            : DateTime.ParseExact((string)token, "yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None);

        private static void CheckOracleRow(LovePlusAudioDocument document, UnityScenarioAudioSink sink,
            JObject row, bool preseed)
        {
            sink.Initialize(document, null);
            var unavailable = new List<uint>();
            void Unavailable(ScenarioAudioBus bus, uint selector, string reason) => unavailable.Add(selector);
            sink.PlaybackUnavailable += Unavailable;
            try
            {
                if (preseed)
                {
                    sink.Play(ScenarioAudioBus.BackgroundMusic, 0x010001ee, new uint[] { 0x010001ee });
                    sink.Play(ScenarioAudioBus.Environment, 0x01000354, new uint[] { 0x01000354 });
                }
                var relationship = (bool)row["relationship"]
                    ? Relationship((int)row["girl"], (int)row["character"], (int)row["relation_mode"]) : null;
                var owner = new BoundVm(document, sink, relationship, (bool)row["process"], (byte)row["replay"])
                {
                    Mode = (int)row["mode"],
                    Rtc = Date(row["rtc_clock"])
                };
                var today = row["today_clock"].Type == JTokenType.Null ? (DateTime?)null : Date(row["today_clock"]);
                owner.Inputs.TodayPresent = today.HasValue;
                owner.Inputs.ScheduleTodayPresent = (bool?)row["global_today"] ?? false;
                owner.Clock = today ?? Date(row["process_clock"]);
                var map = row["map"];
                owner.Map = new LovePlusSpotScheduleContext(
                    (bool)map["present"] ? (int)map["current_root"] : -1,
                    (bool)map["present"] ? (int)map["category"] : 3);
                LovePlusReviewedStateQueryCommands.ObserveBackground(owner.Runtime, (int)row["raw_background"], 10419);
                owner.Commands.Register(65530, _ =>
                {
                    owner.Clock = Date(row["process_clock"]);
                    return ScenarioCommandResult.Completed();
                });
                owner.Run(CallOperation(65530), CallOperation((int)row["native"], row["arguments"].Values<uint>().ToArray()));
                CompareOutput(document, sink, (JArray)row["audio"], unavailable);
                Need(owner.RtcSamples.Count == (int)row["rtc_reads"],
                    "Location music used the wrong number of fresh schedule RTC samples: " + row["raw_background"]);
                var schedule = (JArray)row["schedule_queries"];
                Need(owner.MapReads == schedule.Count,
                    "Location music borrowed or eagerly read a Map schedule owner.");
                if ((int)row["native"] == 24 && (bool)row["process"])
                {
                    var actual = sink.LastSpotBgmResolution;
                    Need(actual != null && actual.RawSpotId == (int)row["raw_background"] &&
                        actual.ResolverSpotId == (int)row["resolver_spot"] &&
                        actual.SpotScheduleState == (schedule.Count == 0 ? (int?)null : (int)schedule.Last["result"]),
                        "Actual location output changed raw/normalized background or original Map schedule result: " +
                        "raw=" + row["raw_background"] + " rtc=" + row["rtc_clock"] + " appToday=" + row["global_today"] +
                        " expected=" + (schedule.Count == 0 ? "none" : schedule.Last["result"].ToString()) +
                        " actual=" + actual?.SpotScheduleState);
                }
            }
            finally { sink.PlaybackUnavailable -= Unavailable; }
        }

        private static void CompareOutput(LovePlusAudioDocument document, UnityScenarioAudioSink sink,
            JArray expected, IReadOnlyCollection<uint> unavailable)
        {
            var bgm = expected.FirstOrDefault(value => (string)value["operation"] == "bgm");
            if (bgm != null)
            {
                var selector = (uint)bgm["arguments"][0];
                if (document.TryGet(selector, out _))
                    Need(sink.BackgroundMusic.HasHandle && sink.BackgroundMusic.Selector == selector,
                        "Actual BGM output differs from original selector " + selector.ToString("x8"));
                else
                    Need(!sink.BackgroundMusic.HasHandle && unavailable.Contains(selector),
                        "Unknown original direct selector fabricated an output instead of the existing explicit rejection.");
            }
            else
                Need(!sink.BackgroundMusic.HasHandle && unavailable.Count == 0,
                    "An original no-play/stop branch produced BGM or attempted a resource lookup.");
            var ambience = expected.FirstOrDefault(value => (string)value["operation"] == "ambience");
            var active = sink.SoundEffectPool.Slots.Where(slot => slot.State == 2).ToArray();
            Need(ambience == null ? active.Length == 0 : active.Length == 1 &&
                active[0].Selector == (uint)ambience["arguments"][0],
                "Actual environment output differs from the original play/stop branch.");
        }

        private static void CheckRelationshipAndLifetime(LovePlusAudioDocument document, UnityScenarioAudioSink sink)
        {
            sink.Initialize(document, null);
            var first = new BoundVm(document, sink, Relationship(0, 2));
            var second = new BoundVm(document, sink, Relationship(2, 3));
            first.Call(23, 9000, 1);
            Need(sink.BackgroundMusic.Selector == 0x010001f5, "Unmatched girl borrowed the current Lover type.");
            first.Call(9, 1001);
            Need(sink.BackgroundMusic.Selector == 0x010001f4, "Dynamic1001 borrowed the preceding native23 girl's sink state.");
            first.Call(23, 0);
            Need(sink.BackgroundMusic.Selector == 0x010001f1, "Matching native23 lost the Process relationship type.");
            first.Mode = 255;
            first.Call(23, 0);
            Need(sink.BackgroundMusic.Selector == 0x010001ef, "Nonzero Process+e4 incorrectly selected a relationship theme.");
            first.Mode = 0;
            first.Inputs.Relationship = Relationship(0, 2, 3);
            Need(!first.Inputs.Relationship.IsActive, "Mode3 fixture unexpectedly has an active normal-bank Lover.");
            first.Call(23, 0);
            Need(sink.BackgroundMusic.Selector == 0x010001f1, "Retained mode3 partner was treated as missing by IsActive.");
            second.Call(9, 1001);
            Need(sink.BackgroundMusic.Selector == 0x01000200, "Second VM borrowed another Process's partner.");
            first.Call(9, 1001);
            Need(sink.BackgroundMusic.Selector == 0x010001f4, "Shared audio output overwrote the first VM's source relationship.");
            first.Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var before = sink.BackgroundMusic.Selector;
            Need(first.Runtime.Start(NativeAsyncRegistrationSmokeTest.Program(CallOperation(23, 0))) == ScenarioRuntimeStatus.Faulted &&
                sink.BackgroundMusic.Selector == before, "A replacement Process retained its predecessor's audio binding.");
            var reads = first.ValidationReads;
            first.Inputs.Document = null;
            first.Inputs.ContextMode = () => throw new InvalidOperationException("Zero argument read mode.");
            first.Inputs.Clock = () => throw new InvalidOperationException("Zero argument read clock.");
            first.Inputs.Validate = () => throw new InvalidOperationException("Zero argument read retired owner.");
            first.Run(CallOperation(9), CallOperation(23));
            Need(first.ValidationReads == reads && sink.BackgroundMusic.Selector == before,
                "Zero-argument9/23 consulted a retired owner or changed playback.");
            second.Call(9, 1001);
            Need(sink.BackgroundMusic.Selector == 0x01000200, "Retiring one VM invalidated another VM's audio owner.");
        }

        private static void CheckClockLifetime(LovePlusAudioDocument document, UnityScenarioAudioSink sink, JArray rows)
        {
            sink.Initialize(document, null);
            var owner = new BoundVm(document, sink, Relationship(0, 0));
            LovePlusReviewedStateQueryCommands.ObserveBackground(owner.Runtime, 10684, 10419);
            var later = new DateTime(2026, 11, 15, 12, 0, 0);
            var original = (JObject)rows.First(row => (int)row["raw_background"] == 10684 &&
                row["today_clock"].Type != JTokenType.Null && Date(row["today_clock"]) == July &&
                Date(row["process_clock"]) == July && (int)row["mode"] == 0);
            var next = (JObject)rows.First(row => (int)row["raw_background"] == 10684 &&
                row["today_clock"].Type != JTokenType.Null && Date(row["today_clock"]) == later && (int)row["mode"] == 0);
            owner.Commands.Register(65530, _ => { owner.Clock = later; return ScenarioCommandResult.Completed(); });
            Need(owner.Runtime.Start(NativeAsyncRegistrationSmokeTest.Program(CallOperation(24), CallOperation(65530),
                CallOperation(5, 1), CallOperation(24))) == ScenarioRuntimeStatus.Suspended,
                "Clock lifecycle fixture did not reach the real native timer boundary.");
            CompareOutput(document, sink, (JArray)original["audio"], Array.Empty<uint>());
            var ticket = owner.Runtime.PendingTicket;
            var clockReads = owner.ClockReads;
            var rejected = false;
            try { owner.Runtime.Start(NativeAsyncRegistrationSmokeTest.Program(CallOperation(24))); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected && owner.ClockReads == clockReads && ReferenceEquals(ticket, owner.Runtime.PendingTicket),
                "A rejected root replaced the existing Today snapshot or pending VM.");
            Need(owner.Runtime.Resume(ticket) == ScenarioRuntimeStatus.Completed, "Audio clock fixture failed to resume.");
            CompareOutput(document, sink, (JArray)original["audio"], Array.Empty<uint>());
            owner.Call(24);
            CompareOutput(document, sink, (JArray)next["audio"], Array.Empty<uint>());
            LovePlusReviewedStateQueryCommands.ObserveBackground(owner.Runtime, 10014, 10684);
            owner.RtcSamples.Clear();
            owner.Rtc = July;
            owner.Commands.Register(65530, _ => { owner.Rtc = new DateTime(2026, 1, 1); return ScenarioCommandResult.Completed(); }, replace: true);
            owner.Run(CallOperation(24), CallOperation(65530), CallOperation(24));
            Need(owner.RtcSamples.SequenceEqual(new[] { July, new DateTime(2026, 1, 1) }),
                "Two location queries in one root reused a frozen Process/Today date as the schedule RTC.");
            sink.Initialize(document, null);
            var probe = new RequestProbe(sink);
            var ordered = new BoundVm(document, sink, Relationship(0, 0), commandSink: probe);
            LovePlusReviewedStateQueryCommands.ObserveBackground(ordered.Runtime, 10416, 10014);
            probe.AfterBgmRequest = () =>
            {
                Need(sink.BackgroundMusic.HasHandle, "RTC ordering probe did not use the real BGM manager request.");
                ordered.Rtc = new DateTime(2026, 5, 3);
            };
            ordered.Call(24);
            Need(ordered.RtcSamples.SequenceEqual(new[] { new DateTime(2026, 5, 3) }),
                "Native24 sampled its schedule RTC before the original BGM start/keep request.");
        }

        //Observe the6db548-equivalent request, not PlaybackStarted, which
        //reports later asynchronous clip output and cannot fire in EditMode.
        private sealed class RequestProbe : IScenarioAudioSink
        {
            private readonly IScenarioAudioSink sink;
            public Action AfterBgmRequest;
            public RequestProbe(IScenarioAudioSink sink) { this.sink = sink; }
            public void Play(ScenarioAudioBus bus, uint selector, IReadOnlyList<uint> args)
            {
                sink.Play(bus, selector, args);
                if (bus == ScenarioAudioBus.BackgroundMusic) AfterBgmRequest?.Invoke();
            }
            public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> args) => sink.Stop(bus, args);
            public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> args) => sink.SetVolume(bus, args);
            public void StartFootsteps(IReadOnlyList<uint> args) => sink.StartFootsteps(args);
            public void StopFootsteps(IReadOnlyList<uint> args) => sink.StopFootsteps(args);
            public void SetGirlBgm(IReadOnlyList<uint> args) => sink.SetGirlBgm(args);
            public void SetSpotBgm() => sink.SetSpotBgm();
            public void PlayEventMusic(uint selector, bool independent, uint milliseconds) => sink.PlayEventMusic(selector, independent, milliseconds);
            public void SetLipSync(bool enabled) => sink.SetLipSync(enabled);
            public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind) => sink.CreateWaitTicket(kind);
        }

        private static void CheckRawBackground(LovePlusAudioDocument document, UnityScenarioAudioSink sink)
        {
            sink.Initialize(document, null);
            sink.ConfigureSpotBgmContextProvider(() => new LovePlusSpotBgmContext(10419,
                new DateTime(2041, 1, 1), 2, new LovePlusSpotScheduleContext(301, 0)));
            var owner = new BoundVm(document, sink, Relationship(0, 0));
            LovePlusReviewedStateQueryCommands.ObserveBackground(owner.Runtime, 10027, 10419);
            Need(LovePlusReviewedStateQueryCommands.EffectiveBackground(owner.Runtime) == 10419,
                "Raw-background fixture did not retain a distinct override.");
            owner.Call(24);
            Need(sink.LastSpotBgmResolution.RawSpotId == 10027 && sink.LastSpotBgmResolution.ResolverSpotId == 2 &&
                sink.BackgroundMusic.Selector == 0x0100022b,
                "Native24 used the background override or a previous renderer/sink provider.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(owner.Runtime, -1, 10027);
            owner.Call(24);
            Need(sink.LastSpotBgmResolution.StopBgm && sink.LastSpotBgmResolution.StopAmbience &&
                !sink.BackgroundMusic.HasHandle && sink.SoundEffectPool.Slots.All(slot => slot.State != 2),
                "An unknown raw background borrowed its override instead of both original200ms stop branches.");
        }

        private static void CheckMapReader()
        {
            var fresh = new ScenarioGameState();
            LovePlusDownloadedSpotEventState.InitializeNewPlayer(fresh);
            Need(new LovePlusDownloadedSpotEventState(fresh).TryReadAudioScheduleContext(0, out var zero) &&
                zero.CurrentSpotRoot == 0 && zero.SpotRootCategory == 3,
                "Known calloc Map source was confused with a missing observation or an invented first row.");
            var source = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            Word(source, 0, 3);
            Word(source, 4, 0xabfeffffu);
            Word(source, 8, 0x0004ffffu);
            Word(source, 12, 0x00ff8000u);
            Word(source, 0x234, 0x7788fffeu);
            var state = new ScenarioGameState();
            var reader = new LovePlusDownloadedSpotEventState(state);
            reader.ImportOriginalSource(source);
            Need(reader.TryReadAudioScheduleContext(-1, out var first) && first.CurrentSpotRoot == -2 && first.SpotRootCategory == 254 &&
                reader.TryReadAudioScheduleContext(-32768, out var signed) && signed.SpotRootCategory == 255 &&
                reader.TryReadAudioScheduleContext(65535, out var fullTarget) && fullTarget.SpotRootCategory == 3,
                "Map reader changed signed16 source roots, first duplicate, unsigned category or the full target integer.");
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                JsonConvert.SerializeObject(state.CaptureSnapshot())));
            Need(new LovePlusDownloadedSpotEventState(restored).TryReadAudioScheduleContext(-1, out var persisted) &&
                persisted.CurrentSpotRoot == -2 && persisted.SpotRootCategory == 254,
                "Map schedule source lost byte identity across JSON save/reload.");
            source = new byte[LovePlusDownloadedSpotEventState.SourceSize];
            Word(source, 0, 120);
            for (var index = 0; index < 119; index++) Word(source, 4 + index * 4, (uint)(1000 + index) | 3u << 16);
            Word(source, 4 + 119 * 4, 301u | 129u << 16);
            reader.ImportOriginalSource(source);
            Need(reader.TryReadAudioScheduleContext(301, out var last) && last.SpotRootCategory == 129,
                "Map schedule search omitted its120th valid row.");
            Word(source, 0, 121);
            reader.ImportOriginalSource(source);
            var invalid = false;
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            try { reader.TryReadAudioScheduleContext(301, out _); }
            catch (FormatException) { invalid = true; }
            Need(invalid && before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                "Invalid Map header121 was accepted or query mutated its source.");
            var partial = new ScenarioGameState();
            partial.WriteNativeValue(LovePlusDownloadedSpotEventState.KnownKey, 1);
            partial.WriteNativeValue(LovePlusDownloadedSpotEventState.KnownKey + 1, 0);
            Need(!new LovePlusDownloadedSpotEventState(partial).TryReadAudioScheduleContext(0, out var absent) && absent == null &&
                !new LovePlusDownloadedSpotEventState(new ScenarioGameState()).TryReadAudioScheduleContext(0, out _),
                "Partial or unknown legacy Map source borrowed the new-player zero constructor.");
        }

        private static void Word(byte[] bytes, int offset, uint value)
        {
            for (var index = 0; index < 4; index++) bytes[offset + index] = (byte)(value >> (index * 8));
        }
        private static ScenarioOperation CallOperation(int native, params uint[] arguments) =>
            LoverDateScriptSmokeTest.Call(native, arguments);
        private static void Need(bool condition, string message)
        {
            checks++;
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
