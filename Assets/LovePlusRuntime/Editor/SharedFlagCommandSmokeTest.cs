using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SharedFlagCommandSmokeTest
    {
        private static int checks;
        private static readonly uint[] banks = { 0x04000000, 0x01000000, 0x02000000, 0x03000000 };
        private static readonly int[] counts = { 20, 9, 9, 9 };

        public static void RunFromCommandLine()
        {
            var count = RunChecks();
            Debug.Log("LOVEPLUS_SHARED_FLAG_COMMANDS_OK checks=" + count + " originalOpcode87Cases=357" +
                " bit8banks/U8byte-and-signed-saturation/TIME47records/replay0-1-2-255/arity/independent-statistics-counter" +
                "/signed-e4-hour/owner-absence/private-root/write-events/unknown-partial/save-roundtrip/retirement; UI=0 naturalRoutes=0 device=0");
        }

        public static int RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/shared_flag_commands_native.json"));
            Need((string)proof["schema"] == "loveplus-shared-flag-commands-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Wrong original shared flag executable/fixture.");
            foreach (var row in proof["cases"]) CompareOriginal(row);
            Need(proof["cases"].Count() == 357, "Original shared flag matrix scope changed.");
            CheckIndependentOwners();
            CheckUnknownAndRetired();
            CheckPartialTime();
            CheckTimeCounterAndHour();
            CheckProgressCounter(proof["progress_counter"]);
            CheckExistingTimeConsumers();
            return checks;
        }

        private static LovePlusSharedFlagCommands.Inputs Inputs(ScenarioGameState state, byte replay = 0,
            int mode = 0, uint counter = 41, int hour = 12) => new LovePlusSharedFlagCommands.Inputs
        {
            ProcessPresent = true, Replay = replay,
            BitOwnerPresent = true, U8OwnerPresent = true, TimeOwnerPresent = true, PlayerPresent = true,
            BitState = state, U8State = state, TimeState = state,
            ContextMode = mode, PlayerDayCounter = () => counter, CapturedHour = () => hour
        };

        private static ScenarioRuntime Runtime(ScenarioGameState vmState, LovePlusSharedFlagCommands.Inputs inputs,
            out NativeCommandRegistry commands)
        {
            commands = new NativeCommandRegistry();
            var runtime = new ScenarioRuntime(vmState, commands) { RejectGenericPortableCommands = true };
            LovePlusSharedFlagCommands.Configure(commands, runtime, inputs);
            return runtime;
        }

        private static void CompareOriginal(JToken row)
        {
            var vmState = new ScenarioGameState();
            var state = new ScenarioGameState();
            state.WriteBitFlag(0x04000026, 1); state.WriteU8Flag(0x04000026, 127);
            var mode = (int)row["mode"]; var day = (uint)row["day"];
            state.WriteNativeValue(0xa5f50002, 1u | (uint)unchecked((byte)mode) << 8 | 23u << 16);
            state.WriteNativeValue(0xa5f50102, unchecked(day + 2));
            var input = Inputs(state, (byte)row["replay"], mode, day, (int)row["hour"]);
            input.ProcessPresent = (bool)row["process"];
            input.BitOwnerPresent = input.U8OwnerPresent = input.TimeOwnerPresent = (bool)row["owners"];
            input.PlayerPresent = (bool)row["player"];
            var runtime = Runtime(vmState, input, out _);
            var vmBefore = Fingerprint(vmState);
            var args = row["arguments"].Values<uint>().ToArray();
            var native = (int)row["native"];
            var actual = Execute(runtime, Call(native, args));
            var label = native + "/" + JsonConvert.SerializeObject(row["arguments"]) + "/" + row["replay"];
            Need(actual == (uint)row["result"], "Original shared flag return differs: " + label);
            var flag = args.Length == 0 ? 0 : args[args.Length - 1];
            Need(state.ReadBitFlag(flag) == (uint)row["target_bit_after"] &&
                state.ReadU8Flag(flag) == (uint)row["target_byte_after"], "Original flag bank bounds/write differ: " + label);
            Need(state.ReadBitFlag(0x04000026) == (uint)row["bit_04000026"] &&
                state.ReadU8Flag(0x04000026) == (uint)row["byte_04000026"], "Original flag owner changed unrelated values: " + label);
            for (var i = 0; i < 47; i++)
            {
                var expected = row["time_records"][i];
                var metadata = state.ReadNativeValue(0xa5f50000u + (uint)i);
                Need((metadata & 255) == (uint)expected[0] && (metadata >> 8 & 255) == (uint)expected[1] &&
                    (metadata >> 16 & 255) == (uint)expected[2] &&
                    state.ReadNativeValue(0xa5f50100u + (uint)i) == (uint)expected[4],
                    "Original TIME record differs: " + label + "/" + i);
            }
            Need(vmBefore == Fingerprint(vmState), "Shared flags borrowed the VM/global/KVS root: " + label);
        }

        private static void CheckIndependentOwners()
        {
            var state = new ScenarioGameState(); var input = Inputs(state);
            var runtime = Runtime(state, input, out _);
            var writes = 0;
            state.BitFlagWritten += (flag, value) => { if (flag == 0x04000002 && value == 0) writes++; };
            Need(Execute(runtime, Call(76, 1, 0x04000002)) == 2, "76 arity changed.");
            Need(Execute(runtime, Call(78, 257, 0x04000002)) == 2, "78 byte setter arity changed.");
            Need(Execute(runtime, Call(81, 3, 0x04000002)) == 2, "81 arity changed.");
            Execute(runtime, Call(76, 0, 0x04000002));
            Need(writes == 1 && Execute(runtime, Call(77, 0x04000002)) == 0 &&
                Execute(runtime, Call(79, 0x04000002)) == 1 && Execute(runtime, Call(664, 0x04000002)) == 1,
                "Bit/U8/TIME aliases or76 value0 stopped reaching real history observation.");
            Need(Execute(runtime, Call(1181, 0x04000002)) == 1 && Execute(runtime, Call(664, 0x04000002)) == 1,
                "Formal single-argument1181 incorrectly cleared TIME.");
            Execute(runtime, Call(1181, 0, 0x04000002));
            Need(Execute(runtime, Call(664, 0x04000002)) == 0, "Valid1181 did not clear its TIME owner.");
            Need(state.ReadU8Flag(0x04000002) == 1 && state.ReadBitFlag(0x04000002) == 0, "TIME clear mutated another bank.");
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(Fingerprint(state)));
            Need(restored.ReadU8Flag(0x04000002) == 1 && restored.ReadBitFlag(0x04000002) == 0,
                "Independent shared flags did not survive JSON restore.");
        }

        private static void CheckUnknownAndRetired()
        {
            var state = new ScenarioGameState(); var input = Inputs(state);
            var runtime = Runtime(state, input, out var commands);
            input.BitOwnerPresent = null;
            NeedFault(runtime, Call(76, 1, 0x04000026), "unknown Bit presence was guessed");
            Need(state.ReadBitFlag(0x04000026) == 0, "Unknown owner published a partial write.");
            input.BitOwnerPresent = true; input.PlayerDayCounter = () => null;
            NeedFault(runtime, Call(81, 3, 0x04000002), "unknown statistics counter was guessed");
            Need(!state.TryReadNativeValue(0xa5f50002, out _), "Unknown counter published TIME metadata.");
            var other = new ScenarioRuntime(state, commands);
            NeedFault(other, Call(76, 1, 0x04000026), "foreign VM accepted shared binding");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            NeedFault(runtime, Call(77, 0x04000026), "replaced Process accepted old flag binding");
            var missingCommands = new NativeCommandRegistry(); LovePlusSharedFlagCommands.ConfigureDefault(missingCommands);
            var missing = new ScenarioRuntime(state, missingCommands);
            Need(Execute(missing, Call(76, 1, 0x04000026)) == 2 && Execute(missing, Call(77, 0x04000026)) == 1 &&
                Execute(missing, Call(664, 8, 0x04000002)) == 2,
                "Standalone component Process lost its own flags/absent statistics contract.");
            Execute(missing, Call(81, 3, 0x04000002));
            Need(state.ReadNativeValue(0xa5f50102) == 3, "Standalone81 borrowed a saved TIME clock instead of absent-statistics day0.");
            var absentInput = Inputs(state); absentInput.ProcessPresent = false;
            var absent = Runtime(state, absentInput, out _);
            Need(Execute(absent, Call(76, 0, 0x04000026)) == 2 && Execute(absent, Call(77, 0x04000026)) == 0 &&
                state.ReadBitFlag(0x04000026) == 1, "Explicit missing native Process unexpectedly read/wrote flags.");
            missing.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            NeedFault(missing, Call(79, 0x04000026), "unbound actual Process silently borrowed flags");
        }

        private static void CheckPartialTime()
        {
            var flat = 0;
            for (var bank = 0; bank < banks.Length; bank++)
            for (uint local = 0; local < counts[bank]; local++, flat++)
            {
                var flag = banks[bank] + local;
                var state = new ScenarioGameState(); var input = Inputs(state);
                state.WriteNativeValue(0xa5f50000u + (uint)flat, 1 | 23u << 16);
                var runtime = Runtime(state, input, out _); var before = Fingerprint(state);
                NeedFault(runtime, Call(81, 3, flag), "partial TIME extension fabricated deadline");
                Need(before == Fingerprint(state), "Partial TIME extension changed known metadata.");
                NeedFault(runtime, Call(664, flag), "partial TIME query fabricated deadline");
                Need(before == Fingerprint(state), "Partial TIME query cleared known metadata.");
                input.ContextMode = 1;
                Need(Execute(runtime, Call(81, 3, flag)) == 2 &&
                    LovePlusFriendTimeFlags.IsEnabled(state, flag, 44, 23, 1), "Friend replacement incorrectly required old deadline.");
                Need(!state.TryReadNativeValue(0xa5f50200, out _), "Explicit Process input wrote the unrelated shared TIME clock.");
            }
        }

        private static void CheckTimeCounterAndHour()
        {
            var state = new ScenarioGameState(); var input = Inputs(state);
            var runtime = Runtime(state, input, out _);
            //Unrelated old shared clock must neither supply nor receive this
            //Process's independently bound statistics counter/hour.
            LovePlusFriendTimeFlags.SetClock(state, 9999, 0, 1);
            LovePlusFriendTimeFlags.SetDeadline(state, 0x04000002, 43, 23, 0);
            input.PlayerDayCounter = () => 43; input.CapturedHour = () => 23;
            Need(Execute(runtime, Call(664, 0x04000002)) == 1, "Inclusive TIME deadline hour changed.");
            input.CapturedHour = () => 24;
            Need(Execute(runtime, Call(664, 0x04000002)) == 0, "TIME ignored the signed captured hour.");
            input.PlayerDayCounter = () => 44; input.CapturedHour = () => 0;
            var before = Fingerprint(state);
            Need(Execute(runtime, Call(664, 0x04000002)) == 0 && before == Fingerprint(state), "664 cleared an expired record.");
            input.PlayerDayCounter = () => null;
            NeedFault(runtime, Call(664, 0x04000002), "Enabled TIME fabricated an unknown progress counter");
            LovePlusFriendTimeFlags.Clear(state, 0x04000002);
            Need(Execute(runtime, Call(664, 0x04000002)) == 0, "Known disabled TIME unnecessarily required an old counter.");
            LovePlusFriendTimeFlags.SetDeadline(state, 0x04000002, 43, 23, 0);
            Need(Execute(runtime, Call(81, 3, 0x04000002)) == 2 && state.ReadNativeValue(0xa5f50102) == 46,
                "RTC extension incorrectly borrowed/required an irrelevant unknown current counter.");
            Need(state.ReadNativeValue(0xa5f50201) == 9999 && state.ReadNativeValue(0xa5f50204) == 2,
                "Process TIME modified another shared clock.");
        }

        private static void CheckProgressCounter(JToken proof)
        {
            var state = new ScenarioGameState(); var counter = new LovePlusProgressDayCounterState(state);
            Need(!counter.ReadNullable().HasValue, "Legacy absent progress counter became zero.");
            var failed = false; try { counter.Advance(1); } catch (NotSupportedException) { failed = true; }
            Need(failed && !counter.ReadNullable().HasValue, "Unknown progress counter was advanced from a guessed value.");
            counter.InitializeConstructed(); Need(counter.ReadNullable() == 0, "Original statistics constructor zero changed.");
            counter.ResetForMode(); Need(counter.ReadNullable() == 1, "Original mode reset lost one-based progress.");
            for (var i = 0; i < 4; i++) counter.Advance(1);
            Need(counter.ReadNullable() == 5, "Original Friend day-end progress differs.");
            counter.ObserveFriendDay(4); Need(counter.ReadNullable() == 5, "Known Friend calendar projection differs.");
            state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 0x3ffffffe);
            counter.Advance(3); Need(counter.ReadNullable() == 0x3fffffff, "Unsigned progress upper bound differs.");
            counter.Advance(0xc0000002); Need(counter.ReadNullable() == 1, "Original uint progress addition did not wrap before clamp.");
            var roundtrip = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(Fingerprint(state)));
            Need(new LovePlusProgressDayCounterState(roundtrip).ReadNullable() == 1, "Actual progress counter was not saved.");
            var transaction = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            new LovePlusProgressDayCounterState(transaction).Advance(3);
            Need(counter.ReadNullable() == 1 && new LovePlusProgressDayCounterState(transaction).ReadNullable() == 4,
                "Progress counter leaked from a private transaction.");
            foreach (var row in proof["scalar_cases"])
            {
                state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, (uint)row["current"]);
                counter.Advance((uint)row["delta"]);
                Need(counter.ReadNullable() == (uint)row["actual"], "Original statistics scalar unsigned Add differs.");
            }
        }

        private static void CheckExistingTimeConsumers()
        {
            var state = new ScenarioGameState(); var input = Inputs(state, counter: 41);
            state.WriteNativeValue(LovePlusProgressDayCounterState.CurrentKey, 41);
            var runtime = Runtime(state, input, out var commands);
            //The old constructor argument is deliberately unrelated. Real
            //meal/cooking commands must use their actual bound statistics.
            LovePlusLoverFoodSession.Attach(runtime, new LovePlusLoverFoodSession(new DateTime(2026, 7, 18), 9999, () => 100));
            LovePlusLoverFoodSession.Register(commands);
            Need(Execute(runtime, Call(880)) == 0 && state.ReadNativeValue(0xa5f50113) == 71,
                "880 borrowed the old elapsed-day constructor argument.");
            Need(Execute(runtime, Call(884, 0, 0, 6u << 14)) == 3 &&
                state.ReadNativeValue(0xa5f50107) == 51 && state.ReadNativeValue(0xa5f50108) == 44,
                "884 failed to produce both original TIME deadlines from actual statistics.");
            var taggedFood = (uint)Enumerable.Range(0, 704).First(id => LovePlusLoverFoodRecord.HasTag((uint)id, 24));
            Execute(runtime, Call(879, taggedFood, 0));
            var deadline = state.ReadNativeValue(0xa5f50112);
            Need(deadline >= 56 && deadline <= 66, "879 tag24 used a calendar/RTC elapsed value for TIME.");
            input.PlayerDayCounter = () => null;
            var before = Fingerprint(state);
            NeedFault(runtime, Call(879, taggedFood, 0), "Meal history accepted unknown TIME input");
            Need(before == Fingerprint(state), "Unknown meal TIME input changed earlier history or RNG.");
            NeedFault(runtime, Call(884, 0, 0, 6u << 14), "Advanced obento history accepted unknown TIME input");
            Need(before == Fingerprint(state), "Unknown obento TIME input published a partial result.");
            var lover = new LovePlusProgressionState().LoverMode;
            var obento = LovePlusLoverObentoCommands.CreateLoverInput(state, lover, new DateTime(2026, 7, 18), 9999, null);
            Need(obento.SharedElapsedDay == 41, "Obento qualification borrowed its old elapsed-day argument.");
            var legacy = new ScenarioGameState();
            var oldObento = LovePlusLoverObentoCommands.CreateLoverInput(legacy, lover, new DateTime(2026, 7, 18), 9999, null);
            Need(!oldObento.SharedElapsedDay.HasValue && oldObento.ReadTimeEnabledAtProgressDay(0x04000007, 12) == false,
                "Known disabled legacy obento TIME fabricated or unnecessarily required a counter.");
            Need(LovePlusLoverStudySessionQuery.CountFlags(legacy, null) == 0,
                "Known disabled legacy study TIME unnecessarily required a counter.");
        }

        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static ScenarioOperation Call(int id, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
            arguments = arguments.Select((value, index) => new ScenarioArgument
                { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
        };
        private static uint Execute(ScenarioRuntime runtime, ScenarioOperation operation)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { operation },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            });
            if (status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Shared flag VM failed.", runtime.Error);
            return runtime.ReturnValue;
        }
        private static void NeedFault(ScenarioRuntime runtime, ScenarioOperation call, string label)
        {
            var failed = false;
            try { Execute(runtime, call); } catch (InvalidOperationException) { failed = true; }
            Need(failed, label);
        }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
