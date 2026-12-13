using System;
using System.Globalization;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Reusable precision Date/Time modal shared by Lover Debug modal and Settings Debug Menu.
    /// Supports both left/right arrow steppers and direct numeric input for Year/Month/Day/Hour/Minute.
    /// </summary>
    public sealed class LovePlusDebugClockDialog : MonoBehaviour
    {
        private Text previewLabel;
        private InputField yearInput, monthInput, dayInput, hourInput, minuteInput;
        private Button followDeviceButton, applyButton, cancelButton;
        private int year, month, day, hour, minute;
        private bool syncing;
        private Action<DateTime, bool> onApply;
        private Action onCancel;

        public bool IsVisible => gameObject.activeSelf;

        private void Update()
        {
            if (LovePlusNavigationInput.BackPressed) Cancel();
        }

        public static LovePlusDebugClockDialog Create(Transform parent, Canvas owner, Font font)
        {
            var root = Rect(parent, "Debug Clock Precision Dialog", Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;

            var overlay = root.gameObject.AddComponent<Canvas>();
            overlay.overrideSorting = true;
            overlay.sortingOrder = (owner != null ? owner.sortingOrder : 10) + 20;
            root.gameObject.AddComponent<GraphicRaycaster>();
            var backdrop = root.gameObject.AddComponent<Image>();
            backdrop.color = new Color(0f, 0f, 0f, 0.58f);
            backdrop.raycastTarget = true;

            var dialog = root.gameObject.AddComponent<LovePlusDebugClockDialog>();

            var safe = Rect(root, "Debug Clock Safe Area", Vector2.zero, Vector2.zero);
            safe.anchorMin = Vector2.zero;
            safe.anchorMax = Vector2.one;
            safe.offsetMin = safe.offsetMax = Vector2.zero;
            safe.gameObject.AddComponent<LovePlusSafeArea>();

            var frame = LovePlusWindowFrame.Create(safe, "Debug Clock Frame", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(226, 304));
            frame.raycastTarget = true;

            Label(frame.transform, font, "Clock Title", "修改日期与时间", 13, new Vector2(0, 132), new Vector2(204, 20));

            var previewBg = Rect(frame.transform, "Clock Live Preview Bg", new Vector2(0, 108), new Vector2(202, 20));
            previewBg.gameObject.AddComponent<Image>().color = new Color32(230, 245, 244, 255);
            dialog.previewLabel = Label(previewBg, font, "Clock Live Preview", "", 9, Vector2.zero, new Vector2(196, 18));
            dialog.previewLabel.color = new Color32(21, 98, 92, 255);
            dialog.previewLabel.fontStyle = FontStyle.Bold;

            // Date rows: Year / Month / Day
            dialog.yearInput = dialog.BuildFieldRow(frame.transform, font, "Year", "年", 76, 4,
                () => dialog.StepYear(-1), () => dialog.StepYear(1), dialog.OnYearTyped);
            dialog.monthInput = dialog.BuildFieldRow(frame.transform, font, "Month", "月", 44, 2,
                () => dialog.StepMonth(-1), () => dialog.StepMonth(1), dialog.OnMonthTyped);
            dialog.dayInput = dialog.BuildFieldRow(frame.transform, font, "Day", "日", 12, 2,
                () => dialog.StepDay(-1), () => dialog.StepDay(1), dialog.OnDayTyped);

            var divider = Rect(frame.transform, "Clock Divider", new Vector2(0, -10), new Vector2(196, 1));
            divider.gameObject.AddComponent<Image>().color = new Color32(206, 224, 224, 255);

            // Time rows: Hour / Minute
            dialog.hourInput = dialog.BuildFieldRow(frame.transform, font, "Hour", "时", -32, 2,
                () => dialog.StepHour(-1), () => dialog.StepHour(1), dialog.OnHourTyped);
            dialog.minuteInput = dialog.BuildFieldRow(frame.transform, font, "Minute", "分", -64, 2,
                () => dialog.StepMinute(-1), () => dialog.StepMinute(1), dialog.OnMinuteTyped);

            var tip = Label(frame.transform, font, "Clock Tip", "点击数字可直接输入，或使用左右箭头精确调整", 7,
                new Vector2(0, -94), new Vector2(204, 14));
            tip.color = new Color32(110, 122, 126, 255);

            dialog.followDeviceButton = LovePlusPillButton.Create(frame.transform, font, "Debug Restore Device Clock",
                "跟随手机", new Vector2(-66, -124), () => dialog.Commit(true), new Vector2(62, 27));
            dialog.applyButton = LovePlusPillButton.Create(frame.transform, font, "Debug Apply Clock",
                "确定", new Vector2(0, -124), () => dialog.Commit(false), new Vector2(62, 27));
            dialog.cancelButton = LovePlusPillButton.Create(frame.transform, font, "Debug Cancel Clock",
                "取消", new Vector2(66, -124), dialog.Cancel, new Vector2(62, 27));

            root.gameObject.SetActive(false);
            return dialog;
        }

        public void Show(DateTime initial, bool allowFollowDevice, Action<DateTime, bool> apply, Action cancel = null)
        {
            onApply = apply ?? throw new ArgumentNullException(nameof(apply));
            onCancel = cancel;
            SetClock(initial);

            followDeviceButton.gameObject.SetActive(allowFollowDevice);
            if (allowFollowDevice)
            {
                ((RectTransform)followDeviceButton.transform).anchoredPosition = new Vector2(-66, -124);
                ((RectTransform)applyButton.transform).anchoredPosition = new Vector2(0, -124);
                ((RectTransform)cancelButton.transform).anchoredPosition = new Vector2(66, -124);
            }
            else
            {
                ((RectTransform)applyButton.transform).anchoredPosition = new Vector2(-42, -124);
                ((RectTransform)cancelButton.transform).anchoredPosition = new Vector2(42, -124);
            }

            transform.SetAsLastSibling();
            gameObject.SetActive(true);
        }

        public void Hide()
        {
            if (!IsVisible) return;
            gameObject.SetActive(false);
            onApply = null;
            onCancel = null;
        }

        public DateTime CurrentClock => new DateTime(year, month, day, hour, minute, 0);

        private void SetClock(DateTime value)
        {
            year = Mathf.Clamp(value.Year, 2000, 2189);
            month = Mathf.Clamp(value.Month, 1, 12);
            day = Mathf.Clamp(value.Day, 1, DateTime.DaysInMonth(year, month));
            hour = Mathf.Clamp(value.Hour, 0, 23);
            minute = Mathf.Clamp(value.Minute, 0, 59);
            SyncFields();
        }

        private void SyncFields()
        {
            syncing = true;
            yearInput.text = year.ToString("0000", CultureInfo.InvariantCulture);
            monthInput.text = month.ToString("00", CultureInfo.InvariantCulture);
            dayInput.text = day.ToString("00", CultureInfo.InvariantCulture);
            hourInput.text = hour.ToString("00", CultureInfo.InvariantCulture);
            minuteInput.text = minute.ToString("00", CultureInfo.InvariantCulture);
            syncing = false;
            RefreshPreview();
        }

        private void RefreshPreview()
        {
            var dt = CurrentClock;
            previewLabel.text = $"{dt:yyyy年MM月dd日} · {LovePlusFriendProgressDebug.DayName((int)dt.DayOfWeek)} · {dt:HH:mm}";
        }

        private void StepYear(int delta)
        {
            year = Mathf.Clamp(year + delta, 2000, 2189);
            day = Mathf.Clamp(day, 1, DateTime.DaysInMonth(year, month));
            SyncFields();
        }

        private void StepMonth(int delta)
        {
            month = ((month - 1 + delta) % 12 + 12) % 12 + 1;
            day = Mathf.Clamp(day, 1, DateTime.DaysInMonth(year, month));
            SyncFields();
        }

        private void StepDay(int delta)
        {
            var max = DateTime.DaysInMonth(year, month);
            day = ((day - 1 + delta) % max + max) % max + 1;
            SyncFields();
        }

        private void StepHour(int delta)
        {
            hour = ((hour + delta) % 24 + 24) % 24;
            SyncFields();
        }

        private void StepMinute(int delta)
        {
            minute = ((minute + delta) % 60 + 60) % 60;
            SyncFields();
        }

        private void OnYearTyped(string raw)
        {
            if (syncing) return;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v))
                year = Mathf.Clamp(v, 2000, 2189);
            day = Mathf.Clamp(day, 1, DateTime.DaysInMonth(year, month));
            SyncFields();
        }

        private void OnMonthTyped(string raw)
        {
            if (syncing) return;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v))
                month = Mathf.Clamp(v, 1, 12);
            day = Mathf.Clamp(day, 1, DateTime.DaysInMonth(year, month));
            SyncFields();
        }

        private void OnDayTyped(string raw)
        {
            if (syncing) return;
            var max = DateTime.DaysInMonth(year, month);
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v))
                day = Mathf.Clamp(v, 1, max);
            SyncFields();
        }

        private void OnHourTyped(string raw)
        {
            if (syncing) return;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v))
                hour = Mathf.Clamp(v, 0, 23);
            SyncFields();
        }

        private void OnMinuteTyped(string raw)
        {
            if (syncing) return;
            if (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var v))
                minute = Mathf.Clamp(v, 0, 59);
            SyncFields();
        }

        private void Commit(bool followDevice)
        {
            // Read all five inputs before syncing so one field's SyncFields() cannot overwrite another typed value.
            if (int.TryParse(yearInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var y))
                year = Mathf.Clamp(y, 2000, 2189);
            if (int.TryParse(monthInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var mo))
                month = Mathf.Clamp(mo, 1, 12);
            var maxDay = DateTime.DaysInMonth(year, month);
            if (int.TryParse(dayInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var d))
                day = Mathf.Clamp(d, 1, maxDay);
            else
                day = Mathf.Clamp(day, 1, maxDay);
            if (int.TryParse(hourInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var h))
                hour = Mathf.Clamp(h, 0, 23);
            if (int.TryParse(minuteInput.text, NumberStyles.None, CultureInfo.InvariantCulture, out var mi))
                minute = Mathf.Clamp(mi, 0, 59);
            SyncFields();
            var target = CurrentClock;
            var callback = onApply;
            Hide();
            callback?.Invoke(target, followDevice);
        }

        private void Cancel()
        {
            var callback = onCancel;
            Hide();
            callback?.Invoke();
        }

        private InputField BuildFieldRow(
            Transform parent,
            Font font,
            string id,
            string caption,
            float y,
            int charLimit,
            Action dec,
            Action inc,
            Action<string> onEndEdit)
        {
            var lbl = Label(parent, font, id + " Label", caption, 10, new Vector2(-84, y), new Vector2(26, 22));
            lbl.alignment = TextAnchor.MiddleCenter;
            lbl.fontStyle = FontStyle.Bold;

            LovePlusPillButton.Create(parent, font, "Clock " + id + " Prev", "◀",
                new Vector2(-46, y), dec, new Vector2(36, 24));

            var box = Rect(parent, "Clock " + id + " Input", new Vector2(12, y), new Vector2(72, 23));
            var border = box.gameObject.AddComponent<Image>();
            border.color = new Color32(180, 206, 208, 255);
            var inner = Rect(box, "Inner", Vector2.zero, new Vector2(70, 21));
            inner.gameObject.AddComponent<Image>().color = Color.white;

            var textRect = Rect(inner, "Text", Vector2.zero, new Vector2(64, 19));
            var text = textRect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.fontSize = 11;
            text.color = new Color32(34, 46, 50, 255);
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;

            var input = box.gameObject.AddComponent<InputField>();
            input.targetGraphic = border;
            input.textComponent = text;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = charLimit;
            input.onEndEdit.AddListener(v => onEndEdit?.Invoke(v));

            LovePlusPillButton.Create(parent, font, "Clock " + id + " Next", "▶",
                new Vector2(70, y), inc, new Vector2(36, 24));
            return input;
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text Label(Transform parent, Font font, string name, string text, int size, Vector2 at, Vector2 dimensions)
        {
            var label = Rect(parent, name, at, dimensions).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(label, font);
            label.fontSize = size;
            label.text = text;
            label.raycastTarget = false;
            label.color = new Color32(36, 47, 50, 255);
            label.alignment = TextAnchor.MiddleCenter;
            return label;
        }
    }
}
