using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverGiftSelectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            CheckPublication(4);
            CheckPublication(null);
            CheckRetirement(false);
            CheckRetirement(true);
            CheckCommandBinding();
            Debug.Log("LOVEPLUS_GIFT_SELECTION_TASK_OK: explicit transaction/inventory, staged confirmation/cancel, " +
                "frozen choice after inventory changes, publication once, retirement and36 registration/arity cases.");
        }

        private static void CheckPublication(int? item)
        {
            var game = new ScenarioGameState();
            game.WriteGlobal(0, 0xabcdef01);
            game.WriteGlobal(1, 0xabcdef02);
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(4, 2012, 4, 15);
            using var owner = new LovePlusLoverGiftSelection(game, inventory);
            var beforeState = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var beforeInventory = JsonConvert.SerializeObject(inventory);
            Need(owner.Active && !owner.Ready && !owner.Poll(), "Unconfirmed gift child reported completion.");
            var rejected = false;
            try { owner.Submit(5); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected && owner.Active && !owner.Ready, "Gift child accepted an ineligible item.");
            Need(owner.Submit(item) && owner.Active && owner.Ready && !owner.Submit(item) &&
                JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeState &&
                JsonConvert.SerializeObject(inventory) == beforeInventory,
                "Gift confirmation published globals or changed inventory before its poll.");
            inventory.SetStatus(4, 0);
            Need(!LovePlusLoverGiftSession.GiftCandidates(inventory).Contains(4), "Inventory-change control retained item4.");
            var changedInventory = JsonConvert.SerializeObject(inventory);
            Need(owner.Poll() && !owner.Active && !owner.Ready &&
                game.ReadGlobal(0) == (item.HasValue ? (uint)item.Value : 513u) &&
                game.ReadGlobal(1) == (item.HasValue ? 0u : 1u) &&
                JsonConvert.SerializeObject(inventory) == changedInventory,
                "Gift poll revalidated a frozen result, changed inventory or lost cancel versus selection.");
            var published = JsonConvert.SerializeObject(game.CaptureSnapshot());
            Need(owner.Poll() && !owner.Submit(null) && JsonConvert.SerializeObject(game.CaptureSnapshot()) == published,
                "Gift child published twice or accepted its retired confirmation.");
        }

        private static void CheckRetirement(bool confirmed)
        {
            var game = new ScenarioGameState();
            var inventory = LovePlusLoverItemInventory.CreateNew();
            inventory.RecordPurchase(4, 2012, 4, 15);
            var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
            var owner = new LovePlusLoverGiftSelection(game, inventory);
            if (confirmed) Need(owner.Submit(4), "Fresh gift child could not confirm.");
            owner.Retire();
            Need(!owner.Active && !owner.Ready && !owner.Submit(4) && owner.Poll() &&
                JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Retiring a gift child published its result.");
            owner = new LovePlusLoverGiftSelection(game, inventory);
            if (confirmed) Need(owner.Submit(null), "Fresh gift child could not cancel.");
            owner.Dispose();
            Need(!owner.Active && !owner.Ready && !owner.Submit(null) && owner.Poll() &&
                JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Disposing a gift child published its result.");
        }

        private static void CheckCommandBinding()
        {
            foreach (var prefix in new[] { 0, 1, LovePlusNativeAsyncRegistration.Capacity })
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 11, 13, 17 } })
            foreach (var registered in new[] { false, true })
            foreach (var suspend in new[] { false, true })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 968, "gift registration fixture");
                var calls = 0;
                ScenarioCommandResult Show(bool afterRegistration)
                {
                    calls++;
                    Need(afterRegistration == registered, "Gift binding chose its compatibility callback at an empty/full bank.");
                    Need(runtime.RegisteredAsyncCommands.Count == (afterRegistration ? Math.Min(prefix + 1,
                        LovePlusNativeAsyncRegistration.Capacity) : prefix), "Gift callback ran on the wrong side of registration.");
                    if (afterRegistration)
                        Need(runtime.RegisteredAsyncCommands.Last() == (prefix == LovePlusNativeAsyncRegistration.Capacity ? 55u : 968u),
                            "Gift callback displaced the full bank's last command.");
                    return suspend ? ScenarioCommandResult.Suspended(ticket, 777) : ScenarioCommandResult.Completed(777);
                }
                commands.Register(968, context => LovePlusLoverGiftSession.WaitForSelection(context,
                    () => Show(false), registered ? () => Show(true) : (Func<ScenarioCommandResult>)null), replace: true);
                var operations = Enumerable.Range(0, prefix).Select(_ => LoverDateScriptSmokeTest.Call(55, 0))
                    .Append(LoverDateScriptSmokeTest.Call(968, arguments)).ToArray();
                var program = NativeAsyncRegistrationSmokeTest.Program(operations);
                var result = new ScenarioExpression
                { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                var status = runtime.Start(program);
                if (suspend)
                {
                    Need(status == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, ticket),
                        "Gift callback did not keep its actual suspended ticket.");
                    status = runtime.Resume(ticket, 999);
                }
                Need(status == ScenarioRuntimeStatus.Completed && calls == 1 && runtime.ReturnValue == arguments.Length,
                    "Gift input or callback result replaced the original native arity.");
            }
        }

        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
