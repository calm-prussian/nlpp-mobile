using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverRtcEventSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var rows = JObject.Parse(File.ReadAllText("tools/data/rtc_event_native.json"))["rows"];
            var now = new DateTime(2026, 11, 1, 18, 37, 0);
            foreach (var row in rows)
            {
                var state = new ScenarioGameState();
                var history = new LovePlusLoverGlobalEventHistory(state);
                history.InitializeNewSave();
                var parts = row["previous"].ToObject<int[]>();
                var encoded = unchecked((uint)(parts[0] * 10000 + parts[1] * 100 + parts[2]));
                for (uint i = 0; i < 8; i++) state.WriteNativeValue(LovePlusLoverGlobalEventHistory.KnownMaskKey + 1 + i, encoded);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                if ((bool)row["present"])
                {
                    runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                    runtime.BindScriptClock(now);
                    if ((bool)row["owner"]) LovePlusLoverRtcEventCommands.BindHistory(runtime);
                }
                var arity = (int)row["arity"];
                var kind = (uint)row["kind"];
                var arguments = arity == 0 ? Array.Empty<uint>() : arity == 1 ? new[] { kind } : new[] { 19u, 23u, kind };
                var result = Execute(runtime, Call((int)row["native"], arguments));
                Need(result == (uint)row["result"], "RTC event original VM result differs: " + row);
                var nativeBytes = Enumerable.Range(0, ((string)row["after"]).Length / 2)
                    .Select(i => Convert.ToByte(((string)row["after"]).Substring(i * 2, 2), 16)).ToArray();
                for (uint i = 0; i < 8; i++)
                {
                    var offset = (int)i * 12;
                    var date = BitConverter.ToUInt32(nativeBytes, offset) * 10000 + nativeBytes[offset + 4] * 100u + nativeBytes[offset + 5];
                    Need(state.ReadNativeValue(LovePlusLoverGlobalEventHistory.KnownMaskKey + 1 + i) == date,
                        "RTC event wrote the wrong date or record.");
                    var captured = nativeBytes[offset + 8] == now.Hour && nativeBytes[offset + 9] == now.Minute;
                    Need(history.TryReadTimestamp(i, out var time) == captured && (!captured || time == now),
                        "RTC event lost the new captured time or populated the legacy record.");
                }
            }
            var unknown = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            LovePlusLoverRtcEventCommands.Configure(commands, () => now);
            var vm = new ScenarioRuntime(unknown, commands);
            vm.Start(new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(854, 0) },
                    state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } });
            Need(vm.Status == ScenarioRuntimeStatus.Faulted, "Unknown legacy event must not become a synthetic never-visited record.");
            var historyKnown = new LovePlusLoverGlobalEventHistory(unknown);
            Execute(new ScenarioRuntime(unknown, commands), Call(855, 256));
            Need(historyKnown.TryAge(0, now.AddDays(2), out var age) && age == 2, "Actual event did not establish its one known record.");
            Need(!historyKnown.TryAge(1, now, out _), "Actual event invented unrelated legacy records.");
            var saved = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), unknown, 1, DateTimeOffset.UnixEpoch);
            var restored = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(saved)));
            var savedHistory = new LovePlusLoverGlobalEventHistory(restored.ScenarioState);
            Need(savedHistory.TryAge(0, now.AddDays(2), out age) && age == 2 &&
                savedHistory.TryReadTimestamp(0, out var timestamp) && timestamp == now,
                "RTC event timestamp was lost in disk serialization.");
            savedHistory.Record(0, now.AddDays(1));
            Need(!savedHistory.TryReadTimestamp(0, out _) && savedHistory.TryAge(0, now, out age) && age == -1,
                "A date-only writer left stale time data in its slot.");
            CheckProgressDayHistory();
            CheckSeasonalAndTravelQueries();
            Debug.Log("LOVER_RTC_EVENT_PASS: " + rows.Count() + " original VM gates/dates and legacy/save boundaries.");
        }
        private static void CheckProgressDayHistory()
        {
            var state = new ScenarioGameState();
            var history = new LovePlusLoverEventTotalDays(state);
            history.InitializeNewSave();
            history.Record(1, 8);
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(),
                RejectGenericPortableCommands = true
            };
            LovePlusLoverRtcEventCommands.BindHistory(vm);
            var observed = 42u;
            var statistics = new LovePlusSharedFlagCommands.Inputs { PlayerPresent = true, PlayerDayCounter = () => observed };
            LovePlusSharedFlagCommands.Bind(vm, statistics);
            Need(Execute(vm, Call(853, 99, 256)) == 2 && history.TryRead(0, out var day) && day == 42 &&
                history.TryRead(1, out day) && day == 8, "853 did not use the independent counter or low-byte slot.");
            state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 45);
            Need(history.Evaluate(0, 30, 73) && !history.Evaluate(0, 31, 73) &&
                !history.Evaluate(0, 1, 40) && history.Evaluate(1, 3, 12),
                "Condition215 must read the separate RTC Clock and preserve legacy data.");
            var oldState = new ScenarioGameState();
            var oldVm = new ScenarioRuntime(oldState, LovePlusNativeCommands.CreateDefault(null))
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            LovePlusLoverRtcEventCommands.BindHistory(oldVm);
            LovePlusSharedFlagCommands.Bind(oldVm, statistics);
            Execute(oldVm, Call(853, 0));
            var migrated = new LovePlusLoverEventTotalDays(ScenarioGameState.FromSnapshot(oldState.CaptureSnapshot()));
            Need(migrated.TryRead(0, out day) && day == 42 && !migrated.TryRead(1, out _),
                "A legacy save must learn only the one observed event progress slot.");
            statistics.PlayerPresent = false;
            observed = 199;
            Need(Execute(vm, Call(853, 0)) == 1 && history.TryRead(0, out day) && day == 42,
                "Missing statistics owner should preserve argc and the slot.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
            LovePlusLoverRtcEventCommands.BindHistory(vm);
            Need(Execute(vm, Call(853, 0)) == 1 && history.TryRead(0, out day) && day == 42,
                "Nonzero replay must leave event progress unchanged.");
        }

        private static void CheckSeasonalAndTravelQueries()
        {
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
            {
                LoverScriptProcess = new LovePlusLoverScriptProcessState(2),
                RejectGenericPortableCommands = true
            };
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyDateFeelingLevel(3);
            state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(1), 168);
            var relationship = new LovePlusRelationshipParameterCommands.Inputs
            { Lover = progression.LoverMode, PlayerState = state, Replay = 2 };
            LovePlusRelationshipParameterCommands.Bind(vm, relationship);
            state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbility(2), 0);
            Need(Execute(vm, Call(376, 7, 1)) == 1 && Execute(vm, Call(377)) == 0,
                "Seasonal checks must use their own ability axis, even when replay is nonzero.");
            relationship.ContextMode = 1;
            Need(Execute(vm, Call(376)) == 0, "The actual hidden Process mode must suppress the seasonal event.");
            relationship.ContextMode = 0;
            relationship.PlayerPresent = false;
            Need(Execute(vm, Call(376)) == 0, "The seasonal event requires the actual ability Player.");

            var expectedRng = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Need(Execute(vm, Call(378, 55, 236)) == expectedRng.NextRandom(3) &&
                Execute(vm, Call(378)) == expectedRng.NextRandom(3), "Ennichi must consume one shared random value per call.");

            var clock = new DateTime(2026, 2, 28, 23, 59, 58);
            vm.BindScriptClock(clock);
            Need(Execute(vm, Call(425, 1)) == 0, "Travel birthday requires the actual Today owner.");
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
            {
                Replay = 2,
                Calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("姓", "名", "せい", "めい", 2, 29),
                    new DateTime(2024, 2, 29), 0),
                Clock = () => vm.ScriptInputClock
            });
            Need(Execute(vm, Call(425, 17, 1)) == 1 && Execute(vm, Call(425, 3)) == 1 &&
                Execute(vm, Call(425, 257)) == 0 && Execute(vm, Call(425)) == 0,
                "Travel birthday/anniversary must preserve leap fallback, last-word width and replay independence.");
        }

        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
