using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusNaturalDateUiSmokeTest
    {
        private static string appointmentHelpPolicy, appointmentHelpSource;
        private static bool appointmentHelpEveryTime;
        private static LovePlusGuideState initialAppointmentGuide;
        private static readonly HashSet<ScenarioAsyncTicket> appointmentHelpVisited = new HashSet<ScenarioAsyncTicket>();
        private static readonly List<int> appointmentHelpSelectors = new List<int>();
        private static readonly List<int> appointmentHelpPages = new List<int>();
        private static object AppointmentHelpReport => appointmentHelpPolicy == null ? null :
            new { policy = appointmentHelpPolicy, source = appointmentHelpSource, selectors = appointmentHelpSelectors, pages = appointmentHelpPages };

        public static void RunAppointmentHelpFromCommandLine()
        {
            RunTelephoneIsolatedFromCommandLine();
        }

        private static void ResetAppointmentHelpProof()
        {
            appointmentHelpPolicy = Environment.GetEnvironmentVariable("LOVEPLUS_APPOINTMENT_HELP_POLICY");
            appointmentHelpSource = Environment.GetEnvironmentVariable("LOVEPLUS_APPOINTMENT_HELP_SOURCE");
            appointmentHelpEveryTime = appointmentHelpPolicy == "every";
            appointmentHelpVisited.Clear(); appointmentHelpSelectors.Clear(); appointmentHelpPages.Clear();
            initialAppointmentGuide = null;
            if (appointmentHelpPolicy == null) return;
            Require(appointmentHelpPolicy is "every" or "first" && telephoneOnly && continuationSave == null,
                "Appointment Help proof requires an isolated phone fixture and the every/first setting.");
        }

        private static void PrepareAppointmentHelpFixture(LovePlusSaveDocument document)
        {
            if (appointmentHelpPolicy == null) return;
            Get<LovePlusGameSettingsState>("gameSettings").ShowHelpEveryTime = appointmentHelpEveryTime;
            if (!string.IsNullOrEmpty(appointmentHelpSource))
            {
                // Carry only the completed run's Guide into a fresh legal phone fixture.
                document.guide = LovePlusSaveCodec.Deserialize(File.ReadAllText(appointmentHelpSource)).guide;
                var previous = LovePlusGuideState.Restore(document.guide);
                Require(previous?.HasSeenHelp(42) == true && previous.HasSeenHelp(43), "Read-back Guide lacks the two real selector help bits.");
            }
            initialAppointmentGuide = LovePlusGuideState.Restore(document.guide);
        }

        private static bool DriveAppointmentHelp(LovePlusPersistentSession slot, GameObject panel,
            LovePlusLoverInvitationTransaction transaction, ScenarioRuntime runtime, ScenarioAsyncTicket ticket,
            ScenarioAsyncTicket selector)
        {
            if (selector.Payload is not (122 or 126) || panel == null) return false;
            var date = selector.Payload == 122;
            var index = date ? 42 : 43;
            var dialog = panel.GetComponentsInChildren<LovePlusInformationDialog>().SingleOrDefault(value =>
                value.name == "Appointment Help " + index);
            var eligible = !date || (!transaction.IsSkip && transaction.Appointments.DraftKind != 3);
            if (appointmentHelpPolicy != null && appointmentHelpVisited.Add(selector))
            {
                appointmentHelpSelectors.Add(index);
                var prior = initialAppointmentGuide?.HasSeenHelp(index) == true;
                Require((dialog != null) == (eligible && (appointmentHelpEveryTime || !prior)), "Appointment Help did not follow the selected setting.");
                var guide = transaction.IsSkip ? Get<LovePlusPersistentSession>("skipReturnSession")?.Guide : slot.Guide;
                Require((guide?.HasSeenHelp(index) == true) == (prior || (eligible && !appointmentHelpEveryTime)),
                    "Guide bit changed in every-time mode or failed to change in first-time mode.");
                if (dialog == null) return false;
                appointmentHelpPages.Add(index);
                Require(dialog.ConfirmButton.Label.text == "O K" && !dialog.CancelButton.gameObject.activeInHierarchy,
                    "Appointment Help must have one confirmation button.");
                var back = panel.GetComponentsInChildren<Button>().Single(button => button.name == "Back Button");
                Require(!ClickVisibleChoice(back) && ReferenceEquals(runtime.PendingTicket, ticket), "The appointment selector accepted input through Help.");
                var debug = Get<GameObject>("scenarioDebugToggleRoot");
                var wasShown = debug != null && debug.activeSelf;
                if (wasShown) debug.SetActive(false);
                try { LovePlusScenarioCapture.Capture(demo, output, date ? "appointment-date-help" : "appointment-time-help", 720, 1280); }
                finally { if (wasShown) debug.SetActive(true); }
            }
            if (dialog == null) return false;
            var draft = transaction.Appointments.Draft.Date;
            if (ClickVisibleChoice(dialog.ConfirmButton))
                Require(transaction.Appointments.Draft.Date == draft && ReferenceEquals(runtime.PendingTicket, ticket) &&
                    ReferenceEquals(Get<ScenarioAsyncTicket>("loverInvitationSelectorTicket"), selector),
                    "Help acknowledgement published the draft or resumed the appointment selector.");
            return true;
        }

        private static void VerifyAppointmentHelpReadback(LovePlusPersistentSession slot)
        {
            if (appointmentHelpPolicy == null) return;
            Require(appointmentHelpSelectors.SequenceEqual(new[] { 42, 43 }), "Both original selectors must be exercised in order.");
            foreach (var index in appointmentHelpSelectors)
            {
                var expected = initialAppointmentGuide?.HasSeenHelp(index) == true || !appointmentHelpEveryTime;
                Require((slot.Guide?.HasSeenHelp(index) == true) == expected, "The appointment Help bits changed during save/reload.");
            }
        }
    }
}
