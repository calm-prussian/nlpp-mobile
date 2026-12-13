using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual replay/private-playback owners and archive readers,
    /// controlled command bodies and original ARM query/RNG expectations.</summary>
    public static class FoodProgressionReplayHostSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks() => LoverEventReplaySmokeTest.RunFoodProgressionReplayHosts();
    }

    public static partial class LoverEventReplaySmokeTest
    {
        private const string FoodHostCodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private static int foodHostChecks;
        private sealed class FoodHostCase
        {
            public int Native;
            public uint[] Arguments;
            public uint Expected, Seed;
            public uint[] Random, Recipes, Stats;
        }

        public static string RunFoodProgressionReplayHosts()
        {
            foodHostChecks = 0;
            var cooking = FoodHostProof("lover_food_cooking_record_native");
            var recipes = FoodHostProof("lover_food_recipe_query_native");
            var owners = FoodHostProof("lover_food_cooking_owner_native");
            var menus = FoodHostProof("lover_food_preference_native");
            var contexts = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                foreach (var prefetch in new byte[] { 0, 1 })
                {
                    foreach (var query in FoodHostRandomCases(girl, 10, cooking, recipes))
                    { FoodHostOrdinaryQuery(girl, prefetch, query); contexts++; }
                    FoodHostOrdinaryInputs(girl, prefetch, owners); contexts++;
                    FoodHostOrdinaryWriteGate(girl, prefetch); contexts++;
                }
                FoodHostDateReplay(girl, cooking, recipes, menus); contexts++;
            }
            var catalog = LovePlusEventGalleryCatalog.FromJson(File.ReadAllText(
                "unity-assets/content/LovePlusDemo/Runtime/EventGallery/catalog.json"));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            for (var girl = 0; girl < 3; girl++)
            foreach (var category in new[] { "memory", "minidrama" })
            {
                var entry = catalog.AllEntries.First(e => e.Girl == girl && e.category == category &&
                    e.Index == (category == "memory" ? 76 : 1));
                FoodHostGallery(entry, text, owners); contexts++;
            }
            return "LOVEPLUS_FOOD_PROGRESSION_REPLAY_HOST_PASS contexts=" + contexts + " checks=" + foodHostChecks +
                " ordinary-three-girl-prefetch0-1/body-before-archive/original-RNG/918-920-actual-owners/" +
                "replay1-eight-writers/Date18-and-independent1102/Memory-Mini-replay2-private-writes-Master/" +
                "retired/source-isolation; controlledBodies=1 naturalRoutes=0 UI=0 device=0 Capsule=separate-suite";
        }

        private static JObject FoodHostProof(string name)
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/" + name + ".json"));
            FoodHostNeed((string)proof["code_sha256"] == FoodHostCodeHash,
                "Food host original proof has another code hash: " + name);
            return proof;
        }

        private static FoodHostCase[] FoodHostRandomCases(int girl, int month, JObject cooking, JObject recipes)
        {
            var choice = recipes["choices"].First(r => (int)r["arity"] == 2 && (uint)r["seed"] == 99 &&
                (uint)r["genre"] == 0 && (uint)r["normal"] == 1 && r["recipes"].Values<uint>().SequenceEqual(new[] { 106u }));
            var cases = new List<FoodHostCase>
            {
                new FoodHostCase { Native = 919, Arguments = new[] { (uint)choice["normal"], (uint)choice["genre"] },
                    Expected = (uint)choice["result"], Seed = (uint)choice["seed"],
                    Random = choice["random"].Values<uint>().ToArray(), Recipes = choice["recipes"].Values<uint>().ToArray() }
            };
            foreach (var native in new[] { 923, 924 })
            {
                var row = cooking["queries"].First(r => (int)r["native"] == native && (int)r["girl"] == girl &&
                    (uint)r["selector"] == 0 && (uint)r["second"] == 0 && (uint)r["seed"] == 99 &&
                    r["stats"].Values<uint>().All(v => v == 0));
                cases.Add(new FoodHostCase { Native = native, Arguments = native == 923
                    ? new[] { (uint)row["selector"] } : new[] { (uint)row["second"], (uint)row["selector"] },
                    Expected = (uint)row["result"], Seed = (uint)row["seed"],
                    Random = row["random"].Values<uint>().ToArray(), Stats = row["stats"].Values<uint>().ToArray() });
            }
            var breakfast = cooking["breakfast"].First(r => (int)r["month"] == month && (uint)r["genre"] == 0 && (uint)r["seed"] == 99);
            cases.Add(new FoodHostCase { Native = 930, Arguments = new[] { (uint)breakfast["genre"] },
                Expected = (uint)breakfast["result"], Seed = (uint)breakfast["seed"],
                Random = breakfast["random"].Values<uint>().ToArray() });
            return cases.ToArray();
        }

        private static LovePlusLoverDateArchive FoodHostArchive(byte prefetch, out ushort root, params int[] natives)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive); writer.Start(RootToken, 0, 0);
            //Actual reader.Select prefetches four presents and four secondary
            //words. These are fixture archive inputs, never native results.
            if (prefetch != 0)
                foreach (var word in new ushort[] { 11, 22, 33, 44, 1, 2, 3, 4 }) archive.AppendWord(word);
            foreach (var native in natives) writer.RecordQuery((uint)native, FoodHostArchived(native));
            archive.AppendWord(0x5a5a);
            return archive;
        }

        private static uint FoodHostArchived(int native) => 0xd00d0000u | (uint)native;
        private static void FoodHostPrepare(ScenarioGameState state, FoodHostCase query)
        {
            if (query.Recipes != null)
                for (var recipe = 1u; recipe <= 106; recipe++)
                    state.WriteBitFlag(0x0400004e + recipe, query.Recipes.Contains(recipe) ? 1u : 0u);
            if (query.Stats != null)
                for (var i = 0; i < 5; i++) state.WriteU8Flag(0x04000137u + (uint)i, query.Stats[i]);
            state.ReseedRandom(query.Seed);
        }

        private static void FoodHostOrdinaryQuery(int girl, byte prefetch, FoodHostCase query)
        {
            var archive = FoodHostArchive(prefetch, out var root, query.Native);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands();
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                FoodHostNeed(LovePlusSharedFlagCommands.TryGetBoundInputs(vm, out var flags), "Ordinary food has no actual flags.");
                var entries = 0; var validate = flags.Validate;
                flags.Validate = () => { validate?.Invoke(); entries++; };
                FoodHostPrepare(fixture.Session.State, query);
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression, true);
                FoodHostNeed(vm.Start(Object(RootToken, new[] { Call(query.Native, 0, query.Arguments) }, Result(0))) ==
                    ScenarioRuntimeStatus.Completed && vm.ReturnValue == (prefetch == 0 ? FoodHostArchived(query.Native) : query.Expected),
                    "Ordinary food query/typed archive result differs: " + query.Native + " prefetch=" + prefetch + " " + vm.Error);
                FoodHostNeed(entries == 1 && fixture.Session.State.CaptureRandomState().SequenceEqual(query.Random),
                    "Ordinary archived food query skipped its real body or original RNG: " + query.Native);
                FoodHostNeed(before == Fingerprint(fixture.Session.State, fixture.Session.Progression, true),
                    "Read-only cooking query changed private flags, inventory or relationship: " + query.Native);
                var expectedWords = prefetch == 0 ? new ushort[] { 0x5a5a } : new[]
                    { unchecked((ushort)FoodHostArchived(query.Native)), (ushort)0xd00d, (ushort)0x5a5a };
                FoodHostNeed(FoodHostRemaining(fixture.Reader).SequenceEqual(expectedWords),
                    "Food query read the wrong archive cursor/order: " + query.Native);
                FoodHostNoWait(vm);
                fixture.Session.Complete(vm);
                FoodHostRetired(vm, Call(query.Native, 0, query.Arguments), "Completed ordinary food owner accepted a late query.");
            }
            FoodHostNeed(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "Food replay changed its source archive.");
        }

        private static void FoodHostOrdinaryInputs(int girl, byte prefetch, JObject proof)
        {
            var archive = FoodHostArchive(prefetch, out var root, 918, 920);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands(); var observed = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                FoodHostNeed(LovePlusSharedFlagCommands.TryGetBoundInputs(vm, out var flags), "Ordinary actual food flags are missing.");
                FoodHostNeed(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var items), "Ordinary actual food Master is missing.");
                for (var i = 0; i < 5; i++) fixture.Session.State.WriteU8Flag(0x04000137u + (uint)i, 0);
                for (var item = 418; item < 430; item++) items.Inventory.status[item] = 6;
                var entries = 0; var categoryReads = 0; var validate = flags.Validate; var category = items.CategoryPresent;
                flags.Validate = () => { validate?.Invoke(); entries++; };
                items.CategoryPresent = value => { categoryReads++; return category(value); };
                var expectedRating = (uint)proof["rows"].First(r => (int)r["arity"] == 1 && !(bool)r["debug"] &&
                    (uint)r["girl"] == (uint)girl && (int)r["arg"] == 4 && r["stats"].Values<uint>().All(v => v == 0))["result"];
                var expectedDish = (uint)proof["inventory"].First(r => (int)r["food"] == 1 &&
                    (int)r["status"] == 6 && !(bool)r["owned"] && (bool)r["present"])["result"];
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                FoodHostNeed(vm.Start(Object(RootToken, new[] { Call(918, 0, 4), Observe(1, 0), Call(920, 2, 1), Observe(3, 2) }, Result(2))) ==
                    ScenarioRuntimeStatus.Completed && observed.SequenceEqual(prefetch == 0
                        ? new[] { FoodHostArchived(918), FoodHostArchived(920) } : new[] { expectedRating, expectedDish }),
                    "Ordinary918/920 did not use its actual relationship/U8/private Master before archive: " + vm.Error);
                FoodHostNeed(entries == 2 && categoryReads > 0 && before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "918/920 body/owner reads were bypassed or changed state/RNG.");
                var remaining = FoodHostRemaining(fixture.Reader);
                FoodHostNeed(remaining.SequenceEqual(prefetch == 0 ? new ushort[] { 0x5a5a } : new ushort[]
                    { 918, 0xd00d, 920, 0xd00d, 0x5a5a }), "918/920 query archive consumption differs.");
                fixture.Session.Complete(vm);
            }
            FoodHostNeed(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()), "918/920 changed saved archive.");
        }

        private static readonly int[] FoodHostWriterIds = { 879, 880, 883, 884, 885, 886, 899, 901 };
        private static readonly uint[][] FoodHostWriterArgs =
            { new uint[] { 0, 1 }, Array.Empty<uint>(), new uint[] { 0, 1 }, new uint[] { 0, 0, 6u << 14 },
              new uint[] { 2, 2, 1 }, new uint[] { 388 }, new uint[] { 10, 1 }, new uint[] { 10, 0 } };

        private static void FoodHostOrdinaryWriteGate(int girl, byte prefetch)
        {
            var archive = FoodHostArchive(prefetch, out var root);
            using (var fixture = Fixture.Create(girl, archive, root, prefetch))
            {
                var commands = Commands(); var observed = new List<uint>();
                commands.Register(65001, c => { observed.Add(c.RequireLastArgument()); return ScenarioCommandResult.Completed(); });
                var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
                fixture.Session.Bind(commands, vm, (_, __) => { }, _ => { });
                FoodHostNeed(LovePlusSharedFlagCommands.TryGetBoundInputs(vm, out var flags), "Missing replay1 flags.");
                //Unknown banks/statistics are deliberate inputs. The original
                //replay1 gate must return before any of these are consulted.
                flags.BitOwnerPresent = flags.U8OwnerPresent = flags.TimeOwnerPresent = flags.PlayerPresent = null;
                var before = Fingerprint(fixture.Session.State, fixture.Session.Progression);
                var operations = new List<ScenarioOperation>();
                for (var i = 0; i < FoodHostWriterIds.Length; i++)
                { operations.Add(Call(FoodHostWriterIds[i], i * 2, FoodHostWriterArgs[i])); operations.Add(Observe(i * 2 + 1, i * 2)); }
                FoodHostNeed(vm.Start(Object(RootToken, operations.ToArray(), Result(14))) == ScenarioRuntimeStatus.Completed &&
                    observed.SequenceEqual(FoodHostWriterArgs.Select(a => (uint)a.Length)) && before == Fingerprint(fixture.Session.State, fixture.Session.Progression),
                    "Replay1 cooking writer touched unknown banks/statistics, changed state/RNG or lost argc: " + vm.Error);
                FoodHostNoWait(vm); fixture.Session.Complete(vm);
            }
        }

        private static void FoodHostDateReplay(int girl, JObject cooking, JObject recipes, JObject menus)
        {
            var proof = FoodHostProof("lover_date_archive_replay_native");
            var row = proof["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
            var archive = LoverArchiveReplayDataSmokeTest.CreateArchive(row);
            var source = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            var state = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            var abilities = row["raw_abilities"].Values<short>().ToArray();
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var liveBefore = Fingerprint(state, progression);
            using (var reader = new LovePlusLoverDateArchiveReader(archive))
            {
                FoodHostNeed(reader.Select(0, 0), "Date food archive head is unavailable.");
                var data = LovePlusLoverDateArchiveReplayData.Decode(archive, reader,
                    new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities,
                        new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1)));
                using (var session = new LovePlusLoverDateReplaySession(state, progression, data,
                    LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")), 1, 2))
                {
                    var commands = Commands(); var observed = new List<uint>(); var expected = new List<uint>();
                    var vm = new ScenarioRuntime(session.State, commands) { RejectGenericPortableCommands = true };
                    session.BindStage(commands, vm, (_, __) => { }, _ => { });
                    FoodHostNeed(!GiftHasArchiveReader(session.CurrentStage.Process), "Date food invented an ordinary archive reader.");
                    FoodHostNeed(LovePlusGiftInventoryCommands.TryGetBoundInputs(vm, out var items), "Date food has no actual Master.");
                    for (var recipe = 1u; recipe <= 106; recipe++) session.State.WriteBitFlag(0x0400004e + recipe, recipe == 106 ? 1u : 0u);
                    for (var i = 0; i < 5; i++) session.State.WriteU8Flag(0x04000137u + (uint)i, 0);
                    session.State.WriteU8Flag(0x0400020a, 37);
                    for (var item = 418; item < 430; item++) items.Inventory.status[item] = 6;
                    var randomCases = FoodHostRandomCases(girl, vm.ScriptInputClock.Value.Month, cooking, recipes);
                    var rngChecks = new Dictionary<int, uint[]>();
                    commands.Register(65002, c => { session.State.ReseedRandom(randomCases[c.RequireLastArgument()].Seed); return ScenarioCommandResult.Completed(); });
                    commands.Register(65001, c =>
                    {
                        var index = observed.Count; observed.Add(c.RequireLastArgument());
                        if (rngChecks.TryGetValue(index, out var words)) FoodHostNeed(session.State.CaptureRandomState().SequenceEqual(words),
                            "Date food query consumed the wrong original RNG words at observation " + index);
                        return ScenarioCommandResult.Completed();
                    });
                    var operations = new List<ScenarioOperation>(); var offset = 0;
                    for (var i = 0; i < FoodHostWriterIds.Length; i++)
                        FoodHostEmit(operations, expected, ref offset, FoodHostWriterIds[i], FoodHostWriterArgs[i], (uint)FoodHostWriterArgs[i].Length);
                    foreach (var native in new[] { 871, 872 })
                    {
                        var menu = menus["cases"].First(r => (int)r["native"] == native && (uint)r["category"] == 6 && (uint)r["selector"] == 1);
                        FoodHostEmit(operations, expected, ref offset, native, new uint[] { 1, 6 }, (uint)menu["result"]);
                    }
                    FoodHostEmit(operations, expected, ref offset, 916, Array.Empty<uint>(), 0);
                    FoodHostEmit(operations, expected, ref offset, 917, new uint[] { 0 }, 37);
                    FoodHostEmit(operations, expected, ref offset, 918, new uint[] { 0 }, 0);
                    FoodHostEmit(operations, expected, ref offset, 920, new uint[] { 1 }, 1);
                    var cached = session.Date.CaptureSnapshot().byte_4ec;
                    FoodHostEmit(operations, expected, ref offset, 1102, new uint[] { 0 }, cached);
                    for (var i = 0; i < randomCases.Length; i++)
                    {
                        operations.Add(Call(65002, offset++, (uint)i));
                        rngChecks.Add(expected.Count, randomCases[i].Random);
                        FoodHostEmit(operations, expected, ref offset, randomCases[i].Native, randomCases[i].Arguments, randomCases[i].Expected);
                    }
                    var before = Fingerprint(session.State, session.Progression, true);
                    FoodHostNeed(vm.Start(Object(RootToken, operations.ToArray(), Result(offset - 2))) == ScenarioRuntimeStatus.Completed &&
                        observed.SequenceEqual(expected), "Date cooking core retained generic returns, ordinary archives or UI: " +
                        string.Join(",", observed) + " " + vm.Error);
                    FoodHostNeed(before == Fingerprint(session.State, session.Progression, true) &&
                        session.Date.CaptureSnapshot().byte_4ec == cached && cached != 0 && !GiftHasArchiveReader(session.CurrentStage.Process),
                        "Date cooking writers changed private flags, replaced1102 cache or installed an ordinary reader.");
                    FoodHostNoWait(vm); session.CompleteStage(vm);
                    FoodHostRetired(vm, Call(918, 0, 0), "Retired Date food stage accepted another command.");
                }
            }
            FoodHostNeed(source == JsonConvert.SerializeObject(archive.CaptureSnapshot()) && liveBefore == Fingerprint(state, progression),
                "Date cooking changed saved source/player/progression.");
        }

        private static void FoodHostGallery(LovePlusEventGalleryEntry entry, LovePlusFriendMailTextCatalog text, JObject proof)
        {
            var live = new ScenarioGameState(); live.WriteU8Flag(0x04000137, 93);
            var liveInventory = LovePlusLoverItemInventory.CreateNew(); liveInventory.status[418] = 21;
            var liveBefore = JsonConvert.SerializeObject(new { state = live.CaptureSnapshot(), inventory = liveInventory });
            using (var gallery = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 11, 15, 18, 23, 41), null, text))
            using (var other = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 11, 15, 18, 23, 41), null, text))
            {
                var otherBefore = FoodHostGalleryCapture(other);
                var commands = Commands(); var vm = new ScenarioRuntime(gallery.State, commands) { RejectGenericPortableCommands = true };
                gallery.BindRuntime(vm, commands);
                FoodHostNeed(gallery.Process.Replay == 2 && gallery.Lover.Inventory == null && gallery.ItemInventory != null,
                    "Gallery food borrowed a Lover inventory or used the wrong replay byte.");
                for (var i = 0; i < 5; i++) gallery.State.WriteU8Flag(0x04000137u + (uint)i, 0);
                var oracleGirl = gallery.IsFriendMode ? uint.MaxValue : (uint)entry.Girl;
                var expectedRating = (uint)proof["rows"].First(r => (int)r["arity"] == 1 && !(bool)r["debug"] &&
                    (uint)r["girl"] == oracleGirl && (int)r["arg"] == 4 && r["stats"].Values<uint>().All(v => v == 0))["result"];
                FoodHostNeed(FoodHostQuery(vm, 918, 4) == expectedRating && FoodHostQuery(vm, 920, 1) == 0,
                    "Memory/Mini cooking did not use actual e4/mode or its empty private Master.");
                for (var item = 418; item < 430; item++) gallery.ItemInventory.status[item] = 6;
                FoodHostNeed(FoodHostQuery(vm, 920, 1) == 1, "Gallery920 did not use its independent real Master status.");
                for (var item = 418; item < 430; item++) gallery.ItemInventory.status[item] = 0;
                FoodHostNeed(FoodHostQuery(vm, 920, 1) == 0, "Gallery920 retained another owner's inventory status.");
                var rngBefore = gallery.State.CaptureRandomState();
                var previousFeeding = gallery.State.ReadU8Flag(0x04000027);
                FoodHostNeed(FoodHostQuery(vm, 901, 10, 0) == 2 && FoodHostQuery(vm, 886, 388) == 1 &&
                    gallery.State.ReadU8Flag(0x04000137) == 20, "Gallery replay2 suppressed actual skill/seasoning writes.");
                FoodHostNeed(FoodHostQuery(vm, 883, 0, 1) == 2 && gallery.State.ReadBitFlag(0x040000ef) == 1 &&
                    gallery.State.ReadU8Flag(0x04000027) == Math.Min(255u, previousFeeding + 1),
                    "Gallery replay2 feeding did not write its actual private Bit/U8 banks.");
                FoodHostNeed(FoodHostQuery(vm, 880) == 0 && LovePlusFriendTimeFlags.IsEnabled(gallery.State, 0x04000013, 30, 5, 0) &&
                    !LovePlusFriendTimeFlags.IsEnabled(gallery.State, 0x04000013, 30, 6, 0),
                    "Gallery dinner deadline borrowed an elapsed day instead of its absent statistics pointer.");
                LovePlusReviewedStateQueryCommands.ObserveBackground(vm, 310, -1);
                FoodHostNeed(FoodHostQuery(vm, 879, 0, 1) == 2 && gallery.State.ReadBitFlag(0x0400013d) == 1 &&
                    gallery.State.ReadU8Flag(0x0400014b) == 1 && gallery.State.ReadU8Flag(0x0400019b) == 11 &&
                    gallery.State.ReadU8Flag(0x0400019c) == 15 && gallery.State.ReadU8Flag(0x040001c3) == 54 &&
                    gallery.State.ReadU8Flag(0x040001c4) == 1,
                    "Gallery meal record lost private replay2 history/captured date/effective background.");
                FoodHostNeed(gallery.State.CaptureRandomState().SequenceEqual(rngBefore), "Non-tag24 private food writers consumed RNG.");
                FoodHostNeed(otherBefore == FoodHostGalleryCapture(other) && gallery.Lover.Inventory == null &&
                    liveBefore == JsonConvert.SerializeObject(new { state = live.CaptureSnapshot(), inventory = liveInventory }),
                    "Gallery cooking leaked into another playback or live state/inventory.");
                FoodHostNoWait(vm); gallery.Retire();
                FoodHostRetired(vm, Call(901, 0, 10, 0), "A retired Memory/Mini food owner accepted another write.");
            }
        }

        private static string FoodHostGalleryCapture(LovePlusEventGalleryPlaybackContext gallery) =>
            JsonConvert.SerializeObject(new { state = gallery.State.CaptureSnapshot(), inventory = gallery.ItemInventory,
                lover = gallery.Lover.CaptureSnapshot() });
        private static uint FoodHostQuery(ScenarioRuntime vm, int native, params uint[] arguments)
        {
            FoodHostNeed(vm.Start(Object(RootToken, new[] { Call(native, 0, arguments) }, Result(0))) == ScenarioRuntimeStatus.Completed,
                "Private cooking command failed: " + native + " " + vm.Error);
            return vm.ReturnValue;
        }
        private static void FoodHostEmit(List<ScenarioOperation> operations, List<uint> expected, ref int offset,
            int native, uint[] arguments, uint result)
        {
            var source = offset++; operations.Add(Call(native, source, arguments));
            operations.Add(Observe(offset++, source)); expected.Add(result);
        }
        private static ushort[] FoodHostRemaining(LovePlusLoverDateArchiveReader reader)
        {
            var words = new List<ushort>();
            while (reader.HasReadableWord) { ushort value = 0; reader.ReadWord(ref value); words.Add(value); }
            return words.ToArray();
        }
        private static void FoodHostNoWait(ScenarioRuntime vm) => FoodHostNeed(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == 0,
            "Cooking state/query command opened UI or an async task.");
        private static void FoodHostRetired(ScenarioRuntime vm, ScenarioOperation command, string message)
        {
            var rejected = false;
            try { rejected = vm.Start(Object(RootToken, new[] { command }, Result(0))) == ScenarioRuntimeStatus.Faulted &&
                vm.Error is InvalidOperationException; }
            catch (InvalidOperationException) { rejected = true; }
            FoodHostNeed(rejected, message);
        }
        private static void FoodHostNeed(bool value, string message)
        { foodHostChecks++; Need(value, message); }
    }
}
