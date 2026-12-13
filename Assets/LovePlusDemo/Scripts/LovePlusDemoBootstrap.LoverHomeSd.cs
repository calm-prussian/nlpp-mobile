using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusHomeSdPresenter loverHomeSd;
        private ScenarioGameState loverHomeSdOwner;
        private int loverHomeSdGirl = -1;
        private RectTransform loverHomeSdArea;
        private LovePlusHomeCurrentAction.Presentation ResolveLoverHomeCurrentAction(DateTime time)
        {
            var lover = persistentSession.Progression.LoverMode;
            return LovePlusHomeCurrentAction.Resolve(time, lover.GirlId, persistentSession.StoryMode.Profile,
                persistentSession.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate,
                storyModeSession.LoverCurrentDay?.Plan, lover.Appointments, persistentSession.ScenarioState);
        }
        private string loverHomeActionLoadError;
        private void RefreshLoverHomeCurrentAction(DateTime time)
        {
            try
            {
                RenderLoverHomeCurrentAction(time);
                loverHomeActionLoadError = null;
            }
            catch (Exception error)
            {
                // A missing/not-yet-mounted presentation asset is retried by
                // Home's own timer, without leaking paths/errors into the card.
                loverHomeActionPanel.Hide();
                if (loverHomeActionLoadError != error.Message)
                    Debug.LogWarning("LOVEPLUS_HOME_ACTION_PENDING: " + error);
                loverHomeActionLoadError = error.Message;
            }
        }
        private void RenderLoverHomeCurrentAction(DateTime time)
        {
            if (IsSkipHome) { loverHomeActionPanel.Hide(); return; }
            if (loverHomeStatus == null) return;
            var info = ResolveLoverHomeCurrentAction(time);
            if (!info.Visible) { loverHomeActionPanel.Hide(); return; }
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            var panels = new System.Collections.Generic.List<string>();
            //45c97c shows independently cycling panels for appointments, event
            //time windows and an unplanned day. Keep these owners separate.
            if (info.Appointment.HasValue)
                panels.Add(text.Resolve(0x500, 24) + "　" + info.Appointment.Value.ToString("HH:mm"));
            if (info.SpecialEvent != 0)
                panels.Add(text.Resolve(0xb200, 0x12) + "　" + info.SpecialStart.Value.ToString("HH:mm") + "–" + info.SpecialEnd.Value.ToString("HH:mm"));
            if (info.EmptyPlan) panels.Add(text.Resolve(0xb200, 0x13));
            if (panels.Count == 0 && info.ActionEnd.HasValue)
            {
                var remaining = info.ActionEnd.Value - time;
                var minutes = Math.Max(0, (int)Math.Ceiling(remaining.TotalMinutes));
                loverHomeActionPanel.Show(text.Resolve(0x500, info.Category >= 38 && info.Category <= 40 ? 0 : info.Category),
                    info.Category, "剩余时间 " + (minutes / 60).ToString("D2") + ":" + (minutes % 60).ToString("D2"));
                return;
            }
            if (panels.Count == 0) { loverHomeActionPanel.Hide(); return; }
            loverHomeActionPanel.Show(panels[(int)(Time.unscaledTime / 5) % panels.Count], 0);
        }
        private void EnsureLoverHomeSd()
        {
            if (skipSession != null) { RetireLoverHomeSd(); return; }
            var state = persistentSession.ScenarioState;
            var girl = persistentSession.Progression.LoverMode.GirlId;
            if (loverHomeSd != null && ReferenceEquals(loverHomeSdOwner, state) && loverHomeSdGirl == girl)
            {
                if (loverHomeSd.IsReady)
                    loverHomeSd.RestartForRoomEntry();
                return;
            }
            RetireLoverHomeSd();
            loverHomeSdOwner = state; loverHomeSdGirl = girl;
            var go = new GameObject("Original Home SD", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
            var rect = (RectTransform)go.transform;
            rect.SetParent(loverHomeSdArea, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            loverHomeSd = go.AddComponent<LovePlusHomeSdPresenter>();
            DateTime Clock() => LoverLocalNow;
            bool AppointmentToday()
            {
                var appointment = persistentSession.Progression.LoverMode.Appointments.MainDate;
                return appointment?.IsActive == true && appointment.Date?.Date == Clock().Date;
            }
            LovePlusHomeSdRules.Selection Select()
            {
                var time = Clock(); var lover = persistentSession.Progression.LoverMode;
                var plan = storyModeSession.LoverCurrentDay?.Plan;
                var slot = LovePlusLoverScheduleDirectory.SlotAt(time);
                var activity = plan != null && slot >= 0 && slot < 4 ? plan.Record(slot).Category : 0;
                var notice = ResolveLoverHomeCurrentAction(time);
                var calendar = new LovePlusLoverCalendar(persistentSession.StoryMode.Profile,
                    persistentSession.Progression.ProfileConfessionDate, lover.GirlId);
                var seen = lover.Appearance.clothing_seen_298;
                return LovePlusHomeSdRules.Select(lover.GirlId, time, activity, calendar.IsSchoolHoliday(time),
                    seen != null && seen.Length > 3 && (seen[3] & 2) != 0,
                    notice != null && notice.Notice,
                    persistentSession.ScenarioState.NextRandom);
            }
            try
            {
                loverHomeSd.Configure(persistentSession.Progression.LoverMode.GirlId, Select, Clock,
                    AppointmentToday, persistentSession.ScenarioState.NextRandomUnitFloat,
                    selector => audioPresentation?.PlayFrameSynchronizedEffect(selector),
                    shouldDeferActivation: () => roomMenuTransition.IsPlaying ||
                        loverTravelSession != null || loverTravelTransitioning ||
                        loverSaveDialog?.IsVisible == true || settingsOverlay?.IsVisible == true);
            }
            catch (Exception exception)
            {
                Destroy(go); loverHomeSd = null;
                Debug.LogWarning("LOVEPLUS_HOME_SD_UNAVAILABLE: " + exception);
            }
        }

        private void RetireLoverHomeSd()
        {
            if (loverHomeSd != null)
            {
                // OnDisable cancels pending imports and hides the independent
                // offscreen stage before deferred GameObject destruction.
                loverHomeSd.gameObject.SetActive(false);
                Destroy(loverHomeSd.gameObject);
                loverHomeSd = null;
            }
            loverHomeSdOwner = null;
            loverHomeSdGirl = -1;
        }
    }
}
