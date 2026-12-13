using System;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverScheduledTravelInvitation scheduledTravelInvitation;
        private GameObject scheduledTravelCalendarPanel;

        private void ConfigureScheduledTravelInvitation(NativeCommandRegistry commands,
            LovePlusLoverScheduledSkinshipSession interaction, LovePlusLoverCalendar calendar)
        {
            // Deferred/replay Calendar ownership remains separate. Their
            // missing adapters must not become a telephone or live transaction.
            if (IsDeferredScene) return;
            DisposeScheduledTravelInvitation();
            var session = new LovePlusLoverScheduledTravelInvitation(activeScenarioState,
                ScheduledLoverProgression.LoverMode, interaction.Clock, calendar, interaction.Process);
            scheduledTravelInvitation = session;
            var text = scheduledItemText;
            session.Configure(commands, scenarioDriver.Runtime, ticket => ShowScheduledTravelCalendar(session, ticket),
                date => text.SetAppointmentDate(date));
            interaction.GuardSceneCommands(commands, 119, 122, 1149, 1150);
        }

        private void ShowScheduledTravelCalendar(LovePlusLoverScheduledTravelInvitation session,
            ScenarioAsyncTicket ticket)
        {
            if (loverTelephoneTransaction != null || loverInvitationTransaction != null ||
                loverIncomingTelephoneTransaction != null || loverCancellationTransaction != null)
                throw new NotSupportedException("Scheduled Calendar with a concurrent C3 telephone owner is not restored.");
            CloseScheduledTravelCalendar();
            var runtime = scenarioDriver.Runtime;
            var panel = CreateSolidPanel("Scheduled Travel Calendar", canvas.transform, Paper);
            LovePlusUiOverlayLayer.Apply(panel, canvas);
            scheduledTravelCalendarPanel = panel;
            var safePage = CreateRectObject("Scheduled Travel Calendar Safe Area", panel.transform);
            Stretch((RectTransform)safePage.transform);
            safePage.AddComponent<LovePlusSafeArea>();
            bool OwnsPage() => panel != null && panel.activeInHierarchy &&
                ReferenceEquals(panel, scheduledTravelCalendarPanel) && ReferenceEquals(session, scheduledTravelInvitation) &&
                session.Owns(scenarioDriver?.Runtime) && ReferenceEquals(session.PendingTicket, ticket);
            void Choose(DateTime date)
            {
                if (!OwnsPage() || runtime.Status != ScenarioRuntimeStatus.Suspended) return;
                try { session.SelectDate(date); CloseScheduledTravelCalendar(); }
                catch (Exception error) { OnScenarioFaulted(error); }
            }
            var progression = ScheduledLoverProgression;
            var lover = progression.LoverMode;
            var anniversary = progression.ProfileConfessionDate ?? lover.RelationshipStartedDate;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile, anniversary, lover.GirlId);
            var presentation = new LovePlusLoverCalendarPresentation(calendar, anniversary, lover.GirlId,
                session.Appointments);
            CreateAppointmentCalendar(safePage, session.Clock, session.Clock.Date, presentation,
                date => date >= session.Clock.Date && session.BandsFor(date) != 0, OwnsPage, Choose, showConfirm: true);
            //17e820 kind3 hides cancel without an active C3 phone (>3).
            //Ordinary061 unconditionally commits after this wait; parent
            //shutdown must abort the checkpoint, never complete this Calendar.
        }

        private void CloseScheduledTravelCalendar()
        {
            if (scheduledTravelCalendarPanel != null)
            { scheduledTravelCalendarPanel.SetActive(false); Destroy(scheduledTravelCalendarPanel); }
            scheduledTravelCalendarPanel = null;
        }
        private void DisposeScheduledTravelInvitation()
        {
            CloseScheduledTravelCalendar();
            scheduledTravelInvitation?.Dispose(); scheduledTravelInvitation = null;
        }
    }
}
