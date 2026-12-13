using System;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LoverTownMapPicker scriptDestinationPicker;
        private LovePlusLoverDateRainyMapSelection scriptDestinationTask;
        private LovePlusLoverDateRainyMapSelection questDestinationMap;

        private void ConfigureQuestDestinationMap(NativeCommandRegistry commands, ScenarioRuntime runtime,
            byte replay, Action validateOwner)
        {
            if (eventGalleryReplay || runtime.LoverDateStageContext != null ||
                !IsScheduledLoverScene && activePlayMode is not (DemoPlayMode.PostActionReaction or
                    DemoPlayMode.StoryOpening or DemoPlayMode.Skip)) return;
            LovePlusLoverDateRainyMapSelection.ConfigureQuest(commands, runtime, replay,
                ShowLoverDateDestinationMap, validateOwner);
        }

        private void ShowLoverDateDestinationMap(LovePlusLoverDateRainyMapSelection menu)
        {
            var runtime = scenarioDriver.Runtime;
            menu.BindRegisteredProcess(runtime);
            HideLoverDateMenu();
            if (CurrentTownMapPicker != null)
                throw new InvalidOperationException("Another task still owns the town map.");
            var ticket = menu.PendingTicket;
            if (ticket == null) throw new InvalidOperationException("Map input has already retired.");
            var clock = menu.MenuClock;
            var time = new DateTime(checked((int)clock.year), clock.month, clock.day, clock.hour, 0, 0);
            LoverTownMapPicker picker = null;
            bool Current() => ReferenceEquals(scriptDestinationPicker, picker) &&
                ReferenceEquals(scenarioDriver?.Runtime, runtime) && menu.OwnsProcess(runtime) &&
                ReferenceEquals(menu.PendingTicket, ticket);
            // These are the actual retained task's candidates, not a second
            // weather/history/opening query against the current Home state.
            picker = new LoverTownMapPicker(time, runtime.GameState,
                menu.Candidates.ToDictionary(row => row.Spot, _ => 0), Current,
                () => { }, spot =>
                {
                    if (Current()) TryCompleteLoverDateRainyMap(runtime, menu, ticket, spot);
                }, scriptMapMode: menu.Mode, scriptInitialArea: menu.Mode == 5 ? menu.Area : -1,
                scriptMapWeather: menu.MenuWeather)
            { HideCosts = true };
            scriptDestinationTask = menu;
            if (menu.IsQuestMap) questDestinationMap = menu;
            scriptDestinationPicker = picker;
            loverTownMap = new LovePlusLoverTownMap(runtime.GameState);
            loverTownMapText = LovePlusFriendMailTextCatalog.LoadFromResources();
            void Retire()
            {
                // A late callback may only close its own map. Confirmation
                //does not dispose the task: retained124 publishes it later.
                if (ReferenceEquals(scriptDestinationPicker, picker)) StopLoverDateDestinationMap();
                if (ReferenceEquals(questDestinationMap, menu)) questDestinationMap = null;
            }
            runtime.ExecutionCompleted += (_, steps) => Retire();
            runtime.ExecutionFaulted += error => Retire();
            // The script can keep its screen faded while waiting for124.
            //Build this task's fullscreen surface immediately above that fade.
            BuildLoverTownMapViewport(picker.InitialArea);
        }

        private void StopLoverDateDestinationMap()
        {
            if (scriptDestinationPicker == null) return;
            scriptDestinationPicker = null;
            scriptDestinationTask = null;
            if (ReferenceEquals(loverDateMenu, loverTownMapRoot)) loverDateMenu = null;
            HideLoverTownMap();
            loverTownMap = null;
        }

        private void RetireQuestDestinationMap()
        {
            var task = questDestinationMap;
            if (task == null) return;
            questDestinationMap = null;
            task.Dispose();
            if (ReferenceEquals(scriptDestinationTask, task)) StopLoverDateDestinationMap();
        }
    }
}
