using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Small-radius button with a cropped pixel texture and configurable label insets.</summary>
    public sealed class LovePlusTexturedButton : Button
    {
        private const float BorderWidth = 3;
        private static readonly Color32 NormalBorder = new Color32(208, 208, 208, 255);
        private static readonly Color32 ArcedNormalBorder = new Color32(222, 222, 222, 255);
        public static readonly Color32 HighlightBorderColor = new Color32(119, 255, 255, 255);
        private Graphic frame;
        private LovePlusArcButtonGraphic arcFace;
        private Color32 pressedBorder = HighlightBorderColor;
        private RectTransform selectedShading;
        private CanvasGroup opacity;
        private bool selected;

        public Text Label { get; private set; }

        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                RefreshSkin(currentSelectionState);
            }
        }

        public static LovePlusTexturedButton Create(Transform parent, Font font, string name, string label,
            Vector2 position, Vector2 size, Action onClick, RectOffset padding = null, int fontSize = 13,
            string patternResource = null, bool showPattern = true)
            => Build(parent, font, name, label, position, size, onClick, padding, fontSize, patternResource, null, showPattern);

        public static LovePlusTexturedButton CreateArced(Transform parent, Font font, string name, string label,
            Vector2 position, bool arcOnRight, Action onClick, float height = LovePlusArcButtonGraphic.ReferenceHeight,
            string patternResource = null)
        {
            if (string.IsNullOrEmpty(label) || new System.Globalization.StringInfo(label).LengthInTextElements > 4 ||
                label.Contains('\n') || label.Contains('\r'))
                throw new ArgumentException("Arced buttons require a single line of one to four characters.", nameof(label));
            if (height <= 0 || float.IsNaN(height) || float.IsInfinity(height))
                throw new ArgumentOutOfRangeException(nameof(height));

            var scale = height / LovePlusArcButtonGraphic.ReferenceHeight;
            var size = new Vector2(LovePlusArcButtonGraphic.ReferenceWidth * scale, height);
            var curvedPadding = Mathf.RoundToInt(20 * scale);
            var straightPadding = Mathf.RoundToInt(4 * scale);
            var padding = arcOnRight ? new RectOffset(straightPadding, curvedPadding, 0, 0)
                : new RectOffset(curvedPadding, straightPadding, 0, 0);
            return Build(parent, font, name, label, position, size, onClick, padding,
                Mathf.Max(1, Mathf.RoundToInt(14 * scale)), patternResource, arcOnRight);
        }

        private static LovePlusTexturedButton Build(Transform parent, Font font, string name, string label,
            Vector2 position, Vector2 size, Action onClick, RectOffset padding, int fontSize,
            string patternResource, bool? arcOnRight, bool showPattern = true)
        {
            var rect = NewRect(name, parent);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            var opacity = rect.gameObject.AddComponent<CanvasGroup>();
            var face = NewRect("Face", rect);
            var inset = arcOnRight.HasValue ? 0 : BorderWidth;
            Inset(face, inset, inset, inset, inset);

            Graphic frame;
            LovePlusArcButtonGraphic arcFace = null;
            RectTransform shading = null;
            if (arcOnRight.HasValue)
            {
                var arcFrame = rect.gameObject.AddComponent<LovePlusArcButtonGraphic>();
                arcFrame.Initialize(arcOnRight.Value, false);
                frame = arcFrame;
                arcFace = face.gameObject.AddComponent<LovePlusArcButtonGraphic>();
                arcFace.Initialize(arcOnRight.Value, true);
                arcFace.raycastTarget = false;
                face.gameObject.AddComponent<Mask>();
            }
            else
            {
                var roundedFrame = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                roundedFrame.Configure(BorderWidth);
                frame = roundedFrame;
                face.gameObject.AddComponent<Image>().raycastTarget = false;
                shading = NewRect("Selected Shading", face);
                Inset(shading, 0, 0, 0, 0);
                AddShade("Top", 2f / 3f, 1, 221);
                AddShade("Middle", 1f / 3f, 2f / 3f, 238);
                shading.gameObject.SetActive(false);
            }

            if (showPattern)
            {
                var patternRect = NewRect("Pattern", face);
                Inset(patternRect, 0, 0, 0, 0);
                patternRect.gameObject.AddComponent<LovePlusTexturedButtonPattern>()
                    .Initialize(inset, patternResource, arcOnRight.HasValue);
            }

            padding ??= new RectOffset(3, 3, 2, 2);
            var labelRect = NewRect("Label", face);
            Inset(labelRect, padding.left, padding.right, padding.top, padding.bottom);
            var text = labelRect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label;
            text.fontSize = fontSize;
            text.alignment = TextAnchor.MiddleCenter;
            // Compact captions must survive fonts with line metrics taller than the padded text box.
            text.alignByGeometry = true;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = new Color32(34, 34, 34, 255);
            if (arcOnRight.HasValue) text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;

            var button = rect.gameObject.AddComponent<LovePlusTexturedButton>();
            button.Label = text;
            button.frame = frame;
            button.arcFace = arcFace;
            if (arcOnRight.HasValue)
                button.pressedBorder = arcOnRight.Value ? new Color32(117, 253, 253, 255) : new Color32(114, 255, 255, 255);
            button.selectedShading = shading;
            button.opacity = opacity;
            button.targetGraphic = frame;
            button.transition = Transition.None;
            button.RefreshSkin(button.currentSelectionState);
            if (onClick != null)
            {
                button.onClick.AddListener(() =>
                {
                    if (button != null && button.IsActive() && button.IsInteractable()) onClick();
                });
            }
            return button;

            void AddShade(string shadeName, float minY, float maxY, byte shade)
            {
                var band = NewRect(shadeName, shading);
                band.anchorMin = new Vector2(0, minY);
                band.anchorMax = new Vector2(1, maxY);
                band.offsetMin = band.offsetMax = Vector2.zero;
                var image = band.gameObject.AddComponent<Image>();
                image.color = new Color32(shade, shade, shade, 255);
                image.raycastTarget = false;
            }
        }

        protected override void DoStateTransition(SelectionState state, bool instant) => RefreshSkin(state);

        private void RefreshSkin(SelectionState state)
        {
            if (frame == null) return;
            var disabled = state == SelectionState.Disabled;
            var showSelected = !disabled && (selected || state == SelectionState.Pressed || state == SelectionState.Selected);
            var normalBorder = arcFace != null ? ArcedNormalBorder : NormalBorder;
            frame.color = showSelected ? pressedBorder : normalBorder;
            if (arcFace != null) arcFace.SetPressed(showSelected);
            if (selectedShading != null) selectedShading.gameObject.SetActive(showSelected);
            opacity.alpha = disabled ? .55f : 1;
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Inset(RectTransform rect, float left, float right, float top, float bottom)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}
