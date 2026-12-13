using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Read-only status display beneath the full-screen date bar.</summary>
    public sealed class LovePlusLplusHud
    {
        private readonly RawImage mail, call, alarm;
        private readonly RawImage[] notifications;
        private readonly GameObject countdown;
        private readonly Text remaining;
        private readonly RawImage timerIcon;
        private Font measuredFont;
        private long lastSeconds = -1;
        private const float RowY = -35;
        private const float TimerIconSize = 20;
        public GameObject Root { get; }

        public LovePlusLplusHud(Transform title, Font font)
        {
            var rect = Rect(title, "Lplus Status HUD", Vector2.zero, new Vector2(240, 84));
            Root = rect.gameObject;
            mail = Icon(rect, "Lplus Mail Indicator", "mail", new Vector2(-100, RowY), new Vector2(24, 24));
            call = Icon(rect, "Lplus Call Indicator", "call", new Vector2(-72, RowY), new Vector2(24, 24));
            alarm = Icon(rect, "Lplus Alarm Indicator", "alarm", new Vector2(-44, RowY), new Vector2(24, 24));
            notifications = new[] { mail, call, alarm };
            var timer = Rect(rect, "Lplus Countdown", new Vector2(0, RowY), new Vector2(100, 22));
            countdown = timer.gameObject;
            timerIcon = Icon(timer, "Lplus Countdown Icon", "timer", Vector2.zero, new Vector2(TimerIconSize, TimerIconSize));
            remaining = Rect(timer, "Lplus Countdown Value", new Vector2(12, 0), new Vector2(92, 26)).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(remaining, font);
            remaining.fontSize = 12; remaining.color = LovePlusTitleBar.TitleColor;
            remaining.alignment = TextAnchor.MiddleCenter; remaining.raycastTarget = false;
            remaining.horizontalOverflow = HorizontalWrapMode.Overflow;
            var outline = remaining.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(1, 1, 1, .9f); outline.effectDistance = new Vector2(.4f, -.4f);
            Refresh(false, false, false, false, 0);
        }

        public void Refresh(bool hasMail, bool hasCall, bool alarmEnabled, bool timerEnabled, long remainingMilliseconds)
        {
            mail.gameObject.SetActive(hasMail); call.gameObject.SetActive(hasCall); alarm.gameObject.SetActive(alarmEnabled);
            var x = -100f;
            foreach (var image in notifications)
                if (image.gameObject.activeSelf)
                {
                    image.rectTransform.anchoredPosition = new Vector2(timerEnabled && x > -60 ? 100 : x, RowY);
                    x += 28;
                }
            countdown.SetActive(timerEnabled);
            var seconds = Math.Max(0, remainingMilliseconds / 1000);
            if (lastSeconds != seconds)
            {
                lastSeconds = seconds;
                remaining.text = (seconds / 3600).ToString("00") + ":" + (seconds / 60 % 60).ToString("00") + ":" + (seconds % 60).ToString("00");
                measuredFont = null;
            }
            if (measuredFont != remaining.font)
            {
                measuredFont = remaining.font;
                var width = remaining.preferredWidth;
                var total = TimerIconSize + 2 + width;
                timerIcon.rectTransform.anchoredPosition = new Vector2(-total / 2 + TimerIconSize / 2, 0);
                remaining.rectTransform.anchoredPosition = new Vector2(total / 2 - width / 2, 0);
                remaining.rectTransform.sizeDelta = new Vector2(width, 26);
            }
        }

        internal static RawImage Icon(Transform parent, string name, string id, Vector2 at, Vector2 size)
        {
            var image = Rect(parent, name, at, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusLplusStatusArt.Load(id); image.raycastTarget = false;
            return image;
        }
        private static RectTransform Rect(Transform parent, string name, Vector2 at, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchoredPosition = at; rect.sizeDelta = size;
            return rect;
        }
    }
}
