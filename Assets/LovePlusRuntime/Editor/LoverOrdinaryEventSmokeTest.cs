using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverOrdinaryEventSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_ordinary_event_native.json"));
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            foreach (var row in doc["command_cases"])
            {
                var visited = new JArray(); var draws = new JArray(); var policy = (string)row["policy"];
                var candidates = LovePlusLoverOrdinaryEventSession.CollectCommandTalk(database, (uint)row["girl"], p =>
                {
                    visited.Add(new JArray((uint)p.Selector, unchecked((uint)p.Operand), p.Argument, p.AuxiliaryArgument));
                    return policy == "all" || policy == "flags" && new[] { 0,13,18,19,22,23,26,27,30,31 }.Contains((int)p.Selector);
                });
                var pool = new JArray(candidates.Select(c => new JObject { ["token"] = c.Token.ToString("x16"), ["flag"] = c.NativeFlag }));
                var picked = LovePlusLoverDateEventResolver.Pick(candidates, bound =>
                    { draws.Add(bound); return (bool)row["last"] ? bound - 1 : 0; });
                Need(JToken.DeepEquals(pool, row["pool"]) && JToken.DeepEquals(visited, row["visited"]) &&
                    JToken.DeepEquals(draws, row["draws"]) && (picked?.Token ?? 0).ToString("x16") == (string)row["selected"],
                    "Original Lover304 descriptor/predicate/pool/picker differs: " + row["girl"] + "/" + policy);
            }
            foreach (var row in doc["tables"]["fixed_getters"])
                Need(LovePlusLoverOrdinaryEventData.FixedToken((uint)row["girl"]).ToString("x16") == (string)row["token"],
                    "Original145 table/invalid girl differs.");
            foreach (var row in doc["tables"]["selected_girls"])
                Need(LovePlusLoverOrdinaryEventData.SelectedGirl((byte)row["mode"], (uint)row["girl"]) == (uint)row["result"],
                    "Original72693c mode3/invalid-girl selection differs.");
            for (var girl = 0; girl < 3; girl++)
            {
                VerifyCapturedProcess(girl); VerifyLiveQueries(girl, false); VerifyLiveQueries(girl, true);
            }
            LoverEventArchiveSmokeTest.RunRegressionsFromCommandLine();
            LoverCallingTalkSmokeTest.RunFromCommandLine();
            LoverCallingConditionSmokeTest.RunFromCommandLine();
            LoverDateEventResolverSmokeTest.RunFromCommandLine();
            LoverDateLocationConditionSmokeTest.RunFromCommandLine();
            ScheduledSkinshipSessionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_ORDINARY_EVENT_OK graphs=18 fixed=6 three-girl VM/nested/arity/zero/cache/counter/record/retired");
        }

        private static void VerifyLiveQueries(int girl, bool mature)
        {
            var clock = new DateTime(2026, 10, 25, 12, 23, 45, 678);
            var path = Path.GetFullPath("build/ordinary-selectors-20261031/queries-" + girl + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            var fresh = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), "component");
            fresh.StartNewGame(new LovePlusPlayerProfile("测试", "玩家", "てすと", "ぷれいやー", 4, 14));
            fresh.Progression.LoverMode.CompleteConfession(girl, fresh.Progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2026, 10, 18, LovePlusOriginalCalendarDateSeed.Id));
            var snapshot = LovePlusSaveCodec.Capture(fresh.Progression, fresh.ScenarioState, 0, storyMode: fresh.StoryMode);
            snapshot.progression.profile_confession_date = clock.AddDays(-7).ToString("O");
            var restored = LovePlusSaveCodec.Restore(snapshot); var game = restored.ScenarioState;
            var progression = restored.Progression;
            if (mature)
            {
                progression.LoverMode.ApplyClockFeeling(192);
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(game).Set(axis, 255);
            }
            if (!LovePlusKissSessionCounters.TryRead(game, out _, out _)) LovePlusKissSessionCounters.InitializeNewPlayer(game);
            var daySnapshot = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
            daySnapshot.plan.active_slot = 1; daySnapshot.grades[1] = 3; daySnapshot.categories[1] = 1;
            var row = daySnapshot.plan.slots[1]; row.category = 1; row.grade = 3; row.event_processed = 1;
            row.event_state = new LovePlusLoverSchedulePlanEventSnapshot { type = 3, subtype = 10,
                token = 0x1003a800440003e8, date = clock.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            var day = LovePlusLoverDayState.Restore(daySnapshot);
            var commands = LovePlusNativeCommands.CreateDefault(null); var scripts = new ComponentScripts();
            var runtime = new ScenarioRuntime(game, commands, scriptResolver: scripts)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(), ScriptWeather = 2 };
            runtime.BindScriptInputs(clock, restored.StoryMode.Profile);
            var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(clock);
            var selected = new List<ulong>();
            var calendar = new LovePlusLoverCalendar(restored.StoryMode.Profile, progression.ProfileConfessionDate, girl);
            using (var queries = new LovePlusLoverOrdinaryEventSession(runtime, commands, progression, restored.StoryMode.Profile,
                day, clock, (background, time) => LovePlusRenewalEnvironment.ResolveWithoutReputation(background, time,
                    id => calendar.TryIsDay(time, id, out var value) ? value : throw new InvalidOperationException("Component calendar unavailable."),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(time)).SpecialSpot))
            using (var capture = new LovePlusLoverEventArchiveCapture(runtime, commands, diary, clock, row.event_state.token,
                10, new LovePlusLoverDiaryContextSnapshot { girl = girl, abilities = new[] { 0,0,0,0 } },
                day.Plan.CaptureSnapshot(), 1, _ => new LovePlusCoordinateAppearance(), () => 1))
            {
                runtime.NativeCommandExecuted += (c, result) =>
                {
                    if (c.Operation.function_id == 304) selected.Add(runtime.CommandTalkScriptToken);
                    else if (queries.TryReadSelectedToken((uint)c.Operation.function_id, out var token)) selected.Add(token);
                };
                var status = runtime.Start(Script(new[] { LoverDateScriptSmokeTest.Call(315, (uint)girl),
                    LoverDateScriptSmokeTest.Call(203, (uint)girl), LoverDateScriptSmokeTest.Call(206, (uint)girl),
                    LoverDateScriptSmokeTest.Call(304), LoverDateScriptSmokeTest.Call(144, (uint)girl) }));
                Need(status == ScenarioRuntimeStatus.Completed, "Live ordinary condition owners failed: " + runtime.Error);
                var completed = capture.Complete(runtime); Need(completed != null, "Live query stream was discarded.");
                Need(completed.Current.TryGetArchiveOwners(out var summaries, out var pools, out var indices), "Live query pools absent.");
                var events = pools.CaptureSnapshot().events; var node = summaries.Get(indices[0]).root.Value;
                var recorded = new List<ulong>();
                while (node != ushort.MaxValue) { recorded.Add(events[node].token); node = events[node].next; }
                Need(selected.Count == 5 && recorded.SequenceEqual(new[] { row.event_state.token }.Concat(selected)),
                    "Live selected tokens and recording differ.");
                File.WriteAllText(Path.Combine(path, "selected.json"), JsonConvert.SerializeObject(new { girl, mature,
                    selected = selected.Select(t => t.ToString("x16")), nested = scripts.Tokens.Select(t => t.ToString("x16")),
                    scope = "Explicit selected RTM component; real conditions/STAT/refine/RNG; nested bodies are component return19, not full original gameplay." }, Formatting.Indented));
            }
        }

        private static void VerifyCapturedProcess(int girl)
        {
            var clock = new DateTime(2026, 10, 25, 12, 23, 45, 678);
            var game = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2026, 10, 18, LovePlusOriginalCalendarDateSeed.Id));
            LovePlusKissSessionCounters.InitializeNewPlayer(game);
            Need(LovePlusKissSessionCounters.TryApplyDelta(game, 11), "Component kiss count was not initialized.");
            var profile = new LovePlusPlayerProfile("测试", "玩家", "てすと", "ぷれいやー", 4, 14);
            var daySnapshot = LovePlusLoverDayState.CreateFreshClock(clock).CaptureSnapshot();
            daySnapshot.plan.active_slot = 1; var row = daySnapshot.plan.slots[1];
            daySnapshot.grades[1] = 3; daySnapshot.categories[1] = 1;
            row.category = 1; row.grade = 3; row.event_processed = 1;
            row.event_state = new LovePlusLoverSchedulePlanEventSnapshot { type = 3, subtype = 10,
                token = 0x1003a800440003e8, date = clock.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            var day = LovePlusLoverDayState.Restore(daySnapshot);
            var commands = LovePlusNativeCommands.CreateDefault(null); var resolver = new ComponentScripts();
            var runtime = new ScenarioRuntime(game, commands, scriptResolver: resolver)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(), ScriptWeather = 2 };
            runtime.BindScriptInputs(clock, profile);
            var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(clock);
            var beforeDiary = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
            var results = new List<(uint, uint)>();
            var random = game.CaptureRandomState();
            using (var selectors = new LovePlusLoverOrdinaryEventSession(runtime, commands, progression, profile, day, clock))
            using (var capture = new LovePlusLoverEventArchiveCapture(runtime, commands, diary, clock,
                row.event_state.token, 10, new LovePlusLoverDiaryContextSnapshot { girl = girl, abilities = new[] { 1,2,3,4 } },
                day.Plan.CaptureSnapshot(), 1, _ => new LovePlusCoordinateAppearance(), () => 1))
            {
                runtime.NativeCommandExecuted += (c, result) => results.Add((checked((uint)c.Operation.function_id), result.ReturnValue));
                var status = runtime.Start(Script(new[] { LoverDateScriptSmokeTest.Call(145, (uint)girl),
                    LoverDateScriptSmokeTest.Call(145, 37, 3), LoverDateScriptSmokeTest.Call(203, 3),
                    LoverDateScriptSmokeTest.Call(206, uint.MaxValue), LoverDateScriptSmokeTest.Call(315, (uint)((girl + 1) % 3)),
                    LoverDateScriptSmokeTest.Call(316), LoverDateScriptSmokeTest.Call(144, 3) }));
                Need(status == ScenarioRuntimeStatus.Completed, "Ordinary component VM failed: " + runtime.Error);
                Need(results.SequenceEqual(new[] { (145u,1u), (145u,2u), (203u,1u), (206u,1u), (315u,1u), (316u,0u), (144u,1u) }),
                    "Ordinary command arity was replaced by nested return value.");
                Need(resolver.Tokens.SequenceEqual(new[] { LovePlusLoverOrdinaryEventData.FixedToken((uint)girl),
                    LovePlusLoverCallingTalkResolver.Fallback("walking", (girl + 1) % 3) }), "Selected/cached nested token differs.");
                Need(random.SequenceEqual(game.CaptureRandomState()), "Empty/foreign/fixed queries consumed RNG.");
                Need(LovePlusKissSessionCounters.TryRead(game, out var total, out var pending) && total == 11 && pending == 0 &&
                    game.ReadBitFlag(LovePlusKissSessionCounters.CafeThresholdFlag) == 1,
                    "Invalid-girl cafe did not apply the original pre-query counter writer.");
                Need(selectors.CafeToken == 0 && selectors.MoveToken == 0 && selectors.WalkingToken == resolver.Tokens[1],
                    "Process-local caches were lost during nested calls.");
                var completed = capture.Complete(runtime);
                Need(completed != null, "The ordinary capture was unavailable.");
                Need(completed.Current.TryGetArchiveOwners(out var summaries, out var pools, out var indices),
                    "Actual selected tokens were not captured.");
                var summary = summaries.Get(indices[0]); var snapshot = pools.CaptureSnapshot();
                var expected = new[] { row.event_state.token, resolver.Tokens[0], 0ul, 0ul, 0ul, resolver.Tokens[1], 0ul };
                var actual = new List<ulong>(); var index = summary.root.Value;
                while (index != ushort.MaxValue) { actual.Add(snapshot.events[index].token); index = snapshot.events[index].next; }
                Need(actual.SequenceEqual(expected) && beforeDiary == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()),
                    "Ordinary token stream/order or source isolation differs.");
                capture.Dispose(); selectors.Dispose();
                Need(runtime.LoverOrdinaryEvents == null && !selectors.TryReadSelectedToken(144, out _), "Retired selector remained available.");
                Need(runtime.Start(Script(new[] { LoverDateScriptSmokeTest.Call(315, (uint)girl) })) == ScenarioRuntimeStatus.Faulted &&
                    runtime.Error is ObjectDisposedException, "A retired scene command remained executable.");
            }
        }

        private sealed class ComponentScripts : IScenarioScriptResolver
        {
            public readonly List<ulong> Tokens = new List<ulong>();
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr script)
            {
                Tokens.Add((ulong)high << 32 | low);
                script = Script(Array.Empty<ScenarioOperation>(), 19);
                return true;
            }
        }

        private static ScenarioObjectIr Script(ScenarioOperation[] operations, uint result = 0)
        {
            for (var i = 0; i < operations.Length; i++) operations[i].source_offsets = new[] { i };
            var value = new ScenarioExpression { kind = "constant", value = result };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = value, condition_flag = value },
                    terminator = new ScenarioTerminator { op = "return", value = value } } } };
        }
        private static void Need(bool value, string detail) { if (!value) throw new InvalidOperationException(detail); }
    }
}
