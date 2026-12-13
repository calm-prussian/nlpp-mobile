using System;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool deferredInteractionRequired;
        private static LovePlusRenewalUiInputDriver deferredInteraction;
        private static int deferredPlainTouches;
        private static object DeferredInteractionReport => new { required = deferredInteractionRequired,
            plainTouches = deferredPlainTouches,
            input = deferredInteraction == null ? null : new { deferredInteraction.Accepted, deferredInteraction.TouchStages,
                deferredInteraction.RomanticStages, deferredInteraction.KissStages, deferredInteraction.SuccessfulKissStages,
                deferredInteraction.GoodCountTotal, deferredInteraction.BadCountTotal, deferredInteraction.KissAttemptsTotal } };

        private static void ResetDeferredInteraction()
        {
            deferredInteractionRequired = Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_UI_EXPECT_INTERACTION") == "1";
            deferredInteraction = null;
            deferredPlainTouches = 0;
        }

        private static void DriveDeferredInteraction()
        {
            if (!deferredInteractionRequired || deferredPhase != 8) return;
            if (deferredInteraction == null) deferredInteraction = new LovePlusRenewalUiInputDriver(host, Capture);
            //Use actual rendered collision regions, voice/input gates and
            //pointer transitions. The same driver is used by live seasonal QA.
            deferredInteraction.Tick();
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Touch &&
                !ReferenceEquals(runtime.PendingTicket, Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction")?.Host.ResultTicket) &&
                ScenarioTouchUiDriver.TryPressBody(Get<UnityScenarioTouchSink>("touchPresentation")))
                deferredPlainTouches++;
        }

        private static void VerifyDeferredInteraction()
        {
            if (!deferredInteractionRequired) return;
            Require(deferredInteraction != null && (deferredInteraction.Accepted > 0 || deferredPlainTouches > 0) &&
                deferredInteraction.SuccessfulKissStages == deferredInteraction.KissStages,
                "Deferred interaction did not accept real pointer input or finish its actual kiss stages successfully.");
        }
    }
}
