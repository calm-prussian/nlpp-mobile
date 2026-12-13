using System;

namespace LovePlus.Scenario
{
    /// <summary>Retail494/3fe794 reads RTC once and returns whole seconds until
    /// the next January1. It has no Process, L+, replay or argument gate.</summary>
    public static class LovePlusNewYearCountdownCommands
    {
        public static uint SecondsUntilNextNewYear(DateTime now)
        {
            //Original dates are integer milliseconds; divide the positive
            //difference using integers, retaining the last sub-second zero.
            var next = new DateTime(checked(now.Year + 1), 1, 1, 0, 0, 0, now.Kind);
            var milliseconds = next.Ticks / TimeSpan.TicksPerMillisecond -
                now.Ticks / TimeSpan.TicksPerMillisecond;
            return checked((uint)(milliseconds / 1000));
        }

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(494, command =>
            {
                var clock = command.Runtime.RealTimeClock ??
                    throw new InvalidOperationException("The device RTC provider is unavailable.");
                return ScenarioCommandResult.Completed(SecondsUntilNextNewYear(clock()));
            }, replace: true);
        }
    }
}
