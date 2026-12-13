using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private RoomMenuBar loverHomePrimaryBar, loverHomeMailBar, loverHomeTelephoneBar;
        private Button loverHomeLplusButton;
        private int loverHomePrimaryChoice;
        private int loverHomePrimaryVisual = int.MinValue;
        private bool loverHomeNativeActionsAvailable = true;

        private static int LoverHomeAppointmentPatience(LovePlusLoverModeState lover, LovePlusLoverCalendar calendar,
            LovePlusLoverAppointmentRecord record, bool calling)
        {
            if (!lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("Appointment character/feeling owner is unavailable.");
            var character = lover.CharacterType.Value;
            var feeling = LovePlusLoverTelephoneRules.FeelingCategory(character, lover.Feeling.Value);
            var time = record.Date.Value;
            return calling ? LovePlusLoverCallingDateRules.PatienceMinutes(lover.GirlId, character, feeling,
                record.Spot, time.Month, time.Hour) : LovePlusLoverDateEnvironment.PatienceMinutes(lover.GirlId,
                character, feeling, record.Spot, time.Month, time.Hour, calendar);
        }

        private bool SettleLoverHomeExpiredAppointment(DateTime now)
        {
            var lover = persistentSession.Progression.LoverMode;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                persistentSession.Progression.ProfileConfessionDate, lover.GirlId);
            return LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(persistentSession.Progression,
                persistentSession.ScenarioState, storyModeSession.LoverCurrentDay, now,
                (record, calling) => LoverHomeAppointmentPatience(lover, calendar, record, calling));
        }

        private void RefreshLoverHomeNativeAvailability(DateTime now)
        {
            var lover = persistentSession.Progression.LoverMode;
            var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                persistentSession.Progression.ProfileConfessionDate, lover.GirlId);
            var departing = LovePlusLoverHomeSecondaryRules.AppointmentDeparting(lover.Appointments, now,
                (record, calling) => LoverHomeAppointmentPatience(lover, calendar, record, calling));
            var sleeping = new LovePlusLoverClockRecoveryState(persistentSession.ScenarioState).PlayerHasSlept;
            var mask = LovePlusLoverHomeAvailabilityRules.Mask(LovePlusLoverTelephoneRules.TimeBandForHour(now.Hour),
                sleeping,
                loverHomeSecondaryChoice == 6, loverHomeSecondaryChoice == 7, departing,
                LovePlusLoverHomeSecondaryRules.StudyStarted(lover.Appointments, now));
            loverHomePrimaryChoice = LovePlusLoverHomeAvailabilityRules.Primary(mask,
                LovePlusLoverHomeAvailabilityRules.StudyToday(lover.Appointments, now));
            //28ec90: mail/tel get disabled acts; L+ is removed by6e7d18.
            loverHomeMailBar.Interactable = loverHomeNativeActionsAvailable && (mask & 2) != 0;
            loverHomeTelephoneBar.Interactable = loverHomeNativeActionsAvailable && (mask & 4) != 0;
            RefreshLoverIncomingTelephonePresentation();
            loverHomeLplusButton.gameObject.SetActive((mask & 8) != 0);
            loverHomeLplusButton.interactable = loverHomeNativeActionsAvailable && (mask & 8) != 0;
            var primaryEnabled = loverHomeNativeActionsAvailable && loverHomePrimaryChoice >= 0;
            if (loverHomePrimaryVisual == loverHomePrimaryChoice && loverHomePrimaryBar.Interactable == primaryEnabled) return;
            loverHomePrimaryVisual = loverHomePrimaryChoice;
            loverHomePrimaryBar.Interactable = true;
            loverHomePrimaryBar.Animator.ResetVisual();
            var icon = loverHomePrimaryChoice == 4 ? "common_icon_date" : loverHomePrimaryChoice == 0x13 ? "common_icon_trip" :
                loverHomePrimaryChoice == 5 ? "common_icon_sleep" : "main_icon_scdule_RGBA4_NEW";
            var label = loverHomePrimaryChoice == 4 ? "去约会" : loverHomePrimaryChoice == 0x13 ? "去旅行" :
                loverHomePrimaryChoice == 5 ? "睡觉" : "日程";
            SetSharedRoomMenuContent(loverHomePrimaryBar, icon, label);
            loverHomePrimaryBar.Interactable = primaryEnabled;
        }

        private static void SetSharedRoomMenuContent(RoomMenuBar bar, string icon, string label)
        {
            bar.SharedItem.SetIcon(LoadRoomMenuIcon(icon));
            SetRoomMenuLabel(bar.SharedItem, label);
        }

        private void DispatchLoverHomePrimary()
        {
            if (IsSkipHome)
            {
                if (skipSession.Plan.IsDayComplete) PlayRoomSleepTransition(loverHomeRoot, StartSkipAction);
                else ShowSkipSchedule();
                return;
            }
            RefreshLoverHomeNativeAvailability(LoverLocalNow);
            if (!loverHomeNativeActionsAvailable || !loverHomePrimaryBar.Interactable) return;
            if (!LovePlusLoverHomeAvailabilityRules.TryGetDirectMenuSelection(loverHomePrimaryChoice, out var selection)) return;
            switch (selection)
            {
                case 0: ShowLoverSchedule(); break;
                case 4: StartLoverDate(); break;
                case 5: PlayRoomSleepTransition(loverHomeRoot, StartLoverHomeSleep); break;
                case 0x20:
                    //4e8768 pane19 -> menu32;4d95cc starts task68 only
                    //after4da6e4's hour gate, otherwise it returns to Home.
                    if (LovePlusLoverHomeSecondaryRules.StudyStarted(persistentSession.Progression.LoverMode.Appointments, LoverLocalNow))
                        StartLoverTravel();
                    else ShowLoverHome();
                    break;
            }
        }
    }
}
