using System;

namespace LovePlus.Scenario
{
    /// <summary>Transient Home Context+95. A fresh native Context starts at5;
    /// slot4 retains the byte, while an unavailable portable row stays unknown.</summary>
    public sealed class LovePlusLoverHomeActionGrade
    {
        public byte? Value { get; private set; } = 5;

        public void Invalidate() => Value = null;
        public void RestoreObservation(byte? value) => Value = value;

        public byte? Observe(DateTime clock, LovePlusLoverDayState day)
        {
            Value = ReadAtClock(clock, day, Value);
            return Value;
        }

        public static byte? ReadAtClock(DateTime clock, LovePlusLoverDayState day, byte? retained)
        {
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            if (slot == 4) return retained;
            //ObservedAt is the previous RTM observation, not ClockOwner+64.
            //The restored day has separately validated all four actual grades.
            return day?.HasClockOwner == true && day.Date.Date == clock.Date && day.Plan != null
                ? (byte?)day.Grade(slot) : null;
        }

        public static void ConfigureQuery(NativeCommandRegistry commands, byte? processGrade)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(324, c => LovePlusFriendSpotVisitCommands.HasBinding(c.Runtime)
                ? LovePlusFriendSpotVisitCommands.CheckLevel(c) : ScenarioCommandResult.Completed(
                LovePlusFriendSpotHistory.ReadAndClearLevelChange(c.GameState,
                    LovePlusMapBackgroundRules.MainMap(unchecked((uint)c.Runtime.ScriptBackground)), processGrade)), replace: true);
        }
    }
}
