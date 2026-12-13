using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class ShopGiftTicketCommandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyCapacityQueries();
            VerifyShopPublication();
            VerifyPresentSlots();
            VerifyAllowanceAndExpiry();
            LoverEventReplaySmokeTest.VerifyShopAndGiftArchive();
            Debug.Log("LOVEPLUS_SHOP_GIFT_TICKET_COMMANDS_OK");
        }

        private static void VerifyCapacityQueries()
        {
            var now = new DateTime(2026, 4, 1);
            var state = new ScenarioGameState();
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            Check(Execute(vm, Call(891)) == 0 && Execute(vm, Call(892)) == 0 &&
                Execute(vm, Call(909, 40)) == 0 && Execute(vm, Call(910)) == uint.MaxValue,
                "Absent Process/default output differs.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var observed = new LovePlusGiftInventoryCommands.Inputs { Inventory = inventory };
            LovePlusGiftInventoryCommands.Bind(vm, observed);
            var stock = new LovePlusLoverSharedStock(state, inventory);
            stock.Acquire(1, 0, now);
            Check(Execute(vm, Call(891, 505, 0x12340006)) == 35 &&
                Execute(vm, Call(891, 0xff)) == 10, "891 category priority, low byte or capacity differs.");
            for (var id = 0; id < 29; id++) inventory.RecordPurchase(id, now.Year, now.Month, now.Day);
            Check(Execute(vm, Call(892, 2)) == 0, "892 rejected 29 gifts.");
            inventory.RecordPurchase(29, now.Year, now.Month, now.Day);
            Check(Execute(vm, Call(892, 2)) == 1, "892 admitted a 30th existing gift.");
            observed.CategoryPresent = _ => false;
            Check(Execute(vm, Call(891, 6)) == 0 && Execute(vm, Call(892, 2)) == 0,
                "Missing category returned a false capacity.");
            LovePlusProcessKvsCommands.Bind(vm, new LovePlusProcessKvsCommands.Inputs { KvsOwnerPresent = false });
            Check(Execute(vm, Call(909)) == 0 && Execute(vm, Call(910)) == 0, "Absent KVS must return zero with a live Process.");
        }

        private static void VerifyShopPublication()
        {
            const uint categoryKey = 0x27ff18cc, itemKey = 0x05fea77b;
            foreach (var free in new[] { 0, 1, 2 })
            {
                var state = new ScenarioGameState();
                var inventory = LovePlusLoverItemInventory.CreateNew();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverShopSession.Register(commands);
                var vm = new ScenarioRuntime(state, commands)
                {
                    RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState()
                };
                var kvs = vm.ProcessKvs;
                for (uint key = 1; key <= LovePlusProcessKvs.Capacity - free; key++) kvs.Register(key);
                var shop = new LovePlusLoverShopSession(inventory, new DateTime(2026, 4, 1, 12, 0, 0),
                    0, _ => 3, 20, 1, _ => true, _ => { });
                LovePlusLoverShopSession.Attach(vm, shop);
                var program = NativeAsyncRegistrationSmokeTest.Program(Call(908, 9), Call(909), Call(910));
                Check(vm.Start(program) == ScenarioRuntimeStatus.Suspended, "908 failed to open.");
                Check(kvs.ContainsKey(categoryKey) == (free >= 1) && kvs.ContainsKey(itemKey) == (free == 2),
                    "908 did not register the category first under KVS capacity pressure.");
                var ticket = vm.PendingTicket;
                var item = (uint)shop.Offers[0].ItemId;
                Check(shop.Purchase(0), "Original shop did not accept the fixture purchase.");
                Check(kvs.Read(categoryKey) == (free >= 1 ? 6u : 0) && kvs.Read(itemKey) == (free == 2 ? item : 0),
                    "908 published an unregistered result key.");
                Check(vm.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed && !kvs.ContainsKey(categoryKey) &&
                    !kvs.ContainsKey(itemKey) && kvs.Count == LovePlusProcessKvs.Capacity - free,
                    "909/910 removed unrelated keys or did not consume their result.");
            }

            var registry = LovePlusNativeCommands.CreateDefault(null);
            var playback = new ScenarioRuntime(new ScenarioGameState(), registry)
                { LoverScriptProcess = new LovePlusLoverScriptProcessState(2) };
            playback.ProcessKvs.Register(itemKey);
            playback.ProcessKvs.Publish(itemKey, 0x12345678);
            Check(Execute(playback, Call(910, 1, 2)) == 2 && Execute(playback, Call(909)) == 0 &&
                playback.ProcessKvs.Read(itemKey) == 0x12345678, "Replay consumed shop state or changed arity.");
        }

        private static void VerifyPresentSlots()
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var state = new ScenarioGameState();
                var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
                    { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                Check(Execute(vm, Call(1063, 0x123401d0)) == 1 &&
                    Execute(vm, Call(1064)) == (replay == 1 ? 1u : 464u), "Present slot truncation/replay differs.");
                Check(Execute(vm, Call(1063, 0x8000)) == 1 &&
                    Execute(vm, Call(1064)) == (replay == 1 ? 1u : 513u), "Present slot has the wrong sentinel.");
                var inventory = LovePlusLoverItemInventory.CreateNew();
                LovePlusGiftInventoryCommands.Bind(vm, new LovePlusGiftInventoryCommands.Inputs
                    { Inventory = inventory, CategoryPresent = category => category != 6 });
                Check(Execute(vm, Call(968, 77)) == 1 && inventory.CountOwned() == 0,
                    "Gift selection without actual category6 wrote inventory or returned the wrong value.");
            }
            var implicitVm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            LovePlusReviewedStateQueryCommands.Bind(implicitVm, new LovePlusReviewedStateQueryCommands.Inputs());
            Check(Execute(implicitVm, Call(1063, 45)) == 1 && Execute(implicitVm, Call(1064)) == 45,
                "Admitted implicit Process lost the present slot.");
        }

        private static void VerifyAllowanceAndExpiry()
        {
            var state = new ScenarioGameState();
            var bank = new ScenarioGameState();
            new LovePlusPlayerEventCounterState(bank).InitializeNewSharedFlags();
            bank.WriteU8Flag(0x04000837, 11);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var wallet = progression.LoverMode.Wallet;
            wallet.work_count_2c = 80;
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
                { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var flags = new LovePlusSharedFlagCommands.Inputs { U8OwnerPresent = true, U8State = bank };
            LovePlusSharedFlagCommands.Bind(vm, flags);
            LovePlusRelationshipParameterCommands.Bind(vm, new LovePlusRelationshipParameterCommands.Inputs
                { Lover = progression.LoverMode });
            Check(Execute(vm, Call(1019)) == 180 && wallet.balance == 230 && wallet.work_count_2c == 0 &&
                wallet.work_previous_2d == 80 && bank.ReadU8Flag(0x04000837) == 0, "Allowance used the wrong wallet or Word bank.");
            flags.U8OwnerPresent = false;
            Check(Execute(vm, Call(1019, 7)) == 50 && wallet.balance == 280, "Absent Word bank suppressed the base allowance.");
            Check(Execute(vm, Call(1022, 8, 1, 1)) == 3, "Insufficient popup arguments lost arity.");

            var clock = new DateTime(2026, 4, 1);
            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14),
                new DateTime(2026, 1, 1), 0);
            LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs
                { Clock = () => clock, Calendar = calendar });
            Check(Execute(vm, Call(1119, 7, 8)) == 2 && bank.ReadU8Flag(0x0400088c) == 0,
                "Absent byte bank unexpectedly published expiry.");
            flags.U8OwnerPresent = true;
            Check(Execute(vm, Call(1119, 7, 8)) == 2 && bank.ReadU8Flag(0x0400088a) == 26 &&
                bank.ReadU8Flag(0x0400088b) == 4 && bank.ReadU8Flag(0x0400088c) == 20 &&
                state.ReadU8Flag(0x0400088c) == 0, "Expiry did not use captured calendar and actual bank.");
        }

        private static void Check(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }

    public static partial class LoverEventReplaySmokeTest
    {
        internal static void VerifyShopAndGiftArchive()
        {
            var archive = LovePlusLoverDateArchive.CreateNew();
            var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive);
            writer.Start(RootToken, 0, 0);
            writer.RecordQuery(891, 17);
            writer.RecordQuery(892, 1);
            writer.RecordQuery(909, 6);
            writer.RecordQuery(910, 464);
            writer.RecordQuery(1064, 468);
            archive.AppendWord(0x99ab);
            using var fixture = Fixture.Create(0, archive, root, 0);
            var commands = Commands();
            var values = new List<uint>();
            commands.Register(65001, c =>
            {
                values.Add(c.RequireLastArgument());
                return ScenarioCommandResult.Completed();
            });
            var vm = new ScenarioRuntime(fixture.Session.State, commands) { RejectGenericPortableCommands = true };
            fixture.Session.Bind(commands, vm, (_, _) => { }, _ => { });
            var kvs = fixture.Session.Process.Kvs;
            kvs.Register(0x27ff18cc);
            kvs.Register(0x05fea77b);
            kvs.Publish(0x27ff18cc, 2);
            kvs.Publish(0x05fea77b, 55);
            var body = new[]
            {
                Call(891, 0, 20), Observe(1, 0), Call(892, 2, 20), Observe(3, 2),
                Call(909, 4), Observe(5, 4), Call(910, 6), Observe(7, 6),
                Call(1064, 8), Observe(9, 8)
            };
            Need(vm.Start(Object(RootToken, body, Result(8))) == ScenarioRuntimeStatus.Completed &&
                values.SequenceEqual(new uint[] { 17, 1, 6, 464, 468 }),
                "Shop/gift ordinary replay did not consume the actual query archive: " + vm.Error);
            ushort remaining = 0;
            fixture.Reader.ReadWord(ref remaining);
            Need(remaining == 0x99ab && kvs.Read(0x27ff18cc) == 2 && kvs.Read(0x05fea77b) == 55,
                "Archived query consumed a current shop key or the archive marker.");
            fixture.Session.Complete(vm);
            Debug.Log("LOVEPLUS_SHOP_GIFT_ORDINARY_REPLAY_OK");
        }
    }
}
