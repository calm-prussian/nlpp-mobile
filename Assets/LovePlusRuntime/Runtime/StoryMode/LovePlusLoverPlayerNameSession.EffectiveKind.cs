using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverPlayerNameSession
    {
        //729050 reads only byte38 and, when zero, raw word20. Native105
        //does not need pronunciation, other daily timers, or enum validation.
        //The caller supplies the actual Player/NameCodeRecord owner scope.
        public static bool TryReadEffectiveKind(ScenarioGameState state, out uint kind)
        {
            kind = 0;
            if (state == null || !state.TryReadNativeValue(DailyValuesKey + 4, out var forced))
                return false;
            if (forced > byte.MaxValue)
                throw new FormatException("Invalid original name override byte.");
            if (forced != 0) return true;
            return state.TryReadNativeValue(KindKey, out kind);
        }

        public static bool TryReadEffectiveKind(LovePlusPlayerCallingNameArchive record, out uint kind)
        {
            kind = 0;
            if (record == null) return false;
            if (record.daily != null && record.daily.Length != 5 ||
                record.partial_daily != null && record.partial_daily.Length != 5)
                throw new FormatException("Invalid original recorded name override bytes.");
            var forced = record.daily != null ? (byte?)record.daily[4] : record.partial_daily?[4];
            if (!forced.HasValue) return false;
            if (forced != 0) return true;
            if (!record.kind.HasValue) return false;
            kind = record.kind.Value; return true;
        }
    }
}
