using System;

namespace LovePlus.Scenario
{
    /// <summary>Original662/663 read signed bytes from ScriptProcess+55/+54.
    /// This is the script's captured execution clock, not the wall clock.</summary>
    public static class LovePlusScriptCalendarCommands
    {
        public static uint ReadByte(byte? value) => value.HasValue ? unchecked((uint)(sbyte)value.Value) : 1u;

        public static void Configure(NativeCommandRegistry commands, Func<DateTime?> scriptClock)
        {
            ConfigureDay(commands, scriptClock);
            commands.Register(663, _ => ScenarioCommandResult.Completed(ReadByte((byte?)scriptClock()?.Month)), replace: true);
        }

        internal static void ConfigureDay(NativeCommandRegistry commands, Func<DateTime?> scriptClock)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            if (scriptClock == null) throw new ArgumentNullException(nameof(scriptClock));
            commands.Register(662, _ =>
            {
                var clock = scriptClock();
                return ScenarioCommandResult.Completed(ReadByte(clock.HasValue ? (byte?)clock.Value.Day : null));
            }, replace: true);
        }
    }
}
