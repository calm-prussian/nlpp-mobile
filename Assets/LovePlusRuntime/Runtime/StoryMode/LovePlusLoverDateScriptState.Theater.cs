using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateScriptState
    {
        public short TheaterCount => state.theater_count_3fc ??
            throw new NotSupportedException("The original DatePlay theater count is unknown.");

        public void CountTheater()
        {
            var value = TheaterCount;
            if (value < 2) state.theater_count_3fc = unchecked((short)(value + 1));
        }

        public void ConfigureTheaterCommands(NativeCommandRegistry commands)
        {
            commands.Register(167, context =>
            {
                CountTheater();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(168, context => ScenarioCommandResult.Completed(unchecked((uint)TheaterCount)), replace: true);
        }
    }
}
