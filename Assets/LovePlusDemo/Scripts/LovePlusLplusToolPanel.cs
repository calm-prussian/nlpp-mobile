using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Visible L+ tool transaction. Buttons never complete a keyword
    /// script; the host consumes PendingRequestItem after this modal closes.</summary>
    public sealed class LovePlusLplusToolPanel : LovePlusLplusHomeSession.IToolWait, IDisposable
    {
        private readonly Font font;
        private readonly Func<int, int, string> text;
        private readonly LovePlusLplusToolMenu menu;
        private GameObject content;
        private RectTransform body;
        private const float RowHeight = 36;
        private bool disposed;
        private int generation;
        public GameObject Root { get; }
        public LovePlusLplusToolMenu Menu => menu;
        public bool Complete => !disposed && menu.IsClosed;
        public int? PendingRequestItem => menu.PendingRequestItem;
        public bool Cancelled => menu.Cancelled;

        public LovePlusLplusToolPanel(Transform parent, Font font, LovePlusLplusToolMenu menu,
            Func<int, int, string> originalText)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            this.font = font ?? throw new ArgumentNullException(nameof(font));
            this.menu = menu ?? throw new ArgumentNullException(nameof(menu));
            text = originalText ?? throw new ArgumentNullException(nameof(originalText));
            Root = new GameObject("Lplus Tools Modal", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)Root.transform; rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
            //Transparent input blocker keeps the actual actor and background visible.
            Root.GetComponent<Image>().color = Color.clear;
            LovePlusUiOverlayLayer.Apply(Root);
            Render();
        }
        public void Refresh()
        {
            if (disposed) return;
            if (menu.IsClosed) { Root.SetActive(false); return; }
        }
        public void Back()
        { if (!disposed && !menu.IsClosed) { menu.Back(); Render(); } }

        private void Render()
        {
            generation++;
            if (content != null) { RetireButtons(content); content.SetActive(false); Destroy(content); }
            if (menu.IsClosed) { Root.SetActive(false); return; }
            content = new GameObject("Lplus Tool Window", typeof(RectTransform));
            var rect = (RectTransform)content.transform; rect.SetParent(Root.transform, false);
            Stretch(rect, Vector2.zero, Vector2.zero);
            body = NewRect(content.transform, "Lplus Tool Rows");
            //The full-screen date/status heading remains owned by the Home
            //view. Keep this modal's content between that heading and footer.
            Stretch(body, new Vector2(8, 46), new Vector2(-8, -44));
            var rows = body.gameObject.AddComponent<LovePlusLplusMenuLayout>();
            rows.childAlignment = TextAnchor.MiddleCenter;
            rows.spacing = 4;
            rows.childControlWidth = rows.childControlHeight = true;
            rows.childForceExpandWidth = rows.childForceExpandHeight = false;
            if (menu.SosConfirmationPending) { RenderSos(); return; }
            switch (menu.Page)
            {
                case LovePlusLplusToolMenu.PageKind.Settings: RenderSettings(); return;
                case LovePlusLplusToolMenu.PageKind.AlarmDays: RenderAlarmDays(); return;
                case LovePlusLplusToolMenu.PageKind.AlarmClock:
                case LovePlusLplusToolMenu.PageKind.TimerClock: RenderClock(); return;
                default: RenderItems(); break;
            }
        }
        private void RenderItems()
        {
            var items = menu.Items();
            for (var i = 0; i < items.Count; i++)
            {
                var raw = items[i];
                var caption = raw switch
                {
                    0 => "设置", 1 => "请求女朋友", 2 => "和女朋友一起玩",
                    _ => text(0x9600, raw)
                };
                var row = Row("Lplus Tool Item " + raw, caption, () => menu.Select(raw));
                row.interactable = LovePlusLplusToolMenu.SupportsSelection(raw);
            }
            Footer("Lplus Tool Back", "返回", false, menu.Back);
        }
        private void RenderSettings()
        {
            var ids = new[] { 5, 6, 7, 8, 28 };
            for (var i = 0; i < ids.Length; i++)
            {
                var index = i; var enabled = menu.SettingEnabled(i);
                var speechUnavailable = i == 0 && !menu.SpeechRecognitionAvailable;
                var batteryUnavailable = i == 3 && !menu.LowBatteryReminderAvailable;
                var unavailable = speechUnavailable || batteryUnavailable;
                var suffix = batteryUnavailable ? "\n设备不提供电量" : string.Empty;
                var caption = text(0x9600, ids[i]) + suffix;
                var button = Row("Lplus Tool Setting " + i, caption, () => menu.SetSettingEnabled(index, !enabled));
                AddSettingIndicator(button, enabled);
                if (unavailable) button.interactable = false;
            }
            Footer("Lplus Tool Settings Cancel", "返回", false, menu.Cancel);
            Footer("Lplus Tool Settings Apply", "确定", true, menu.ConfirmSettings);
        }
        private void RenderAlarmDays()
        {
            var choices = new[] { LovePlusLplusTimeTools.AlarmDays.EveryDay,
                LovePlusLplusTimeTools.AlarmDays.Weekdays, LovePlusLplusTimeTools.AlarmDays.Holidays };
            for (var i = 0; i < choices.Length; i++)
            {
                var day = choices[i]; var enabled = (menu.DraftAlarmDays & day) != 0;
                var button = Row("Lplus Tool Alarm Day " + i, text(0x4001, 4 + i), () => menu.SetAlarmDay(day, !enabled));
                AddSettingIndicator(button, enabled);
            }
            Footer("Lplus Tool Alarm Days Cancel", "返回", false, menu.Cancel);
            Footer("Lplus Tool Alarm Days Apply", "确定", true, menu.ConfirmAlarmDays);
        }
        private void RenderClock()
        {
            var stamp = generation;
            LovePlusLplusClockPopup.Create(content.transform, font, menu.DraftClock,
                menu.Page == LovePlusLplusToolMenu.PageKind.AlarmClock,
                (component, delta) => InvokeCurrent(stamp, () => ShiftClock(component, delta)));
            Footer("Lplus Tool Clock Back", "返回", false, menu.Back);
            Footer("Lplus Tool Clock Apply", "确定", true, menu.ConfirmClock);
        }
        private void ShiftClock(int component, int delta)
        {
            var at = menu.DraftClock; var hour = at.Hour; var minute = at.Minute; var second = at.Second;
            if (component == 0) hour = (hour + delta + 24) % 24;
            else if (component == 1) minute = (minute + delta + 60) % 60;
            else second = (second + delta + 60) % 60;
            menu.SetClockFields(hour, minute, second);
        }
        private void RenderSos()
        {
            Label("Lplus SOS Confirmation", text(0x23, 12), 140, 15);
            Footer("Lplus SOS Cancel", "取消", false, () => menu.ConfirmSos(false));
            Footer("Lplus SOS Confirm", "确定", true, () => menu.ConfirmSos(true));
        }
        private LovePlusOptionMenuItem Row(string name, string value, Action action,
            Transform parent = null, bool navigation = true)
        {
            var stamp = generation;
            var item = LovePlusOptionMenuItem.CreateLplus(parent ?? body, font, name, value,
                () => InvokeCurrent(stamp, action), width: 218, height: RowHeight);
            item.Label.fontSize = 13;
            item.Label.alignByGeometry = true;
            item.Label.verticalOverflow = VerticalWrapMode.Overflow;
            item.Label.rectTransform.offsetMin = new Vector2(navigation ? 24 : 10, 3);
            item.Label.rectTransform.offsetMax = new Vector2(navigation ? -36 : -10, -1);
            SetLayout(item.gameObject, 218, RowHeight);
            if (navigation)
            {
                var arrow = NewRect(item.Label.transform.parent, "Lplus Row Navigation");
                arrow.anchorMin = arrow.anchorMax = new Vector2(1, .5f);
                arrow.anchoredPosition = new Vector2(-20.25f, 1.5f); arrow.sizeDelta = new Vector2(18, 18);
                var graphic = arrow.gameObject.AddComponent<LovePlusLplusMenuIndicator>();
                graphic.Configure(LovePlusLplusMenuIndicator.Kind.Navigation); graphic.raycastTarget = false;
            }
            return item;
        }
        private void AddSettingIndicator(LovePlusOptionMenuItem row, bool enabled)
        {
            var navigation = row.transform.Find("Option Menu Visual/Lplus Row Navigation");
            if (navigation != null) navigation.gameObject.SetActive(false);
            var rect = NewRect(row.Label.transform.parent, "Lplus Setting Indicator");
            rect.anchorMin = rect.anchorMax = new Vector2(1, .5f);
            rect.anchoredPosition = new Vector2(-20.25f, 1.5f); rect.sizeDelta = new Vector2(18, 18);
            var circle = rect.gameObject.AddComponent<LovePlusLplusMenuIndicator>();
            circle.Configure(enabled ? LovePlusLplusMenuIndicator.Kind.On : LovePlusLplusMenuIndicator.Kind.Off);
            circle.raycastTarget = false;
        }
        private LovePlusTexturedButton Footer(string name, string caption, bool alignRight, Action action)
        {
            var stamp = generation;
            var button = LovePlusTexturedButton.CreateArced(content.transform, font, name, caption,
                Vector2.zero, arcOnRight: !alignRight, onClick: () => InvokeCurrent(stamp, action));
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(alignRight ? 1 : 0, 0);
            rect.anchoredPosition = Vector2.zero;
            return button;
        }
        private void InvokeCurrent(int stamp, Action action)
        {
            if (disposed || menu.IsClosed || stamp != generation || !Root.activeInHierarchy) return;
            action(); Render();
        }
        private Text Label(string name, string value, float height, int fontSize, Transform parent = null)
        {
            var rect = NewRect(parent ?? body, name);
            SetLayout(rect.gameObject, 218, height);
            var label = rect.gameObject.AddComponent<Text>(); LovePlusFonts.Bind(label, font); label.text = value;
            label.color = Color.white; label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter; label.supportRichText = false; label.raycastTarget = false;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 10; label.resizeTextMaxSize = fontSize;
            var outline = rect.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, .6f);
            outline.effectDistance = new Vector2(.5f, -.5f);
            return label;
        }
        private static LayoutElement SetLayout(GameObject node, float width, float height)
        {
            var size = node.AddComponent<LayoutElement>();
            size.minWidth = 0; size.preferredWidth = width;
            size.minHeight = size.preferredHeight = height;
            return size;
        }
        private static RectTransform NewRect(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); return rect;
        }
        private static void Stretch(RectTransform rect, Vector2 minimum, Vector2 maximum)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = minimum; rect.offsetMax = maximum;
        }
        public void Dispose()
        {
            if (disposed) return; disposed = true; generation++; menu.Dispose();
            RetireButtons(Root);
            Root.SetActive(false); Destroy(Root);
        }
        private static void RetireButtons(GameObject root)
        {
            foreach(var button in root.GetComponentsInChildren<Button>(true))button.onClick.RemoveAllListeners();
        }
        private static void Destroy(GameObject node)
        { if (Application.isPlaying) UnityEngine.Object.Destroy(node); else UnityEngine.Object.DestroyImmediate(node); }
    }
}
