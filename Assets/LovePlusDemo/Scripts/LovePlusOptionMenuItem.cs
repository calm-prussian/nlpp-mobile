using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Option menu row with a geometric frame and dynamic label.</summary>
    public sealed class LovePlusOptionMenuItem : Button
    {
        private const float FrameHeight = 44;
        private const float MinimumWidth = 30;
        public const int PatternedFontSize = 13;
        public const float PatternedRowSpacing = 48;

        /// <summary>Centered stack with the shared 44-high row and 4-unit gap.</summary>
        public static Vector2 PatternedRowPosition(int index, int count, float centerY = 0)
        {
            if (count <= 0 || index < 0 || index >= count) throw new ArgumentOutOfRangeException(nameof(index));
            return new Vector2(0, centerY + ((count - 1) * .5f - index) * PatternedRowSpacing);
        }

        private enum Style { Plain, Mail, DataPlate, Classic, Lplus }

        private RectTransform visual;
        private Graphic frame;
        private LovePlusMailMenuPattern pattern;
        private Graphic dataPlateHighlight;
        private RawImage imagePattern;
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

        public static LovePlusOptionMenuItem Create(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, float width = 218, TextAnchor alignment = TextAnchor.MiddleLeft,
            float height = FrameHeight)
            => Build(parent, font, name, label, position, onClick, width, alignment, Style.Plain, heightOverride: height);

        public static LovePlusOptionMenuItem CreateLplus(Transform parent, Font font, string name, string label,
            Action onClick, float width = 218, float height = 36)
            => Build(parent, font, name, label, Vector2.zero, onClick, width, TextAnchor.MiddleLeft,
                Style.Lplus, heightOverride: height);

        /// <summary>Plain option geometry with a sampled interior pattern, keeping hit area and press feedback shared.</summary>
        public static LovePlusOptionMenuItem CreatePatterned(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, float width = 218, TextAnchor alignment = TextAnchor.MiddleCenter,
            Texture pattern = null, Rect? patternUv = null, float height = FrameHeight)
        {
            var useRoomPattern = pattern == null;
            var source = patternUv ?? (useRoomPattern ? new Rect(10f / 218, 11f / 44, 198f / 218, 30f / 44)
                : new Rect(0, 0, 1, 1));
            if (!(source.width > 0 && source.height > 0 && source.xMin >= 0 && source.yMin >= 0 &&
                source.xMax <= 1 && source.yMax <= 1)) throw new ArgumentOutOfRangeException(nameof(patternUv));
            var item = Create(parent, font, name, label, position, onClick, width, alignment, height);
            if (useRoomPattern) pattern = LovePlus.Content.LovePlusResources.Load<Texture2D>(
                "LovePlusDemo/UI/Todo/Quest_Btn01_base");
            var inset = height / FrameHeight;
            var patternRect = NewRect("Interior Pattern", item.visual);
            Stretch(patternRect, new Vector2(10, 10 * inset), new Vector2(-10, -3 * inset));
            patternRect.SetAsFirstSibling();
            var image = patternRect.gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = pattern;
            image.raycastTarget = false;
            patternRect.gameObject.AddComponent<LovePlusTextureCover>().Configure(source);
            item.imagePattern = image;
            item.Label.fontSize = item.Label.resizeTextMaxSize = PatternedFontSize;
            item.Label.alignByGeometry = true;
            item.Label.rectTransform.anchoredPosition = new Vector2(0, 3.5f * inset);
            item.RefreshSkin(item.currentSelectionState);
            return item;
        }

        public static LovePlusOptionMenuItem CreateMail(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, float width = 200, TextAnchor alignment = TextAnchor.MiddleLeft)
            => Build(parent, font, name, label, position, onClick, width, alignment, Style.Mail);

        public static LovePlusOptionMenuItem CreateDataPlate(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, float width = 196, TextAnchor alignment = TextAnchor.MiddleLeft)
            => Build(parent, font, name, label, position, onClick, width, alignment, Style.DataPlate);

        public static LovePlusOptionMenuItem CreateClassic(Transform parent, Font font, string name, string label,
            Vector2 position, LovePlusClassicMenuStyle style, Action onClick = null, float? width = null)
        {
            var reference = LovePlusClassicMenuFrame.ReferenceSize(style);
            return Build(parent, font, name, label, position, onClick, width ?? reference.x,
                TextAnchor.MiddleCenter, Style.Classic, style);
        }

        private static LovePlusOptionMenuItem Build(Transform parent, Font font, string name, string label,
            Vector2 position, Action onClick, float width, TextAnchor alignment, Style style,
            LovePlusClassicMenuStyle classicStyle = default, float? heightOverride = null)
        {
            var minimumWidth = MinimumWidth;
            if (style == Style.Classic)
            {
                var inset = LovePlusClassicMenuFrame.FaceInsets(classicStyle);
                minimumWidth = Mathf.Max(minimumWidth, inset.x + inset.z + 16);
            }
            if (width < minimumWidth || float.IsNaN(width) || float.IsInfinity(width))
                throw new ArgumentOutOfRangeException(nameof(width));
            if (alignment != TextAnchor.MiddleLeft && alignment != TextAnchor.MiddleCenter)
                throw new ArgumentOutOfRangeException(nameof(alignment));

            var rect = NewRect(name, parent);
            rect.anchoredPosition = position;
            var height = heightOverride ?? (style switch
            {
                Style.Mail => LovePlusMailMenuFrame.ReferenceHeight,
                Style.DataPlate => 40,
                Style.Classic => LovePlusClassicMenuFrame.ReferenceSize(classicStyle).y,
                _ => FrameHeight
            });
            if (height <= 0 || float.IsNaN(height) || float.IsInfinity(height))
                throw new ArgumentOutOfRangeException(nameof(heightOverride));
            rect.sizeDelta = new Vector2(width, height);
            // Keep the hit rectangle fixed while the complete face moves on press.
            var hitArea = rect.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;
            var visual = NewRect("Option Menu Visual", rect);
            Stretch(visual, Vector2.zero, Vector2.zero);
            Graphic frame = style switch
            {
                Style.Mail => visual.gameObject.AddComponent<LovePlusMailMenuFrame>(),
                Style.DataPlate => visual.gameObject.AddComponent<LovePlusRoundedRectGraphic>(),
                Style.Classic => visual.gameObject.AddComponent<LovePlusClassicMenuFrame>(),
                Style.Lplus => visual.gameObject.AddComponent<LovePlusLplusMenuFrame>(),
                _ => visual.gameObject.AddComponent<LovePlusOptionMenuFrame>()
            };
            if (frame is LovePlusClassicMenuFrame classic)
            {
                classic.Initialize(classicStyle);
                hitArea.raycastTarget = onClick != null;
            }
            frame.raycastTarget = false;
            LovePlusMailMenuPattern pattern = null;
            if (style == Style.Mail)
            {
                var patternRect = NewRect("Centered Pattern", visual);
                Stretch(patternRect, Vector2.zero, Vector2.zero);
                pattern = patternRect.gameObject.AddComponent<LovePlusMailMenuPattern>();
                pattern.Initialize();
            }

            LovePlusRoundedRectGraphic dataPlateHighlight = null;
            if (style == Style.DataPlate)
            {
                var highlightRect = NewRect("Selection Edge Highlight", visual);
                highlightRect.anchorMin = new Vector2(1, 0);
                highlightRect.anchorMax = Vector2.one;
                highlightRect.offsetMin = new Vector2(-3, 7);
                highlightRect.offsetMax = new Vector2(-2, -7);
                dataPlateHighlight = highlightRect.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                dataPlateHighlight.Configure(0);
                dataPlateHighlight.color = new Color32(157, 242, 242, 255);
                dataPlateHighlight.raycastTarget = false;
            }

            var labelRect = NewRect("Label", visual);
            var labelBottom = style == Style.Mail ? 5 : style == Style.DataPlate ? 1 : 7;
            if (style == Style.Classic)
            {
                var inset = LovePlusClassicMenuFrame.FaceInsets(classicStyle);
                Stretch(labelRect, new Vector2(inset.x + 4, inset.y), new Vector2(-inset.z - 4, -inset.w));
            }
            else Stretch(labelRect, new Vector2(18, labelBottom), new Vector2(-18, -1));
            var text = labelRect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label;
            text.fontSize = style == Style.Mail ? 12 : 14;
            text.alignment = alignment;
            text.supportRichText = false;
            text.raycastTarget = false;

            var item = rect.gameObject.AddComponent<LovePlusOptionMenuItem>();
            item.visual = visual;
            item.frame = frame;
            item.pattern = pattern;
            item.dataPlateHighlight = dataPlateHighlight;
            item.Label = text;
            item.targetGraphic = frame;
            item.transition = Transition.None;
            if (style == Style.Classic && onClick == null)
                item.navigation = new Navigation { mode = Navigation.Mode.None };
            item.RefreshSkin(item.currentSelectionState);
            if (onClick != null)
            {
                item.onClick.AddListener(() =>
                {
                    if (item != null && item.IsActive() && item.IsInteractable()) onClick();
                });
            }
            return item;
        }

        protected override void DoStateTransition(SelectionState state, bool instant) => RefreshSkin(state);

        private void RefreshSkin(SelectionState state)
        {
            if (frame == null) return;
            var disabled = state == SelectionState.Disabled;
            frame.color = new Color(1, 1, 1, disabled && !(frame is LovePlusLplusMenuFrame) ? .55f : 1);
            var pressed = state == SelectionState.Pressed;
            visual.anchoredPosition = pressed ? LovePlusIconMenuItem.PressOffset : Vector2.zero;
            var highlighted = !disabled && (selected || pressed);
            if (frame is LovePlusMailMenuFrame mailFrame)
            {
                mailFrame.SetHighlighted(highlighted);
                pattern.SetHighlighted(highlighted);
                pattern.color = frame.color;
            }
            else if (frame is LovePlusRoundedRectGraphic dataPlate)
            {
                // The original Efe asset overlays the white plate with a cyan ring.
                var border = highlighted ? new Color32(113, 255, 255, 255) : new Color32(208, 208, 208, 255);
                border.a = (byte)Mathf.RoundToInt(255 * frame.color.a);
                dataPlate.ConfigureBorder(6, 3, border, newEdgeFeather: .65f);
                dataPlateHighlight.enabled = highlighted;
            }
            else if (frame is LovePlusClassicMenuFrame classicFrame) classicFrame.SetHighlighted(highlighted);
            else if (frame is LovePlusLplusMenuFrame lplusFrame) lplusFrame.SetHighlighted(highlighted);
            else ((LovePlusOptionMenuFrame)frame).SetHighlighted(highlighted);
            if (imagePattern != null) imagePattern.color = frame.color;
            Label.color = frame is LovePlusLplusMenuFrame
                ? (disabled ? new Color32(176, 176, 176, 255) : Color.white)
                : (disabled ? new Color32(110, 110, 110, 255) : new Color32(34, 34, 34, 255));
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, Vector2 offsetMin, Vector2 offsetMax)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
        }
    }
}
