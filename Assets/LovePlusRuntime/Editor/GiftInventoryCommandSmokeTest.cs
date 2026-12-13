using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Shared retail adapter and real stock transaction boundaries.
    /// These controlled inputs do not establish natural event eligibility.</summary>
    public static class GiftInventoryCommandSmokeTest
    {
        private static int checks;
        private static readonly DateTime Clock = new(2026, 11, 15, 12, 34, 56);
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_GIFT_INVENTORY_COMMAND_PASS checks=" + RunChecks() +
            " actual-defaults/arity/replay-byte/category-tail/352-vs913/special46/894-owner/unknown-records/transaction-save/no-UI; natural=0 device=0");

        public static int RunChecks()
        {
            checks = 0;
            VerifyShortArityAndId();
            VerifyAcquisitionAndStatus();
            VerifySouvenir();
            VerifyFixedEventDoesNotReadRandomInputs();
            VerifyEarlyOwnerOrder();
            VerifyOutputOnlyBinding();
            VerifyCommitCancelAndSave();
            return checks;
        }
        private sealed class Fixture
        {
            public ScenarioGameState State = new();
            public LovePlusProgressionState Progression = new();
            public NativeCommandRegistry Commands = LovePlusNativeCommands.CreateDefault(null);
            public ScenarioRuntime Vm;
            public LovePlusGiftInventoryCommands.Inputs Input;
            public Fixture(byte replay = 0)
            {
                State.ReseedRandom(0x10203040);
                LovePlusLoverSharedStock.InitializeNewPlayer(State);
                LovePlusLoverCouponInventory.InitializeNewPlayer(State);
                LovePlusLoverPledgeState.InitializeNewPlayer(State);
                new LovePlusLoverReceivedGiftState(State).InitializeNewSave();
                new LovePlusLoverSpecialItemState(State).InitializeNewSave();
                new LovePlusLoverGiftHistory(State).InitializeNewSave();
                Progression.LoverMode.CompleteConfession(0, Progression.Relationship(0), Progression.Calendar.OriginalDate);
                Vm = new ScenarioRuntime(State, Commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                Vm.BindScriptInputs(Clock, LovePlusPlayerProfile.CreateDefault());
                Input = LovePlusGiftInventoryCommands.ForProcess(Vm, Progression, replay, 0, 1);
                LovePlusGiftInventoryCommands.Configure(Commands, Vm, Input);
            }
            public uint Run(int id, params uint[] args)
            {
                if (Vm.Start(Program(Call(id, 10, args))) != ScenarioRuntimeStatus.Completed)
                    throw new InvalidOperationException("Gift native failed: " + id, Vm.Error);
                return Vm.ReturnValue;
            }
        }
        private static void VerifyShortArityAndId()
        {
            var f = new Fixture();
            f.Input.Validate = () => throw new InvalidOperationException("Short arity touched an owner.");
            foreach (var id in new[] { 322, 345, 348, 351, 352, 893, 894, 913, 972, 1004, 1009 })
                Need(f.Run(id) == (id == 345 ? 2u : 0u), "Short arity result differs: " + id);
            Need(f.Run(322, 3, 65) == 2, "322 accepted two parameters or lost arity.");
            foreach (var value in new uint[] { 0, 1, 512, 513, 65535, 0x10000, uint.MaxValue })
                Need(f.Run(350, 999, value) == (value <= 512 ? 1u : 0u), "350 queried holdings or truncated full ID.");
            Need(f.Run(350) == 0, "350 zero-parameter result changed.");
            f.Input.Validate = null;
            f.Input.ProcessPresent = false;
            foreach (var id in new[] { 320, 345, 348, 349, 351, 352, 399, 890, 893, 894, 913, 972, 997, 1000, 1004, 1009 })
            {
                var args = new uint[] { 0, 0, 0 };
                var expected = id == 320 ? 65535u : id == 345 ? 2u : id == 1000 ? 464u :
                    new[] { 348, 349, 351, 352, 894, 913 }.Contains(id) ? 3u : 0u;
                Need(f.Run(id, args) == expected, "Missing Process invented a game owner: " + id);
            }
        }
        private static void VerifyAcquisitionAndStatus()
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var f = new Fixture(replay); var received = new LovePlusLoverReceivedGiftState(f.State);
                var rng = f.State.CaptureRandomState();
                Need(f.Run(913, 4, 0x103) == 2, "913 failed low-byte category or arity.");
                Need(f.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership(4) == (replay != 1),
                    "913 category3 used the wrong replay gate.");
                Need(received.ReadEffectCounter(4) == (replay != 1 ? 30 : 0), "913 category3 omitted its actual use effect.");
                Need(f.Run(894, 17, 0x10004, 3) == 3, "894 changed arity/signed item.");
                Need(received.ReadStatus(4) == (replay == 0 ? 17 : 0), "894 failed nonzero replay write protection.");
                Need(received.FirstBirthdayGift == (replay == 0 ? 4 : 255), "894 changed birthday first-record rules.");
                Need(f.Run(913, 0x10004, 3) == 2 && !f.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership(0),
                    "913 truncated item before its full-word range check.");
                Need(f.State.CaptureRandomState().SequenceEqual(rng), "Receipt/status unexpectedly drew shared RNG.");
                Need(f.Vm.PendingTicket == null && f.Vm.RegisteredAsyncCommands.Count == 0, "Receipt/status started UI wait.");
            }
            foreach (var directReceipt in new[] { false, true })
            {
                var f = new Fixture();
                for (var item = 0; item < 9; item++) f.Run(913, (uint)item, 3);
                Need(f.Run(directReceipt ? 352 : 913, 9, directReceipt ? 0u : 3u) == 2, "Tenth receipt arity changed.");
                var special = new LovePlusLoverSpecialItemState(f.State);
                Need(special.TryOwns(46, out var owned) && owned == directReceipt, "Plain913 incorrectly ran352's collection reward or352 omitted it.");
            }
            var noConversation = new Fixture();
            noConversation.Input.BirthdayRecordPresent = false;
            Need(noConversation.Run(894, 17, 5, 3) == 3 &&
                new LovePlusLoverReceivedGiftState(noConversation.State).ReadStatus(5) == 17 &&
                new LovePlusLoverReceivedGiftState(noConversation.State).FirstBirthdayGift == 255,
                "Absent Process+94 prevented the status write or invented a birthday record.");
            Need(noConversation.Run(894, 9, 5, 0x103) == 3 &&
                new LovePlusLoverReceivedGiftState(noConversation.State).ReadStatus(5) == 17,
                "894 masked its full-word category switch.");
        }
        private static void VerifySouvenir()
        {
            var current = new Fixture();
            LovePlusSharedMapState.InitializeNewPlayer(current.State);
            while (LovePlusFriendSpotCounts.Read(current.State, 0, 11) < 20) LovePlusFriendSpotCounts.Increment(current.State, 0, 11);
            LovePlusReviewedStateQueryCommands.ObserveBackground(current.Vm, 10005, 5);
            Need(current.Run(320) == 49, "320 zero parameters did not prefer25e logical override to25c resource ID.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(current.Vm, 5, -1);
            Need(current.Run(320) == 49, "320 zero parameters did not fall back to25c when25e is-1.");
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var f = new Fixture(replay); var coupon = new LovePlusLoverCouponInventory(f.State);
                Need(f.Run(322, 0x10041) == 1 && coupon.IsOwned(65) == (replay == 0), "322 arity/signed16/replay differs.");
                Need(f.Run(322, 48) == 1 && coupon.TryReadCouponEffect(0, out var count) &&
                    count == (replay == 0 ? 5 : 0), "322 did not reuse the actual coupon effect owner.");
                Need(f.Run(322, 0x10000, 65) == 2, "322 accepted a non-single parameter invocation.");
            }
        }
        private static void VerifyFixedEventDoesNotReadRandomInputs()
        {
            var f = new Fixture(); f.Input.Inventory = null; f.Vm.UniqueRandomSeed = () => throw new Exception("Fixed event read a birthday.");
            f.Vm.UniqueRandom.Initialize(1, new ScenarioUniqueRandom.Seed(Clock, 1, 1));
            Need(f.Run(1009, 0, 2) == 38 && f.Vm.UniqueRandom.HasOwner, "Fixed1009 read unknown inventory or retired the old random owner.");
            Need(f.Run(1009, 3, 1) == 34 && f.Vm.UniqueRandom.HasOwner, "Fixed1009 kind3 changed.");
            Need(f.Run(1009, 4, 3) == 0 && f.Vm.UniqueRandom.HasOwner, "Invalid girl consumed the random owner.");
        }
        private static void VerifyCommitCancelAndSave()
        {
            var live = new Fixture(); var before = JsonConvert.SerializeObject(live.Progression.LoverMode.Inventory);
            var session = new LovePlusLoverItemSession(live.Progression.LoverMode.Inventory);
            LovePlusLoverItemSession.Attach(live.Vm, session); live.Input.Inventory = session.Inventory;
            Need(live.Run(352, 7, 0) == 2 && session.Inventory.ReadDateAccessoryOwnership(7), "Receipt lost its actual ItemSession inventory.");
            Need(JsonConvert.SerializeObject(live.Progression.LoverMode.Inventory) == before, "Receipt published before full VM END commit.");
            session.Commit(live.Vm);
            Need(live.Progression.LoverMode.Inventory.ReadDateAccessoryOwnership(7), "Complete item transaction failed to publish receipt.");
            var saved = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(live.Progression.LoverMode.Inventory));
            Need(saved.ReadDateAccessoryOwnership(7) && saved.IsReceivedNew(7), "Received ownership/NEW did not survive save round trip.");
            var canceled = new Fixture(); var untouched = JsonConvert.SerializeObject(canceled.Progression.LoverMode.Inventory);
            var abandoned = new LovePlusLoverItemSession(canceled.Progression.LoverMode.Inventory);
            LovePlusLoverItemSession.Attach(canceled.Vm, abandoned); canceled.Input.Inventory = abandoned.Inventory;
            Need(canceled.Run(352, 8, 0) == 2 && JsonConvert.SerializeObject(canceled.Progression.LoverMode.Inventory) == untouched,
                "Discarded item transaction wrote the live inventory.");
        }
        private static void VerifyEarlyOwnerOrder()
        {
            var f = new Fixture();
            f.Input.CategoryPresent = _ => null;
            Need(f.Run(913, 0x10000, 5) == 2, "913 read an unknown category before full-word item validation.");
            f.Input.Inventory = null;
            Need(f.Run(894, 4, uint.MaxValue, 6) == 3, "894 read category/stock before490058's invalid-item return.");
            f.Input.ItemMasterPresent = null;
            Need(f.Run(1009, 4, uint.MaxValue) == 0, "1009 read Master before rejecting an invalid girl.");
            f = new Fixture(); f.Input.GlobalMapPresent = null;
            Need(f.Run(320, ushort.MaxValue) == ushort.MaxValue, "320 read an unknown Map for an unmatched background.");
            var other = new ScenarioGameState(); other.WriteU8Flag(0x040001f3, 1);
            f.State.WriteU8Flag(0x040001f3, 2);
            var flags = new LovePlusSharedFlagCommands.Inputs { U8OwnerPresent = true, U8State = other };
            LovePlusSharedFlagCommands.Bind(f.Vm, flags);
            Need(f.Run(1009, 2, 1) == 43, "1009 kind2 read a different U8 root.");
            flags.U8OwnerPresent = false;
            Need(f.Run(1009, 2, 1) == 42, "1009 invented a counter for absent Process+7c.");
            flags.U8OwnerPresent = null;
            Need(f.Run(1009, 0, 1) == 37 && f.Run(1009, 3, 1) == 34, "Fixed1009 kind read unused U8 inputs.");
            Need(f.Vm.Start(Program(Call(1009, 10, 2, 1))) == ScenarioRuntimeStatus.Faulted && f.Vm.Error is NotSupportedException,
                "Unknown1009 counter owner silently became zero.");
        }
        private static void VerifyOutputOnlyBinding()
        {
            var f = new Fixture(2);
            f.Commands.TryGetHandler(351, out var giftBefore);
            f.Commands.TryGetHandler(345, out var reactionBefore);
            var sprite = new LovePlusItemSpriteProcess(); var requested = 0;
            sprite.ResourceRequested += (_, __) => requested++;
            sprite.Initialize(1, 0); sprite.SetBaseResourcesReady(true); sprite.SetGeometryReady(true); sprite.Tick(0);
            LovePlusItemSpriteCommands.BindOutput(f.Vm, sprite, (category, item) =>
                new LovePlusItemSpriteProcess.Request(category, item, (uint)(1000 + item), "component item", null));
            f.Commands.TryGetHandler(351, out var giftAfter);
            f.Commands.TryGetHandler(345, out var reactionAfter);
            Need(ReferenceEquals(giftBefore, giftAfter) && ReferenceEquals(reactionBefore, reactionAfter),
                "Binding the playback C0 view replaced final scene/archive guards.");
            var before = JsonConvert.SerializeObject(f.State.CaptureSnapshot());
            Need(f.Run(351, 4, 0) == 2 && requested == 1 && sprite.Giving && !f.Progression.LoverMode.Inventory.owned[4],
                "Default playback gift dispatcher did not use output-only binding before its replay gate.");
            Need(f.Run(995, 4, 6) == 2 && sprite.Giving, "Default995 ignored a real output-only metadata/view binding.");
            Need(JsonConvert.SerializeObject(f.State.CaptureSnapshot()) == before, "Playback output-only binding changed gameplay state.");
            sprite.Dispose();
        }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
