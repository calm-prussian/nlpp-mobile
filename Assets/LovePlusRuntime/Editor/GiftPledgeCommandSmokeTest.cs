using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Managed component checks against frozen original ARM results.
    /// No UI, content loading, wall clock or Unity startup is required.</summary>
    public static class GiftPledgeCommandSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static readonly DateTime Clock = new DateTime(2026, 11, 15, 16, 23, 41);
        private static int checks;

        public static int RunChecks()
        {
            checks = 0;
            VerifyEventGiftResultsAndLifetime(ReadProof("lover_event_gift_native.json"));
            VerifyEventGiftOriginalLifetime(ReadProof("event_gift_lifetime_native.json"));
            VerifyEventGiftUnknownAndSharedProcess();
            VerifyCompatibleCommandBinding();
            VerifyPledgeAcquisition(ReadProof("pledge_native.json"));
            VerifyPledgeSharedRandom(ReadProof("lover_food_pledge_replay_native.json"));
            VerifyPledgeUnknownAndSave();
            return checks;
        }

        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_GIFT_PLEDGE_COMMAND_PASS checks=" + RunChecks() +
            " original1009/real-shared-UniqueRandom/order/unknown-inputs/890-shared-RNG/913-full-word/20-item-cycle/893-pure-reward/JSON; UI=0 device=0");

        private static JObject ReadProof(string name)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine("tools/data", name)));
            Need((string)proof["code_sha256"] == CodeHash, "Original gift oracle hash changed: " + name);
            return proof;
        }

        private static ScenarioUniqueRandom.Seed Seed() => new ScenarioUniqueRandom.Seed(Clock, 2, 29);
        private static void Need(bool value, string message)
        {
            checks++;
            if (!value) throw new InvalidOperationException(message);
        }

        private static ScenarioRuntime Runtime() => new ScenarioRuntime(new ScenarioGameState(), new NativeCommandRegistry());
        private static string Snapshot(ScenarioGameState state) => JsonConvert.SerializeObject(state.CaptureSnapshot());

        private static ScenarioUniqueRandom StartOldOwner(ScenarioRuntime runtime)
        {
            runtime.UniqueRandom.Initialize(3, Seed());
            runtime.UniqueRandom.Next(11);
            var expected = new ScenarioUniqueRandom(); expected.Initialize(3, Seed()); expected.Next(11);
            return expected;
        }

        private static void VerifyEventGiftResultsAndLifetime(JObject proof)
        {
            foreach (var row in proof["rows"])
            {
                var runtime = Runtime(); var expected = StartOldOwner(runtime);
                var date = row["date"].Values<int>().ToArray();
                var owned = row["owned"].Values<int>().ToHashSet();
                var fixedKind = new[] { 0u, 2u, 3u }.Contains((uint)row["kind"]);
                var before = Snapshot(runtime.GameState); var preflight = false; var queries = 0;
                var actual = LovePlusLoverEventGiftSelection.SelectForProcess(runtime, (uint)row["girl"], (uint)row["kind"],
                    () =>
                    {
                        Need(!fixedKind, "A fixed1009 kind read birthday/clock inputs.");
                        return new ScenarioUniqueRandom.Seed(new DateTime(date[0], date[1], date[2], date[3], 5, 6),
                            (int)row["birthday"][0], (int)row["birthday"][1]);
                    }, 0, index =>
                    {
                        Need(preflight && !runtime.UniqueRandom.HasOwner, "1009 queried ownership before clearing the new shared shuffle.");
                        queries++; return owned.Contains(index);
                    }, () =>
                    {
                        Need(!fixedKind && runtime.UniqueRandom.HasOwner, "1009 preflight changed the old shuffle or ran for a fixed kind.");
                        preflight = true;
                    });
                Need(actual == (uint)row["result"], "Original1009 selection differs: " + row);
                Need(before == Snapshot(runtime.GameState), "1009 consumed the shared RNG or granted a gift.");
                Need(fixedKind ? !preflight && queries == 0 && runtime.UniqueRandom.HasOwner &&
                    runtime.UniqueRandom.Next(17) == expected.Next(17) : preflight && queries > 0 && queries <= 27 &&
                    !runtime.UniqueRandom.HasOwner && runtime.UniqueRandom.Next(17) == 0,
                    "1009 did not preserve fixed-kind history or retire random-kind history.");
            }
        }

        private static void VerifyEventGiftUnknownAndSharedProcess()
        {
            var runtime = Runtime(); var expected = StartOldOwner(runtime);
            foreach (var badInput in new[] { 0, 1, 2 })
            {
                try
                {
                    LovePlusLoverEventGiftSelection.SelectForProcess(runtime, 0, 4,
                        () => badInput == 0 ? throw new NotSupportedException("Unknown original seed") :
                            badInput == 1 ? default : Seed(), 0,
                        _ => throw new InvalidOperationException("Unknown bank reached the actual ownership query."),
                        () => { if (badInput == 2) throw new NotSupportedException("Unknown original ownership bank"); });
                    throw new InvalidOperationException("Unknown1009 input was accepted.");
                }
                catch (NotSupportedException) when (badInput != 1) { checks++; }
                catch (ArgumentOutOfRangeException) when (badInput == 1) { checks++; }
                Need(runtime.UniqueRandom.HasOwner && runtime.UniqueRandom.Next(19) == expected.Next(19),
                    "An unsupported1009 input damaged the previous shuffle.");
            }
            Need(LovePlusLoverEventGiftSelection.SelectForProcess(runtime, uint.MaxValue, 4,
                () => throw new InvalidOperationException("Invalid heroine read seed."), 0, null) == 0,
                "1009 narrowed the full-width heroine input.");
            Need(runtime.UniqueRandom.HasOwner && runtime.UniqueRandom.Next(19) == expected.Next(19),
                "Invalid1009 heroine changed the old shuffle.");

            var process = new LovePlusLoverScriptProcessState();
            var first = Runtime(); var second = Runtime(); var unrelated = Runtime();
            first.LoverScriptProcess = second.LoverScriptProcess = process;
            unrelated.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            first.UniqueRandom.Initialize(4, Seed()); var independent = StartOldOwner(unrelated);
            Need(second.UniqueRandom.HasOwner, "Two VMs lost the same Process+17c owner.");
            LovePlusLoverEventGiftSelection.SelectForProcess(second, 0, 4, Seed, 0, _ => false);
            Need(!first.UniqueRandom.HasOwner && !second.UniqueRandom.HasOwner && unrelated.UniqueRandom.HasOwner &&
                unrelated.UniqueRandom.Next(17) == independent.Next(17), "1009 retired a VM-local or unrelated shuffle instead of its actual Process.");
        }

        private static void VerifyEventGiftOriginalLifetime(JObject proof)
        {
            foreach (var row in proof["rows"])
            {
                var date = row["clock"].Values<int>().ToArray();
                var clock = new DateTime(date[0], date[1], date[2], date[3], date[4], date[5]);
                var state = new ScenarioGameState(); state.ReseedRandom(0x19401950);
                var commands = new NativeCommandRegistry(); var replay = (byte)row["replay"];
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                var seed = new ScenarioUniqueRandom.Seed(clock, (int)row["birthday"][0], (int)row["birthday"][1]);
                runtime.UniqueRandom.Initialize((byte)row["old_capacity"], seed);
                Need(runtime.UniqueRandom.Next((byte)row["prior_bound"]) == (uint)row["prior_result"], "Original1009 prior shuffle draw differs.");
                Need(state.CaptureRandomState().SequenceEqual(row["rng_before"].Values<uint>()), "Original1009 shared RNG input differs.");
                var arguments = row["arguments"].Values<uint>().ToArray();
                uint actual;
                if (replay == 0)
                    actual = LovePlusLoverEventGiftSelection.SelectForProcess(runtime, arguments[1], arguments[0], () => seed, 0,
                        _ => { Need(!runtime.UniqueRandom.HasOwner, "Original1009 queried before shuffle retirement."); return false; });
                else
                {
                    //This original fixture has no+dc query recorder. The root
                    //adapter tests the separate archive-enabled replay case.
                    LovePlusLoverEventGiftSelection.ConfigureDate(commands, LovePlusLoverItemInventory.CreateNew(), null,
                        () => throw new InvalidOperationException("Nonzero replay read1009 live clock."), replay: true);
                    actual = Call(runtime, 1009, arguments);
                }
                Need(actual == (uint)row["result"] && runtime.UniqueRandom.HasOwner == (bool)row["unique_present"],
                    "Original1009 opcode result/shared owner lifetime differs: " + row);
                Need(runtime.UniqueRandom.Next((byte)row["followup_bound"]) == (uint)row["followup"],
                    "Original1009 changed the retained shuffle's following draw.");
                Need(state.CaptureRandomState().SequenceEqual(row["rng_after"].Values<uint>()), "1009 consumed the persistent RNG.");
            }
        }

        private static void VerifyCompatibleCommandBinding()
        {
            var state = new ScenarioGameState(); var commands = new NativeCommandRegistry();
            var runtime = new ScenarioRuntime(state, commands);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var profile = new LovePlusPlayerProfile("A", "B", "あ", "い", 2, 29);
            LovePlusLoverEventGiftSelection.ConfigureDate(commands, inventory, profile, () => Clock);
            StartOldOwner(runtime);
            Need(Call(runtime, 1009, 4, 0) == LovePlusLoverEventGiftSelection.Select(0, 4, Clock, 2, 29, 0, _ => false) &&
                !runtime.UniqueRandom.HasOwner, "Compatible1009 command retained the replaced shuffle.");
            var expected = StartOldOwner(runtime);
            Need(Call(runtime, 1009, 0, 1) == 37 && runtime.UniqueRandom.Next(17) == expected.Next(17),
                "Compatible fixed1009 command changed the old shuffle.");
            foreach (var invalid in new[] { Array.Empty<uint>(), new[] { 4u }, new[] { 4u, uint.MaxValue } })
                Need(Call(runtime, 1009, invalid) == 0 && runtime.UniqueRandom.HasOwner, "Malformed1009 command changed the shuffle.");
            inventory.specialAccessoryOwned = null;
            try { Call(runtime, 1009, 4, 0); throw new InvalidOperationException("Unknown inventory was accepted."); }
            catch (InvalidOperationException failure) when (failure.InnerException is NotSupportedException) { checks++; }
            Need(runtime.UniqueRandom.HasOwner && runtime.UniqueRandom.Next(17) == expected.Next(17),
                "Legacy unknown1009 inventory destroyed an earlier shuffle.");
            LovePlusLoverEventGiftSelection.ConfigureDate(commands, inventory, null,
                () => throw new InvalidOperationException("Fixed1009 read an unused clock."));
            Need(Call(runtime, 1009, 0, 2) == 38 && runtime.UniqueRandom.HasOwner &&
                runtime.UniqueRandom.Next(17) == expected.Next(17), "Fixed1009 required an unused birthday or ownership bank.");
            LovePlusLoverEventGiftSelection.ConfigureDate(commands, inventory, null,
                () => throw new InvalidOperationException("Replay read live clock."), replay: true);
            Need(Call(runtime, 1009, 4, 0) == 0 && runtime.UniqueRandom.HasOwner, "Replay1009 ran live selection.");
        }

        private static void VerifyPledgeAcquisition(JObject proof)
        {
            var state = new ScenarioGameState(); LovePlusLoverPledgeState.InitializeNewPlayer(state);
            var owner = new LovePlusLoverPledgeState(state);
            foreach (var receipt in proof["acquisitions"])
            {
                owner.AcquireCategory5((uint)receipt["item"]);
                MatchPledge(state, receipt["after"]);
            }
            foreach (var selection in proof["selections"])
            {
                var sample = PledgeState(selection["before"]); var before = Snapshot(sample); var draws = 0;
                var result = new LovePlusLoverPledgeState(sample).Select(limit =>
                {
                    draws++; Need(limit == (uint)selection["draws"][0][0], "Original890 candidate bound differs.");
                    return (uint)selection["draws"][0][1];
                });
                Need(result == (uint)selection["result"] && draws == 1 && before == Snapshot(sample),
                    "Original890 order/last exclusion or no-acquisition contract differs.");
            }
            foreach (var feeling in proof["feelings"])
                Need(LovePlusLoverPledgeState.Feeling(unchecked((short)(int)feeling["item"])) == (uint)feeling["result"],
                    "Original893 signed16 reward table differs.");
            var commands = new NativeCommandRegistry(); LovePlusLoverPledgeState.Configure(commands, null, () => 0);
            var runtime = new ScenarioRuntime(state, commands);
            Need(Call(runtime, 913, 7, 5) == 2 && Call(runtime, 913, 99, 8, 0x105) == 3,
                "913 category5 lost arity or the low-byte category.");
            foreach (var item in new[] { 20u, 0x10000u, 0x10007u, uint.MaxValue })
            {
                var before = Snapshot(state); owner.AcquireCategory5(item);
                Need(before == Snapshot(state) && Call(runtime, 913, item, 5) == 2 && before == Snapshot(state),
                    "913 category5 narrowed an invalid full-width item into a valid receipt.");
            }
        }

        private static void VerifyPledgeSharedRandom(JObject proof)
        {
            foreach (var row in proof["pledge"].Concat(proof["explicit_empty_candidates"]))
            {
                //The root adapter separately implements original missing-Process
                //and callback replacement gates. Here compare the actual core.
                if (!(bool)row["process"]) continue;
                var state = PledgeState(row["before"]); state.ReseedRandom((uint)row["seed"]);
                Need(state.CaptureRandomState().SequenceEqual(row["random_before"].Values<uint>()), "890 original RNG input differs.");
                var result = new LovePlusLoverPledgeState(state).Select(state.NextRandom);
                Need(result == (uint)row["result"] && state.CaptureRandomState().SequenceEqual(row["random_after"].Values<uint>()),
                    "890 original one-draw shared RNG result differs, including empty candidates/replay.");
                MatchPledge(state, row["after"]);
            }
        }

        private static ScenarioGameState PledgeState(JToken expected)
        {
            var state = new ScenarioGameState(); LovePlusLoverPledgeState.InitializeNewPlayer(state);
            uint mask = 0; var owned = expected["owned"].Values<uint>().ToArray();
            for (var i = 0; i < 20; i++) mask |= owned[i] << i;
            state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 1, mask);
            state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 2, unchecked((uint)(int)expected["last"]));
            return state;
        }

        private static void MatchPledge(ScenarioGameState state, JToken expected)
        {
            var mask = state.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1);
            Need(Enumerable.Range(0, 20).Select(i => (int)(mask >> i & 1)).SequenceEqual(expected["owned"].Values<int>()) &&
                unchecked((short)state.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 2)) == (int)expected["last"],
                "Original category5 ownership/last/20th-receipt reset differs.");
        }

        private static void VerifyPledgeUnknownAndSave()
        {
            var valid = new ScenarioGameState(); LovePlusLoverPledgeState.InitializeNewPlayer(valid);
            new LovePlusLoverPledgeState(valid).AcquireCategory5(7);
            for (var missing = 0; missing < 3; missing++)
            {
                var snapshot = valid.CaptureSnapshot(); snapshot.native_values = snapshot.native_values
                    .Where(row => row.id != LovePlusLoverPledgeState.KnownKey + missing).ToArray();
                var partial = ScenarioGameState.FromSnapshot(snapshot); var before = Snapshot(partial);
                var owner = new LovePlusLoverPledgeState(partial);
                try { owner.Select(partial.NextRandom); throw new InvalidOperationException("Unknown890 history was accepted."); }
                catch (NotSupportedException) { checks++; }
                try { owner.AcquireCategory5(8); throw new InvalidOperationException("Unknown913 history was accepted."); }
                catch (NotSupportedException) { checks++; }
                Need(before == Snapshot(partial), "Unknown category5 history mutated or consumed RNG.");
            }
            var restored = ScenarioGameState.FromSnapshot(JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(Snapshot(valid)));
            Need(Snapshot(restored) == Snapshot(valid), "Category5 receipt did not survive the actual snapshot JSON codec.");
            var beforeReward = Snapshot(restored);
            Need(LovePlusLoverPledgeState.Feeling(7) == 5 && beforeReward == Snapshot(restored),
                "893 applied a relationship/mood effect instead of returning its reward.");
        }

        private static uint Call(ScenarioRuntime runtime, int native, params uint[] arguments)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = native, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
                        arguments = arguments.Select((value, index) => new ScenarioArgument
                        { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
                    } }, state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Gift command failed: " + native, runtime.Error);
            return runtime.ReturnValue;
        }
    }
}
