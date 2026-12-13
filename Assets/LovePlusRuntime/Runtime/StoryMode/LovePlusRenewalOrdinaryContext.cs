using System;

namespace LovePlus.Scenario
{
    /// <summary>Observed scene and controller inputs; no synthetic owner defaults.</summary>
    public sealed class LovePlusRenewalOrdinaryContext
    {
        public int PersonEyeLevel { get; }
        public bool SpecialSpot { get; }
        public bool ListedBackground { get; }
        public int TimeBand { get; }
        public int AbilityLevelTotal { get; }
        public int GirlFeeling { get; }
        public uint ConditionFlags { get; }
        private LovePlusRenewalOrdinaryContext(LovePlusRenewalOrdinaryContext captured, LovePlusRenewalOrdinaryContext live)
        {
            PersonEyeLevel = captured.PersonEyeLevel; SpecialSpot = captured.SpecialSpot; ListedBackground = captured.ListedBackground;
            TimeBand = live.TimeBand; AbilityLevelTotal = live.AbilityLevelTotal; GirlFeeling = live.GirlFeeling;
            ConditionFlags = live.ConditionFlags;
        }
        internal LovePlusRenewalOrdinaryContext WithCapturedEnvironment(LovePlusRenewalOrdinaryContext captured) =>
            new LovePlusRenewalOrdinaryContext(captured, this);

        public LovePlusRenewalOrdinaryContext(int personEyeLevel, bool specialSpot, bool listedBackground,
            DateTime clock, int abilityLevelTotal, int girlFeeling, uint conditionFlags)
        {
            if (personEyeLevel < 0 || personEyeLevel > 4) throw new ArgumentOutOfRangeException(nameof(personEyeLevel));
            if (abilityLevelTotal < 0 || abilityLevelTotal > 24) throw new ArgumentOutOfRangeException(nameof(abilityLevelTotal));
            PersonEyeLevel = personEyeLevel; SpecialSpot = specialSpot; ListedBackground = listedBackground;
            TimeBand = LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour);
            AbilityLevelTotal = abilityLevelTotal; GirlFeeling = girlFeeling; ConditionFlags = conditionFlags;
        }
    }
}
