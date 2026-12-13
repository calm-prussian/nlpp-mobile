using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeMenuChoiceSmokeTest
    {
        public static void RunFromCommandLine()
        {
            foreach (var count in new uint[] { 1, 2, 6, 7, 14, 32 })
            {
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, count, "native-menu",
                    ScenarioResumeValueBinding.ArgumentSlot0AndOperationResult,
                    choiceListKind: ScenarioChoiceListKind.NativeMenu);
                var state = new ScenarioGameState(); state.WriteGlobal(0, 0x12345678);
                var commands = new NativeCommandRegistry();
                commands.Register(959, _ => ScenarioCommandResult.Suspended(ticket));
                var vm = new ScenarioRuntime(state, commands);
                Require(vm.Start(Program()) == ScenarioRuntimeStatus.Suspended, "Native list did not suspend.");
                foreach (var invalid in new[] { 0u, count + 1 })
                {
                    var rejected = false;
                    try { vm.Resume(ticket, invalid); }
                    catch (ArgumentOutOfRangeException) { rejected = true; }
                    Require(rejected && vm.PendingTicket == ticket && vm.Status == ScenarioRuntimeStatus.Suspended,
                        "Invalid menu selection consumed the pending VM.");
                }
                Require(ticket.EncodeChoiceIndex((int)count - 1) == count, "Menu lost its one-based result.");
                Require(vm.Resume(ticket, count) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == count &&
                    vm.CaptureDebugSnapshot().arguments.Single(x => x.slot == 0).value == count &&
                    state.ReadGlobal(0) == 0x12345678, "Menu result did not bind argument[0] independently of global0.");
            }
            foreach (var count in new uint[] { 0, 1, 7, 32 })
            {
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, count);
                var rejected = false;
                try { ticket.EncodeChoiceIndex(0); }
                catch (ArgumentOutOfRangeException) { rejected = true; }
                Require(rejected, "Native menu support weakened the original SceneData group bounds.");
            }
            Debug.Log("LOVEPLUS_NATIVE_MENU_CHOICE_OK: dynamic1/2/6/7/14/32-row lists, one-based range/stale input, argument0/global0 isolation; SceneData remains2..6.");
        }

        private static ScenarioObjectIr Program()
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { new ScenarioOperation
                    { op = "call_native", function_id = 959, argument_count = 0, source_offsets = new[] { 0, 1 }, arguments = Array.Empty<ScenarioArgument>() } },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
