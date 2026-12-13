using System;

namespace LovePlus.Scenario
{
    /// <summary>Live task76 sets context6c=1. Arrival uses captured execution
    /// time, mutable main map, and the matching Lover record (never Friend).
    /// The independent Skip entry is not represented by this live context.</summary>
    public sealed class LovePlusLoverDateArrivalContext
    {
        private readonly LovePlusLoverDateScriptState date;
        private readonly LovePlusLoverDateEntryContext entry;
        private readonly LovePlusLoverModeState lover;
        private readonly LovePlusLoverCalendar calendar;

        public LovePlusLoverDateArrivalContext(LovePlusLoverDateScriptState date,
            LovePlusLoverDateEntryContext entry, LovePlusLoverModeState lover, LovePlusLoverCalendar calendar)
        {
            this.date = date ?? throw new ArgumentNullException(nameof(date));
            this.entry = entry ?? throw new ArgumentNullException(nameof(entry));
            this.lover = lover;
            this.calendar = calendar;
        }

        public uint Query(uint girl)
        {
            if (girl >= 3) return 1;
            var current = entry.ExecutedAt;
            var scheduled = entry.ScheduledAt;
            var late = current.Hour * 3600 + current.Minute * 60 + current.Second -
                scheduled.Hour * 3600 - scheduled.Minute * 60;
            if (late < -300) return 0;
            //726958 accepts mode2/3 and matching active girl only. A missing
            //relationship gives zero patience, not the minimum five minutes.
            var patience = 0;
            if (lover != null && lover.HasNativeRecord && (lover.NativeMode == 2 || lover.NativeMode == 3) &&
                girl == (uint)lover.GirlId && lover.CharacterType.HasValue && lover.CharacterType.Value >= 0 &&
                lover.CharacterType.Value < 4 && lover.Feeling.HasValue)
                patience = LovePlusLoverDateEnvironment.PatienceMinutes((int)girl, lover.CharacterType.Value,
                    LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value), date.MainMap,
                    current.Month, scheduled.Hour, calendar);
            return LovePlusLoverDateArrivalRules.RealTime(late, patience);
        }

        public void Configure(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            //No ScriptProcess-presence or replay gate. No arguments means girl0.
            commands.Register(140, c => ScenarioCommandResult.Completed(Query(c.Arguments.Count == 0
                ? 0u : c.RequireLastArgument())), replace: true);
        }
    }
}
