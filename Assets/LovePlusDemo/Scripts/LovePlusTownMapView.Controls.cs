using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusTownMapView
    {
        private const string MapArt = "LovePlusDemo/UI/TownMap/";
        // Native 598e44/598fb4 cycle is ALL, NPC, OFF, AUTO; texture order differs.
        private static readonly string[] FilterArt = { "Btn_Change_Obj01", "Btn_Change_Obj03", "Btn_Change_Obj04", "Btn_Change_Obj02" };
        private RectTransform listControl;
        private RectTransform filterControl;
        private RawImage filterIcon;
        private GameObject listCloseIcon;
        private GameObject placeListOverlay;
        public bool HasPlaceList => placeListOverlay != null;

        public void CreateAreaShortcut(string label, int destination, Action action)
        {
            var button = LovePlusStandardButton.Create(chrome, font, "Town Map Area " + destination, label,
                new Vector2(-8, -6), new Vector2(68, 28), action);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1, 1);
            controls.Add(rect);
        }

        public void BuildRegionControls(int filter, Action toggleList, Action cycleFilter)
        {
            listControl = MapControl("Town Map List", false, "Btn_List00", toggleList, out _);
            var listIcon = listControl.Find("Visual/Icon").GetComponent<LovePlusHighDefinitionUiRawImage>();
            listIcon.uvRect = new Rect(6f / 40, 3f / 40, 29f / 40, 33f / 40);
            listIcon.rectTransform.sizeDelta = new Vector2(32, 36);
            listIcon.PreserveMappedAspect = true;
            listCloseIcon = MapTexture(listIcon.transform.parent, "List Close State", "Btn_List00_Obj", new Vector2(9, 12), new Vector2(16, 16)).gameObject;
            listCloseIcon.SetActive(false);
            if (cycleFilter == null) return;
            filterControl = MapControl("Town Map Filter", true, FilterArt[filter], () => AnimateFilterChange(cycleFilter), out filterIcon);
            filterControl.GetComponent<Button>().transition = Selectable.Transition.None;
            ConfigureFilterMotion(filter);
        }

        private RectTransform MapControl(string name, bool right, string texture, Action action, out RawImage icon)
        {
            var rect = Rect(name, chrome, new Vector2(right ? -4 : 4, 0), new Vector2(right ? 64 : 40, 32));
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(right ? 1 : 0, 1);
            var hit = rect.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            // Scale artwork and its state/arrow children together; retain the touch target.
            var visual = Rect("Visual", rect, Vector2.zero, Vector2.zero);
            visual.localScale = Vector3.one * .7f;
            icon = MapTexture(visual, "Icon", texture, Vector2.zero, new Vector2(40, 40));
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = icon;
            var colors = button.colors; colors.pressedColor = new Color(.7f, .9f, 1); colors.fadeDuration = 0;
            button.colors = colors; button.onClick.AddListener(() => action?.Invoke());
            controls.Add(rect);
            return rect;
        }

        public void SetSpeechFilter(int filter)
        {
            if (filterIcon == null) return;
            filterIcon.texture = LovePlusResources.Load<Texture2D>(MapArt + FilterArt[filter]);
            // Original alpha rectangles, cropped into one fixed centered 34x34 logical box.
            filterIcon.uvRect = filter == 3 ? new Rect(3f / 40, 3f / 40, 35f / 40, 36f / 40)
                : new Rect((filter == 2 ? 4f : 3f) / 40, 3f / 40, 34f / 40, 34f / 40);
            filterIcon.rectTransform.sizeDelta = new Vector2(34, 34);
        }

        public void ShowPlaceList(IReadOnlyList<string> names, Action<int> choose, Action<IReadOnlyList<int>> presented)
        {
            ClosePlaceList(); ClearSelection();
            var overlay = Rect("Town Map Place List Overlay", chrome, Vector2.zero, Vector2.zero);
            Stretch(overlay); placeListOverlay = overlay.gameObject;
            var owner = placeListOverlay;
            bool IsCurrentList() => owner != null && owner.activeInHierarchy && ReferenceEquals(placeListOverlay, owner);
            var outside = overlay.gameObject.AddComponent<Image>(); outside.color = Color.clear;
            var dismiss = overlay.gameObject.AddComponent<Button>(); dismiss.transition = Selectable.Transition.None;
            dismiss.onClick.AddListener(() => { if (IsCurrentList()) ClosePlaceList(); });
            var originalWidth = Mathf.Min(224, chrome.rect.width - 16);
            var originalRowHeight = (originalWidth - 24) * 44 / 188;
            var originalHeight = Mathf.Min(Mathf.Min(names.Count, 5) * (originalRowHeight + 4) + 12, chrome.rect.height - 108);
            var width = originalWidth * .6f;
            var rowWidth = width - 14.4f;
            var rowHeight = rowWidth * 44 / 188;
            var pitch = rowHeight + 2;
            var contentHeight = Mathf.Max(8, names.Count * pitch);
            var height = originalHeight * .6f;
            var panel = Rect("Town Map Place List", overlay, new Vector2((chrome.rect.width - originalWidth) / 2, -36), new Vector2(width, height));
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0, 1);
            LovePlusMyroomActionList.Frame(panel);
            panel.gameObject.AddComponent<CanvasGroup>().alpha = 1;
            var viewport = Rect("List Viewport", panel, Vector2.zero, Vector2.zero);
            Stretch(viewport); viewport.offsetMin = new Vector2(5, 6); viewport.offsetMax = new Vector2(-7, -6);
            viewport.gameObject.AddComponent<RectMask2D>();
            var viewportHit = viewport.gameObject.AddComponent<Image>(); viewportHit.color = Color.clear;
            var content = Rect("List Items", viewport, Vector2.zero, new Vector2(rowWidth, contentHeight));
            content.anchorMin = content.anchorMax = content.pivot = new Vector2(.5f, 1);
            var rows = new List<RectTransform>();
            for (var i = 0; i < names.Count; i++)
            {
                var index = i;
                var row = LovePlusMyroomActionList.Row(content, font, "Town Map Place Row " + i, names[i],
                    new Vector2(0, -4 - i * pitch), new Vector2(rowWidth, rowHeight), () =>
                    {
                        if (!IsCurrentList()) return;
                        ClosePlaceList();
                        choose?.Invoke(index);
                    });
                rows.Add(row);
            }
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content; scroll.viewport = viewport; scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            var scrolling = contentHeight > height - 12;
            scroll.vertical = scrolling;
            if (scrolling) scroll.verticalScrollbar = ListScrollbar(panel);
            var shown = new HashSet<int>();
            void NotifyPresented()
            {
                if (!IsCurrentList()) return;
                var visible = new List<int>();
                for (var i = 0; i < rows.Count; i++)
                {
                    if (shown.Contains(i) || !RectIn(rows[i], viewport).Overlaps(viewport.rect)) continue;
                    shown.Add(i); visible.Add(i);
                }
                if (visible.Count > 0) presented?.Invoke(visible);
            }
            scroll.onValueChanged.AddListener(_ => NotifyPresented());
            if (listCloseIcon != null) listCloseIcon.SetActive(true);
            // The native controls remain clickable above the outside-dismiss surface.
            listControl?.SetAsLastSibling(); filterControl?.SetAsLastSibling();
            Canvas.ForceUpdateCanvases(); NotifyPresented();
        }

        private static Scrollbar ListScrollbar(RectTransform panel)
        {
            var track = Rect("List Scrollbar", panel, Vector2.zero, Vector2.zero);
            track.anchorMin = new Vector2(1, 0); track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(-7, 7); track.offsetMax = new Vector2(-3, -7);
            var background = track.gameObject.AddComponent<Image>(); background.color = new Color(0, 0, 0, .18f);
            var handle = Rect("Handle", track, Vector2.zero, Vector2.zero); Stretch(handle);
            var thumb = handle.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            thumb.ConfigureBorder(2, .5f, Border); thumb.color = Color.white;
            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop; scrollbar.handleRect = handle; scrollbar.targetGraphic = thumb;
            return scrollbar;
        }

        public void ClosePlaceList()
        {
            if (listCloseIcon != null) listCloseIcon.SetActive(false);
            if (placeListOverlay == null) return;
            placeListOverlay.SetActive(false); Destroy(placeListOverlay); placeListOverlay = null;
        }

        private static RawImage MapTexture(Transform parent, string name, string texture, Vector2 position, Vector2 size)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(MapArt + texture); image.raycastTarget = false;
            return image;
        }
    }
}
