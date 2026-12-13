using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LplusAstrologyCommandSmokeTest
    {
        private const ulong Root = 0x1403b40000000000UL;
        private const ulong Child = 0x1403b40000010000UL;
        private static int checks;

        public static void RunFromCommandLine()
        {
            checks = 0;
            VerifyOriginalOracle();
            VerifyCalendarAndInverse();
            VerifyArgumentsAndOwners();
            VerifyTwoClockReads();
            VerifyNestedAndLifetime();
            Debug.Log("LOVEPLUS_LPLUS_ASTROLOGY_COMMAND_PASS checks=" + checks +
                " daily12/inverse/leap/year/last-u32/arity/explicit-absence/replay-independent/two-live-clocks/nested/foreign-retired/no-KVS-RNG-wait; UI=none device=0");
        }

        private static void VerifyOriginalOracle()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lplus_astrology_native.json"));
            Need((int)proof["schema"] == 1 && (string)proof["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "The original astrology fixture identity differs.");
            var state = PoisonState(); var before = Fingerprint(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var clock = new DateTime(2000, 1, 1);
            using (var owner = new LovePlusLplusScriptState(() => clock, () => null, Profile(3, 21)))
            {
                owner.Configure(commands, runtime, _ => { });
                foreach (var row in proof["dates"])
                {
                    clock = new DateTime((int)row["year"], (int)row["month"], (int)row["day"]);
                    var order = row["ranking"].Values<uint>().ToArray();
                    for (var rank = 1; rank <= 12; rank++)
                    {
                        Need(Execute(runtime, Call(478, (uint)rank)) == order[rank - 1], "Daily ranking differs from the original ARM array: " + clock);
                        Need(Execute(runtime, Call(479, order[rank - 1])) == rank, "Inverse rank differs from the original ARM array: " + clock);
                    }
                }
            }
            foreach (var row in proof["birthdays"])
                using (var owner = new LovePlusLplusScriptState(() => throw new InvalidOperationException("480 must not read RTC."),
                    () => null, Profile((int)row["month"], (int)row["day"])))
                {
                    owner.Configure(commands, runtime, _ => { });
                    Need(Execute(runtime, Call(480)) == (uint)row["astrology"], "Birthday sign differs from the original ARM threshold table: " + row);
                }
            foreach (var row in proof["opcode_matrix"])
            {
                runtime.LoverScriptProcess = (bool)row["process_present"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null;
                var clockReads = 0;
                using (var owner = (bool)row["context_present"] ? new LovePlusLplusScriptState(() =>
                    { clockReads++; return new DateTime(2026, 11, 13); }, () => null, Profile(4, 20)) : null)
                {
                    LovePlusLplusScriptState.ConfigureAbsent(commands);
                    owner?.Configure(commands, runtime, _ => { });
                    Need(Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                        "Astrology differs from full original opcode87 Process/replay/arity/owner gates: " + row);
                    Need(clockReads == (int)row["clock_reads"], "Astrology clock side effects differ from original opcode87.");
                }
            }
            foreach (var row in proof["clock_rollovers"])
            {
                var first = DateTime.Parse((string)row["first_rtc"], CultureInfo.InvariantCulture);
                var second = DateTime.Parse((string)row["second_rtc"], CultureInfo.InvariantCulture);
                var reads = 0;
                using (var owner = new LovePlusLplusScriptState(() => (++reads & 1) != 0 ? first : second, () => null, Profile(3, 21)))
                {
                    owner.Configure(commands, runtime, _ => { });
                    var order = row["ranking"].Values<uint>().ToArray();
                    for (var rank = 1; rank <= 12; rank++)
                        Need(Execute(runtime, Call(478, (uint)rank)) == order[rank - 1], "The original mixed-field midnight seed differs.");
                    Need(reads == 24, "A rollover query consolidated the original two RTC samples.");
                }
            }
            foreach (var row in proof["rank_boundaries"])
                using (var owner = new LovePlusLplusScriptState(() => new DateTime(2026, 11, 13), () => null, Profile(3, 21)))
                {
                    owner.Configure(commands, runtime, _ => { });
                    var operation = Call(478, row["arguments"].Values<uint>().ToArray());
                    if ((bool)row["portable_value"])
                        Need(Execute(runtime, operation) == (uint)row["result"], "Native478 known RNG-wrapper zero byte differs.");
                    else ExpectFailure(runtime, operation, typeof(NotSupportedException));
                }
            Need(Fingerprint(state) == before && runtime.PendingTicket == null && runtime.RegisteredAsyncCommands.Count == 0,
                "Original astrology fixture execution changed KVS, shared RNG or waits.");
        }

        private static void VerifyCalendarAndInverse()
        {
            var state = PoisonState(); var before = Fingerprint(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var clock = new DateTime(2000, 1, 1);
            using (var owner = new LovePlusLplusScriptState(() => clock, () => null, Profile(3, 21)))
            {
                owner.Configure(commands, runtime, _ => { });
                for (var date = new DateTime(2000, 1, 1); date.Year == 2000; date = date.AddDays(1))
                {
                    clock = date;
                    var order = Enumerable.Range(1, 12).Select(rank => Execute(runtime, Call(478, (uint)rank))).ToArray();
                    Need(order.Distinct().Count() == 12 && order.All(value => value < 12), "Daily astrology is not a twelve-sign permutation.");
                    for (var rank = 1; rank <= 12; rank++)
                        Need(Execute(runtime, Call(479, order[rank - 1])) == rank, "Rank/sign queries are not inverses.");
                    clock = date.AddYears(400);
                    for (var rank = 1; rank <= 12; rank++)
                        Need(Execute(runtime, Call(478, (uint)rank)) == order[rank - 1], "The astrology seed incorrectly includes year.");
                }
                clock = new DateTime(2026, 11, 13);
                var original = new uint[] { 0, 3, 8, 7, 5, 1, 2, 4, 9, 10, 11, 6 };
                Need(Enumerable.Range(1, 12).Select(rank => Execute(runtime, Call(478, (uint)rank))).SequenceEqual(original),
                    "The 2026-11-13 original full-opcode permutation differs.");
                Need(Execute(runtime, Call(480)) == 0, "The original3/21 birthday boundary differs.");
            }
            Need(Fingerprint(state) == before && runtime.PendingTicket == null && runtime.RegisteredAsyncCommands.Count == 0,
                "Astrology mutated saved fields/shared RNG or created a wait.");
        }

        private static void VerifyArgumentsAndOwners()
        {
            foreach (var present in new[] { false, true })
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var state = PoisonState(); var before = Fingerprint(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands)
                { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                var reads = 0;
                using (var owner = present ? new LovePlusLplusScriptState(() => { reads++; return new DateTime(2026, 11, 13); },
                    () => null, Profile(12, 22)) : null)
                {
                    owner?.Configure(commands, runtime, _ => { });
                    for (var arity = 0; arity <= 4; arity++)
                    foreach (var value in new uint[] { 0, 1, 2, 3, 12, 255, 256, 65535, 65536, 0x80000000, 0xfffffffc, 0xfffffffd, 0xfffffffe, uint.MaxValue })
                    foreach (var native in new[] { 478, 479, 480 })
                    {
                        var arguments = Enumerable.Repeat(0xdeadbeefu, arity).ToArray();
                        if (arity > 0) arguments[arity - 1] = value;
                        var selected = arity == 0 ? 0u : value;
                        var beforeReads = reads;
                        if (present && native == 478 && selected > 12 && selected < 0xfffffffd)
                        {
                            ExpectFailure(runtime, Call(native, arguments), typeof(NotSupportedException));
                        }
                        else
                        {
                            var expected = !present ? (uint)arity : native == 480 ? 9u : native == 478 ?
                                selected == 0 || selected >= 0xfffffffd ? 0 : new uint[] { 0, 3, 8, 7, 5, 1, 2, 4, 9, 10, 11, 6 }[selected - 1] :
                                selected >= 12 ? uint.MaxValue : (uint)(Array.IndexOf(new uint[] { 0, 3, 8, 7, 5, 1, 2, 4, 9, 10, 11, 6 }, selected) + 1);
                            Need(Execute(runtime, Call(native, arguments)) == expected, "Astrology changed arity, last argument, raw u32 or imposed a replay gate.");
                        }
                        Need(reads - beforeReads == (present && native != 480 ? 2 : 0), "Astrology sampled the wrong clock count or inspected a missing L+ task.");
                    }
                }
                Need(Fingerprint(state) == before && runtime.RegisteredAsyncCommands.Count == 0,
                    "Astrology used a generic key or the actual shared RNG.");
            }
            var missingProfileCommands = LovePlusNativeCommands.CreateDefault(null);
            var missingProfileRuntime = new ScenarioRuntime(new ScenarioGameState(), missingProfileCommands);
            using (var unknown = new LovePlusLplusScriptState(() => new DateTime(2026, 11, 13), () => null))
            {
                unknown.Configure(missingProfileCommands, missingProfileRuntime, _ => { });
                ExpectFailure(missingProfileRuntime, Call(480), typeof(NotSupportedException));
            }
        }

        private static void VerifyTwoClockReads()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = PoisonState(); var before = Fingerprint(state);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            runtime.BindScriptClock(new DateTime(2012, 4, 16));
            var read = 0;
            using (var owner = new LovePlusLplusScriptState(() => (++read & 1) != 0 ?
                new DateTime(2026, 11, 30, 23, 59, 59) : new DateTime(2026, 12, 1), () => null, Profile(1, 20)))
            {
                owner.Configure(commands, runtime, _ => { });
                //Two RTC samples yield day30 + December*100, not either
                //individual day's seed, and not the frozen ScriptProcess clock.
                var referenceCommands = LovePlusNativeCommands.CreateDefault(null);
                var referenceRuntime = new ScenarioRuntime(new ScenarioGameState(), referenceCommands);
                using (var reference = new LovePlusLplusScriptState(() => new DateTime(2026, 12, 30), () => null, Profile(1, 20)))
                {
                    reference.Configure(referenceCommands, referenceRuntime, _ => { });
                    for (uint rank = 1; rank <= 12; rank++)
                        Need(Execute(runtime, Call(478, rank)) == Execute(referenceRuntime, Call(478, rank)),
                            "Astrology collapsed the two live RTC reads or borrowed the frozen script clock.");
                    for (uint star = 0; star < 12; star++)
                        Need(Execute(runtime, Call(479, star)) == Execute(referenceRuntime, Call(479, star)),
                            "Inverse astrology sampled a different clock path.");
                }
                Need(read == 48 && Execute(runtime, Call(480)) == 10 && read == 48,
                    "Player birthday unexpectedly sampled the RTC.");
            }
            Need(Fingerprint(state) == before, "Two-clock astrology changed player state or shared RNG.");
        }

        private static void VerifyNestedAndLifetime()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = PoisonState(); var before = Fingerprint(state);
            commands.Register(65000, _ => ScenarioCommandResult.CallingScript(Child));
            var childCall = Call(480);
            var catalog = new ScenarioScriptCatalog().Add(Object(Child, new[] { childCall }, NativeResult(childCall)));
            var runtime = new ScenarioRuntime(state, commands, scriptResolver: catalog) { RejectGenericPortableCommands = true };
            var starts = 0; runtime.ExecutionStarted += (_, __, ___) => starts++;
            var current = true;
            var owner = new LovePlusLplusScriptState(() => new DateTime(2026, 11, 13), () => null, Profile(2, 19));
            owner.Configure(commands, runtime, _ => { if (!current) throw new InvalidOperationException("Retired test host."); });
            var nested = Call(65000);
            Need(runtime.Start(Object(Root, new[] { nested }, NativeResult(nested))) == ScenarioRuntimeStatus.Completed &&
                runtime.ReturnValue == 11 && starts == 1, "Nested scripts lost their actual L+ task/Profile owner.");
            Need(Execute(runtime, Call(480)) == 11 && starts == 2, "A new VM root fabricated a different astrology owner.");
            var foreign = new ScenarioRuntime(state, commands);
            foreach (var native in new[] { 478, 479, 480 })
                ExpectFailure(foreign, Call(native, 1), typeof(InvalidOperationException));
            current = false;
            foreach (var native in new[] { 478, 479, 480 })
                ExpectFailure(runtime, Call(native, 1), typeof(InvalidOperationException));
            current = true; owner.Dispose();
            foreach (var native in new[] { 478, 479, 480 })
                ExpectFailure(runtime, Call(native, 1), typeof(ObjectDisposedException));
            Need(Fingerprint(state) == before, "Nested/foreign/retired astrology modified persistent state.");
        }

        private static LovePlusPlayerProfile Profile(int month, int day) => new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", month, day);
        private static ScenarioGameState PoisonState()
        {
            var state = new ScenarioGameState();
            foreach (uint native in new uint[] { 478, 479, 480 })
                foreach (uint selector in new uint[] { 0, 1, 2, 12, 65535 })
                    state.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, selector), 0xdeadbeef);
            return state;
        }
        private static string Fingerprint(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
        private static void ExpectFailure(ScenarioRuntime runtime, ScenarioOperation operation, Type expected)
        {
            Need(runtime.Start(Object(Root, new[] { operation }, NativeResult(operation))) == ScenarioRuntimeStatus.Faulted &&
                expected.IsInstanceOfType(runtime.Error), "Astrology failed to reject an unsupported/foreign/retired call: " + runtime.Error);
        }
        private static ScenarioExpression NativeResult(ScenarioOperation operation) => new ScenarioExpression
        { kind = "operation_result", operation = "call_native", source_offset = operation.source_offsets[0] };
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations, ScenarioExpression result) => new ScenarioObjectIr
        {
            route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000) },
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = result } } }
        };
    }
}
