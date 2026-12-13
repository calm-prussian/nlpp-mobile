using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual ordinary/Date replay hosts and readers, controlled
    /// command bodies. No natural event qualification or graphical claim.</summary>
    public static class GiftInventoryReplayIntegrationSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(Run());
        public static string Run() => LoverEventReplaySmokeTest.RunGiftInventoryReplayIntegration();
    }

    public static partial class LoverEventReplaySmokeTest
    {
        public static string RunGiftInventoryReplayIntegration()
        {
            var cases = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var prefetch in new byte[] { 0, 1 })
                {
                    VerifyGiftOrdinaryReplay(girl, prefetch); cases++;
                    VerifyGiftUnknownBeforeArchive(girl, prefetch); cases++;
                }
                VerifyGiftDateReplay(girl); cases++;
            }
            return "LOVEPLUS_GIFT_INVENTORY_REPLAY_INTEGRATION_PASS cases=" + cases +
                " actual-Session/three-girl/345-972-body-before-archive/350-1009-shared-present-cursor/399-1004-893-no-archive/84-replay-gate/unknown-before-archive/Date-972-metadata/Date-1000-464-no4c/retired/source-isolation; controlledBodies=1 naturalRoutes=0 UI=0 device=0";
        }

        private static LovePlusLoverDateArchive GiftQueryArchive(byte prefetch, out ushort root,
            bool failedScore = false)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
            if (prefetch != 0)
                foreach (var word in new ushort[] { 11, 22, 33, 44, 2, 3, 1, 2 }) archive.AppendWord(word);
            writer.RecordQuery(345, 0xdead1001);
            writer.RecordQuery(972, 0xdead1002);
            if (!failedScore)
            {
                writer.RecordQuery(350, 0xdead1003);
                writer.RecordQuery(1009, 0xdead1004);
            }
            archive.AppendWord(0x99ab);
            return archive;
        }

        private static void VerifyGiftOrdinaryReplay(int girl, byte prefetch)
        {
            var archive = GiftQueryArchive(prefetch, out var root);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands(); var observed = new List<uint>();
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                var bodyEntries = 0; var categoryReads = 0; var calendarReads = 0;
                commands.Register(65001, c =>
                {
                    observed.Add(c.RequireLastArgument());
                    if (observed.Count == 1) Need(bodyEntries == 1,
                        "Ordinary345 replaced its archived result without entering its actual native body.");
                    if (observed.Count == 2) Need(categoryReads == 1,
                        "Ordinary972 consumed saved words before consulting its actual metadata child.");
                    return ScenarioCommandResult.Completed();
                });
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var input),
                    "Ordinary Session did not install its actual gift inputs before query wrappers.");
                Need(commands.TryGetHandler(345, out var archivedReaction), "Ordinary345 wrapper is missing.");
                Need(commands.TryGetHandler(972, out var archivedScore), "Ordinary972 wrapper is missing.");
                //The enclosing scene may refresh inputs after Session.Bind.
                //Use its Bind-only contract without replacing the wrappers.
                LovePlusGiftInventoryCommands.Bind(vm, input);
                Need(commands.TryGetHandler(345, out var reboundReaction) && ReferenceEquals(archivedReaction, reboundReaction) &&
                    commands.TryGetHandler(972, out var reboundScore) && ReferenceEquals(archivedScore, reboundScore),
                    "A late input Bind replaced ordinary query archive wrappers.");
                var validate = input.Validate; input.Validate = () => { validate?.Invoke(); bodyEntries++; };
                var category = input.CategoryPresent;
                input.CategoryPresent = value => { categoryReads++; return category(value); };
                //Explicit Profile date observation for this calendar component;
                //the fixture's CompleteConfession call is not its natural writer.
                input.ConfessionDate = () => { calendarReads++; return fixture.Clock.Date.AddMonths(-1); };
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                var operations = new[]
                {
                    Call(345, 0, 464, (uint)girl), Observe(1, 0),
                    Call(972, 2, 0, (uint)girl, 464), Observe(3, 2),
                    Call(399, 4, 71, 72), Observe(5, 4),
                    Call(1004, 6, 36), Observe(7, 6),
                    Call(893, 8, 0), Observe(9, 8),
                    GiftReplayFeeling(10, 8, girl), Observe(11, 10),
                    Call(1000, 12), Observe(13, 12),
                    Call(1000, 14, 0), Observe(15, 14),
                    Call(350, 16, 464), Observe(17, 16),
                    Call(1009, 18, 0, (uint)girl), Observe(19, 18),
                    Call(1000, 20, 0), Observe(21, 20),
                    Call(1000, 22, 0), Observe(23, 22)
                };
                var expected = prefetch == 0
                    ? new uint[] { 0xdead1001, 0xdead1002, 1, 2, 8, 2, 464, 464, 0xdead1003, 0xdead1004, 464, 464 }
                    : new uint[] { 2, 2, 1, 2, 8, 2, 464, 11, 22, 33, 44, 0 };
                Need(vm.Start(Object(RootToken, operations, Result(22))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(expected), "Ordinary gift query/result/cursor integration differs: prefetch=" +
                    prefetch + " observed=" + string.Join(",", observed) + " error=" + vm.Error);
                Need(calendarReads == 1 && categoryReads == 2 &&
                    vm.RegisteredAsyncCommands.Count == 0 && vm.PendingTicket == null,
                    "A pure replay query read an unrelated owner or opened a UI/wait.");
                var remaining = GiftRemainingWords(fixture.Reader);
                var expectedRemaining = prefetch == 0 ? new ushort[] { 0x99ab } :
                    new ushort[] { 0x1001, 0xdead, 0x1002, 0xdead, 0x1003, 0xdead, 0x1004, 0xdead, 0x99ab };
                Need(remaining.SequenceEqual(expectedRemaining),
                    "399/1004/893 consumed archive words, or350/1009 split the shared present cursor.");
                Need(before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "Gift queries or893→84 changed private inventory, friendship, flags or RNG in replay1.");
                fixture.Session.Complete(vm);
                Reject(() => { if (vm.Start(Object(RootToken, new[] { Call(1004, 0, 36) }, Result(0))) ==
                    ScenarioRuntimeStatus.Faulted) throw vm.Error; },
                    "A completed ordinary gift owner accepted a late command.");
            }
            Need(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()),
                "Ordinary gift query replay changed the source archive.");
        }

        private static void VerifyGiftUnknownBeforeArchive(int girl, byte prefetch)
        {
            var archive = GiftQueryArchive(prefetch, out var root, failedScore: true);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands(); var observed = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var input), "Missing ordinary gift binding.");
                input.ItemMasterPresent = null;
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                Need(vm.Start(Object(RootToken, new[] { Call(345, 0, 464, (uint)girl), Observe(1, 0),
                    Call(972, 2, 0, (uint)girl, 464) }, Result(2))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is NotSupportedException && observed.SequenceEqual(new[] { prefetch == 0 ? 0xdead1001u : 2u }),
                    "Replay345 consulted gated metadata, or an archived972 result concealed its unknown live child.");
                ushort first = 0;
                Need(fixture.Reader.ReadWord(ref first) && first == (prefetch == 0 ? 0x1002 : 0x1001) &&
                    before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "Failed972 consumed its archived result or repaired unknown metadata.");
            }
            Need(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Failed query changed the source archive.");
        }

        private static ushort[] GiftRemainingWords(LovePlusLoverDateArchiveReader reader)
        {
            var words = new List<ushort>();
            while (reader.HasReadableWord) { ushort word = 0; reader.ReadWord(ref word); words.Add(word); }
            return words.ToArray();
        }

        private static ScenarioOperation GiftReplayFeeling(int offset, int scoreSource, int girl)
        {
            var operation = Call(84, offset, 0, (uint)girl);
            operation.arguments[0].value = Result(scoreSource);
            return operation;
        }

        private static bool GiftHasArchiveReader(LovePlusLoverScriptProcessState process) =>
            (bool)typeof(LovePlusLoverScriptProcessState).GetProperty("HasArchiveReader",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(process);

        private static void VerifyGiftDateReplay(int girl)
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_archive_replay_native.json"));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Date replay proof has a different original code hash.");
            var row = proof["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
            var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            var abilities = row["raw_abilities"].Values<short>().ToArray();
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var realPlayer = Fingerprint(state, progression);
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                Need(reader.Select(0, 0), "Actual Date archive head is unavailable.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                    new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities,
                        new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1)));
                using (var session = new LovePlusLoverDateReplaySession(state, progression, data,
                    LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                        "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")), 1, 2))
                {
                    var commands = Commands(); var observed = new List<uint>();
                    commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                    var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                    session.BindStage(commands, vm, (_, __) => { }, _ => { });
                    Need(!GiftHasArchiveReader(session.CurrentStage.Process),
                        "Date replay invented an ordinary+4c reader.");
                    Need(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var input),
                        "Date replay lost its gift binding.");
                    //These read-only operations require metadata presence, not
                    //a receipt/status bank. Explicitly remove the adapter's stock.
                    input.Inventory = null;
                    var before = Fingerprint(session.State, session.Progression);
                    var operations = new[]
                    {
                        Call(972, 0, 0, (uint)girl, 464), Observe(1, 0),
                        Call(1004, 2, 36), Observe(3, 2), Call(1004, 4, uint.MaxValue), Observe(5, 4),
                        Call(1000, 6), Observe(7, 6), Call(1000, 8, 0), Observe(9, 8),
                        Call(350, 10, 464), Observe(11, 10), Call(1009, 12, 0, (uint)girl), Observe(13, 12),
                        Call(345, 14, 464, (uint)girl), Observe(15, 14),
                        Call(893, 16, 0), Observe(17, 16), GiftReplayFeeling(18, 16, girl), Observe(19, 18)
                    };
                    Need(vm.Start(Object(RootToken, operations, Result(18))) == ScenarioRuntimeStatus.Completed &&
                        observed.SequenceEqual(new uint[] { 2, 2, 7, 464, 464, 1, 0, 2, 8, 2 }),
                        "Date replay gift dispatch retained a generic result, required owned stock or read ordinary archive words: " +
                        string.Join(",", observed) + " " + vm.Error);
                    Need(!GiftHasArchiveReader(session.CurrentStage.Process) && before == Fingerprint(session.State, session.Progression) &&
                        vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
                        "Date gift queries created an archive/UI owner or changed replay state/RNG.");
                    session.CompleteStage(vm);
                    Reject(() => { if (vm.Start(Object(RootToken, new[] { Call(972, 0, 0, (uint)girl, 464) }, Result(0))) ==
                        ScenarioRuntimeStatus.Faulted) throw vm.Error; },
                        "A retired Date replay stage accepted a late gift query.");
                }
            }
            Need(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()) && realPlayer == Fingerprint(state, progression),
                "Date gift replay changed saved archive/player/progression.");
        }
    }
}
