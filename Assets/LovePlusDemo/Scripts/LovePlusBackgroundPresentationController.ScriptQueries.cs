using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusBackgroundPresentationController :
        IScenarioOriginalBackgroundIdentitySource,
        IScenarioBackgroundTimeBandSource
    {
        public int CurrentRawBackground => Current?.Resource == null ? -1 :
            unchecked((short)Current.Resource.background_id);
        public int CurrentBackgroundOverride => Current?.Resource == null ? -1 :
            LovePlusReviewedStateQueryCommands.RawBackgroundOverride(Current.RequestedSelector, Current.Resource.background_id);
        public int? CurrentBackgroundTimeBand => Current?.Resource != null && database != null &&
            database.TryReadOriginalTimeBand(Current.Resource.background_id, out var band) ? band : (int?)null;
    }
}
