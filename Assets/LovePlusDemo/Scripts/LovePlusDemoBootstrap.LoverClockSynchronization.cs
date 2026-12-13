using System;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void ShowLoverClockSynchronization()
        {
            if (loverCalendarRoot != null) { loverCalendarRoot.SetActive(false); Destroy(loverCalendarRoot); }
            loverCalendarRoot = CreateLoverRoomPage("Synchronize Lover Clock", "日历");
            var parent = loverCalendarRoot.transform;
            AddText("Title", parent, "同步系统时间", 18, Ink,
                new Vector2(0, 160), new Vector2(240, 34), TextAnchor.MiddleCenter);
            AddText("Clocks", parent, "游戏时间\n" + storyModeSession.LoverCurrentDay.ObservedAt.Value.ToString("yyyy-MM-dd HH:mm") +
                "\n\n系统时间\n" + LoverDeviceNow.ToString("yyyy-MM-dd HH:mm"), 14, Ink,
                new Vector2(0, 65), new Vector2(240, 120), TextAnchor.MiddleCenter);
            var status = AddText("Status", parent, "确认后按系统时间更新生活记录。跨日校时会清除已有约定；向过去校时会清理之后的日记。", 12, Ink,
                new Vector2(0, -65), new Vector2(235, 105), TextAnchor.MiddleCenter);
            var accepted = false;
            CreateSizedTextButton(parent, "确认同步", new Vector2(-63, -165), new Vector2(115, 36), 12, () =>
            {
                if (accepted) return;
                try
                {
                    EnsureLoverHomeFashion();
                    storyModeSession.SynchronizeLoverClock(LoverDeviceNow, loverHomeFashion);
                    accepted = true;
                    status.text = "时间已同步。";
                    PublishLoverHomeFashion();
                }
                catch (Exception exception)
                {
                    status.text = (accepted ? "时间已同步，画面更新未完成。\n" : "时间同步未完成。\n") + exception.Message;
                    Debug.LogWarning("LOVEPLUS_CLOCK_SYNCHRONIZATION_UNAVAILABLE: " + exception);
                }
            });
            CreateSizedTextButton(parent, "返回", new Vector2(63, -165), new Vector2(115, 36), 12, ShowLoverCalendar);
        }
    }
}
