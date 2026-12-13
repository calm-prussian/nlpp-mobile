using System;

namespace LovePlus.Scenario
{
    /// <summary>56d5e0's six voice conditions from the actual scene and visible
    /// 0x3c Fashion descriptor, including1fd548's clothing classification.</summary>
    public static class LovePlusRenewalVoiceConditions
    {
        private static readonly int[] TypeOne = { 79, 80, 162, 163, 244, 245, 392, 393, 398, 408, 409, 423, 424, 429, 466, 467, 468, 469, 530, 531, 532, 533, 596, 597, 598, 599 };
        private static readonly int[] TypeTwo = { 84, 85, 108, 109, 169, 170, 189, 190, 249, 250, 274, 275, 397, 413, 428, 957, 958, 959, 960, 961, 974, 975, 976, 977, 978, 991, 992, 993, 994, 995 };
        public static bool IsSwimsuitBody(short body) => Array.BinarySearch(TypeOne,(int)body)>=0;

        public static uint Capture(int background, DateTime clock, LovePlusCoordinateAppearance visibleAppearance)
        {
            //1fd548/7250e0/7252b0 classify the known clothing slots only.
            //Manual36 may preserve the base-model hair with native sentinel-1;
            //the unrelated full-coordinate IsValid gate rejects that real state.
            if (visibleAppearance?.Cloth == null || visibleAppearance.Cloth.Length != 4)
                throw new InvalidOperationException("Renewal voice conditions require the currently visible original clothing slots.");
            var warmth = Warmth(background, clock.Month, clock.Hour);
            var bits = warmth == 1 ? 1u : warmth == 2 ? 2u : 0u;
            if (NightCondition(background, clock.Month, clock.Hour)) bits |= 4;
            var cloth = unchecked((short)visibleAppearance.Cloth[0]);
            //Model's descriptor begins at12c:138=Cloth[0],144=Cloth[3].
            if (unchecked((short)visibleAppearance.Cloth[3]) < 1 && cloth >= 0)
            {
                if (Array.BinarySearch(TypeTwo, (int)cloth) >= 0) bits |= 16;
                else if (Array.BinarySearch(TypeOne, (int)cloth) >= 0) bits |= 8;
            }
            return bits; //sixth condition remains0 in native56d5e0.
        }
        public static int Warmth(int background, int month, int hour)
        {
            if (month < 1 || month > 12 || hour < 0 || hour > 23) throw new ArgumentOutOfRangeException();
            if (LovePlusLoverDateStageRules.IsExcluded(background)) return 0;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(hour);
            var column = band == 1 ? 0 : band >= 2 && band < 6 ? band - 2 : 3;
            return LovePlusLoverDateStageClockTables.Warmth[LovePlusLoverDateStageRules.WarmthGroup(background) * 48 + (month - 1) * 4 + column];
        }
        public static bool NightCondition(int background, int month, int hour)
        {
            if (month < 1 || month > 12 || hour < 0 || hour > 23) throw new ArgumentOutOfRangeException();
            if (background == 20 || background == 21 || background == 22 || background == 55 ||
                background == 78 || background == 80 || background == 92 || background == 93) return true;
            var season = month < 3 || month == 12 ? 3 : month < 6 ? 0 : month < 9 ? 1 : 2;
            var dawn = LovePlusLoverDateStageClockTables.SeasonalHourThresholds[season * 3];
            var night = LovePlusLoverDateStageClockTables.SeasonalHourThresholds[season * 3 + 2];
            return (hour < dawn || hour >= night) && !LovePlusLoverDateStageRules.IsExcluded(background);
        }
    }
}
