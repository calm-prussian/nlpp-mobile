using System;

namespace LovePlus.Scenario
{
    /// <summary>402478's native1149/1150 use this ScriptProcess's +88 owner,
    /// with only replay1 excluded. No Calendar UI or asynchronous child exists.</summary>
    public static class LovePlusTravelAppointmentCommands
    {
        public static void Configure(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverAppointmentState appointments, byte replay, Action<NativeCommandContext> validate)
        {
            if (commands == null || runtime == null || validate == null)
                throw new ArgumentNullException();
            runtime.ScriptAppointments = appointments;
            var state = runtime.GameState;
            void RequireOwner(NativeCommandContext context)
            {
                if (!ReferenceEquals(context.Runtime, runtime) || !ReferenceEquals(context.GameState, state))
                    throw new InvalidOperationException("Travel appointment command belongs to another script VM.");
                validate(context);
            }
            commands.Register(1149, context =>
            {
                RequireOwner(context);
                return ScenarioCommandResult.Completed(replay != 1 && appointments != null &&
                    appointments.IsMainDateOnTravelDays() ? 1u : 0u);
            }, replace: true);
            commands.Register(1150, context =>
            {
                RequireOwner(context);
                if (replay != 1) appointments?.CancelMainDates();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
