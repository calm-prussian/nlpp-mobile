using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Time option UI with a local, uncommitted forward adjustment.</summary>
    public sealed class LovePlusLoverTimeSettingsView : MonoBehaviour
    {
        private Text hours, minutes, clock;
        private Button confirm;
        private int hour, minute;
        public void Initialize(Font font, DateTime current, Action<TimeSpan> apply, Action synchronize, Action back,
            Action<uint> playSound = null)
        {
            var panel = LovePlusPhotoAlbumView.Rect("Time Settings Panel", transform, Vector2.zero, new Vector2(228, 204));
            var frame = panel.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); frame.ConfigureBorder(7, 2.5f, new Color32(185, 185, 185, 255)); frame.color = Color.white;
            var pattern = LovePlusPhotoAlbumView.Rect("Time Panel Pattern", panel, Vector2.zero, new Vector2(216, 192)).gameObject.AddComponent<LovePlusTownVoicePatternGraphic>();
            pattern.raycastTarget = false;
            Text(font, panel, "Offset Plus", "+", new Vector2(-77, 45), new Vector2(24, 28), 25);
            hours = Text(font, panel, "Offset Hours", "00", new Vector2(-33, 45), new Vector2(40, 24), 18);
            minutes = Text(font, panel, "Offset Minutes", "00", new Vector2(42, 45), new Vector2(40, 24), 18);
            Text(font, panel, "Hour Unit", "小时", new Vector2(-2, 45), new Vector2(28, 20), 10);
            Text(font, panel, "Minute Unit", "分", new Vector2(73, 45), new Vector2(22, 20), 10);
            foreach (var column in new[] { 0, 1 }) foreach (var direction in new[] { 1, -1 })
            {
                var x = column == 0 ? -33 : 42; var isHours = column == 0; var delta = direction;
                var rect = LovePlusPhotoAlbumView.Rect((isHours ? "Hour" : "Minute") + (direction > 0 ? " Up" : " Down"), panel, new Vector2(x, 45 + direction * 23), new Vector2(26, 26));
                var circle = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); circle.ConfigureBorder(13, 1.5f, new Color32(185, 185, 185, 255)); circle.color = Color.white;
                Text(font, rect, "Arrow", direction > 0 ? "▲" : "▼", Vector2.zero, new Vector2(24, 24), 13);
                var button = rect.gameObject.AddComponent<ClockArrowButton>(); button.targetGraphic = circle;
                button.onClick.AddListener(() =>
                {
                    if (isHours) hour = (hour + delta + 24) % 24;
                    else minute = (minute + delta + 60) % 60;
                    UpdateDraft();
                    playSound?.Invoke(delta > 0 ? 0x0100032du : 0x0100032eu);
                });
            }
            var label = LovePlusPhotoAlbumView.Rect("Game Clock Display", panel, new Vector2(0, -24), new Vector2(178, 37));
            var gray = label.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); gray.Configure(4); gray.color = new Color32(160, 160, 160, 255); gray.raycastTarget = false;
            Text(font, label, "Game Clock Label", "游戏中的时间", new Vector2(0, 10), new Vector2(172, 17), 11).color = Color.white;
            clock = Text(font, label, "Game Clock Value", "", new Vector2(0, -8), new Vector2(172, 19), 12); clock.color = new Color32(117, 242, 243, 255); SetClock(current);
            LovePlusPillButton.Create(panel, font, "Sync Phone Time", "与手机时间同步", new Vector2(0, -70), () =>
            {
                playSound?.Invoke(0x0100031au);
                synchronize();
            }, new Vector2(154, 28), showShadow: false);
            LovePlusMyroomBackButton.Create(transform, font, () =>
            {
                playSound?.Invoke(0x0100031bu);
                back();
            });
            confirm = LovePlusMyroomBackButton.Create(transform, font, () =>
            {
                playSound?.Invoke(0x0100031au);
                apply(new TimeSpan(hour, minute, 0));
            },
                name: "Confirm Time Adjustment", label: "确定", alignRight: true);
            UpdateDraft();
        }
        public void SetClock(DateTime value) { clock.text = value.ToString("yyyy/MM/dd  tt hh:mm", System.Globalization.CultureInfo.InvariantCulture); }

        public void ShowAppliedClock(DateTime value)
        {
            hour = minute = 0;
            UpdateDraft();
            SetClock(value);
        }

        private void UpdateDraft()
        {
            hours.text = hour.ToString("00");
            minutes.text = minute.ToString("00");
            confirm.gameObject.SetActive(hour != 0 || minute != 0);
        }
        private static Text Text(Font font, Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var text = LovePlusPhotoAlbumView.Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = fontSize; text.color = new Color32(34, 34, 34, 255); text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; return text;
        }

        private sealed class ClockArrowButton : Button
        {
            // Lyt_ClockSet_01 starts the repeat counter at -40 and repeats at +10 ticks.
            private const double FirstRepeatDelay = 50d / 60d;
            private const double RepeatInterval = 10d / 60d;
            private int? pointerId;
            private double repeatAt;

            public override void OnPointerDown(PointerEventData data)
            {
                base.OnPointerDown(data);
                if (data.button != PointerEventData.InputButton.Left || pointerId.HasValue ||
                    !IsActive() || !IsInteractable()) return;
                pointerId = data.pointerId;
                repeatAt = Time.unscaledTimeAsDouble + FirstRepeatDelay;
                onClick.Invoke();
            }

            // The first adjustment already ran on press. Button.OnSubmit remains available.
            public override void OnPointerClick(PointerEventData data) { }

            public override void OnPointerUp(PointerEventData data)
            {
                base.OnPointerUp(data);
                if (pointerId == data.pointerId) pointerId = null;
            }

            public override void OnPointerExit(PointerEventData data)
            {
                base.OnPointerExit(data);
                if (pointerId == data.pointerId) pointerId = null;
            }

            protected override void OnDisable()
            {
                pointerId = null;
                base.OnDisable();
            }

            private void OnApplicationFocus(bool focused)
            {
                if (!focused) pointerId = null;
            }

            private void Update()
            {
                if (!pointerId.HasValue) return;
                if (!IsInteractable())
                {
                    pointerId = null;
                    return;
                }
                var now = Time.unscaledTimeAsDouble;
                if (now < repeatAt) return;
                repeatAt = now + RepeatInterval;
                onClick.Invoke();
            }
        }
    }
}
