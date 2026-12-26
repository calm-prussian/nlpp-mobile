using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace LovePlus.Scenario
{
    public interface ILovePlusLocalNotificationBackend
    {
        void RequestPermission();
        void SetLplusForegroundActive(bool active);
        void Schedule(int numericId, string stringId, DateTime triggerLocalTime, double delaySeconds, string title, string body);
        void Cancel(int numericId, string stringId);
    }

    /// <summary>
    /// Synchronizes L+ Mode alarm and countdown timer state in <see cref="LovePlusLplusSharedState"/>
    /// with OS-level local notifications (Android AlarmManager / iOS UNUserNotificationCenter)
    /// so alarms and timers fire reliably when L+ is exited, backgrounded, or locked.
    /// </summary>
    public sealed class LovePlusLplusNotificationCoordinator
    {
        public const int AlarmNumericId = 573101;
        public const string AlarmStringId = "loveplus.lplus.alarm";
        public const int TimerNumericId = 573102;
        public const string TimerStringId = "loveplus.lplus.timer";

        private static readonly string[] HeroineNames = { "高岭爱花", "小早川凛子", "姐崎宁宁" };

        private readonly ILovePlusLocalNotificationBackend backend;
        private DateTime? scheduledAlarmAt;
        private DateTime? scheduledTimerAt;
        private int scheduledGirlId = -1;
        private bool permissionRequested;
        private bool lastForegroundActive;

        public LovePlusLplusNotificationCoordinator(ILovePlusLocalNotificationBackend backend = null)
        {
            this.backend = backend ?? PlatformBackend.Instance;
        }

        public DateTime? ScheduledAlarmAt => scheduledAlarmAt;
        public DateTime? ScheduledTimerAt => scheduledTimerAt;

        public void SetLplusForegroundActive(bool active)
        {
            if (lastForegroundActive == active) return;
            lastForegroundActive = active;
            backend.SetLplusForegroundActive(active);
        }

        public void CancelAll()
        {
            if (scheduledAlarmAt.HasValue)
            {
                scheduledAlarmAt = null;
                backend.Cancel(AlarmNumericId, AlarmStringId);
            }
            else
            {
                backend.Cancel(AlarmNumericId, AlarmStringId);
            }

            if (scheduledTimerAt.HasValue)
            {
                scheduledTimerAt = null;
                backend.Cancel(TimerNumericId, TimerStringId);
            }
            else
            {
                backend.Cancel(TimerNumericId, TimerStringId);
            }
        }

        public void Sync(
            LovePlusLplusSharedState shared,
            int girlId,
            DateTime now,
            Func<DateTime, byte> weekdayAt = null,
            bool forceReschedule = false)
        {
            LovePlusLplusTimeTools.ComputePendingTriggers(
                shared, now, weekdayAt, out var nextAlarm, out var nextTimer);

            var heroine = girlId >= 0 && girlId < HeroineNames.Length
                ? HeroineNames[girlId]
                : "LovePlus";
            var girlChanged = scheduledGirlId != girlId;
            scheduledGirlId = girlId;

            if ((nextAlarm.HasValue || nextTimer.HasValue) && !permissionRequested)
            {
                permissionRequested = true;
                backend.RequestPermission();
            }

            if (nextAlarm.HasValue)
            {
                var target = nextAlarm.Value;
                if (forceReschedule || girlChanged || !SameSecond(scheduledAlarmAt, target))
                {
                    scheduledAlarmAt = target;
                    var delay = Math.Max(1.0, (target - now).TotalSeconds);
                    backend.Schedule(
                        AlarmNumericId,
                        AlarmStringId,
                        target,
                        delay,
                        $"{heroine} · L+ 闹钟",
                        $"设定的闹钟时间（{target:HH:mm}）到了。");
                }
            }
            else if (scheduledAlarmAt.HasValue || forceReschedule)
            {
                scheduledAlarmAt = null;
                backend.Cancel(AlarmNumericId, AlarmStringId);
            }

            if (nextTimer.HasValue)
            {
                var target = nextTimer.Value;
                if (forceReschedule || girlChanged || !SameSecond(scheduledTimerAt, target))
                {
                    scheduledTimerAt = target;
                    var delay = Math.Max(1.0, (target - now).TotalSeconds);
                    backend.Schedule(
                        TimerNumericId,
                        TimerStringId,
                        target,
                        delay,
                        $"{heroine} · L+ 定时器",
                        "设定的倒计时已经结束。");
                }
            }
            else if (scheduledTimerAt.HasValue || forceReschedule)
            {
                scheduledTimerAt = null;
                backend.Cancel(TimerNumericId, TimerStringId);
            }
        }

        private static bool SameSecond(DateTime? a, DateTime b) =>
            a.HasValue && Math.Abs((a.Value - b).TotalMilliseconds) < 950.0;

        private sealed class PlatformBackend : ILovePlusLocalNotificationBackend
        {
            public static readonly PlatformBackend Instance = new PlatformBackend();

#if UNITY_IOS && !UNITY_EDITOR
            [DllImport("__Internal")]
            private static extern void LovePlusRequestIosNotificationAuthorization();

            [DllImport("__Internal")]
            private static extern void LovePlusScheduleIosLocalNotification(
                string identifier, double delaySeconds, string title, string body);

            [DllImport("__Internal")]
            private static extern void LovePlusCancelIosLocalNotification(string identifier);
#endif

            public void RequestPermission()
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var bridge = new AndroidJavaClass("dev.loveplus.content.LocalNotifications");
                    bridge.CallStatic("requestPermissionIfNeeded");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_ANDROID_PERM_WARN: " + ex.Message);
                }
#elif UNITY_IOS && !UNITY_EDITOR
                try
                {
                    LovePlusRequestIosNotificationAuthorization();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_IOS_PERM_WARN: " + ex.Message);
                }
#endif
            }

            public void SetLplusForegroundActive(bool active)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var bridge = new AndroidJavaClass("dev.loveplus.content.LocalNotifications");
                    bridge.CallStatic("setLplusForegroundActive", active);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_ANDROID_FG_WARN: " + ex.Message);
                }
#endif
            }

            public void Schedule(int numericId, string stringId, DateTime triggerLocalTime, double delaySeconds, string title, string body)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    var epochMillis = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (long)Math.Round(delaySeconds * 1000.0);
                    using var bridge = new AndroidJavaClass("dev.loveplus.content.LocalNotifications");
                    bridge.CallStatic("schedule", numericId, epochMillis, title, body);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_ANDROID_SCHED_WARN: " + ex.Message);
                }
#elif UNITY_IOS && !UNITY_EDITOR
                try
                {
                    LovePlusScheduleIosLocalNotification(stringId, delaySeconds, title, body);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_IOS_SCHED_WARN: " + ex.Message);
                }
#endif
            }

            public void Cancel(int numericId, string stringId)
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using var bridge = new AndroidJavaClass("dev.loveplus.content.LocalNotifications");
                    bridge.CallStatic("cancel", numericId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_ANDROID_CANCEL_WARN: " + ex.Message);
                }
#elif UNITY_IOS && !UNITY_EDITOR
                try
                {
                    LovePlusCancelIosLocalNotification(stringId);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_LOCAL_NOTIFICATION_IOS_CANCEL_WARN: " + ex.Message);
                }
#endif
            }
        }
    }
}
