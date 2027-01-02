using System;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        // Same dimensions, captions, artwork and type as GalleryGirlButton's
        // approved Title-host heroine selector. No window or backing is added.
        private Button CreateContactHeroineItem(Transform parent, int girl, Action selected)
        {
            var icon = LovePlusResources.Load<Texture2D>(LovePlusGalleryMenuStyle.ResourceRoot +
                "Gallery_icon_" + new[] { "m", "r", "n" }[girl]);
            return LovePlusIconMenuItem.CreateTelephone(parent, uiFont, "Telephone Girl " + girl,
                new[] { "高岭 爱花", "小早川 凛子", "姊崎 宁宁" }[girl], icon,
                new Vector2(0, (1 - girl) * 54), selected, width: 218, height: 52, fontSize: 14);
        }

        private void CreateSelectionRows(GameObject page, int count, Func<int, string> label,
            int pageIndex, int pageSize, string title, string choicePrefix, Action<int> selected,
            Action previous, Action next, float footerHeight = 56,
            LovePlusChoiceStyle style = LovePlusChoiceStyle.Spacious,
            bool compactRightPagination = false)
        {
            var hasTitle = !string.IsNullOrEmpty(title);
            if (hasTitle)
            {
                var heading = AddText("Title", page.transform, title, 14, Ink,
                    new Vector2(0, -26), new Vector2(230, 28), TextAnchor.MiddleCenter);
                heading.rectTransform.anchorMin = heading.rectTransform.anchorMax = new Vector2(.5f, 1);
            }
            var viewport = LovePlusOriginalLayoutUi.Rect("Selection Viewport", page.transform,
                Vector2.zero, Vector2.zero);
            viewport.anchorMin = Vector2.zero; viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(6, footerHeight);
            viewport.offsetMax = new Vector2(-6, hasTitle ? -52 : -44);
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var first = pageIndex * pageSize;
            var rows = Math.Min(pageSize, count - first);
            var rowSize = LovePlusChoiceButton.ReferenceSize(style);
            if (style == LovePlusChoiceStyle.Compact)
            {
                Canvas.ForceUpdateCanvases();
                var availableWidth = viewport.rect.width > 12f ? viewport.rect.width - 10f : 218f;
                rowSize.x = Mathf.Clamp(availableWidth, 72f, 218f);
            }
            var rowHeight = rowSize.y + 6f;
            var content = LovePlusOriginalLayoutUi.Rect("Selection Rows", viewport,
                Vector2.zero, new Vector2(rowSize.x, Math.Max(0, rows) * rowHeight));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            scroll.content = content;
            for (var row = 0; row < rows; row++)
            {
                var choice = first + row + 1;
                var button = LovePlusChoiceButton.Create(content, uiFont, choicePrefix + choice,
                    label(choice), new Vector2(0, -(row + .5f) * rowHeight), () => selected(choice),
                    number: row + 1, style: style, size: rowSize);
                button.GetComponent<RectTransform>().anchorMin =
                    button.GetComponent<RectTransform>().anchorMax = new Vector2(.5f, 1);
            }
            if (rows == 0) AddText("Empty", viewport, "目前没有可选的项目。", 12, Ink,
                Vector2.zero, new Vector2(230, 50), TextAnchor.MiddleCenter);
            if (compactRightPagination)
            {
                if (previous != null) CompactRightPageButton(page.transform, "上一页", -70f, 3f, previous);
                if (next != null) CompactRightPageButton(page.transform, "下一页", -8f, 3f, next);
            }
            else
            {
                if (previous != null) SelectionPageButton(page.transform, "上一页", -62, footerHeight - 25, previous);
                if (next != null) SelectionPageButton(page.transform, "下一页", 62, footerHeight - 25, next);
            }
        }

        private void CompactRightPageButton(Transform parent, string label, float rightOffset, float bottomOffset, Action action)
        {
            var button = LovePlusTexturedButton.Create(parent, uiFont, label, label,
                new Vector2(rightOffset, bottomOffset), new Vector2(58, 26), action,
                fontSize: 11, padding: new RectOffset(2, 2, 1, 1));
            var rect = button.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        }

        private void SelectionPageButton(Transform parent, string label, float x, float y, Action action)
        {
            var button = LovePlusTexturedButton.Create(parent, uiFont, label, label,
                new Vector2(x, y), new Vector2(100, 30), action, fontSize: 11);
            button.GetComponent<RectTransform>().anchorMin = button.GetComponent<RectTransform>().anchorMax = new Vector2(.5f, 0);
        }

        private void CreateAppointmentCalendar(GameObject page, DateTime now, DateTime initial,
            LovePlusLoverCalendarPresentation presentation, Func<DateTime, bool> canChoose,
            Func<bool> ownsPage, Action<DateTime> choose, Action cancel = null, bool showConfirm = false)
        {
            now = now.Date;
            var firstMonth = new DateTime(now.Year, now.Month, 1);
            var lastDate = firstMonth.AddMonths(2).AddDays(-1);
            var calendarEnd = new DateTime(LovePlusLoverCalendarMonth.LastYear, 12, 31);
            if (lastDate > calendarEnd) lastDate = calendarEnd;
            var navigation = new LovePlusLoverCalendarMonth(initial >= now && initial <= lastDate ? initial : now,
                firstMonth, lastDate);
            var monthRoot = LovePlusOriginalLayoutUi.Rect("Invitation Calendar", page.transform,
                new Vector2(0, -LoverCalendarContentTop), new Vector2(256, LovePlusOriginalCalendarUi.Height));
            monthRoot.anchorMin = monthRoot.anchorMax = monthRoot.pivot = new Vector2(.5f, 1);
            var viewport = page.AddComponent<LoverCalendarViewport>();
            viewport.Initialize(monthRoot, null);
            viewport.SetHeights(LovePlusOriginalCalendarUi.Height, LovePlusOriginalCalendarUi.Height);
            Button confirm = null;
            if (cancel != null || showConfirm)
            {
                confirm = CreateTelephoneFooterButton(page.transform, "Confirm Date", true, ownsPage,
                    () => { if (canChoose(navigation.SelectedDate)) choose(navigation.SelectedDate); });
                confirm.interactable = canChoose(navigation.SelectedDate);
            }
            if (cancel != null)
            {
                CreateTelephoneFooterButton(page.transform, "Back Button", false, ownsPage, cancel);
            }
            var view = monthRoot.gameObject.AddComponent<LovePlusOriginalCalendarUi>();
            view.Initialize(uiFont, navigation, now,
                presentation.Resolve, date =>
                {
                    if (!ownsPage()) return;
                    if (confirm != null) confirm.interactable = canChoose(date);
                }, null, null, restricted: true, playSound: PlayUiSoundEffect,
                canChooseDate: canChoose);
            if (confirm == null) view.DateActivated += date =>
            {
                if (ownsPage() && canChoose(date)) choose(date);
            };
        }
    }
}
