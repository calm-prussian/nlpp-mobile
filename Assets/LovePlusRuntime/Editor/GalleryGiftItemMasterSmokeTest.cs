using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Private Gallery Master construction and replay2 gift bodies.
    /// Uses original catalogs/text and explicit command fixtures, no scene UI.</summary>
    public static class GalleryGiftItemMasterSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(Run());
        public static string Run()
        {
            checks = 0;
            VerifyReceivedOwnerSplit();
            var catalog = LovePlusEventGalleryCatalog.FromJson(File.ReadAllText(
                "unity-assets/content/LovePlusDemo/Runtime/EventGallery/catalog.json"));
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes(
                "unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            var scores = JObject.Parse(File.ReadAllText("tools/data/lover_gift_effects_native.json"));
            Need((string)scores["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Gallery score proof has a different original code hash.");
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var category in new[] { "memory", "minidrama" })
                VerifyGallery(catalog.AllEntries.First(entry => entry.Girl == girl && entry.category == category &&
                    entry.Index == (category == "memory" ? 76 : 1)), text, scores);
            return "LOVEPLUS_GALLERY_GIFT_ITEM_MASTER_PASS contexts=6 checks=" + checks +
                " separate-private-Master/Lover-inventory-absent/new-category0-6/102-modifiers/893-890-913-replay2/shared-RNG/345-cross-girl/972/1004/no-Conversation/retired/source-isolation; controlledBodies=1 naturalRoutes=0 UI=0 device=0";
        }

        private static void VerifyReceivedOwnerSplit()
        {
            var state = new ScenarioGameState(); var received = new LovePlusLoverReceivedGiftState(state);
            received.InitializeNewItemMaster();
            Need(received.IsAvailable && !received.TryReadFirstBirthdayGift(out _) &&
                !received.TryReadAlternateFirstMeeting(out _), "Master-only construction invented a Conversation record.");
            for (var item = 0; item < 60; item++)
                Need(received.ReadReceipt(item) == 0 && received.ReadStatus(item) == 0 && !received.IsFirstReceiptMarked(item),
                    "A newly constructed category3 contains receipt/status/NEW history.");
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            try { received.InitializeNewItemMaster(); throw new Exception("Existing Master was silently reset."); }
            catch (InvalidOperationException) { }
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Rejected duplicate Master construction changed state.");
            var full = new LovePlusLoverReceivedGiftState(new ScenarioGameState()); full.InitializeNewSave();
            Need(full.FirstBirthdayGift == 255 && !full.AlternateFirstMeeting && full.ReadReceipt(0) == 0,
                "Full new-save construction lost its independent Conversation defaults.");
        }

        private static void VerifyGallery(LovePlusEventGalleryEntry entry, LovePlusFriendMailTextCatalog text, JObject scores)
        {
            var stream = new ScenarioRandomStream(0x12345678);
            var live = new ScenarioGameState(); live.BindRandomStream(stream); live.WriteNativeValue(0xdead0123, 123);
            var liveInventory = LovePlusLoverItemInventory.CreateNew(); liveInventory.owned[12] = true;
            var liveBefore = WithoutRandom(live); var inventoryBefore = JsonConvert.SerializeObject(liveInventory);
            var control = new ScenarioGameState(); control.BindRandomStream(new ScenarioRandomStream(0x12345678));
            using (var gallery = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 11, 15, 18, 23, 41), null, text, stream))
            using (var other = new LovePlusEventGalleryPlaybackContext(entry, new DateTime(2026, 11, 15, 18, 23, 41), null, text))
            {
                Need(gallery.ItemInventory != null && gallery.Lover.Inventory == null &&
                    !ReferenceEquals(gallery.ItemInventory, other.ItemInventory),
                    "Gallery attached its Process Master to Lover/Fashion or shared it across plays.");
                var stock = new LovePlusLoverSharedStock(gallery.State, gallery.ItemInventory);
                for (var category = 0; category < 3; category++)
                    Need(stock.IsKnown && stock.CountOwned(category) == 0, "New Gallery shared stock is missing or nonempty.");
                var received = new LovePlusLoverReceivedGiftState(gallery.State);
                Need(received.IsAvailable && !received.TryReadFirstBirthdayGift(out _) &&
                    !received.TryReadAlternateFirstMeeting(out _), "Gallery invented an absent Conversation owner.");
                for (var item = 0; item < 60; item++)
                    Need(!gallery.ItemInventory.ReadDateAccessoryOwnership(item) && received.ReadReceipt(item) == 0 &&
                        received.ReadStatus(item) == 0 && !received.IsFirstReceiptMarked(item) && !gallery.ItemInventory.IsReceivedNew(item),
                        "Gallery category3 is not a known-empty private Master child.");
                for (var item = 0; item < 513; item++)
                    Need(!gallery.ItemInventory.owned[item] && gallery.ItemInventory.status[item] == 0 &&
                        gallery.ItemInventory.TryReadSecondaryOwned(item, out var given) && !given &&
                        gallery.ItemInventory.TryReadGivenDate(item, out var date) && date == null &&
                        gallery.ItemInventory.TryReadPurchaseRecord(item, out var year, out var month, out var day) &&
                        year == 0 && month == 0 && day == 0 && !gallery.ItemInventory.IsGiftNew(item),
                        "Gallery category6 construction has unknown or nonempty records.");
                for (var index = 0; index < LovePlusOriginalAbilityEffectResolver.ModifierCount; index++)
                    Need(gallery.State.TryReadNativeValue(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(index), out var count) && count == 0,
                        "Gallery Master+40 did not construct every modifier at known zero.");
                for (var index = 0; index < 17; index++)
                    Need(new LovePlusLoverCouponInventory(gallery.State).TryReadCouponEffect(index, out var count) && count == 0,
                        "Gallery Master+44 did not construct the coupon counters.");
                Need(gallery.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1) == 0 &&
                    gallery.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 2) == uint.MaxValue,
                    "Gallery pledge ownership/last differs from48e9c4/48c090.");
                var otherBefore = Capture(other);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(gallery.State, commands) { RejectGenericPortableCommands = true };
                gallery.BindRuntime(vm, commands);
                LovePlusRelationshipParameterCommands.TryGetBoundInputs(vm, out var parameters);
                LovePlusGiftInventoryCommands.Configure(commands, vm, new LovePlusGiftInventoryCommands.Inputs
                {
                    Replay = gallery.Process.Replay, Inventory = gallery.ItemInventory,
                    Clock = () => vm.ScriptInputClock, Relationship = parameters,
                    ContextMode = gallery.IsFriendMode ? 1 : 0, ContextClockMode = 0,
                    ConfessionDate = () => gallery.ProfileDate, BirthdayRecordPresent = false,
                    Validate = () => gallery.Validate(vm)
                });
                var queryBefore = Capture(gallery);
                for (uint girl = 0; girl < 3; girl++)
                {
                    var personality = gallery.CharacterType(girl);
                    var raw = (int)scores["scores"][(int)((girl * 4 + personality) * 513)];
                    Need(Query(vm, 345, 0, girl) == (raw >= 7 ? 0u : raw >= 3 ? 1u : 2u),
                        "Gallery345 did not select the actual current-Lover/other-Friend record.");
                    Need(Query(vm, 972, personality, girl, 0) == (raw >= 7 ? 2u : raw >= 3 ? 1u : 0u),
                        "Gallery972 did not use its private metadata child.");
                }
                Need(Query(vm, 1004, 36) == 2 && Query(vm, 399) == 0 && Query(vm, 893, 0) == 8 && Capture(gallery) == queryBefore,
                    "Gallery pure queries changed private state/RNG or borrowed a nonexistent calendar mode.");
                var first = Query(vm, 890);
                Need(first == 19 - control.NextRandom(20) &&
                    live.CaptureRandomState().SequenceEqual(control.CaptureRandomState()),
                    "Gallery890 did not use its known-empty private pledge bank and shared process RNG.");
                Need(Query(vm, 913, first, 5) == 2 &&
                    gallery.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 1) == 1u << (int)first &&
                    gallery.State.ReadNativeValue(LovePlusLoverPledgeState.KnownKey + 2) == first,
                    "Replay2 native913 did not acquire only the private category5 item.");
                var candidates = Enumerable.Range(0, 20).Reverse().Where(item => item != first).ToArray();
                Need(Query(vm, 890) == candidates[control.NextRandom(19)] &&
                    live.CaptureRandomState().SequenceEqual(control.CaptureRandomState()),
                    "Gallery pledge selection ignored private receipt/last or changed RNG consumption.");
                Need(Query(vm, 913, 464, 6) == 2 && gallery.ItemInventory.owned[464] &&
                    gallery.ItemInventory.status[464] == 0 && gallery.ItemInventory.IsGiftNew(464),
                    "Gallery replay2 category6 acquisition had no actual private inventory.");
                Need(Query(vm, 913, 0, 3) == 2 && gallery.ItemInventory.ReadDateAccessoryOwnership(0) &&
                    received.ReadReceipt(0) != 0 && received.IsFirstReceiptMarked(0) && !received.TryReadFirstBirthdayGift(out _),
                    "Gallery category3 acquisition lost private receipt/NEW or invented Conversation.");
                foreach (var category in new uint[] { 0, 1, 2 })
                    Need(Query(vm, 913, 0, category) == 2 && stock.IsOwned((int)category, 0),
                        "Gallery acquisition reached an uninitialized shared stock child.");
                Need(Query(vm, 913, 48, 4) == 2 && new LovePlusLoverCouponInventory(gallery.State).IsOwned(48),
                    "Gallery coupon child is not the same private Master.");
                Need(Capture(other) == otherBefore && WithoutRandom(live) == liveBefore &&
                    JsonConvert.SerializeObject(liveInventory) == inventoryBefore && gallery.Lover.Inventory == null,
                    "Gallery gifts leaked into another play, live stock/state or Fashion inventory.");
                Need(vm.RegisteredAsyncCommands.Count == 0 && vm.PendingTicket == null, "Pure gift bodies opened UI/wait tasks.");
                gallery.Retire();
                Need(vm.Start(Program(Call(972, 10, 0, (uint)entry.Girl, 464))) == ScenarioRuntimeStatus.Faulted &&
                    vm.Error is InvalidOperationException, "A retired private Gallery Master accepted another command.");
            }
        }

        private static uint Query(ScenarioRuntime vm, int id, params uint[] args)
        {
            Need(vm.Start(Program(Call(id, 10, args))) == ScenarioRuntimeStatus.Completed,
                "Gallery gift command failed: " + id + " " + vm.Error);
            return vm.ReturnValue;
        }
        private static string Capture(LovePlusEventGalleryPlaybackContext gallery) =>
            JsonConvert.SerializeObject(new { state = gallery.State.CaptureSnapshot(), inventory = gallery.ItemInventory,
                lover = gallery.Lover.CaptureSnapshot() });
        private static string WithoutRandom(ScenarioGameState state)
        {
            var snapshot = state.CaptureSnapshot(); snapshot.random_state = 0; snapshot.random_state_words = Array.Empty<uint>();
            return JsonConvert.SerializeObject(snapshot);
        }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
