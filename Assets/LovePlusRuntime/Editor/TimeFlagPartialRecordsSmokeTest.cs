using System;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TimeFlagPartialRecordsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            //Original verified TIME groups; all47 saved record positions.
            var groups = new uint[,] { { 0x04000000, 20 }, { 0x01000000, 9 }, { 0x02000000, 9 }, { 0x03000000, 9 } };
            var recordIndex = 0;
            var checks = 0;
            for (var group = 0; group < 4; group++)
            for (uint local = 0; local < groups[group, 1]; local++, recordIndex++)
            {
                var flag = groups[group, 0] + local;
                var metadata = 0xa5f50000u + (uint)recordIndex;
                var deadline = 0xa5f50100u + (uint)recordIndex;
                for (var kind = 0; kind < 6; kind++)
                {
                    var state = new ScenarioGameState();
                    LovePlusFriendTimeFlags.SetClock(state, 10, 12, 0);
                    if (kind < 3) state.WriteNativeValue(metadata, 1 | (23u << 16));
                    else state.WriteNativeValue(deadline, 27);
                    state = Roundtrip(state);
                    var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                    var failed = false;
                    try
                    {
                        switch (kind % 3)
                        {
                            case 0: LovePlusFriendTimeFlags.Add(state, flag, 3); break;
                            case 1: LovePlusFriendTimeFlags.IsEnabled(state, flag, 10, 12, 0); break;
                            default: LovePlusFriendTimeFlags.TestAndExpire(state, flag, 10, 12, 0); break;
                        }
                    }
                    catch (NotSupportedException) { failed = true; }
                    Need(failed && JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                        "Partial TIME query/extension/expiry changed known data: " + flag.ToString("x8") + "/" + kind);
                    checks++;
                }
                VerifyNative81(flag, metadata, deadline);
                VerifyCompleteAndShortCircuits(flag, metadata, deadline);
            }
            FriendConditionDatabaseSmokeTest.RunFromCommandLine();
            LoverHomeFashionClockSmokeTest.RunFromCommandLine();
            LoverClockCrossDaySmokeTest.RunFromCommandLine();
            LoverClockSynchronizationTransactionSmokeTest.RunFromCommandLine();
            LoverRtcLifecycleSmokeTest.RunFromCommandLine();
            ConditionResultFlagsSmokeTest.RunFromCommandLine();
            Debug.Log("TIME_FLAG_PARTIAL_RECORDS_OK partial=" + checks + " native81=47 + complete/disabled/mode replacement + original Friend/Home/clock/schedule regressions");
        }

        private static void VerifyNative81(uint flag, uint metadata, uint deadline)
        {
            var state = new ScenarioGameState();
            LovePlusFriendTimeFlags.SetClock(state, 10, 12, 0);
            state.WriteNativeValue(metadata, 1 | (23u << 16));
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var zero = Constant(0);
            var operation = new ScenarioOperation { op = "call_native", function_id = 81, argument_count = 2,
                source_offsets = new[] { 0, 1 }, arguments = new[] {
                    new ScenarioArgument { push_index = 0, value = Constant(3) },
                    new ScenarioArgument { push_index = 1, value = Constant(flag) } } };
            var script = new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { operation },
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } } };
            var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            Need(runtime.Start(script) == ScenarioRuntimeStatus.Faulted && runtime.Error is NotSupportedException && runtime.Error.Message.Contains("unknown deadline") &&
                JsonConvert.SerializeObject(state.CaptureSnapshot()) == before && !state.TryReadNativeValue(deadline, out _),
                "Formal81 failed to preserve a partial TIME record.");
        }

        private static void VerifyCompleteAndShortCircuits(uint flag, uint metadata, uint deadline)
        {
            var state = new ScenarioGameState();
            LovePlusFriendTimeFlags.SetClock(state, 10, 12, 0);
            state.WriteNativeValue(metadata, 0);
            Need(!LovePlusFriendTimeFlags.IsEnabled(state, flag, 10, 12, 0) && !state.TryReadNativeValue(deadline, out _),
                "Known disabled TIME must not require an unread deadline.");
            LovePlusFriendTimeFlags.Add(state, flag, 3);
            Need(state.ReadNativeValue(deadline) == 13 && LovePlusFriendTimeFlags.IsEnabled(state, flag, 13, 23, 0), "Known disabled TIME replacement changed.");
            LovePlusFriendTimeFlags.Add(state, flag, 7);
            Need(state.ReadNativeValue(deadline) == 20, "Complete native RTC extension changed.");
            Need(!LovePlusFriendTimeFlags.TestAndExpire(state, flag, 21, 0, 0) && state.ReadNativeValue(metadata) == 0 &&
                state.ReadNativeValue(deadline) == 0, "Complete original expiry changed.");
            //Mode1 is a complete replacement in2520ac and need not inspect
            //the previous record's unknown fields.
            var replacement = new ScenarioGameState(); replacement.WriteNativeValue(deadline, 27);
            LovePlusFriendTimeFlags.SetClock(replacement, 10, 12, 1);
            LovePlusFriendTimeFlags.Add(replacement, flag, 3);
            Need(replacement.ReadNativeValue(deadline) == 13 && LovePlusFriendTimeFlags.IsEnabled(replacement, flag, 13, 23, 1), "Native Friend replacement unnecessarily required old metadata.");
            LovePlusFriendTimeFlags.SetDeadline(replacement, flag, uint.MaxValue, 5, 0);
            Need(LovePlusFriendTimeFlags.IsEnabled(Roundtrip(replacement), flag, uint.MaxValue, 5, 0), "Explicit complete writer lost unsigned deadline.");
        }

        private static ScenarioGameState Roundtrip(ScenarioGameState state) => ScenarioGameState.FromSnapshot(
            JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(JsonConvert.SerializeObject(state.CaptureSnapshot())));
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
