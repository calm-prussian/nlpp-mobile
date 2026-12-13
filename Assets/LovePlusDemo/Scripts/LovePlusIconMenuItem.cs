using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusIconMenuItem : Button
    {
        public const float ReferenceWidth = 224;
        public const float ReferenceHeight = 56;
        public const float ReferenceRowSpacing = 48.5f;
        public const float MinimumWidth = 112;
        internal static readonly Vector2 PressOffset = new Vector2(2, -2);
        private static readonly Color NativeDisabledTint = new Color32(128, 128, 128, 255);

        private enum Style { Standard, Telephone, Compact }

        private RectTransform visual;
        private CanvasGroup visualOpacity;
        private Graphic[] availabilityGraphics;
        private Action<bool> setFramePressed;
        private Vector2 pressOffset;
        private float iconSize;
        private float iconScale = 1;
        private LovePlusHighDefinitionUiRawImage icon;
        private Texture[] iconFrames = Array.Empty<Texture>();
        private double animationStart;
        private float secondsPerFrame;
        private bool selected;

        public Text Label { get; private set; }
        public RectTransform IconTransform => icon.rectTransform;

        internal void SetSelected(bool value)
        {
            selected = value;
            DoStateTransition(currentSelectionState, true);
        }

        public void SetIconScale(float scale)
        {
            if (scale <= 0 || float.IsNaN(scale) || float.IsInfinity(scale))
                throw new ArgumentOutOfRangeException(nameof(scale));
            iconScale = scale;
            ApplyIcon(icon.texture);
        }

        public void SetCompactIconFillsBadge(bool fillsBadge)
        {
            var frame = visual.GetComponent<LovePlusCompactIconMenuFrame>();
            if (frame == null) throw new InvalidOperationException("This item is not compact.");
            frame.Initialize(!fillsBadge);
            iconSize = fillsBadge ? 34 : 16;
            icon.uvRect = fillsBadge ? new Rect(0, 0, 1, 1) : new Rect(0, 1f / 18, 1, 17f / 18);
            icon.rectTransform.anchoredPosition = new Vector2(fillsBadge ? 17.5f : LovePlusCompactIconMenuFrame.IconX,
                -LovePlusCompactIconMenuFrame.IconDepth);
            PlaceCompactLabel(Label.rectTransform, fillsBadge);
            ApplyIcon(icon.texture);
        }

        public static LovePlusIconMenuItem Create(Transform parent, Font font, string name, string label,
            Texture icon, Vector2 position, Action onClick, float width = ReferenceWidth)
            => Build(parent, font, name, label, icon, position, onClick, width, Style.Standard);

        public static LovePlusIconMenuItem CreateTelephone(Transform parent, Font font, string name, string label,
            Texture icon, Vector2 position, Action onClick, float width = ReferenceWidth, Rect? iconUvRect = null,
            float height = LovePlusTelephoneMenuFrame.DefaultHeight, int fontSize = 16)
        {
            if (!(height > 15) || float.IsInfinity(height)) throw new ArgumentOutOfRangeException(nameof(height));
            if (fontSize <= 0) throw new ArgumentOutOfRangeException(nameof(fontSize));
            return Build(parent, font, name, label, icon, position, onClick, width, Style.Telephone,
                iconUvRect: iconUvRect, telephoneHeight: height, fontSize: fontSize);
        }

        public static LovePlusIconMenuItem CreateCompact(Transform parent, Font font, string name, string label,
            Texture icon, Vector2 position, Action onClick, float width = 102, bool iconFillsBadge = false,
            Rect? iconUvRect = null)
            => Build(parent, font, name, label, icon, position, onClick, width, Style.Compact, iconFillsBadge, iconUvRect);

        private static LovePlusIconMenuItem Build(Transform parent, Font font, string name, string label,
            Texture icon, Vector2 position, Action onClick, float width, Style style, bool iconFillsBadge = false,
            Rect? iconUvRect = null, float telephoneHeight = LovePlusTelephoneMenuFrame.ReferenceHeight, int? fontSize = null)
        {
            var compact = style == Style.Compact;
            var minimumWidth = compact ? 76 : MinimumWidth;
            if (float.IsNaN(width) || float.IsInfinity(width) || width < minimumWidth)
                throw new ArgumentOutOfRangeException(nameof(width));
            if (iconUvRect is Rect crop && !(crop.width > 0 && crop.height > 0 &&
                    crop.xMin >= 0 && crop.yMin >= 0 && crop.xMax <= 1 && crop.yMax <= 1))
                throw new ArgumentOutOfRangeException(nameof(iconUvRect));

            var rect = NewRect(parent, name);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(width, style == Style.Telephone ? telephoneHeight : compact ? 38 : ReferenceHeight);
            var telephoneScale = telephoneHeight / LovePlusTelephoneMenuFrame.ReferenceHeight;
            var hitArea = rect.gameObject.AddComponent<Image>();
            hitArea.color = Color.clear;

            var visual = NewRect(rect, "Icon Menu Visual");
            Stretch(visual, Vector2.zero, Vector2.zero);
            Action<bool> setFramePressed;
            Vector2 iconPosition;
            Vector2 pressOffset;
            switch (style)
            {
                case Style.Telephone:
                    var telephone = visual.gameObject.AddComponent<LovePlusTelephoneMenuFrame>();
                    telephone.raycastTarget = false;
                    setFramePressed = telephone.SetPressed;
                    iconPosition = new Vector2(LovePlusTelephoneMenuFrame.IconX, -LovePlusTelephoneMenuFrame.IconDepth * telephoneScale);
                    pressOffset = PressOffset;
                    AddTelephonePattern(visual, width, telephoneScale);
                    break;
                case Style.Compact:
                    var shortFrame = visual.gameObject.AddComponent<LovePlusCompactIconMenuFrame>();
                    shortFrame.raycastTarget = false;
                    shortFrame.Initialize(!iconFillsBadge);
                    setFramePressed = shortFrame.SetPressed;
                    iconPosition = new Vector2(iconFillsBadge ? 17.5f : LovePlusCompactIconMenuFrame.IconX,
                        -LovePlusCompactIconMenuFrame.IconDepth);
                    pressOffset = new Vector2(0, -1);
                    break;
                default:
                    var frame = visual.gameObject.AddComponent<LovePlusIconMenuFrame>();
                    frame.raycastTarget = false;
                    setFramePressed = frame.SetPressed;
                    iconPosition = new Vector2(LovePlusIconMenuFrame.IconX, -LovePlusIconMenuFrame.IconDepth) *
                        LovePlusIconMenuFrame.ReferenceScale;
                    pressOffset = PressOffset;
                    break;
            }

            var iconRect = NewRect(visual, "Icon");
            iconRect.anchorMin = iconRect.anchorMax = new Vector2(0, 1);
            iconRect.anchoredPosition = iconPosition;
            var image = iconRect.gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            if (iconUvRect.HasValue) image.uvRect = iconUvRect.Value;
            image.PreserveMappedAspect = true;
            image.raycastTarget = false;

            var labelRect = NewRect(visual, "Label");
            if (compact) PlaceCompactLabel(labelRect, iconFillsBadge);
            else if (style == Style.Standard)
                Stretch(labelRect, new Vector2(LovePlusIconMenuFrame.LabelStart, 15.7f * LovePlusIconMenuFrame.ReferenceScale),
                    new Vector2(-LovePlusIconMenuFrame.LabelEndInset, -9.0f * LovePlusIconMenuFrame.ReferenceScale));
            else Stretch(labelRect, new Vector2(22, 14 * telephoneScale), new Vector2(-22, -9 * telephoneScale));
            var text = labelRect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label;
            text.fontSize = fontSize ?? (compact ? 15 : 16);
            text.alignment = TextAnchor.MiddleCenter;
            text.alignByGeometry = true;
            text.supportRichText = false;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = Math.Min(10, text.fontSize);
            text.resizeTextMaxSize = text.fontSize;
            text.color = style == Style.Standard ? new Color32(60, 60, 60, 255) : new Color32(34, 34, 34, 255);
            text.raycastTarget = false;

            var item = rect.gameObject.AddComponent<LovePlusIconMenuItem>();
            item.visual = visual;
            item.visualOpacity = visual.gameObject.AddComponent<CanvasGroup>();
            item.setFramePressed = setFramePressed;
            item.pressOffset = pressOffset;
            item.iconSize = compact ? (iconFillsBadge ? 34 : 16) :
                style == Style.Standard ? 35.5f * LovePlusIconMenuFrame.ReferenceScale : 32 * telephoneScale;
            item.icon = image;
            item.Label = text;
            item.targetGraphic = hitArea;
            item.transition = Transition.None;
            item.SetIcon(icon);
            if (style == Style.Standard) item.UseNativeDisabledTint();
            else item.DoStateTransition(item.currentSelectionState, true);
            if (onClick != null)
                item.onClick.AddListener(() =>
                {
                    if (item != null && item.IsActive() && item.IsInteractable()) onClick();
                });
            return item;
        }

        private static void AddTelephonePattern(RectTransform visual, float width, float heightScale)
        {
            var texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/MiniGame/game_icon_plus_RGBA4_NEW");
            if (texture == null) return;
            // Use the source's visible texel bounds and keep the pattern clear
            // of the medallion and the curved end.
            var pattern = NewRect(visual, "Telephone Pattern");
            pattern.anchoredPosition = new Vector2(23.5f, 2.5f * heightScale);
            const float visibleWidth = 83;
            pattern.sizeDelta = new Vector2(visibleWidth, texture.height) *
                Mathf.Min(33f * heightScale / texture.height, (width - 79) / visibleWidth);
            var image = pattern.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.uvRect = new Rect(0, 0, visibleWidth / texture.width, 1);
            image.raycastTarget = false;
        }

        public void SetIcon(Texture texture)
        {
            iconFrames = Array.Empty<Texture>();
            ApplyIcon(texture);
        }

        internal void UseNativeDisabledTint()
        {
            availabilityGraphics = visual.GetComponentsInChildren<Graphic>(true);
            DoStateTransition(currentSelectionState, true);
        }

        public void SetIconFrames(IReadOnlyList<Texture> frames, float interval = .4f)
        {
            if (frames == null) throw new ArgumentNullException(nameof(frames));
            if (interval <= 0 || float.IsNaN(interval) || float.IsInfinity(interval))
                throw new ArgumentOutOfRangeException(nameof(interval));
            var copy = new Texture[frames.Count];
            for (var i = 0; i < copy.Length; i++) copy[i] = frames[i];
            iconFrames = copy;
            secondsPerFrame = interval;
            RestartAnimation();
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (iconFrames.Length > 0) RestartAnimation();
        }

        private void Update()
        {
            if (iconFrames.Length < 2) return;
            var elapsed = Time.unscaledTimeAsDouble - animationStart;
            var index = (int)(Math.Floor(elapsed / secondsPerFrame) % iconFrames.Length);
            if (icon.texture != iconFrames[index]) ApplyIcon(iconFrames[index]);
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            if (visual == null) return;
            var pressed = state == SelectionState.Pressed;
            visual.anchoredPosition = pressed ? pressOffset : Vector2.zero;
            setFramePressed(pressed || selected);
            var disabled = state == SelectionState.Disabled;
            if (availabilityGraphics == null)
            {
                visualOpacity.alpha = disabled ? .55f : 1f;
                return;
            }

            // Myroom availability acts dim the pane RGB and retain its alpha.
            visualOpacity.alpha = 1f;
            var tint = disabled ? NativeDisabledTint : Color.white;
            foreach (var graphic in availabilityGraphics)
                graphic.canvasRenderer.SetColor(tint);
        }

        private void RestartAnimation()
        {
            animationStart = Time.unscaledTimeAsDouble;
            ApplyIcon(iconFrames.Length == 0 ? null : iconFrames[0]);
        }

        private void ApplyIcon(Texture texture)
        {
            icon.texture = texture;
            icon.enabled = texture != null;
            if (texture == null) return;
            var size = new Vector2(texture.width * icon.uvRect.width, texture.height * icon.uvRect.height);
            icon.rectTransform.sizeDelta = size * (iconSize * iconScale / Mathf.Max(size.x, size.y));
        }

        private static RectTransform NewRect(Transform parent, string name)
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

        private static void PlaceCompactLabel(RectTransform rect, bool iconFillsBadge)
        {
            var start = iconFillsBadge ? 36.5f : LovePlusCompactIconMenuFrame.LabelStart;
            Stretch(rect, new Vector2(start, 8), new Vector2(-LovePlusCompactIconMenuFrame.LabelEndInset, -7));
        }
    }
}
