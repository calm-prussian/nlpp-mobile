using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void RenderSkipOutingMap(int slot, int page = 0)
        {
            if (skipScheduleDraft == null) ShowSkipSchedule();
            var owner = skipSession;
            var calendar = new LovePlusLoverCalendar(owner.Story.Profile, owner.Progression.ProfileConfessionDate, owner.Progression.LoverMode.GirlId);
            var places = LovePlusSkipOutingMap.Candidates(owner.State, owner.EntryClock, slot, calendar);
            var state = ScenarioGameState.FromSnapshot(owner.State.CaptureSnapshot());
            loverOutingPicker = new LoverTownMapPicker(owner.ActionClock, state, places.ToDictionary(x => x.Spot, _ => 0),
                () => ReferenceEquals(owner, skipSession) && skipScheduleDraft != null,
                ReturnFromLoverOutingMap, spot =>
                {
                    LovePlusSkipOutingMap.Select(skipScheduleDraft, owner.State, owner.EntryClock, slot, spot, calendar);
                    ReturnFromLoverOutingMap();
                }) { HideCosts = true };
            loverTownMap = new LovePlusLoverTownMap(state);
            loverTownMapText = LovePlusFriendMailTextCatalog.LoadFromResources();
            var previous = LovePlusSkipOutingMap.Spot(skipScheduleDraft.Action(slot));
            ShowLoverTownMapViewport(previous >= 0 ? previous / 100 : -1);
        }
    }
}
