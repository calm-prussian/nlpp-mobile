using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusPersistentSession
    {
        public void PublishLoverTravelBoundary(LovePlusLoverTravelSession travel, LovePlusSaveDocument baseline)
        {
            if (travel == null || baseline == null || travel.IsReplay || travel.HasActiveScript || travel.IsDisposed || travel.ReturnNoticePending ||
                scheduledEventCheckpoint != null || Progression.ActiveEventId != "lover-travel" ||
                ReferenceEquals(travel.State, ScenarioState) || ReferenceEquals(travel.Progression, Progression))
                throw new InvalidOperationException("Only an idle isolated travel save boundary may publish.");
            var record = travel.Archive.Record(travel.Progression.LoverMode.GirlId, travel.ArchiveIndex);
            if (record.status != (travel.ReturnCompleted ? 2 : 1) ||
                travel.State.ReadU8Flag(0x0400083b) != (travel.ReturnCompleted ? 0u : (uint)travel.Kind))
                throw new InvalidOperationException("Travel archive and persistent task disagree.");
            PublishIsolatedLoverResult("lover-travel", travel.Progression, travel.State, baseline, travel.Story);
        }
    }
}
