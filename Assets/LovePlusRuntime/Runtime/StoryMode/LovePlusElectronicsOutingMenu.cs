using System;

namespace LovePlus.Scenario
{
    public static class LovePlusElectronicsOutingMenu
    {
        public const int OptionCount = 7;
        public const ushort TextGroup = 0x6400;
        private const string TicketLabel = "gooutSelectDenki";

        public static bool IsChoice(ScenarioAsyncTicket ticket) =>
            ticket?.Kind == ScenarioTicketKind.Choice && ticket.Label == TicketLabel;

        public static void ConfigureLive(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Action<ScenarioAsyncTicket> showMenu)
        {
            if (!commands.TryGetHandler(1, out var wait))
                throw new InvalidOperationException("The electronics outing requires its original all-wait handler.");
            var waitStatus = commands.GetImplementationStatus(1);
            var armed = false;
            commands.Register(929, context =>
            {
                RequireActive(context);
                armed = true; // 3f0190 sets Process+2ff without suspending opcode87.
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(1, context =>
            {
                if (!armed) return wait(context);
                RequireActive(context);
                if (showMenu == null)
                    throw new NotSupportedException("The electronics outing requires a selection presentation.");
                armed = false;
                // 3ea3ac converts the VM wait to Process state5. Completion
                // writes argument[0] through 3e9af0, independently of arity.
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, OptionCount, TicketLabel,
                    ScenarioResumeValueBinding.ArgumentSlot0, choiceListKind: ScenarioChoiceListKind.NativeMenu);
                showMenu(ticket);
                return ScenarioCommandResult.Suspended(ticket, (uint)context.Arguments.Count);
            }, waitStatus, replace: true);

            void RequireActive(NativeCommandContext context)
            {
                if (!ReferenceEquals(runtime, context.Runtime) || runtime.Status != ScenarioRuntimeStatus.Running)
                    throw new InvalidOperationException("Electronics selection belongs to another script execution.");
            }
        }
    }
}
