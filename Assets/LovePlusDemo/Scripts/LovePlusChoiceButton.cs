using System;
using System.Globalization;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public enum LovePlusChoiceStyle { Spacious, Compact }

    /// <summary>Numbered choices with independent text and dimensions; the entire skin is UI geometry.</summary>
    public sealed class LovePlusChoiceButton : Button
    {
        private LovePlusChoiceGraphic frame;
        private RectTransform visual;
        private RectTransform badge;
        private bool selected;
        private int? number;

        public Text Label { get; private set; }
        public Text NumberLabel { get; private set; }
        public LovePlusChoiceStyle Style { get; private set; }
        public bool Selected
        {
            get => selected;
            set { selected = value; RefreshSkin(currentSelectionState); }
        }

        /// <summary>One-based displayed number; null hides the badge and returns its space to the label.</summary>
        public int? Number
        {
            get => number;
            set
            {
                if (value.HasValue && value.Value < 1) throw new ArgumentOutOfRangeException(nameof(value));
                number = value;
                if (NumberLabel == null) return;
                NumberLabel.text = value?.ToString(CultureInfo.InvariantCulture) ?? "";
                badge.gameObject.SetActive(value.HasValue);
                frame.SetNumberVisible(value.HasValue);
                RefreshLayout();
            }
        }

        public static Vector2 ReferenceSize(LovePlusChoiceStyle style) => style switch
        {
            LovePlusChoiceStyle.Spacious => new Vector2(240, 56),
            LovePlusChoiceStyle.Compact => new Vector2(240, 34),
            _ => throw new ArgumentOutOfRangeException(nameof(style))
        };

        internal static Vector2 LabelHorizontalInsets(float height, LovePlusChoiceStyle style, bool numbered)
        {
            var compact = style == LovePlusChoiceStyle.Compact;
            var left = compact ? height * .65f : height * .23f + 14;
            var right = numbered
                ? compact ? LovePlusChoiceGraphic.BadgeDiameter(height, style) + height * .12f : height * .53f
                : height * .35f;
            return new Vector2(left, right);
        }

        public static LovePlusChoiceButton Create(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick = null, int? number = 1,
            LovePlusChoiceStyle style = LovePlusChoiceStyle.Spacious, Vector2? size = null,
            int? fontSize = null, bool autoFit = true, LovePlusFontRole fontRole = LovePlusFontRole.Story,
            Font labelFontOverride = null)
        {
            var reference = ReferenceSize(style);
            var dimensions = size ?? reference;
            if (!Valid(dimensions.x) || !Valid(dimensions.y) || dimensions.x < 72 || dimensions.y < 24)
                throw new ArgumentOutOfRangeException(nameof(size), "Choices require a finite width >= 72 and height >= 24.");
            if (fontSize.HasValue && fontSize.Value < 1) throw new ArgumentOutOfRangeException(nameof(fontSize));
            if (number.HasValue && number.Value < 1) throw new ArgumentOutOfRangeException(nameof(number));

            var rect = Child(parent, name);
            rect.anchoredPosition = position;
            rect.sizeDelta = dimensions;
            var button = rect.gameObject.AddComponent<LovePlusChoiceButton>();
            button.Style = style;
            button.visual = Child(rect, "Choice Visual");
            Stretch(button.visual);
            var frameRect = Child(button.visual, "Frame");
            Stretch(frameRect);
            button.frame = frameRect.gameObject.AddComponent<LovePlusChoiceGraphic>();
            button.frame.Initialize(style);
            var roundedSans = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/chill-round-f") ?? font;
            button.Label = CreateText(button.visual, "Label",
                labelFontOverride ?? (style == LovePlusChoiceStyle.Spacious ? roundedSans : null));
            button.badge = Child(button.visual, "Number Badge");
            button.NumberLabel = CreateText(button.badge, "Number", roundedSans);
            Stretch(button.NumberLabel.rectTransform);
            var labelSize = fontSize ?? 11;
            button.Label.fontSize = labelSize;
            button.Label.resizeTextForBestFit = autoFit;
            button.Label.resizeTextMinSize = Mathf.Min(8, labelSize);
            button.Label.resizeTextMaxSize = labelSize;
            button.Label.text = label ?? "";
            button.Label.alignment = TextAnchor.MiddleLeft;
            button.Label.fontStyle = FontStyle.Normal;
            button.NumberLabel.fontStyle = FontStyle.Bold;
            button.NumberLabel.fontSize = Mathf.Max(1, Mathf.RoundToInt(dimensions.y *
                (style == LovePlusChoiceStyle.Compact ? .48f : .2f)) - (style == LovePlusChoiceStyle.Compact ? 2 : 0));
            button.NumberLabel.resizeTextForBestFit = true;
            button.NumberLabel.resizeTextMinSize = Mathf.Min(6, button.NumberLabel.fontSize);
            button.NumberLabel.resizeTextMaxSize = button.NumberLabel.fontSize;
            button.NumberLabel.alignment = TextAnchor.MiddleCenter;
            button.NumberLabel.color = Color.white;
            if (style == LovePlusChoiceStyle.Spacious)
            {
                var weight = button.NumberLabel.gameObject.AddComponent<Outline>();
                weight.effectColor = Color.white;
                weight.effectDistance = new Vector2(.25f, -.25f);
                weight.useGraphicAlpha = true;
            }
            button.targetGraphic = button.frame;
            button.transition = Transition.None;
            button.Number = number;
            button.RefreshSkin(button.currentSelectionState);
            if (onClick != null) button.onClick.AddListener(() =>
            {
                if (button != null && button.IsActive() && button.IsInteractable()) onClick();
            });
            return button;

            Text CreateText(Transform owner, string childName, Font fixedFont)
            {
                var text = Child(owner, childName).gameObject.AddComponent<Text>();
                if (fixedFont != null) text.font = fixedFont;
                else LovePlusFonts.Bind(text, font, fontRole);
                text.alignByGeometry = false;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.supportRichText = false;
                text.raycastTarget = false;
                return text;
            }
        }

        protected override void OnRectTransformDimensionsChange()
        {
            base.OnRectTransformDimensionsChange();
            RefreshLayout();
        }

        protected override void DoStateTransition(SelectionState state, bool instant) => RefreshSkin(state);

        private void RefreshSkin(SelectionState state)
        {
            if (frame == null) return;
            var disabled = state == SelectionState.Disabled;
            frame.SetHighlighted(!disabled && (selected || state == SelectionState.Pressed));
            visual.anchoredPosition = !disabled && state == SelectionState.Pressed ? new Vector2(1, -1) : Vector2.zero;
            Label.color = disabled ? new Color32(154, 163, 163, 255) : new Color32(225, 236, 235, 255);
        }

        private void RefreshLayout()
        {
            if (Label == null || frame == null) return;
            var height = ((RectTransform)transform).rect.height;
            var diameter = LovePlusChoiceGraphic.BadgeDiameter(height, Style);
            var insets = LabelHorizontalInsets(height, Style, number.HasValue);
            Label.rectTransform.anchorMin = Vector2.zero;
            Label.rectTransform.anchorMax = Vector2.one;
            Label.rectTransform.offsetMin = new Vector2(insets.x, height * .12f);
            Label.rectTransform.offsetMax = new Vector2(-insets.y, -height * .12f);
            badge.anchorMin = badge.anchorMax = new Vector2(1, .5f);
            badge.pivot = new Vector2(.5f, .5f);
            badge.anchoredPosition = new Vector2(-LovePlusChoiceGraphic.BadgeRightOffset(height, Style), 0);
            badge.sizeDelta = Vector2.one * diameter;
            frame.SetVerticesDirty();
        }

        private static bool Valid(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        private static RectTransform Child(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
    }
}
