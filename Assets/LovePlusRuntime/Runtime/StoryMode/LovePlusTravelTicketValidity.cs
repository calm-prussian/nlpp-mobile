using System;

namespace LovePlus.Scenario
{
    /// <summary>402478/native1119 ->40ff58. Calendar, script clock and replay
    /// are supplied by the actual scene owner. No matching term leaves flags intact.</summary>
    public static partial class LovePlusTravelTicketValidity
    {
        //40b7c0/selector299 initializes its result to true. Invalid/unset
        //calendar dates retain that value; only an actual valid date is compared.
        public static bool Evaluate(ScenarioGameState state, DateTime clock, uint argument, short operand)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var expired = true;
            var year = 2000 + (int)state.ReadU8Flag(0x0400088a);
            var month = (int)state.ReadU8Flag(0x0400088b);
            var day = (int)state.ReadU8Flag(0x0400088c);
            if (month >= 1 && month <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month))
                expired = clock.Date >= new DateTime(year, month, day);
            return (expired != (argument == 0)) != (operand != 0);
        }

        public static bool Apply(ScenarioGameState state, DateTime clock)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            // 0x40ff58 queries Today::Rtm::IsDay (0x3ca8ec -> 0x602168) across
            // the 7 travel windows; out-of-range years (<1900 or >2189) match
            // no window and leave the ticket byte flags unchanged.
            if (clock.Year < 1900 || clock.Year > 2189) return false;
            var key = clock.Month * 100 + clock.Day;
            var rows = Ranges[clock.Year - 1900];
            for (var index = 0; index < rows.Length; index += 3)
            {
                if (key < rows[index] || key > rows[index + 1]) continue;
                var encoded = rows[index + 2];
                state.WriteU8Flag(0x0400088a, (uint)(encoded >> 16));
                state.WriteU8Flag(0x0400088b, (uint)((encoded >> 8) & 255));
                state.WriteU8Flag(0x0400088c, (uint)(encoded & 255));
                return true;
            }
            return false;
        }

        internal static ScenarioCommandResult ExecuteBound(NativeCommandContext context)
        {
            var argc = (uint)context.Arguments.Count;
            var process = LovePlusScriptProcessCommands.GetProcess(context.Runtime);
            if (process == null || process.Replay == 1 ||
                !LovePlusReviewedStateQueryCommands.TryGetInputs(context.Runtime, out var observed) || observed.Calendar == null)
                return ScenarioCommandResult.Completed(argc);
            return Publish(context, observed.Clock ?? (() => context.Runtime.ScriptInputClock),
                requireBankObservation: true);
        }

        private static ScenarioCommandResult Publish(NativeCommandContext context, Func<DateTime?> readClock,
            bool requireBankObservation = false)
        {
            var argc = (uint)context.Arguments.Count;
            var state = context.GameState;
            if (LovePlusSharedFlagCommands.TryGetBoundInputs(context.Runtime, out var flags))
            {
                flags.Validate?.Invoke();
                if (!flags.ProcessPresent || flags.U8OwnerPresent == false) return ScenarioCommandResult.Completed(argc);
                state = flags.U8OwnerPresent == true && flags.U8State != null ? flags.U8State :
                    throw new NotSupportedException("The travel ticket requires its observed Process byte bank.");
            }
            else if (requireBankObservation)
                throw new NotSupportedException("The travel ticket has no observed Process byte bank.");
            var clock = readClock();
            if (clock.HasValue) Apply(state, clock.Value);
            else if (requireBankObservation)
                throw new NotSupportedException("The travel ticket has no captured Process date.");
            return ScenarioCommandResult.Completed(argc);
        }

        public static void Configure(NativeCommandRegistry commands, Func<DateTime?> scriptClock,
            byte replay = 0, bool calendarPresent = true, bool byteBankPresent = true,
            Action<NativeCommandContext> validate = null)
        {
            if (commands == null || scriptClock == null) throw new ArgumentNullException();
            commands.Register(1119, context =>
            {
                validate?.Invoke(context);
                return replay == 1 || !calendarPresent || !byteBankPresent
                    ? ScenarioCommandResult.Completed((uint)context.Arguments.Count)
                    : Publish(context, scriptClock);
            }, replace: true);
        }
    }
}
