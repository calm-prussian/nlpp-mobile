using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Drives a hand-built uGUI pane hierarchy from an original BCLAN act.
    /// Object names must match the pane names in the matching BCLYT, so the
    /// CLPA (transform), CLVI (visibility) and CLTP (texture pattern) channels
    /// apply exactly as authored.
    /// </summary>
    public sealed class LovePlusBclanPanePlayer
    {
        private const float AnimationFramesPerSecond = 60f;
        private const float BlackColorWash = 0.75f;

        private static readonly Dictionary<string, LovePlusBclanDocument> DocumentCache =
            new Dictionary<string, LovePlusBclanDocument>(StringComparer.Ordinal);
        private static readonly HashSet<string> ReportedMissing =
            new HashSet<string>(StringComparer.Ordinal);

        internal static void ClearDocumentCache()
        {
            DocumentCache.Clear();
            ReportedMissing.Clear();
        }

        private sealed class PaneState
        {
            public RectTransform Rect;
            public Image Image;
            public CanvasGroup ParentAlpha;
            public Vector2 BasePosition;
            public Vector2 BaseSize;
            public Vector3 BaseScale;
            public float BaseRotation;
            public bool BaseVisible;
            public Color BaseColor;
            public Sprite BaseSprite;
            public Vector2 BaseTextureOffset;
            public float BasePaneAlpha = 1f;
            public Color BaseVertexColor = Color.white;
            public float FramePaneAlpha;
            public Color FrameVertexColor;
            public Color[] BaseCornerColors;
            public Color[] FrameCornerColors;
        }

        private readonly Dictionary<string, PaneState> panes =
            new Dictionary<string, PaneState>(StringComparer.Ordinal);
        private readonly Dictionary<string, Sprite> textures =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);

        private LovePlusBclanDocument document;
        private LovePlusUiAnimationClock clock;
        private bool holdLastFrame;

        //Full BCLYT bindings opt in. Legacy hand-built menus retain their
        //existing base-tint behavior until their authored vertex colors are bound.
        public bool UseAuthoredPaneChannels { get; set; }
        public bool UseParentPaneAlpha { get; set; }
        public float PlaybackSpeed { get; set; } = 1f;

        public bool Playing => document != null && clock != null;
        public bool Finished => clock != null && !clock.Playing && !clock.SourceLoop;
        public bool StaticPose => document?.sections.pai1.frame_size <= 1;
        internal bool AtNativeFinalFrame => clock != null && clock.Frame >= clock.FrameCount - 1;

        public void RegisterPane(string paneName, RectTransform rect, Image image)
        {
            if (string.IsNullOrWhiteSpace(paneName) || rect == null)
            {
                throw new ArgumentException("A BCLAN pane needs a name and a transform.");
            }
            panes[paneName] = new PaneState
            {
                Rect = rect,
                Image = image,
                BasePosition = rect.anchoredPosition,
                BaseSize = rect.sizeDelta,
                BaseScale = rect.localScale,
                BaseRotation = rect.localEulerAngles.z,
                BaseVisible = rect.gameObject.activeSelf,
                BaseColor = image != null ? image.color : Color.white,
                BaseSprite = image != null ? image.sprite : null,
                BaseTextureOffset = image is LovePlusTextureScrollImage scrolling ? scrolling.TextureOffset : Vector2.zero
            };
        }

        public void RegisterAuthoredPane(string paneName, RectTransform rect, Image image,
            float paneAlpha, Color vertexColor)
        {
            RegisterPane(paneName,rect,image);
            var pane=panes[paneName];
            pane.BasePaneAlpha=paneAlpha;
            pane.FramePaneAlpha=paneAlpha;
            pane.BaseVertexColor=vertexColor;
            pane.FrameVertexColor=vertexColor;
            pane.BaseColor=new Color(vertexColor.r,vertexColor.g,vertexColor.b,vertexColor.a*paneAlpha);
            if(image!=null)image.color=pane.BaseColor;
            else if (UseParentPaneAlpha)
            {
                if (!rect.TryGetComponent<CanvasGroup>(out var group))
                    group = rect.gameObject.AddComponent<CanvasGroup>();
                pane.ParentAlpha = group;
                group.alpha = paneAlpha;
            }
        }

        public void RegisterAuthoredVertexPane(string paneName, RectTransform rect,
            LovePlusVertexColorImage image, float paneAlpha,
            Color topLeft, Color topRight, Color bottomLeft, Color bottomRight)
        {
            RegisterAuthoredPane(paneName, rect, image, paneAlpha, Color.white);
            var pane = panes[paneName];
            pane.BaseCornerColors = new[] { topLeft, topRight, bottomLeft, bottomRight };
            pane.FrameCornerColors = (Color[])pane.BaseCornerColors.Clone();
            ApplyCornerColors(pane, pane.BaseCornerColors);
        }

        private static void ApplyCornerColors(PaneState pane, Color[] colors)
        {
            ((LovePlusVertexColorImage)pane.Image).SetVertexColors(colors[0], colors[1], colors[2], colors[3]);
        }

        public void SetPaneSprite(string paneName, Sprite sprite)
        {
            if (!panes.TryGetValue(paneName, out var pane)) throw new ArgumentException("Unknown pane: " + paneName);
            pane.BaseSprite = sprite;
            if (pane.Image != null) pane.Image.sprite = sprite;
        }

        public void SetPaneRgb(string paneName, Color color)
        {
            var pane = panes[paneName];
            pane.BaseVertexColor = new Color(color.r, color.g, color.b, pane.BaseVertexColor.a);
            pane.BaseColor = new Color(color.r, color.g, color.b, pane.BaseColor.a);
            if (pane.Image != null) pane.Image.color = pane.BaseColor;
        }

        public void TintRest(float shade)
        {
            foreach (var pane in panes.Values)
                if (pane.Image != null)
                    pane.Image.color = new Color(pane.BaseColor.r * shade, pane.BaseColor.g * shade,
                        pane.BaseColor.b * shade, pane.BaseColor.a);
        }

        public void SetPaneVisible(string paneName, bool visible)
        {
            if (!panes.TryGetValue(paneName, out var pane)) throw new ArgumentException("Unknown pane: " + paneName);
            pane.BaseVisible = visible;
            pane.Rect.gameObject.SetActive(visible);
        }

        public void SetPaneSize(string paneName, Vector2 size)
        {
            if (!panes.TryGetValue(paneName, out var pane)) throw new ArgumentException("Unknown pane: " + paneName);
            pane.BaseSize = size;
            if (pane.Rect != null) pane.Rect.sizeDelta = size;
        }

        /// <summary>Binds an original texture file name (with or without the
        /// .bclim suffix) to the sprite CLTP pattern swaps should use.</summary>
        public void RegisterTexture(string textureName, Sprite sprite)
        {
            if (string.IsNullOrWhiteSpace(textureName) || sprite == null)
            {
                return;
            }
            textures[Path.GetFileNameWithoutExtension(textureName)] = sprite;
        }

        public bool Play(LovePlusBclanDocument act, bool holdLast, bool playOnce = false)
        {
            var pai = act?.sections?.pai1;
            if (pai == null || pai.frame_size <= 0)
            {
                return false;
            }
            document = act;
            clock = new LovePlusUiAnimationClock(pai.frame_size, pai.loop && !playOnce);
            clock.Restart();
            holdLastFrame = holdLast;
            ApplyFrame();
            return true;
        }

        /// <summary>
        /// Applies frame zero without advancing. This keeps authored entrance
        /// elements collapsed while an earlier act (or platform splash) runs.
        /// A later <see cref="Play"/> restarts the act from that same frame.
        /// </summary>
        public bool Prepare(LovePlusBclanDocument act)
        {
            var pai = act?.sections?.pai1;
            if (pai == null || pai.frame_size <= 0)
            {
                return false;
            }
            document = act;
            clock = new LovePlusUiAnimationClock(pai.frame_size, pai.loop);
            clock.Restart();
            clock.Pause();
            holdLastFrame = true;
            ApplyFrame();
            return true;
        }

        /// <summary>Advances by wall-clock seconds and reapplies every channel.
        /// Returns true on the frame a non-looping act reaches its end.</summary>
        public bool Advance(float deltaSeconds)
        {
            deltaSeconds *= PlaybackSpeed;
            if (document == null || clock == null)
            {
                return false;
            }
            var wasPlaying = clock.Playing;
            if (wasPlaying)
            {
                clock.Advance(deltaSeconds * AnimationFramesPerSecond / 60f);
            }
            ApplyFrame();
            var justFinished = wasPlaying && Finished;
            if (justFinished && !holdLastFrame)
            {
                ResetToRest();
            }
            return justFinished;
        }

        public void ResetToRest()
        {
            document = null;
            clock = null;
            RestorePaneDefaults();
        }

        internal void Sample(float frame)
        {
            clock.Seek(frame);
            ApplyFrame();
        }

        private void RestorePaneDefaults()
        {
            foreach (var pane in panes.Values)
            {
                pane.FramePaneAlpha=pane.BasePaneAlpha;
                pane.FrameVertexColor=pane.BaseVertexColor;
                if (pane.BaseCornerColors != null)
                {
                    Array.Copy(pane.BaseCornerColors, pane.FrameCornerColors, 4);
                }
                if (pane.Rect == null)
                {
                    continue;
                }
                pane.Rect.anchoredPosition = pane.BasePosition;
                pane.Rect.sizeDelta = pane.BaseSize;
                pane.Rect.localScale = pane.BaseScale;
                pane.Rect.localEulerAngles = new Vector3(0f, 0f, pane.BaseRotation);
                pane.Rect.gameObject.SetActive(pane.BaseVisible);
                if (pane.ParentAlpha != null) pane.ParentAlpha.alpha = pane.BasePaneAlpha;
                if (pane.Image != null)
                {
                    if (pane.BaseCornerColors != null) ApplyCornerColors(pane, pane.BaseCornerColors);
                    pane.Image.color = pane.BaseColor;
                    pane.Image.sprite = pane.BaseSprite;
                    if (pane.Image is LovePlusTextureScrollImage scrolling) scrolling.TextureOffset = pane.BaseTextureOffset;
                }
            }
        }

        public void ApplyFrame()
        {
            var pai = document?.sections?.pai1;
            if (pai == null || clock == null)
            {
                return;
            }
            var frame = Mathf.Min(clock.Frame, Mathf.Max(0, pai.frame_size - 1));
            if(UseAuthoredPaneChannels)RestorePaneDefaults();
            foreach (var entry in pai.entries ?? Array.Empty<LovePlusBclanEntry>())
            {
                if (entry?.name == null || !panes.TryGetValue(entry.name, out var pane) ||
                    pane.Rect == null)
                {
                    continue;
                }
                ApplyEntry(pane, entry, pai, frame);
            }
        }

        private void ApplyEntry(
            PaneState pane,
            LovePlusBclanEntry entry,
            LovePlusBclanPaiSection pai,
            float frame)
        {
            var position = UseAuthoredPaneChannels ? pane.Rect.anchoredPosition : pane.BasePosition;
            var size = UseAuthoredPaneChannels ? pane.Rect.sizeDelta : pane.BaseSize;
            var scale = UseAuthoredPaneChannels ? pane.Rect.localScale : pane.BaseScale;
            var rotation = UseAuthoredPaneChannels ? pane.Rect.localEulerAngles.z : pane.BaseRotation;
            var scrolling = pane.Image as LovePlusTextureScrollImage;
            var textureOffset = UseAuthoredPaneChannels && scrolling != null ? scrolling.TextureOffset : pane.BaseTextureOffset;
            var tint = UseAuthoredPaneChannels && pane.Image!=null ? pane.Image.color : pane.BaseColor;
            var parentAlpha = UseAuthoredPaneChannels ? pane.FramePaneAlpha : pane.BasePaneAlpha;
            foreach (var tag in entry.tags ?? Array.Empty<LovePlusBclanTag>())
            {
                switch (tag.tag)
                {
                    case "CLPA":
                        // Keyframes carry absolute pane-space values: frame 0
                        // equals the BCLYT layout transform, so channels replace
                        // the rest pose instead of offsetting it.
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0)
                            {
                                continue;
                            }
                            var value = LovePlusUiAnimationEvaluator.Evaluate(channel, frame);
                            switch (channel.target_name)
                            {
                                case "TranslateX":
                                    position.x = value;
                                    break;
                                case "TranslateY":
                                    position.y = value;
                                    break;
                                case "ScaleX":
                                    scale.x = value;
                                    break;
                                case "ScaleY":
                                    scale.y = value;
                                    break;
                                case "RotateZ":
                                    rotation = value;
                                    break;
                                case "SizeX":
                                    size.x = value;
                                    break;
                                case "SizeY":
                                    size.y = value;
                                    break;
                            }
                        }
                        break;
                    case "CLTS":
                        if (scrolling == null) break;
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0) continue;
                            var value = LovePlusUiAnimationEvaluator.Evaluate(channel, frame);
                            // Weather uses translation only; texture scale/rotation
                            // remains outside this adapter's supported contract.
                            // NW4C BCLYT/BCLAN T=0 is top-down, whereas Unity UI uv0.y=0 is bottom-up.
                            if (channel.target_name == "TranslateS") textureOffset.x = value;
                            else if (channel.target_name == "TranslateT") textureOffset.y = -value;
                        }
                        break;
                    case "CLVI":
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0 ||
                                channel.target_name != "Visibility")
                            {
                                continue;
                            }
                            pane.Rect.gameObject.SetActive(
                                LovePlusUiAnimationEvaluator.Evaluate(channel, frame) >= 0.5f);
                        }
                        break;
                    case "CLVC":
                        if (pane.Image == null && pane.ParentAlpha == null)
                        {
                            break;
                        }
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0)
                            {
                                continue;
                            }
                            var component = LovePlusUiAnimationEvaluator.Evaluate(channel, frame) /
                                255f;
                            if(UseAuthoredPaneChannels)
                            {
                                if(channel.target_name=="PaneAlpha")pane.FramePaneAlpha=component;
                                else if (pane.FrameCornerColors != null && channel.target >= 0 && channel.target < 16)
                                {
                                    var corner = channel.target / 4;
                                    var color = pane.FrameCornerColors[corner];
                                    color[channel.target % 4] = component;
                                    pane.FrameCornerColors[corner] = color;
                                }
                                else if(channel.target_name.EndsWith("Alpha",StringComparison.Ordinal))pane.FrameVertexColor.a=component;
                                else if(channel.target_name.EndsWith("Red",StringComparison.Ordinal))pane.FrameVertexColor.r=component;
                                else if(channel.target_name.EndsWith("Green",StringComparison.Ordinal))pane.FrameVertexColor.g=component;
                                else if(channel.target_name.EndsWith("Blue",StringComparison.Ordinal))pane.FrameVertexColor.b=component;
                                tint=pane.FrameVertexColor;
                                tint.a*=pane.FramePaneAlpha;
                                parentAlpha=pane.FramePaneAlpha;
                                continue;
                            }
                            if (channel.target_name == "PaneAlpha")
                            {
                                tint.a = pane.BaseColor.a * component;
                                parentAlpha = pane.BasePaneAlpha * component;
                            }
                            else if (channel.target_name.EndsWith("Alpha", StringComparison.Ordinal))
                            {
                                tint.a = pane.BaseColor.a * component;
                            }
                            else if (channel.target_name.EndsWith("Red", StringComparison.Ordinal))
                            {
                                tint.r = pane.BaseColor.r * component;
                            }
                            else if (channel.target_name.EndsWith("Green", StringComparison.Ordinal))
                            {
                                tint.g = pane.BaseColor.g * component;
                            }
                            else if (channel.target_name.EndsWith("Blue", StringComparison.Ordinal))
                            {
                                tint.b = pane.BaseColor.b * component;
                            }
                        }
                        break;
                    case "CLMC":
                        // NW4C blends a pane as black + tex * (white - black).
                        // uGUI can only multiply, so the white colour becomes the
                        // tint and a non-zero black colour is folded in as a
                        // partial wash — enough to reproduce the blue press
                        // highlight the arrows use. TEV constant and per-texture
                        // channels have no equivalent and are ignored.
                        if (pane.Image == null)
                        {
                            break;
                        }
                        var black = Color.black;
                        var hasBlack = false;
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0)
                            {
                                continue;
                            }
                            var component =
                                LovePlusUiAnimationEvaluator.Evaluate(channel, frame) / 255f;
                            switch (channel.target_name)
                            {
                                case "WhiteColorRed":
                                    tint.r = pane.BaseColor.r * component;
                                    break;
                                case "WhiteColorGreen":
                                    tint.g = pane.BaseColor.g * component;
                                    break;
                                case "WhiteColorBlue":
                                    tint.b = pane.BaseColor.b * component;
                                    break;
                                case "WhiteColorAlpha":
                                    tint.a = pane.BaseColor.a * component;
                                    break;
                                case "BlackColorRed":
                                    black.r = component;
                                    hasBlack |= component > 0f;
                                    break;
                                case "BlackColorGreen":
                                    black.g = component;
                                    hasBlack |= component > 0f;
                                    break;
                                case "BlackColorBlue":
                                    black.b = component;
                                    hasBlack |= component > 0f;
                                    break;
                            }
                        }
                        if (hasBlack)
                        {
                            tint.r = Mathf.Lerp(tint.r, black.r, BlackColorWash);
                            tint.g = Mathf.Lerp(tint.g, black.g, BlackColorWash);
                            tint.b = Mathf.Lerp(tint.b, black.b, BlackColorWash);
                        }
                        break;
                    case "CLTP":
                        if (pane.Image == null || pai.textures == null || pai.textures.Length == 0)
                        {
                            break;
                        }
                        foreach (var channel in tag.entries ?? Array.Empty<LovePlusBclanChannel>())
                        {
                            if (channel?.keyframes == null || channel.keyframes.Length == 0)
                            {
                                continue;
                            }
                            var index = Mathf.Clamp(
                                Mathf.RoundToInt(
                                    LovePlusUiAnimationEvaluator.Evaluate(channel, frame)),
                                0,
                                pai.textures.Length - 1);
                            if (textures.TryGetValue(
                                    Path.GetFileNameWithoutExtension(pai.textures[index]),
                                    out var sprite))
                            {
                                pane.Image.sprite = sprite;
                            }
                        }
                        break;
                }
            }
            if (scrolling != null) scrolling.TextureOffset = textureOffset;
            pane.Rect.anchoredPosition = position;
            pane.Rect.sizeDelta = size;
            pane.Rect.localScale = scale;
            pane.Rect.localEulerAngles = new Vector3(0f, 0f, rotation);
            if (pane.ParentAlpha != null) pane.ParentAlpha.alpha = parentAlpha;
            if (pane.FrameCornerColors != null) ApplyCornerColors(pane, pane.FrameCornerColors);
            if (pane.Image != null)
            {
                pane.Image.color = tint;
            }
        }

        /// <summary>
        /// Loads one original act. <paramref name="editorPackagePath"/> is the
        /// path under resource/ui/animations/partition0/romfs/Image; on device
        /// the same file lives under the external content root at
        /// <paramref name="externalRelativeRoot"/>.
        /// </summary>
        public static LovePlusBclanDocument LoadAct(
            string editorPackagePath,
            string externalRelativeRoot,
            string fileName)
        {
            var cacheKey = editorPackagePath + "/" + fileName;
            if (DocumentCache.TryGetValue(cacheKey, out var cached))
            {
                return cached;
            }
            try
            {
                var path = ResolvePath(editorPackagePath, externalRelativeRoot, fileName);
                if (!File.Exists(path))
                {
                    Report(cacheKey, $"path={path}");
                    DocumentCache[cacheKey] = null;
                    return null;
                }
                var loaded = JsonConvert.DeserializeObject<LovePlusBclanDocument>(
                    File.ReadAllText(path));
                if (loaded?.sections?.pai1 == null || loaded.sections.pai1.frame_size <= 0)
                {
                    throw new InvalidDataException(
                        $"BCLAN act is not playable: {fileName}");
                }
                DocumentCache[cacheKey] = loaded;
                return loaded;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException)
            {
                Report(cacheKey, $"error={exception.Message}");
                DocumentCache[cacheKey] = null;
                return null;
            }
        }

        private static string ResolvePath(
            string editorPackagePath,
            string externalRelativeRoot,
            string fileName)
        {
#if UNITY_EDITOR
            var romPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "rom",
                externalRelativeRoot,
                fileName));
            if (File.Exists(romPath)) return romPath;
            var externalPath = Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                externalRelativeRoot,
                fileName);
            if (File.Exists(externalPath)) return externalPath;
            var legacyPath = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "ui",
                "animations",
                "partition0",
                "romfs",
                "Image",
                editorPackagePath,
                fileName));
            return File.Exists(legacyPath) ? legacyPath : romPath;
#else
            return Path.Combine(
                LovePlusExternalContentRoot.DefaultPath,
                externalRelativeRoot,
                fileName);
#endif
        }

        private static void Report(string cacheKey, string detail)
        {
            if (ReportedMissing.Add(cacheKey))
            {
                Debug.LogWarning($"LOVEPLUS_BCLAN_ACT_UNAVAILABLE: act={cacheKey}, {detail}");
            }
        }
    }
}
