using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static readonly List<ulong> homeEventTokens = new List<ulong>();
        private static readonly HashSet<ScenarioRuntime> homeEventDialogues = new HashSet<ScenarioRuntime>();
        private static LovePlusRenewalUiInputDriver homeEventInput;
        private static int homeEventAdvances, homeEventChoices;
        private static double nextHomeEventInput;
        private static object HomeEventReport => new { homeEventTokens, homeEventAdvances, homeEventChoices };

        private static void ResetHomeEvents()
        {
            homeEventTokens.Clear(); homeEventDialogues.Clear(); homeEventInput = null;
            homeEventAdvances = homeEventChoices = 0; nextHomeEventInput = 0;
        }

        //Newly restored ordinary Home events run before/after a date as in the
        //game. Advance their actual dialogue and input, never set their results.
        private static bool DriveHomeEvent()
        {
            var scheduler = Get<LovePlusStoryModeSession>("storyModeSession");
            if (scheduler?.IsExecutingLoverHomeInterrupt != true) return false;
            var token = scheduler.CurrentExecutingEvent.Token;
            if (!homeEventTokens.Contains(token)) homeEventTokens.Add(token);
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Home event before/after date failed: " + runtime?.Error);
            if (runtime == null) return true;
            if (homeEventInput == null) homeEventInput = new LovePlusRenewalUiInputDriver(demo, Capture);
            homeEventInput.Tick();
            if (EditorApplication.timeSinceStartup < nextHomeEventInput) return true;
            nextHomeEventInput = EditorApplication.timeSinceStartup + .12;
            var ticket = runtime.PendingTicket;
            if (ticket?.Kind == ScenarioTicketKind.Dialogue)
            {
                if (homeEventDialogues.Add(runtime)) Capture("date-home-event-" + token.ToString("x16"));
                homeEventAdvances++; Call("OnScenarioAdvance");
            }
            else if (ticket?.Kind == ScenarioTicketKind.Choice)
            {
                var choice = Buttons().FirstOrDefault(value => value.name == "Scenario Choice 1");
                if (choice != null && ClickVisibleChoice(choice)) homeEventChoices++;
            }
            else if (ticket?.Kind == ScenarioTicketKind.Touch &&
                !ReferenceEquals(ticket, Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket))
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation"));
            return true;
        }
    }
}
