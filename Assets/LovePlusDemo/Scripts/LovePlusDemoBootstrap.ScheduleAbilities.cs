using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.Sprites;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        /// <summary>
        /// Shared portrait schedule view. The host supplies current abilities and,
        /// where supported, the deltas for its own mode.
        /// </summary>
        private sealed class ScheduleAbilityPanel
        {
            private const float MeterWidth = 110f;
            private const float MeterHeight = 36f;
            private const float GridGap = 4f;
            private const float PanelWidth = 232f;
            private const float PanelVerticalPadding = 4f;
            public const float Height =
                MeterHeight * 2f + GridGap + PanelVerticalPadding * 2f;
            private const float TrackCenterX = 17.5f;
            private const float TrackWidth = 70f;
            private const float TrackBorderHeight = 7f;
            private const float TrackHeight = 4f;
            private const float HeartRowCenterY = -11f;
            private const float HeartRowHeight = 7f;
            private const float HeartWidth = 8.5f;
            private const float HeartHeight = 7f;
            private const float HeartStep = 11.75f;
            private const float FirstHeartCenterX = -(LovePlusAbilityDisplay.HeartCount - 1) * HeartStep * 0.5f;
            private const float IndicatorX = 38f;
            private const float IndicatorY = 8.5f;
            private const float IndicatorScale = 0.6f;

            private readonly Image[] currentFills =
                new Image[LovePlusPlayerAbilityState.AbilityCount];
            private readonly Image[] projectedFills =
                new Image[LovePlusPlayerAbilityState.AbilityCount];
            private readonly Image[] decreaseFills =
                new Image[LovePlusPlayerAbilityState.AbilityCount];
            private readonly Image[,] hearts =
                new Image[LovePlusPlayerAbilityState.AbilityCount, LovePlusAbilityDisplay.HeartCount];
            private readonly LovePlusScheduleUpIndicator[] upIndicators =
                new LovePlusScheduleUpIndicator[LovePlusPlayerAbilityState.AbilityCount];

            public ScheduleAbilityPanel(LovePlusDemoBootstrap host, Transform parent, float topOffset, Image backdrop)
            {
                var meters = new[]
                {
                    (title: "运动", icon: "stat_icon_undo_1", heart: "Mv",
                        accent: new Color32(25, 119, 108, 255),
                        badgeTint: new Color32(50, 183, 183, 255),
                        fill: new Color(0.55f, 0.90f, 0.88f)),
                    (title: "知识", icon: "stat_icon_chishiki_1", heart: "Kw",
                        accent: new Color32(58, 117, 80, 255),
                        badgeTint: new Color32(97, 166, 3, 255),
                        fill: new Color(0.62f, 0.87f, 0.53f)),
                    (title: "感性", icon: "stat_icon_kansei_1", heart: "Sn",
                        accent: new Color32(150, 89, 12, 255),
                        badgeTint: new Color32(195, 152, 0, 255),
                        fill: new Color(0.96f, 0.80f, 0.36f)),
                    (title: "魅力", icon: "stat_icon_miryoku_1", heart: "Cm",
                        accent: new Color32(115, 76, 163, 255),
                        badgeTint: new Color32(178, 73, 178, 255),
                        fill: new Color(0.78f, 0.62f, 0.90f))
                };
                // A compact 2x2 block leaves the phone-height slack between the
                // status items and the schedule selectors.
                var abilityBlock = CreateTopAnchoredBlock(
                    "Ability Meters", parent, topOffset, Height);
                CreateGlass(abilityBlock, backdrop);
                var abilityColumnX =
                    (MeterWidth + GridGap) * 0.5f;
                var abilityRowY =
                    (MeterHeight + GridGap) * 0.5f;
                var heartMaterial = host.GetScheduleAbilityAlphaTintMaterial();
                for (var index = 0; index < LovePlusPlayerAbilityState.AbilityCount; index++)
                {
                    var meter = meters[index];
                    CreateMeter(
                        host,
                        heartMaterial,
                        abilityBlock,
                        index,
                        meter.title,
                        meter.icon,
                        meter.heart,
                        meter.accent,
                        meter.badgeTint,
                        meter.fill,
                        new Vector2(
                            index % 2 == 0 ? -abilityColumnX : abilityColumnX,
                            index < 2 ? abilityRowY : -abilityRowY));
                }
            }

            private static void CreateGlass(Transform parent, Image backdrop)
            {
                var size = new Vector2(PanelWidth, Height);
                var panel = CreateRectObject("Ability Panel", parent);
                SetRect((RectTransform)panel.transform, Vector2.zero, size);
                var shape = panel.AddComponent<LovePlusRoundedRectGraphic>();
                shape.Configure(7f);
                shape.raycastTarget = false;
                panel.AddComponent<Mask>().showMaskGraphic = false;

                if (backdrop != null)
                {
                    var blur = CreateRectObject("Blurred Room", panel.transform).AddComponent<ScheduleGlassImage>();
                    blur.Initialize(backdrop);
                }
                AddSolidImage("Glass Tint", panel.transform, new Color(.96f, .985f, 1f, .54f), Vector2.zero, size);

                var edge = CreateRectObject("Glass Edge", parent);
                SetRect((RectTransform)edge.transform, Vector2.zero, size);
                var rim = edge.AddComponent<LovePlusRoundedRectGraphic>();
                rim.color = Color.clear;
                rim.ConfigureBorder(7f, 1.1f, new Color(1f, 1f, 1f, .84f), .55f);
                rim.raycastTarget = false;
            }

            public void Show(int[] current, int[] deltas = null)
            {
                for (var index = 0; index < LovePlusPlayerAbilityState.AbilityCount; index++)
                {
                    var value = current[index];
                    var delta = deltas?[index] ?? 0;
                    var projected = Mathf.Max(0, value + delta);
                    var heartCount = LovePlusAbilityDisplay.GetHeartCount(value);
                    var currentRatio = LovePlusAbilityDisplay.GetBarFill(value);
                    var projectedRatio = LovePlusAbilityDisplay.GetHeartCount(projected) == heartCount
                        ? LovePlusAbilityDisplay.GetBarFill(projected)
                        : delta > 0 ? 1f : 0f;

                    SetAbilityFillWidth(currentFills[index], currentRatio);
                    SetPreview(projectedFills[index], currentRatio, projectedRatio);
                    SetPreview(decreaseFills[index], projectedRatio, currentRatio);

                    for (var heart = 0; heart < LovePlusAbilityDisplay.HeartCount; heart++)
                    {
                        hearts[index, heart].color = heart < heartCount
                            ? new Color32(231, 107, 99, 255) : new Color32(137, 140, 141, 255);
                    }

                    var indicator = upIndicators[index];
                    indicator.gameObject.SetActive(delta != 0);
                    if (delta != 0)
                    {
                        indicator.SetDirection(delta > 0);
                    }
                }
            }

            private static void SetPreview(Image image, float from, float to)
            {
                image.gameObject.SetActive(to > from);
                if (to <= from) return;

                var rect = image.rectTransform;
                rect.anchorMin = new Vector2(from, 0f);
                rect.anchorMax = new Vector2(to, 1f);
                rect.offsetMin = new Vector2(0f, 1f);
                rect.offsetMax = new Vector2(0f, -1f);
            }

            private void CreateMeter(
                LovePlusDemoBootstrap host,
                Material heartMaterial,
                Transform parent,
                int abilityIndex,
                string title,
                string iconMaskName,
                string heartSuffix,
                Color accent,
                Color badgeTint,
                Color color,
                Vector2 position)
            {
                var root = CreateRectObject($"Ability {abilityIndex}", parent);
                SetRect(
                    (RectTransform)root.transform,
                    position,
                    new Vector2(MeterWidth, MeterHeight));

                var badge = CreateRectObject("Ability Badge", root.transform);
                SetRect((RectTransform)badge.transform, new Vector2(-37.5f, 0f), new Vector2(34f, 34f));
                AddBadgeDisc("Badge Edge", 34f, new Color32(211, 224, 227, 255));
                AddBadgeDisc("White Rim", 32.4f, Color.white);

                var iconSprite =
                    LovePlus.Content.LovePlusResources.Load<Sprite>(
                        $"LovePlusDemo/HighDefinition/UI/Schedule/AbilityIcons/{iconMaskName}") ??
                    LovePlus.Content.LovePlusResources.Load<Sprite>(
                        $"LovePlusDemo/UI/Schedule/{iconMaskName}");
                var iconObject = CreateRectObject("Ability Icon", badge.transform);
                SetRect((RectTransform)iconObject.transform, Vector2.zero, new Vector2(31f, 31f));
                var iconImage = iconObject.AddComponent<Image>();
                iconImage.sprite = iconSprite;
                iconImage.color = badgeTint;
                iconImage.preserveAspect = true;
                iconImage.raycastTarget = false;
                host.AddText("Ability Name", root.transform, title, 9, accent,
                    new Vector2(0f, 11f), new Vector2(35f, 15f), TextAnchor.MiddleLeft).raycastTarget = false;

                var heartRow = CreateRectObject("Heart Row", root.transform);
                SetRect(
                    (RectTransform)heartRow.transform,
                    new Vector2(
                        TrackCenterX,
                        HeartRowCenterY),
                    new Vector2(
                        TrackWidth,
                        HeartRowHeight));
                for (var heart = 0; heart < LovePlusAbilityDisplay.HeartCount; heart++)
                {
                    var heartImage = host.AddImage(
                        $"Heart {heart}", heartRow.transform,
                        $"LovePlusDemo/UI/Schedule/Scd_Status_Heart_{heartSuffix}",
                        new Vector2(
                            FirstHeartCenterX +
                            heart * HeartStep,
                            0f),
                        new Vector2(
                            HeartWidth,
                            HeartHeight));
                    heartImage.material = heartMaterial;
                    heartImage.color = Color.white;
                    heartImage.preserveAspect = true;
                    heartImage.raycastTarget = false;
                    hearts[abilityIndex, heart] = heartImage;
                }

                var trackBorder = CreateRectObject("Track Border", root.transform);
                SetRect(
                    (RectTransform)trackBorder.transform,
                    new Vector2(
                        TrackCenterX,
                        0f),
                    new Vector2(
                        TrackWidth,
                        TrackBorderHeight));
                var trackFrame = trackBorder.AddComponent<LovePlusRoundedRectGraphic>();
                trackFrame.Configure(2f);
                trackFrame.color = new Color32(86, 100, 103, 255);
                trackFrame.raycastTarget = false;
                var track = CreateRectObject("Track", trackBorder.transform);
                SetRect(
                    (RectTransform)track.transform,
                    Vector2.zero,
                    new Vector2(
                        TrackWidth - 4f,
                        TrackHeight));
                var trackImage = track.AddComponent<Image>();
                trackImage.color = new Color32(50, 60, 63, 255);
                trackImage.raycastTarget = false;

                projectedFills[abilityIndex] =
                    CreateAbilityFill(
                        "Projected", track.transform,
                        new Color(color.r, color.g, color.b, 0.42f));
                currentFills[abilityIndex] =
                    CreateAbilityFill(
                        "Current", track.transform,
                        new Color(color.r, color.g, color.b, 1f));
                decreaseFills[abilityIndex] = AddSolidImage(
                    "Decrease", track.transform,
                    new Color(0.90f, 0.28f, 0.22f, 0.82f),
                    Vector2.zero, Vector2.zero);

                var indicatorRoot = CreateRectObject("Up Indicator", root.transform);
                SetRect(
                    (RectTransform)indicatorRoot.transform,
                    new Vector2(IndicatorX, IndicatorY),
                    new Vector2(54f, 14f));
                indicatorRoot.transform.localScale =
                    Vector3.one * IndicatorScale;
                upIndicators[abilityIndex] =
                    indicatorRoot.AddComponent<LovePlusScheduleUpIndicator>();
                indicatorRoot.SetActive(false);

                void AddBadgeDisc(string name, float diameter, Color tint)
                {
                    var disc = AddSolidImage(name, badge.transform, tint,
                        Vector2.zero, new Vector2(diameter, diameter));
                    disc.sprite = WhiteCircleSprite();
                }
            }
        }

        private sealed class ScheduleGlassImage : RawImage
        {
            private Image source;
            private Texture sourceTexture;
            private RenderTexture blurred;

            public void Initialize(Image backdrop)
            {
                source = backdrop;
                color = Color.clear;
                raycastTarget = false;
            }

            protected override void OnEnable()
            {
                base.OnEnable();
                Canvas.preWillRenderCanvases += Refresh;
            }

            protected override void OnDisable()
            {
                Canvas.preWillRenderCanvases -= Refresh;
                ReleaseBlur();
                base.OnDisable();
            }

            private void Refresh()
            {
                var sprite = source != null && source.isActiveAndEnabled ? source.sprite : null;
                if (sprite == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    color = Color.clear;
                    return;
                }

                if (sourceTexture != sprite.texture || blurred == null || !blurred.IsCreated())
                    Blur(sprite.texture);
                var uv = DataUtility.GetOuterUV(sprite);
                uvRect = Rect.MinMaxRect(uv.x, uv.y, uv.z, uv.w);
                var tint = source.color;
                tint.a *= .9f;
                color = tint;

                // Reuse the exact crop and rotation of the room art. The
                // rounded stencil clips this copy to the ability panel.
                var sourceRect = source.rectTransform;
                var size = sourceRect.rect.size;
                var center = sourceRect.TransformPoint(sourceRect.rect.center);
                if (rectTransform.sizeDelta != size)
                    rectTransform.sizeDelta = size;
                if (rectTransform.position != center || rectTransform.rotation != sourceRect.rotation)
                    rectTransform.SetPositionAndRotation(center, sourceRect.rotation);
            }

            private void Blur(Texture roomTexture)
            {
                ReleaseBlur();
                var ratio = 40f / Mathf.Max(roomTexture.width, roomTexture.height);
                var width = Mathf.Max(1, Mathf.RoundToInt(roomTexture.width * ratio));
                var height = Mathf.Max(1, Mathf.RoundToInt(roomTexture.height * ratio));
                var previous = RenderTexture.active;
                var intermediate = RenderTexture.GetTemporary(width * 2, height * 2, 0, RenderTextureFormat.ARGB32);
                try
                {
                    intermediate.filterMode = FilterMode.Bilinear;
                    blurred = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
                    {
                        name = "Schedule Room Blur",
                        filterMode = FilterMode.Bilinear,
                        wrapMode = TextureWrapMode.Clamp
                    };
                    Graphics.Blit(roomTexture, intermediate);
                    Graphics.Blit(intermediate, blurred);
                    texture = blurred;
                    sourceTexture = roomTexture;
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(intermediate);
                }
            }

            private void ReleaseBlur()
            {
                texture = null;
                sourceTexture = null;
                if (blurred == null) return;
                blurred.Release();
                if (Application.isPlaying) Destroy(blurred);
                else DestroyImmediate(blurred);
                blurred = null;
            }
        }

        private static Image CreateAbilityFill(
            string name,
            Transform parent,
            Color color)
        {
            var root = CreateRectObject(name, parent);
            Stretch((RectTransform)root.transform);
            var image = root.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            SetAbilityFillWidth(image, 0f);
            return image;
        }

        private static void SetAbilityFillWidth(Image image, float amount)
        {
            var rect = (RectTransform)image.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = new Vector2(Mathf.Clamp01(amount), 1f);
            rect.offsetMin = new Vector2(0f, 1f);
            rect.offsetMax = new Vector2(0f, -1f);
        }

        private Material GetScheduleAbilityAlphaTintMaterial()
        {
            if (scheduleAbilityAlphaTintMaterial == null)
            {
                var shader = Shader.Find("LovePlus/UI Alpha Tint");
                if (shader == null)
                {
                    throw new InvalidOperationException(
                        "LovePlus/UI Alpha Tint shader is unavailable.");
                }
                scheduleAbilityAlphaTintMaterial = new Material(shader)
                {
                    name = "Schedule Ability Alpha Tint"
                };
            }
            return scheduleAbilityAlphaTintMaterial;
        }
    }
}
