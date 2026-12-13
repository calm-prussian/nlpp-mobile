using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverSceneTalkCommandSmokeTest
    {
        private static readonly DateTime Clock = new(2026, 4, 15, 12, 0, 0);
        private static readonly char[] ScriptGirls = { 't', 'k', 'a' };

        public static void RunFromCommandLine() => Debug.Log(
            "LOVEPLUS_SCENE_TALK_COMMANDS_OK checks=" + Verify(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static int Verify(string repository)
        {
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(Path.Combine(repository, "build", "LovePlusContent", "v1"),
                new[] { LovePlusScenarioPlayerLoader.CatalogPackageId });
            Need(scan.Status == LovePlusContentScanStatus.Available, "Formal talk packages are unavailable.");
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(repository,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            using var input = File.OpenText(Path.Combine(repository, "tools/data/lover_date_archive_replay_native.json"));
            using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
            var archiveRows = JObject.Load(reader)["rows"];
            var checks = VerifyEmptyDefault();
            for (var girl = 0; girl < ScriptGirls.Length; girl++)
            {
                LovePlusLoadedScenario Load(int script, int index) => LovePlusScenarioPlayerLoader.Load(scan, catalog,
                    catalog.RequireEntry($"script/{ScriptGirls[girl]}{script}"), index, 0);
                var dateMove = Load(900, 19);
                var dateCafe = Load(900, 22);
                var meeting = Load(940, 1);
                var otherCafe = Load(941, 0);
                Need((uint)Find(otherCafe, 203).arguments.Single().value.value == (uint)girl &&
                    Find(otherCafe, 204).argument_count == 0, "The original 941 cafe selection and call changed.");
                checks += VerifyLive(girl, dateCafe, dateMove, calling: false);
                checks += VerifyLive(girl, meeting, meeting, calling: true);
                checks += VerifyDateReplay(girl, dateCafe, dateMove, database,
                    archiveRows.First(r => (int)r["girl"] == girl && (int)r["count"] == 1));
            }
            return checks;
        }

        public static int VerifyEmptyDefault()
        {
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Need(Run(vm, Call(203, 17), Call(204, 18, 19), Call(206, 20, 21), Call(207, 22), Call(208, 23))
                .SequenceEqual(new[] { (1u, 0UL), (2u, 0UL), (2u, 0UL), (1u, 0UL), (0u, 0UL) }) &&
                before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                "No host must use the native arity/zero results without writing old fallback keys.");
            return 1;
        }

        private static int VerifyLive(int scriptedGirl, LovePlusLoadedScenario cafe, LovePlusLoadedScenario move, bool calling)
        {
            // Give the meeting a different actual lover from the requested
            // girl. Its two move descriptors must still use the SBIN request.
            var activeGirl = calling ? (scriptedGirl + 1) % 3 : scriptedGirl;
            var live = new LovePlusPersistentSession(new LovePlusJsonSaveStore(Path.Combine(
                Application.temporaryCachePath, "scene-talk-smoke-unused")), localNowProvider: () => Clock);
            live.Progression.LoverMode.CompleteConfession(activeGirl, live.Progression.Relationship((uint)activeGirl),
                live.Progression.Calendar.OriginalDate);
            var draft = live.Progression.LoverMode.Appointments;
            draft.BeginDraft(calling ? 2 : 0);
            draft.SelectDate(Clock);
            draft.SelectSpot(calling ? 101 : 201);
            draft.CommitDraft(calling);
            var snapshot = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, 0, storyMode: live.StoryMode);
            snapshot.progression.profile_confession_date = Clock.AddDays(-30).ToString("O");
            var copy = LovePlusSaveCodec.Restore(snapshot);
            Need(LovePlusKissSessionCounters.TryApplyDelta(copy.ScenarioState, 10), "The new game's start counters are unknown.");
            var day = LovePlusLoverDayState.CreateFreshClock(Clock);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var resolver = new VerifiedChildren(cafe.Scripts);
            var vm = new ScenarioRuntime(copy.ScenarioState, commands, scriptResolver: resolver)
            { RejectGenericPortableCommands = true, ScriptBackground = 11079 };
            var date = new LovePlusLoverDateScriptState();
            using var stage = calling ? null : new LovePlusLoverDateStageContext(date,
                LovePlusLoverDateEntryContext.FromMainDateTask(copy.Progression.LoverMode.Appointments, Clock));
            using var meeting = calling ? new LovePlusLoverCallingDateSession(copy.ScenarioState, copy.Progression, Clock) : null;
            if (calling)
            {
                meeting.ConfigureConditions(copy.StoryMode.Profile, day);
                meeting.Configure(commands, vm);
            }
            else
            {
                stage.Bind(vm);
                stage.BindProcess(commands, new LovePlusLoverScriptProcessState());
                var conditions = new LovePlusLoverDreamProgressionInput(copy.Progression, Clock,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: copy.ScenarioState, playerProfile: copy.StoryMode.Profile, weatherAvailable: true, currentDay: day)
                    { NativeClockTime = Clock, IsFriendContext = false };
                new LovePlusLoverDateTalkSession(copy.ScenarioState, copy.Progression.LoverMode, date).Configure(commands,
                    new LovePlusLoverCallingConditionContext(copy.ScenarioState, conditions, () => vm.ScriptBackground,
                        Clock, copy.StoryMode.Profile, copy.Progression.LoverMode), vm);
            }

            var threshold = LovePlusKissSessionCounters.CafeThresholdFlag;
            var moveUntouched = false;
            var zeroArgumentKeptThreshold = false;
            vm.NativeCommandExecuted += (context, result) =>
            {
                if (context.Operation.function_id == 203 && context.Arguments.Count == 0 && !moveUntouched)
                    zeroArgumentKeptThreshold = context.GameState.ReadBitFlag(threshold) == 0;
                if (context.Operation.function_id == 207 && result.ScriptCallToken != 0)
                    moveUntouched = date.CaptureSnapshot().event_recording.pending == 0;
            };
            var results = Run(vm, Call(203), Find(move, 206), Call(206), Find(move, 208), Find(move, 207),
                Call(203, 17, 0x100u), Call(204, 19), Find(cafe, 203), Call(203), Find(cafe, 204),
                Call(206, uint.MaxValue), Call(208, 29), Call(207, 31, 37));
            var selectedCafe = results[9].Item2;
            var selectedMove = results[4].Item2;
            Need(results.Select(result => result.Item1).SequenceEqual(new uint[] { 0, 1, 0, 1, 0, 2, 1, 1, 0, 0, 1, 0, 2 }) &&
                selectedCafe != 0 && selectedMove != 0 && results[6].Item2 == 0 && results[12].Item2 == 0 &&
                resolver.Reached == 2 && moveUntouched && (byte)(selectedMove >> 56) == new byte[] { 0x14, 0x0b, 0x01 }[scriptedGirl],
                "Live original ABI, separate caches, requested girl or verified nested calls differ.");
            Need(zeroArgumentKeptThreshold && copy.ScenarioState.ReadBitFlag(threshold) == 1 &&
                LovePlusKissSessionCounters.TryRead(copy.ScenarioState, out var total, out var pending) && total == 10 && pending == 0,
                "The live cafe prerequisite did not consume exactly the pending count.");
            var recorded = date.CaptureSnapshot().event_recording;
            Need(recorded.pending == (!calling && !LovePlusLoverDateEventRecording.IsExcluded(selectedCafe) ? 1 : 0),
                "Only native204 in a Date may mark a record before the nested script.");
            Need(Run(vm, Call(204, 43), Call(207, 47), Call(208)).SequenceEqual(new[] { (1u, 0UL), (1u, 0UL), (0u, 0UL) }),
                "A newly admitted root inherited an earlier conversation token.");
            if (calling) meeting.Dispose(); else stage.Dispose();
            Need(vm.Start(Script(new[] { Call(208) })) == ScenarioRuntimeStatus.Faulted,
                "A retired conversation host still accepted a cache query.");
            return 4;
        }

        private static int VerifyDateReplay(int girl, LovePlusLoadedScenario cafe, LovePlusLoadedScenario move,
            LovePlusFriendConditionDatabase database, JToken row)
        {
            var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
            var state = new ScenarioGameState();
            var abilities = row["raw_abilities"].Select(value => (short)value).ToArray();
            for (var axis = 0; axis < abilities.Length; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            using var reader = new LovePlusLoverDateArchiveReader(archive);
            Need(reader.Select(0, 0), "The test recording has no Date head.");
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
            var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities, profile));
            using var replay = new LovePlusLoverDateReplaySession(state, progression, data, database, 1, 2);
            var recordedToken = data.RecordedEvents.Single().Token;
            var scripts = new ScenarioScriptCatalog().Add(Child(recordedToken));
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(replay.State, commands, scriptResolver: scripts) { RejectGenericPortableCommands = true };
            replay.BindStage(commands, vm, (_, _) => { }, _ => { });
            var before = JsonConvert.SerializeObject(replay.Date.CaptureSnapshot());
            var random = replay.State.CaptureRandomState();
            var calls = 0;
            vm.ScriptCallStarted += (_, _) => calls++;
            Need(Run(vm, Find(cafe, 203), Call(205), Find(cafe, 204), Find(move, 206), Find(move, 208), Find(move, 207))
                .SequenceEqual(new[] { (1u, 0UL), (0u, 0UL), (0u, 0UL), (1u, 0UL), (0u, 0UL), (0u, 0UL) }) &&
                calls == 0 && before == JsonConvert.SerializeObject(replay.Date.CaptureSnapshot()) &&
                random.SequenceEqual(replay.State.CaptureRandomState()), "Date diary borrowed live/ordinary conversation data.");
            Need(Run(vm, Call(1026, 0)).Single() == (1u, recordedToken) && calls == 1,
                "Clearing the selection caches suppressed the independent recorded Date event.");
            replay.CompleteStage(vm);
            Need(vm.Start(Script(new[] { Call(208) })) == ScenarioRuntimeStatus.Faulted,
                "Retired Date diary remained an active conversation host.");
            return 3;
        }

        private static ScenarioOperation Find(LovePlusLoadedScenario scene, int native) => scene.ScenarioObject.blocks
            .SelectMany(block => block.operations).Single(op => op.op == "call_native" && op.function_id == native);

        private static (uint, ulong)[] Run(ScenarioRuntime runtime, params ScenarioOperation[] operations)
        {
            var values = new List<(uint, ulong)>();
            void Observe(NativeCommandContext _, ScenarioCommandResult value) => values.Add((value.ReturnValue, value.ScriptCallToken));
            runtime.NativeCommandExecuted += Observe;
            try
            {
                Need(runtime.Start(Script(operations)) == ScenarioRuntimeStatus.Completed, "Talk script failed: " + runtime.Error);
                return values.ToArray();
            }
            finally { runtime.NativeCommandExecuted -= Observe; }
        }

        private static ScenarioObjectIr Child(ulong token)
        {
            var child = Script(Array.Empty<ScenarioOperation>(), unchecked((ushort)token));
            child.route = new ScenarioDispatchRoute
            {
                dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000UL)
            };
            return child;
        }

        private static ScenarioObjectIr Script(ScenarioOperation[] operations, int selector = 0)
        {
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = selector, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } }
            };
        }

        private sealed class VerifiedChildren : IScenarioScriptResolver
        {
            private readonly IScenarioScriptResolver scripts;
            public int Reached { get; private set; }
            public VerifiedChildren(IScenarioScriptResolver scripts) => this.scripts = scripts;
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr scenario)
            {
                scenario = null;
                if (!scripts.TryResolve(high, low, out var original)) return false;
                // Keep all real selectors and route identity. The no-op
                // bodies isolate cache, call/return and recording from UI.
                scenario = Script(Array.Empty<ScenarioOperation>());
                scenario.entry_points = original.entry_points.Select(entry => new ScenarioEntryPoint
                    { selector = entry.selector, target = "main" }).ToArray();
                scenario.route = original.route;
                Reached++;
                return true;
            }
        }

        private static void Need(bool check, string message)
        { if (!check) throw new InvalidOperationException(message); }
    }
}
