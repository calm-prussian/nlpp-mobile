using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventReplaySmokeTest
    {
        private static Fixture QueryFixture(int girl, byte prefetch = 1, int? recordedPlayerKind = 3)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
            //Explicit historical-prefetch component; no claim of a new natural
            //producer. Eight words are consumed on Select; a sentinel remains.
            for (var i = 0; i < 9; i++) archive.AppendWord((ushort)(i + 1));
            return Fixture.Create(girl, archive, root, prefetch, recordedPlayerKind);
        }

        private static void VerifyAdditionalQueryBindings()
        {
            var gates = JObject.Parse(File.ReadAllText("tools/data/lover_ordinary_query_native.json"));
            var count = 0;
            foreach (var row in gates["rows"].Where(r => (int)r["replay"] == 1))
            {
                var args = row["args"].Values<uint>().ToArray();
                Need(LovePlusLoverReplayCommandRules.TryGetReturn((uint)row["native"], args.Length, out var result) &&
                    result == (uint)row["result"], "Four added pure replay gates differ from original opcode87."); count++;
            }
            foreach (var row in gates["native378"])
            {
                var state = new ScenarioGameState(); state.ReseedRandom((uint)row["seed"]);
                Need(state.CaptureRandomState().SequenceEqual(row["random_before"].Values<uint>()), "Original RNG seed differs.");
                var before = state.CaptureSnapshot();
                var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
                Need(LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(378, row["args"].Values<uint>().ToArray())) ==
                    (uint)row["result"], "Native378 did not use exactly one original global draw.");
                before.random_state_words = row["random_after"].Values<uint>().ToArray();
                before.random_state = before.random_state_words[3];
                Need(JsonConvert.SerializeObject(before) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Native378 changed another field or used the wrong RNG stream."); count++;
            }
            VerifyFoodPledgeQueryBindings();
            VerifyOrdinaryReadBindings();
            VerifyRecordedAdditionalQueries();
            Debug.Log("LOVEPLUS_ORDINARY_QUERY_BINDINGS_OK gates-and-RNG=" + count + " local-before-archive/private/partial/retired");
        }

        private static void VerifyFoodPledgeQueryBindings()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_food_pledge_replay_native.json"));
            var count = 0;
            foreach (var row in proof["recipe"].Where(r => (int)r["replay"] == 1))
            using (var fixture = QueryFixture(0))
            {
                var state = fixture.Session.State; var flag = unchecked(0x0400020au + (uint)row["selector"]);
                if (proof["byte_banks"].Any(b => (flag & 0xff000000) == (uint)b[0] && (flag & 0xffffff) < (uint)b[1]))
                    state.WriteU8Flag(flag, (uint)row["input_value"]);
                var before = Fingerprint(state, fixture.Session.Progression);
                var commands = Commands(); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(917, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "917 lost uint wrap, byte bank or arity.");
                fixture.Session.Complete(vm);
                Need(before == Fingerprint(state, fixture.Session.Progression), "917 mutated byte counters or RNG."); count++;
            }
            foreach (var row in proof["pledge"].Concat(proof["explicit_empty_candidates"]).Where(r => (int)r["replay"] == 1))
            using (var fixture = QueryFixture(0))
            {
                var state = fixture.Session.State;
                var bits = row["before"]["owned"].Values<uint>().Select((v, i) => v << i).Aggregate(0u, (a, b) => a | b);
                state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey, 1);
                state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 1, bits);
                state.WriteNativeValue(LovePlusLoverPledgeState.KnownKey + 2, unchecked((uint)(int)row["before"]["last"]));
                state.ReseedRandom((uint)row["seed"]); var before = state.CaptureSnapshot();
                var commands = Commands(); var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(890, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "890 lost descending candidates/last/empty draw.");
                before.random_state_words = row["random_after"].Values<uint>().ToArray(); before.random_state = before.random_state_words[3];
                Need(JsonConvert.SerializeObject(before) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "890 mutated receipts or consumed the wrong draw."); fixture.Session.Complete(vm); count++;
            }
            Debug.Log("LOVEPLUS_ORDINARY_FOOD_PLEDGE_QUERY_OK cases=" + count + " wrapped-byte/descending/empty-RNG/no-acquire");
        }

        private static void VerifyOrdinaryReadBindings()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_ordinary_read_queries_native.json")); var count = 0;
            foreach (var row in proof["fashion493"].Where(r => (bool)r["process"] && (bool)r["relationship"] &&
                (int)r["mode"] == 2 && (uint)r["girl"] < 3 && (int)r["replay"] == 1))
            using (var fixture = QueryFixture((int)row["girl"]))
            {
                fixture.Session.Progression.LoverMode.Appearance.style_263 = (sbyte)row["style"];
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(493, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "493 lost actual style/sign/full32 girl/arity.");
                fixture.Session.Complete(vm);
                Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "493 mutated actual private owners."); count++;
            }
            foreach (var row in proof["name105"].Where(r => (bool)r["process"] && (bool)r["player"] && (int)r["replay"] == 1))
            using (var fixture = QueryFixture(0))
            {
                fixture.Session.State.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, (uint)row["forced"]);
                fixture.Session.State.WriteNativeValue(0x4c510186, (uint)row["name_kind"]);
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(vm.Start(Object(RootToken, new[] { Call(105, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "105 narrowed raw kind or ignored actual override.");
                fixture.Session.Complete(vm); count++;
            }
            foreach (var row in proof["personality781"].Where(r => (bool)r["process"] && (bool)r["player"] &&
                (int)r["replay"] == 1 && (uint)r["player_kind"] < 4))
            using (var fixture = QueryFixture(0, recordedPlayerKind: (int)row["player_kind"]))
            {
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(781, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "781 did not read the applied recorded PlayerType.");
                fixture.Session.Complete(vm);
                Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "781 changed PlayerType or RNG."); count++;
            }
            foreach (var row in proof["friend294"].Where(r => (bool)r["process"] && (bool)r["relationship"] &&
                (int)r["mode"] == 2 && (uint)r["girl"] < 3 && (int)r["replay"] == 1))
            using (var fixture = QueryFixture((int)row["girl"]))
            {
                for (uint i = 0; i < 3; i++) fixture.Session.Progression.Relationship(i).SetTokimeki((int)row["tokimeki"][(int)i]);
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(294, 0, row["args"].Values<uint>().ToArray()) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"], "294 did not preserve Friend-only/full-girl/signed16 routing.");
                fixture.Session.Complete(vm);
                Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "294 changed Friend Tokimeki or RNG."); count++;
            }
            using (var fixture = QueryFixture(0, 0, recordedPlayerKind: null))
            {
                var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(781, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException && fixture.Reader.HasReadableWord && before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "781 fabricated missing recorded metadata or consumed the archive before dispatch failure.");
            }
            Debug.Log(OrdinaryReadQueryPartialSmokeTest.RunChecks());
            Debug.Log("LOVEPLUS_ORDINARY_READ_QUERY_OK original-cases=" + count + " mode2/actual-style/raw-name");
        }

        private static void VerifyRecordedAdditionalQueries()
        {
            var ids = new[] { 378, 603, 913, 966, 1079, 493, 781, 105, 294, 917, 890 };
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
                var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
                foreach (var id in ids) writer.RecordQuery((uint)id, 0xabcdef12);
                var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var fixture = Fixture.Create(girl, archive, root, 0))
                {
                    var state = fixture.Session.State;
                    fixture.Session.Progression.LoverMode.Appearance.style_263 = -128;
                    state.WriteNativeValue(LovePlusLoverPlayerNameSession.DailyValuesKey + 4, 1);
                    LovePlusLoverPledgeState.InitializeNewPlayer(state);
                    var expected = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                    expected.NextRandom(3); new LovePlusLoverPledgeState(expected).Select(expected.NextRandom);
                    var commands = Commands(); var observed = new System.Collections.Generic.List<uint>();
                    commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                    var operations = ids.SelectMany((id, i) => new[] { Call(id, i * 2, (uint)girl), Observe(i * 2 + 1, i * 2) }).ToArray();
                    var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    Need(vm.Start(Object(RootToken, operations, Result(20))) == ScenarioRuntimeStatus.Completed &&
                        observed.Count == ids.Length && observed.All(v => v == 0xabcdef12) && !fixture.Reader.HasReadableWord,
                        "Recorded query failed to dispatch before consuming its two saved words.");
                    Need(JsonConvert.SerializeObject(expected.CaptureSnapshot()) == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                        "Recorded query skipped original RNG or changed independent history.");
                    fixture.Session.Complete(vm);
                    var stale = new ScenarioRuntime(state, commands);
                    Need(stale.Start(Object(RootToken, new[] { Call(890, 0) }, Result(0))) == ScenarioRuntimeStatus.Faulted,
                        "Completed selector owner accepted a stale VM.");
                }
                Need(original == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "New query replay modified source archive.");
                foreach (var id in new[] { 493, 105, 890 })
                using (var fixture = Fixture.Create(girl, archive, root, 0))
                {
                    fixture.Session.Progression.LoverMode.Appearance.style_263 = null;
                    var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                    var commands = Commands(); var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                    fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                    Need(vm.Start(Object(RootToken, new[] { Call(id, 0, (uint)girl) }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                        vm.Error is NotSupportedException && fixture.Reader.HasReadableWord,
                        "Unknown portable query owner was fabricated or skipped using the archived result.");
                    Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression), "Failed query changed RNG or history.");
                }
            }
        }
    }
}
