using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateLocationVisitHost
    {
        /// <summary>3b1a94 stage11 prerequisite. Invoke once for each host
        /// stage entry, after STAT resolution but before zero-token rejection
        /// and ScriptProcess clock setup/Start. Statistics may be absent.</summary>
        public static bool BeforeStageScript(uint stage, short selectedSubmap,
            short originalAppointmentMap, LovePlusLoverDateStageRules.Clock executedAt,
            LovePlusLoverStatisticsState statistics, LovePlusLoverDateLocationVisits dateVisits,
            Action beachArrival = null)
        {
            if (stage != 11) return false;
            //The live caller must provide Date context and Fashion owners before
            //the first mutation. Standalone/replay hosts cannot guess them.
            if (selectedSubmap == 305 && beachArrival == null)
                throw new NotSupportedException("Original beach arrival requires its Date/Fashion owner transition.");
            statistics?.RecordDateLocation(originalAppointmentMap, executedAt);
            dateVisits?.Append(selectedSubmap);
            if (selectedSubmap == 305) beachArrival();
            return true;
        }

        public static bool BeforeStageScript(uint stage, short selectedSubmap,
            LovePlusLoverDateEntryContext entry, LovePlusLoverStatisticsState statistics,
            LovePlusLoverDateLocationVisits dateVisits, Action beachArrival = null)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return BeforeStageScript(stage, selectedSubmap, checked((short)entry.MainMap),
                LovePlusLoverDateStageRules.Clock.FromDateTime(entry.ExecutedAt), statistics, dateVisits, beachArrival);
        }
    }
}
