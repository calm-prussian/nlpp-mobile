using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Public query adapter versus original ARM observations; no UI.</summary>
    public static class GiftQueryCompletionSmokeTest
    {
        private const string CodeSha = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int checks, originalCases, contracts;

        public static void RunFromCommandLine() => Debug.Log(Run());
        public static string Run()
        {
            checks = originalCases = contracts = 0;
            using (var sha = SHA256.Create())
                Need(string.Concat(sha.ComputeHash(File.ReadAllBytes("extracted/partition0/exefs/code.bin"))
                    .Select(value => value.ToString("x2"))) == CodeSha, "Gift query original code hash differs.");
            var scores = Proof("lover_gift_score_query_native.json");
            ScoreCases(scores); ReactionCases(); GroupCases(Proof("date-replay-item-group-native.json"));
            MonthlyCases(Proof("lover_date_monthly_native.json")); UnknownInputsAndLifetime();
            Need(LovePlusLoverEventArchiveQueries.Records(345) && LovePlusLoverEventArchiveQueries.Records(972) &&
                !LovePlusLoverEventArchiveQueries.Records(399) && !LovePlusLoverEventArchiveQueries.Records(1004),
                "Gift query typed archive eligibility differs from7295ec.");
            return "LOVEPLUS_GIFT_QUERY_COMPLETION_PASS originalCases=" + originalCases + " contracts=" + contracts +
                " checks=" + checks + " actual-public-adapter/defaults/owner-gates/345-mode2-Friend/972-fixed-score/u16-s16/399-captured-calendar/no-inventory-or-RNG-writes/retired; UI=none naturalRoutes=0 device=0";
        }

        private static JObject Proof(string name)
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/" + name));
            Need((string)proof["code_sha256"] == CodeSha, "Unexpected gift query oracle: " + name);
            return proof;
        }

        private sealed class Fixture
        {
            public readonly ScenarioGameState State = new();
            public readonly LovePlusProgressionState Progression = new();
            public readonly NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public readonly ScenarioRuntime Vm;
            public readonly LovePlusGiftInventoryCommands.Inputs Input;
            public bool? Child = true;
            public bool Current = true;
            public Fixture(byte replay = 0)
            {
                Progression.Relationship(0).SetCharacterType(3);
                Progression.LoverMode.CompleteConfession(0, Progression.Relationship(0), Progression.Calendar.OriginalDate);
                for (uint girl = 0; girl < 3; girl++) Progression.Relationship(girl).SetCharacterType(1);
                Vm = new ScenarioRuntime(State, Commands)
                    { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                Input = new LovePlusGiftInventoryCommands.Inputs
                {
                    Replay = replay, ItemMasterPresent = true, CategoryPresent = category => category == 6 ? Child : false,
                    //Metadata-only queries deliberately have no owned/status bank.
                    Inventory = null, Clock = () => new DateTime(2026, 10, 15, 12, 30, 0),
                    ContextMode = 0, ContextClockMode = 1, TodayPresent = true, TodayProfilePresent = true,
                    ConfessionDate = () => new DateTime(2024, 5, 15),
                    Relationship = new LovePlusRelationshipParameterCommands.Inputs
                        { Lover = Progression.LoverMode, Friends = Progression.Relationship },
                    Validate = () => { if (!Current) throw new InvalidOperationException("Retired gift query scene"); }
                };
                LovePlusGiftInventoryCommands.Bind(Vm, Input);
            }
            public uint Query(int id, params uint[] args)
            {
                Need(Vm.Start(Program(Call(id, 10, args))) == ScenarioRuntimeStatus.Completed,
                    "Public gift query failed: " + id + " " + Vm.Error);
                Need(Vm.PendingTicket == null && Vm.RegisteredAsyncCommands.Count == 0,
                    "A pure gift query created a UI/wait task.");
                return Vm.ReturnValue;
            }
            public string Fingerprint() => JsonConvert.SerializeObject(
                LovePlusSaveCodec.Capture(Progression, State, 0, DateTimeOffset.UnixEpoch));
        }

        private static void ScoreCases(JObject proof)
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            {
                var f = new Fixture(replay); var before = f.Fingerprint();
                foreach (var row in proof["rows"].Where(row => (byte)row["replay"] == replay))
                {
                    f.Input.ProcessPresent = (bool)row["process"];
                    f.Input.ItemMasterPresent = (bool)row["master"]; f.Child = (bool)row["child"];
                    Need(f.Query(972, row["args"].Values<uint>().ToArray()) == (uint)row["result"],
                        "Original972 arity/metadata/replay/signed16 result differs: " + row);
                    originalCases++;
                }
                Need(f.Fingerprint() == before, "972 wrote inventory, relationship, flags or shared RNG.");
            }
            var wide = new Fixture(); var wideBefore = wide.Fingerprint();
            foreach (var row in proof["width_inputs"])
            {
                Need(wide.Query(972, row["args"].Values<uint>().ToArray()) == (uint)row["result"],
                    "972 narrowed girl/type or indexed before its fixed9 branch: " + row);
                originalCases++;
            }
            foreach (var item in proof["fixed_score_items"].Values<uint>())
            {
                Need(wide.Query(972, uint.MaxValue, uint.MaxValue, item) == 2,
                    "A proven original fixed9 branch accessed girl/personality tables.");
                contracts++;
            }
            Need(wide.Fingerprint() == wideBefore, "Fixed-score query changed gameplay/RNG.");
        }

        private static void ReactionCases()
        {
            //132 actual-opcode investigation cases provide these boundaries.
            //Use fixed464 (original raw9) to separate owner/arity gates from
            //the independently retained original score table and reaction direction.
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var f = new Fixture(replay); var before = f.Fingerprint();
                foreach (var owner in new[] { "no_process", "no_relationship", "no_master", "no_child", "all" })
                foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 464 }, new uint[] { 464, 0 }, new uint[] { 17, 464, 0 } })
                {
                    f.Input.ProcessPresent = owner != "no_process";
                    f.Input.Relationship.RelationshipPresent = owner != "no_relationship";
                    f.Input.ItemMasterPresent = owner != "no_master"; f.Child = owner != "no_child";
                    var expected = owner == "all" && replay != 1 && args.Length >= 2 ? 0u : 2u;
                    Need(f.Query(345, args) == expected, "Original345 did not retain its poor-reaction owner/replay/arity default.");
                    originalCases++;
                }
                Need(f.Fingerprint() == before, "345 changed gameplay or RNG.");
            }

            //Actual original probe: Lover type3, all Friend records type1,
            //item0 gives mode2/current girl1, mode3/current girl2. Other valid
            //girls are Friend records even in mode2.
            foreach (var mode in new[] { 0, 2, 3 })
            {
                var f = new Fixture();
                if (mode == 0) f.Input.Relationship.Lover = null;
                if (mode == 3) f.Progression.LoverMode.SuspendForFriendReplay();
                var before = f.Fingerprint();
                var expected = mode == 2 ? new uint[] { 1, 0, 0, 2, 2 } : new uint[] { 2, 0, 0, 2, 2 };
                var girls = new uint[] { 0, 1, 2, 3, uint.MaxValue };
                for (var i = 0; i < girls.Length; i++)
                {
                    Need(f.Query(345, 0, girls[i]) == expected[i], "345 did not follow original268d84 mode2/current-girl routing.");
                    originalCases++;
                }
                Need(f.Fingerprint() == before, "Relationship routing initialized or modified a record.");
            }
            var narrow = new Fixture();
            Need(narrow.Query(345, 17, 0x10001d0, 0) == 0 && narrow.Query(345, uint.MaxValue, 0) == 2 &&
                narrow.Query(345, 464, 0x10000) == 2, "345 failed its original u16-item/full-u32-girl contract.");
            contracts++;
        }

        private static void GroupCases(JObject proof)
        {
            var f = new Fixture(1); var before = f.Fingerprint();
            foreach (var row in proof["abi"])
            {
                Need(f.Query(1004, row["args"].Values<uint>().ToArray()) == (uint)row["result"],
                    "Original1004 signed16/last-argument classification differs."); originalCases++;
            }
            foreach (var row in proof["presence"])
            {
                var owner = (string)row["owner"];
                f.Input.Replay = (byte)row["replay"]; f.Input.ProcessPresent = owner != "no_process";
                f.Input.ItemMasterPresent = owner == "master" || owner == "child"; f.Child = owner == "child";
                Need(f.Query(1004, row["args"].Values<uint>().ToArray()) == (uint)row["result"],
                    "1004 confused absent metadata with unknown ownership or Date availability."); originalCases++;
            }
            f.Input.ProcessPresent = true; f.Input.ItemMasterPresent = true; f.Child = true;
            foreach (var item in Enumerable.Range(0, 513))
            {
                Need(f.Query(1004, (uint)item) == (uint)proof["direct_groups"][item], "Original gift group boundary differs: " + item);
                originalCases++;
            }
            Need(f.Fingerprint() == before, "1004 persisted metadata lookup or consumed RNG.");
        }

        private static void MonthlyCases(JObject proof)
        {
            var f = new Fixture(); var before = f.Fingerprint();
            f.Input.ItemMasterPresent = null;
            f.Input.CategoryPresent = _ => throw new InvalidOperationException("399 borrowed ItemMaster");
            f.Input.Relationship = null;
            foreach (var row in proof["rows"])
            {
                var parts = row["confession"].Values<int>().ToArray();
                var date = row["date"].Values<int>().ToArray();
                f.Input.Clock = () => new DateTime(date[0], date[1], date[2], 23, 59, 59);
                f.Input.TodayProfilePresent = (bool)row["active"];
                f.Input.ConfessionDate = () => f.Input.TodayProfilePresent == true
                    ? new DateTime(parts[0], parts[1], parts[2], parts[3], 0, 0)
                    : throw new InvalidOperationException("Absent Profile supplied a date");
                f.Input.ContextMode = (int)row["friend"]; f.Input.ContextClockMode = (byte)row["real_time"];
                var args = new uint[] { 77, 88, 99 }.Take((int)row["arity"]).ToArray();
                Need(f.Query(399, args) == (uint)row["result"], "Original399 captured-calendar/monthly/annual/arity boundary differs: " + row);
                originalCases++;
            }
            Need(f.Fingerprint() == before, "399 wrote clock/date/gameplay or consumed shared RNG.");
            f.Input.ContextMode = 0; f.Input.ContextClockMode = 1; f.Input.TodayProfilePresent = true;
            f.Input.Clock = () => new DateTime(2026, 10, 15); f.Input.ConfessionDate = () => new DateTime(2024, 5, 15);
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                f.Input.Replay = replay;
                Need(f.Query(399, 1, 2, 3) == 1, "399 incorrectly used replay or argument count as a gate."); contracts++;
            }
        }

        private static void UnknownInputsAndLifetime()
        {
            var f = new Fixture(); var before = f.Fingerprint();
            f.Input.ItemMasterPresent = null; Fault(f, 972, 0, 0, 10); Fault(f, 1004, 36);
            f.Input.ItemMasterPresent = true; f.Child = null; Fault(f, 1004, 36);
            f.Child = true; f.Input.Relationship = null; Fault(f, 345, 0, 0);
            var relationship = new LovePlusRelationshipParameterCommands.Inputs
                { Lover = f.Progression.LoverMode, Friends = f.Progression.Relationship };
            LovePlusRelationshipParameterCommands.Bind(f.Vm, relationship);
            Need(f.Query(345, 0, 0) == 1, "345 did not borrow its existing actual Parameter binding.");
            f.Input.Replay = 1; f.Input.ItemMasterPresent = null;
            f.Input.CategoryPresent = _ => throw new InvalidOperationException("Gated345 consulted a child");
            Need(f.Query(345, 464, 0) == 2 && f.Query(972) == 0 && f.Query(1004) == 0,
                "A native gate consulted unused unknown metadata.");

            f.Input.Replay = 0; f.Input.TodayPresent = null; f.Input.ContextMode = 1; f.Input.ContextClockMode = null;
            f.Input.ConfessionDate = () => throw new InvalidOperationException("Gated399 consulted a date");
            Need(f.Query(399) == 0, "Friend-mode399 needed an irrelevant Today/date observation.");
            f.Input.TodayPresent = false; f.Input.ContextMode = null;
            Need(f.Query(399) == 0, "AbsentToday399 needed irrelevant mode/date inputs.");
            f.Input.TodayPresent = true; f.Input.ContextMode = 0; f.Input.ContextClockMode = 1;
            f.Input.ConfessionDate = () => null; Fault(f, 399);
            f.Input.ConfessionDate = () => new DateTime(2024, 5, 15);
            f.Input.ContextMode = 2; Fault(f, 399); f.Input.ContextMode = 0; f.Input.ContextClockMode = 255; Fault(f, 399);
            Need(f.Fingerprint() == before, "Unknown inputs repaired a legacy owner or changed state.");

            var scoped = new Fixture(); var scopedBefore = scoped.Fingerprint();
            LovePlusGiftInventoryCommands.Configure(scoped.Commands, scoped.Vm, scoped.Input);
            var foreign = new ScenarioRuntime(scoped.State, scoped.Commands) { LoverScriptProcess = scoped.Vm.LoverScriptProcess };
            Need(foreign.Start(Program(Call(1004, 10, 36))) == ScenarioRuntimeStatus.Faulted,
                "A scoped adapter accepted another VM borrowing the same Process.");
            scoped.Current = false; Fault(scoped, 1004, 36);
            scoped.Current = true; scoped.Vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(); Fault(scoped, 1004, 36);
            Need(scoped.Fingerprint() == scopedBefore, "Foreign/retired query wrote gameplay state.");
            contracts++;
        }

        private static void Fault(Fixture fixture, int native, params uint[] args)
        {
            Need(fixture.Vm.Start(Program(Call(native, 10, args))) == ScenarioRuntimeStatus.Faulted &&
                (fixture.Vm.Error is NotSupportedException || fixture.Vm.Error is InvalidOperationException),
                "Unknown/retired gift query was silently accepted: " + native + " " + fixture.Vm.Error);
            contracts++;
        }
        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
