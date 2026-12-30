using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Reproduces the original 3DS 7-frame animated microphone / voice-recognition HUD
    /// indicator (code.bin 0x00455850..0x00455e60, 0x00457c48, Com_Mike_Ico_Anm00..06,
    /// 500ms per frame) positioned near the top-right corner without overlapping active
    /// header bars or buttons.
    /// </summary>
    public sealed class LovePlusVoiceRecognitionIndicator : MonoBehaviour
    {
        public const int FrameCount = 7;
        public const float FrameDurationSeconds = 0.5f; // Original 0x00455cfc: 500.0f ms

        private static Texture2D[] proceduralFrames;

        private RectTransform iconRect;
        private RawImage iconImage;
        private RectTransform debugBannerRect;
        private Text debugBannerText;
        private CanvasGroup canvasGroup;
        private readonly Texture2D[] frames = new Texture2D[FrameCount];
        private int currentFrame;
        private float frameTimer;
        private bool isVisible;
        private bool isSpeechActive;
        private bool debugTranscriptVisible;
        private string debugTranscriptText = string.Empty;

        public bool IsShowing => isVisible && gameObject.activeSelf;
        public int CurrentFrameIndex => currentFrame;
        public bool IsDebugTranscriptShowing => IsShowing && debugBannerRect != null && debugBannerRect.gameObject.activeSelf;
        public string DebugTranscriptText => debugBannerText != null ? debugBannerText.text : string.Empty;

        public static LovePlusVoiceRecognitionIndicator Attach(RectTransform safeArea)
        {
            var root = new GameObject("Voice Recognition Indicator", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            var rootRect = (RectTransform)root.transform;
            rootRect.SetParent(safeArea, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            var canvas = root.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = 26000;

            var group = root.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;

            var iconGo = new GameObject("Com_Mike_Ico_Anm", typeof(RectTransform), typeof(RawImage));
            var rect = (RectTransform)iconGo.transform;
            rect.SetParent(rootRect, false);
            rect.anchorMin = new Vector2(1f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(28f, 28f);
            rect.anchoredPosition = new Vector2(-8f, -44f);

            var raw = iconGo.GetComponent<RawImage>();
            raw.raycastTarget = false;

            var bannerGo = new GameObject("Voice Debug Transcript Banner", typeof(RectTransform), typeof(Image));
            var bannerRect = (RectTransform)bannerGo.transform;
            bannerRect.SetParent(rootRect, false);
            bannerRect.anchorMin = new Vector2(1f, 1f);
            bannerRect.anchorMax = new Vector2(1f, 1f);
            bannerRect.pivot = new Vector2(1f, 1f);
            bannerRect.sizeDelta = new Vector2(106f, 18f);
            bannerRect.anchoredPosition = new Vector2(-8f, -70f);
            var bannerBg = bannerGo.GetComponent<Image>();
            bannerBg.color = new Color32(18, 28, 32, 208);
            bannerBg.raycastTarget = false;

            var textGo = new GameObject("Voice Debug Transcript Text", typeof(RectTransform), typeof(Text));
            var textRect = (RectTransform)textGo.transform;
            textRect.SetParent(bannerRect, false);
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(4f, 1f);
            textRect.offsetMax = new Vector2(-4f, -1f);
            var bannerText = textGo.GetComponent<Text>();
            bannerText.font = LovePlusFonts.Current(LovePlusFontRole.Interface) ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            bannerText.fontSize = 9;
            bannerText.resizeTextForBestFit = true;
            bannerText.resizeTextMinSize = 6;
            bannerText.resizeTextMaxSize = 9;
            bannerText.alignment = TextAnchor.MiddleRight;
            bannerText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bannerText.verticalOverflow = VerticalWrapMode.Truncate;
            bannerText.color = Color.white;
            bannerText.raycastTarget = false;
            bannerGo.SetActive(false);

            var indicator = root.AddComponent<LovePlusVoiceRecognitionIndicator>();
            indicator.iconRect = rect;
            indicator.iconImage = raw;
            indicator.debugBannerRect = bannerRect;
            indicator.debugBannerText = bannerText;
            indicator.canvasGroup = group;
            indicator.LoadOrBuildFrames();
            raw.texture = indicator.frames[0];
            root.SetActive(false);
            return indicator;
        }

        public void SetDebugTranscript(bool visible, string text, Font uiFont = null)
        {
            debugTranscriptVisible = visible;
            debugTranscriptText = text ?? string.Empty;
            if (debugBannerRect == null || debugBannerText == null)
                return;
            if (uiFont != null && debugBannerText.font != uiFont)
                debugBannerText.font = uiFont;
            var shouldShow = isVisible && visible && !string.IsNullOrEmpty(debugTranscriptText);
            if (debugBannerRect.gameObject.activeSelf != shouldShow)
                debugBannerRect.gameObject.SetActive(shouldShow);
            if (shouldShow && !string.Equals(debugBannerText.text, debugTranscriptText, System.StringComparison.Ordinal))
                debugBannerText.text = debugTranscriptText;
            if (shouldShow)
                SyncDebugBannerPosition();
        }

        private void SyncDebugBannerPosition()
        {
            if (debugBannerRect == null || iconRect == null)
                return;
            var iconSize = iconRect.sizeDelta;
            debugBannerRect.anchorMin = iconRect.anchorMin;
            debugBannerRect.anchorMax = iconRect.anchorMax;
            debugBannerRect.pivot = new Vector2(1f, 1f);
            // Align right edge with icon's right edge and sit 2px directly underneath the icon.
            var rightX = iconRect.anchoredPosition.x + (1f - iconRect.pivot.x) * iconSize.x;
            var bottomY = iconRect.anchoredPosition.y - iconRect.pivot.y * iconSize.y - 2f;
            var targetPos = new Vector2(rightX, bottomY);
            if ((debugBannerRect.anchoredPosition - targetPos).sqrMagnitude > 0.01f)
                debugBannerRect.anchoredPosition = targetPos;
        }

        public void SetState(bool visible, float topInset, float rightInset = 8f, bool speechActive = false, float iconSize = 24f)
        {
            ApplyVisibility(visible);
            if (!visible || iconRect == null)
                return;

            isSpeechActive = speechActive;
            iconRect.anchorMin = new Vector2(1f, 1f);
            iconRect.anchorMax = new Vector2(1f, 1f);
            iconRect.pivot = new Vector2(1f, 1f);
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
            var targetPos = new Vector2(-rightInset, -topInset);
            if ((iconRect.anchoredPosition - targetPos).sqrMagnitude > 0.01f)
                iconRect.anchoredPosition = targetPos;
            SyncDebugBannerPosition();
        }

        public void SetStateWorldCenter(Vector3 worldCenter, float iconSize = 24f, bool speechActive = false)
        {
            ApplyVisibility(true);
            if (iconRect == null)
                return;

            isSpeechActive = speechActive;
            var parentRect = (RectTransform)transform;
            var localPos = (Vector2)parentRect.InverseTransformPoint(worldCenter);
            iconRect.anchorMin = new Vector2(0.5f, 0.5f);
            iconRect.anchorMax = new Vector2(0.5f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(iconSize, iconSize);
            if ((iconRect.anchoredPosition - localPos).sqrMagnitude > 0.01f)
                iconRect.anchoredPosition = localPos;
            SyncDebugBannerPosition();
        }

        private void ApplyVisibility(bool visible)
        {
            if (isVisible != visible)
            {
                isVisible = visible;
                if (visible)
                {
                    currentFrame = 0;
                    frameTimer = 0f;
                    if (iconImage != null && frames[0] != null)
                        iconImage.texture = frames[0];
                }
                if (gameObject.activeSelf != visible)
                    gameObject.SetActive(visible);
            }
        }

        private void Update()
        {
            if (!isVisible || iconImage == null)
                return;

            frameTimer += Time.unscaledDeltaTime;
            while (frameTimer >= FrameDurationSeconds)
            {
                frameTimer -= FrameDurationSeconds;
                currentFrame = (currentFrame + 1) % FrameCount;
                if (frames[currentFrame] != null)
                    iconImage.texture = frames[currentFrame];
            }

            if (iconRect != null)
            {
                var scale = isSpeechActive
                    ? 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 14f)
                    : 1f;
                iconRect.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private void LoadOrBuildFrames()
        {
            var allLoaded = true;
            for (var i = 0; i < FrameCount; i++)
            {
                var custom = LovePlusResources.Load<Texture2D>("HighDefinition/UI/Common/Com_Mike_Ico_Anm0" + i);
                if (custom != null)
                    frames[i] = custom;
                else
                    allLoaded = false;
            }
            if (allLoaded)
                return;

            EnsureProceduralFrames();
            for (var i = 0; i < FrameCount; i++)
            {
                if (frames[i] == null)
                    frames[i] = proceduralFrames[i];
            }
        }

        private static void EnsureProceduralFrames()
        {
            if (proceduralFrames != null && proceduralFrames.Length == FrameCount && proceduralFrames[0] != null)
                return;

            proceduralFrames = new Texture2D[FrameCount];
            for (var i = 0; i < FrameCount; i++)
                proceduralFrames[i] = BuildProceduralFrame(i);
        }

        private static Texture2D BuildProceduralFrame(int frameIndex)
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Procedural_Com_Mike_Ico_Anm0" + frameIndex,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };

            var pixels = new Color32[size * size];
            // Original Com_Mike_Ico palette: crisp cyan-teal stroke (#5AB9C4), bright aqua fill (#DDF9FC),
            // and clean white outer halo so the icon stays legible against any 3D room or sky backdrop.
            var cyanStroke = new Color(0.27f, 0.71f, 0.76f, 1f);
            var aquaFill = new Color(0.88f, 0.99f, 1.00f, 0.96f);
            var whiteHalo = new Color(1.00f, 1.00f, 1.00f, 0.92f);
            var dropShadow = new Color(0.08f, 0.24f, 0.28f, 0.32f);

            // Speaking mouth opening and sound-wave propagation across 7 frames (0..6):
            // Left: studio condenser microphone at x ~ 17.
            // Right: speaking silhouette head at x ~ 48 facing left, emitting wave arcs toward the mic.
            float mouthDeg;
            int activeWaveMask; // bit 0 = near mouth (r=7), bit 1 = mid (r=12), bit 2 = near mic (r=17)
            switch (frameIndex)
            {
                case 0: mouthDeg = 22f; activeWaveMask = 0; break;
                case 1: mouthDeg = 34f; activeWaveMask = 1; break;
                case 2: mouthDeg = 40f; activeWaveMask = 3; break;
                case 3: mouthDeg = 32f; activeWaveMask = 7; break;
                case 4: mouthDeg = 20f; activeWaveMask = 6; break;
                case 5: mouthDeg = 28f; activeWaveMask = 4; break;
                default: mouthDeg = 14f; activeWaveMask = 0; break;
            }

            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    var dShape = EvaluateIconSdf(p, mouthDeg, activeWaveMask, out var isInteriorFill);
                    var dShadow = EvaluateIconSdf(p + new Vector2(-1.2f, 1.4f), mouthDeg, activeWaveMask, out _);

                    var c = Color.clear;

                    // Soft drop shadow
                    var shadowAlpha = Mathf.Clamp01(1.3f - Mathf.Max(0f, dShadow - 1.6f) * 0.65f) * dropShadow.a;
                    if (shadowAlpha > 0.001f)
                        c = BlendOver(c, new Color(dropShadow.r, dropShadow.g, dropShadow.b, shadowAlpha));

                    // White outer halo (1.8px outside stroke)
                    var haloAlpha = Mathf.Clamp01(2.4f - Mathf.Max(0f, dShape)) * whiteHalo.a;
                    if (haloAlpha > 0.001f)
                        c = BlendOver(c, new Color(whiteHalo.r, whiteHalo.g, whiteHalo.b, haloAlpha));

                    // Interior light aqua fill for mic capsule and speaker head
                    if (isInteriorFill && dShape < 0.8f)
                    {
                        var fillAlpha = Mathf.Clamp01(0.8f - dShape) * aquaFill.a;
                        c = BlendOver(c, new Color(aquaFill.r, aquaFill.g, aquaFill.b, fillAlpha));
                    }

                    // Crisp cyan stroke around shapes & wave arcs
                    float strokeDist = isInteriorFill ? Mathf.Abs(dShape + 1.0f) - 1.15f : dShape;
                    var strokeAlpha = Mathf.Clamp01(1.1f - strokeDist);
                    if (strokeAlpha > 0.001f)
                        c = BlendOver(c, new Color(cyanStroke.r, cyanStroke.g, cyanStroke.b, strokeAlpha));

                    // Mic grille mesh dots inside upper capsule
                    if (p.x >= 12f && p.x <= 22f && p.y >= 38f && p.y <= 50f)
                    {
                        var gx = Mathf.Abs(((p.x - 13f) % 4f) - 2f);
                        var gy = Mathf.Abs(((p.y - 39f) % 4f) - 2f);
                        var dotDist = Vector2.Distance(new Vector2(gx, gy), Vector2.zero) - 0.85f;
                        var capsuleDist = SdfCapsuleVertical(p, new Vector2(17f, 34f), new Vector2(17f, 47f), 6.2f);
                        if (capsuleDist < -2.2f && dotDist < 0.6f)
                        {
                            var da = Mathf.Clamp01(0.6f - dotDist) * 0.55f;
                            c = BlendOver(c, new Color(cyanStroke.r, cyanStroke.g, cyanStroke.b, da));
                        }
                    }

                    pixels[y * size + x] = (Color32)c;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            return tex;
        }

        private static float EvaluateIconSdf(Vector2 p, float mouthHalfAngleDeg, int waveMask, out bool hasFill)
        {
            // 1. Microphone capsule (filled rounded pill)
            var dCapsule = SdfCapsuleVertical(p, new Vector2(17f, 31f), new Vector2(17f, 47f), 6.8f);

            // 2. Microphone U-cradle, stem, and base (stroke primitives)
            var dCradle = SdfBottomSemicircleArc(p, new Vector2(17f, 32f), 11.0f, 1.35f);
            var dStem = SdfSegment(p, new Vector2(17f, 13f), new Vector2(17f, 21f)) - 1.45f;
            var dBase = SdfSegment(p, new Vector2(11f, 12.5f), new Vector2(23f, 12.5f)) - 1.65f;
            var dCrossbar = SdfSegment(p, new Vector2(10.8f, 38f), new Vector2(23.2f, 38f)) - 0.9f;
            if (dCapsule > -0.5f)
                dCrossbar = 999f;

            // 3. Speaking silhouette head facing left (Pac-Man style mouth cutout, matching Com_Mike_Ico_Anm!)
            var headCenter = new Vector2(49.5f, 36f);
            const float headRadius = 10.5f;
            var toP = p - headCenter;
            var dHeadCircle = toP.magnitude - headRadius;
            // Wedge facing left (-X direction, angle around 180 deg)
            var angleFromLeft = Mathf.Abs(Mathf.Atan2(toP.y, -toP.x) * Mathf.Rad2Deg);
            float dHead;
            if (toP.x < 1.5f && angleFromLeft < mouthHalfAngleDeg)
            {
                // Distance to the two mouth rays
                var rad = mouthHalfAngleDeg * Mathf.Deg2Rad;
                var dirTop = new Vector2(-Mathf.Cos(rad), Mathf.Sin(rad));
                var dirBot = new Vector2(-Mathf.Cos(rad), -Mathf.Sin(rad));
                var dMouthEdge = Mathf.Min(
                    SdfSegment(p, headCenter, headCenter + dirTop * headRadius),
                    SdfSegment(p, headCenter, headCenter + dirBot * headRadius));
                dHead = Mathf.Max(dHeadCircle, dMouthEdge * 0.85f);
                // Inside wedge is outside the head!
                dHead = dMouthEdge;
            }
            else
            {
                dHead = dHeadCircle;
            }

            // 4. Propagating sound-wave arcs between mouth (x~39, y~36) and mic (x~24, y~38)
            var waveOrigin = new Vector2(42f, 36f);
            var dWaves = 999f;
            if ((waveMask & 1) != 0)
                dWaves = Mathf.Min(dWaves, SdfLeftArc(p, waveOrigin, 6.2f, 34f, 1.25f));
            if ((waveMask & 2) != 0)
                dWaves = Mathf.Min(dWaves, SdfLeftArc(p, waveOrigin, 10.6f, 36f, 1.25f));
            if ((waveMask & 4) != 0)
                dWaves = Mathf.Min(dWaves, SdfLeftArc(p, waveOrigin, 15.0f, 38f, 1.25f));

            var dFilled = Mathf.Min(dCapsule, dHead);
            var dStroked = Mathf.Min(Mathf.Min(dCradle, dStem), Mathf.Min(dBase, dWaves));
            dStroked = Mathf.Min(dStroked, dCrossbar);

            if (dFilled <= dStroked)
            {
                hasFill = true;
                return dFilled;
            }

            hasFill = false;
            return dStroked;
        }

        private static float SdfCapsuleVertical(Vector2 p, Vector2 a, Vector2 b, float r) =>
            SdfSegment(p, a, b) - r;

        private static float SdfSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var pa = p - a;
            var ba = b - a;
            var h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(0.0001f, Vector2.Dot(ba, ba)));
            return (pa - ba * h).magnitude;
        }

        private static float SdfBottomSemicircleArc(Vector2 p, Vector2 c, float r, float thickness)
        {
            var d = p - c;
            if (d.y <= 1.5f)
                return Mathf.Abs(d.magnitude - r) - thickness;
            var leftCap = Vector2.Distance(p, c + new Vector2(-r, 1.5f)) - thickness;
            var rightCap = Vector2.Distance(p, c + new Vector2(r, 1.5f)) - thickness;
            return Mathf.Min(leftCap, rightCap);
        }

        private static float SdfLeftArc(Vector2 p, Vector2 origin, float r, float halfAngleDeg, float thickness)
        {
            var d = p - origin;
            var ang = Mathf.Atan2(d.y, -d.x) * Mathf.Rad2Deg;
            if (d.x < 0f && Mathf.Abs(ang) <= halfAngleDeg)
                return Mathf.Abs(d.magnitude - r) - thickness;
            var rad = halfAngleDeg * Mathf.Deg2Rad;
            var topEnd = origin + new Vector2(-Mathf.Cos(rad), Mathf.Sin(rad)) * r;
            var botEnd = origin + new Vector2(-Mathf.Cos(rad), -Mathf.Sin(rad)) * r;
            return Mathf.Min(Vector2.Distance(p, topEnd), Vector2.Distance(p, botEnd)) - thickness;
        }

        private static Color BlendOver(Color dst, Color src)
        {
            var outA = src.a + dst.a * (1f - src.a);
            if (outA <= 0.0001f)
                return Color.clear;
            var rgb = (new Vector3(src.r, src.g, src.b) * src.a +
                       new Vector3(dst.r, dst.g, dst.b) * dst.a * (1f - src.a)) / outA;
            return new Color(rgb.x, rgb.y, rgb.z, outA);
        }
    }
}
