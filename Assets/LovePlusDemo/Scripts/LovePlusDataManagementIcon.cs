using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original DataDelete texture/alpha acts with crisp8x redraws; vector slot status symbols.</summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusDataManagementIcon : MaskableGraphic
    {
        public enum Kind { GameDelete, GalleryDelete, Saved, Empty, Import3ds, LocalTransfer, ResourcePatch }
        private sealed class Part
        {
            public string name, pane;
            public Dictionary<string, LovePlusBclanDocument> acts;
        }
        private sealed class Pack { public Part[] parts; }
        private static Pack pack;
        private static readonly Dictionary<string, Texture2D> drawings = new();
        private static bool missingReported;
        private static Texture2D importDrawing;
        private static Texture2D localTransferDrawing;
        private static Texture2D resourceUpdateDrawing;

        internal static void ClearCache()
        {
            pack = null;
            drawings.Clear();
            missingReported = false;
            importDrawing = null;
            localTransferDrawing = null;
            resourceUpdateDrawing = null;
        }
        private Kind kind;
        private bool disabled, configured;
        private Texture2D[] nativeTextures;
        private LovePlusUiAnimationClock clock;
        private LovePlusBclanChannel textureChannel, alphaChannel;
        private int nativeTextureIndex;
        private float nativeAlpha = 1;

        public Kind IconKind => kind;
        public bool NativeAnimationReady => nativeTextures != null && clock != null;
        public float NativeFrame => clock?.Frame ?? 0;
        public int NativeTextureIndex => nativeTextureIndex;
        public float NativeOpacity => nativeAlpha;
        public string NativeAct => disabled ? "02" : "01";
        public override Texture mainTexture => NativeAnimationReady ? nativeTextures[nativeTextureIndex] :
            kind == Kind.Import3ds && importDrawing != null ? importDrawing :
            kind == Kind.LocalTransfer && localTransferDrawing != null ? localTransferDrawing :
            kind == Kind.ResourcePatch && resourceUpdateDrawing != null ? resourceUpdateDrawing : base.mainTexture;

        public void Configure(Kind value, bool isDisabled)
        {
            kind = value;
            disabled = isDisabled;
            configured = true;
            if (kind == Kind.Import3ds && importDrawing == null)
                importDrawing = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DataManagementRedraw/DD_Data_iconImport3ds");
            else if (kind == Kind.LocalTransfer && localTransferDrawing == null)
                localTransferDrawing = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DataManagementRedraw/DD_Data_iconLocalTransfer");
            else if (kind == Kind.ResourcePatch && resourceUpdateDrawing == null)
                resourceUpdateDrawing = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DataManagementRedraw/DD_Data_iconResourceUpdate");
            PrepareNativeAnimation();
            SetAllDirty();
        }

        private void PrepareNativeAnimation()
        {
            nativeTextures = null;
            clock = null;
            nativeTextureIndex = 0;
            nativeAlpha = 1;
            if (!configured || (kind != Kind.GameDelete && kind != Kind.GalleryDelete)) return;
            if (pack == null)
            {
                var source = LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/DataManagementNative/presentation");
                if (source != null) pack = JsonConvert.DeserializeObject<Pack>(source.text);
            }
            var part = pack?.parts.SingleOrDefault(item => item.name ==
                (kind == Kind.GameDelete ? "Pts_DD_icon01" : "Pts_DD_icon02"));
            if (part == null || !part.acts.TryGetValue(NativeAct, out var act))
            {
                ReportMissing(); return;
            }
            var frames = act.sections.pai1.textures.Select(path =>
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!drawings.TryGetValue(name, out var drawing) || drawing == null)
                    drawings[name] = drawing = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DataManagementRedraw/" + name)
                        ?? LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DataManagementNative/" + name);
                return drawing;
            }).ToArray();
            if (frames.Length == 0 || frames.Any(frame => frame == null))
            {
                ReportMissing(); return;
            }
            nativeTextures = frames;
            textureChannel = act.sections.pai1.entries.Where(entry => entry.name == part.pane)
                .SelectMany(entry => entry.tags).Where(tag => tag.tag == "CLTP")
                .SelectMany(tag => tag.entries).Single(channel => channel.target_name == "Image1");
            alphaChannel = act.sections.pai1.entries.Where(entry => entry.name == part.pane)
                .SelectMany(entry => entry.tags).Where(tag => tag.tag == "CLVC")
                .SelectMany(tag => tag.entries).Single(channel => channel.target_name == "PaneAlpha");
            clock = new LovePlusUiAnimationClock(act.sections.pai1.frame_size, act.sections.pai1.loop);
            clock.Play();
            ApplyNativeFrame();
        }

        private static void ReportMissing()
        {
            if (missingReported) return;
            missingReported = true;
            Debug.LogWarning("LOVEPLUS_DATA_DELETE_ICON_NATIVE_MISSING: using the existing vector fallback.");
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (configured) PrepareNativeAnimation();
        }

        private void Update() => AdvanceAnimation(Time.unscaledDeltaTime);

        public void AdvanceAnimation(float seconds)
        {
            if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
            if (!NativeAnimationReady) return;
            clock.Advance(seconds);
            ApplyNativeFrame();
        }

        private void ApplyNativeFrame()
        {
            var texture = Mathf.Clamp(Mathf.RoundToInt(LovePlusUiAnimationEvaluator.Evaluate(textureChannel, clock.Frame)),
                0, nativeTextures.Length - 1);
            var alpha = LovePlusUiAnimationEvaluator.Evaluate(alphaChannel, clock.Frame) / 255f;
            if (nativeTextureIndex != texture)
            {
                nativeTextureIndex = texture;
                SetMaterialDirty();
            }
            if (Mathf.Abs(nativeAlpha - alpha) > .0001f)
            {
                nativeAlpha = alpha;
                SetVerticesDirty();
            }
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (NativeAnimationReady ||
                (kind == Kind.Import3ds && importDrawing != null) ||
                (kind == Kind.LocalTransfer && localTransferDrawing != null) ||
                (kind == Kind.ResourcePatch && resourceUpdateDrawing != null))
            {
                var rect = rectTransform.rect;
                var tint = color;
                tint.a *= nativeAlpha;
                mesh.AddVert(new Vector3(rect.xMin, rect.yMin, 0), tint, Vector2.zero);
                mesh.AddVert(new Vector3(rect.xMin, rect.yMax, 0), tint, Vector2.up);
                mesh.AddVert(new Vector3(rect.xMax, rect.yMax, 0), tint, Vector2.one);
                mesh.AddVert(new Vector3(rect.xMax, rect.yMin, 0), tint, Vector2.right);
                mesh.AddTriangle(0, 1, 2); mesh.AddTriangle(0, 2, 3);
                return;
            }
            var edge = disabled ? new Color32(184, 188, 188, 255) : new Color32(143, 154, 156, 255);
            var pale = new Color32(227, 238, 238, 255);
            if (kind == Kind.Saved)
            {
                Disc(16, 16, 15.5f, edge); Disc(16, 16, 14.7f, Color.white);
                for (var i = 0; i < 8; i++)
                {
                    var a = i * Mathf.PI / 4;
                    Disc(16 + Mathf.Cos(a) * 11.7f, 16 + Mathf.Sin(a) * 11.7f, 1.5f, edge);
                    Disc(16 + Mathf.Cos(a) * 11.7f, 16 + Mathf.Sin(a) * 11.7f, 1, pale);
                }
                Heart(16, 16, 1, edge); Heart(16, 16.2f, .85f, pale);
            }
            else if (kind == Kind.Empty)
            {
                Box(2, 2, 30, 30, new Color32(164, 219, 221, 255));
                Frame(5, 4, 27, 28, Color.white); Frame(7, 6, 25, 26, Color.white);
                Line(new Vector2(11, 17), new Vector2(21, 17), 1, Color.white);
                Polygon(Color.white, new Vector2(13, 11), new Vector2(19, 11), new Vector2(16, 8));
            }
            else if (kind == Kind.Import3ds)
            {
                var accent = edge;
                // Hinged handheld on the left, with its two screens and controls.
                Box(3, 15, 30, 30, pale);
                Frame(3, 15, 30, 30, edge);
                Box(8, 19, 25, 26, new Color32(165, 218, 224, 255));
                Box(3, 2, 30, 14, pale);
                Frame(3, 2, 30, 14, edge);
                Frame(12, 5, 22, 11, edge);
                Line(new Vector2(5, 8), new Vector2(10, 8), 1.2f, edge);
                Line(new Vector2(7.5f, 5.5f), new Vector2(7.5f, 10.5f), 1.2f, edge);
                Disc(25, 9, 1, edge);
                Disc(27, 6, 1, edge);
                // A transfer arrow points to the upright save file.
                Line(new Vector2(32, 16), new Vector2(43, 16), 2, accent);
                Polygon(accent, new Vector2(40, 20), new Vector2(46, 16), new Vector2(40, 12));
                Box(48, 5, 61, 25, pale);
                Frame(48, 5, 61, 25, edge);
                Heart(54.5f, 16, .59f, accent);
                Line(new Vector2(51, 9), new Vector2(58, 9), 1, edge);
            }
            else if (kind == Kind.LocalTransfer)
            {
                var accent = edge;
                Box(5, 3, 25, 29, Color.white);
                Frame(5, 3, 25, 29, edge);
                Frame(8, 7, 22, 24, edge);
                Line(new Vector2(12, 26.8f), new Vector2(18, 26.8f), 1.1f, edge);
                Disc(15, 5, 1.1f, edge);
                Line(new Vector2(29, 19.5f), new Vector2(42, 19.5f), 1.8f, accent);
                Polygon(accent, new Vector2(39, 22.5f), new Vector2(44, 19.5f), new Vector2(39, 16.5f));
                Line(new Vector2(31, 12.5f), new Vector2(44, 12.5f), 1.8f, accent);
                Polygon(accent, new Vector2(34, 15.5f), new Vector2(29, 12.5f), new Vector2(34, 9.5f));
                Box(48, 5, 61, 25, pale);
                Frame(48, 5, 61, 25, edge);
                Heart(54.5f, 16, .59f, accent);
                Line(new Vector2(51, 9), new Vector2(58, 9), 1, edge);
            }
            else if (kind == Kind.ResourcePatch)
            {
                // Pure monochrome line-art fallback: folder -> smartphone
                Box(3, 6, 26, 22, Color.white);
                Frame(3, 6, 26, 22, edge);
                Box(3, 22, 13, 25, Color.white);
                Frame(3, 22, 13, 25, edge);
                Line(new Vector2(3.5f, 18.5f), new Vector2(25.5f, 18.5f), 0.9f, edge);
                Line(new Vector2(29.5f, 16), new Vector2(39.5f, 16), 1.8f, edge);
                Polygon(edge, new Vector2(36.5f, 19.2f), new Vector2(41, 16), new Vector2(36.5f, 12.8f));
                Box(43, 3, 61, 29, Color.white);
                Frame(43, 3, 61, 29, edge);
                Frame(46, 7, 58, 24, edge);
                Line(new Vector2(49.5f, 26.8f), new Vector2(54.5f, 26.8f), 1.0f, edge);
                Disc(52, 5, 1.0f, edge);
            }
            else
            {
                if (kind == Kind.GalleryDelete)
                {
                    Frame(1, 9, 27, 28, edge); Frame(4, 5, 30, 24, edge);
                    Heart(17, 14, .7f, edge);
                }
                else
                {
                    Frame(4, 5, 29, 28, edge); Frame(7, 10, 26, 25, edge);
                    Polygon(edge, new Vector2(14, 9), new Vector2(20, 9), new Vector2(17, 6));
                }
                Frame(37, 2, 59, 24, edge);
                for (var x = 42; x <= 54; x += 6) Box(x, 6, x + 1.5f, 21, edge);
                Line(new Vector2(36, 28), new Vector2(60, 25), 1.7f, edge);
                Line(new Vector2(43, 30), new Vector2(51, 29), 1.7f, edge);
            }

            void Frame(float x, float y, float right, float top, Color tint)
            {
                Box(x, y, right, y + 1.2f, tint); Box(x, top - 1.2f, right, top, tint);
                Box(x, y, x + 1.2f, top, tint); Box(right - 1.2f, y, right, top, tint);
            }
            void Heart(float x, float y, float scale, Color tint)
            {
                Disc(x - 3 * scale, y + 2 * scale, 4 * scale, tint);
                Disc(x + 3 * scale, y + 2 * scale, 4 * scale, tint);
                Polygon(tint, new Vector2(x - 6.8f * scale, y + scale), new Vector2(x + 6.8f * scale, y + scale), new Vector2(x, y - 7 * scale));
            }
            void Box(float x, float y, float right, float top, Color tint) => Polygon(tint,
                new Vector2(x, y), new Vector2(right, y), new Vector2(right, top), new Vector2(x, top));
            void Line(Vector2 a, Vector2 b, float width, Color tint)
            {
                var delta = (b - a).normalized;
                var n = new Vector2(-delta.y, delta.x) * width / 2;
                Polygon(tint, a - n, b - n, b + n, a + n);
            }
            void Disc(float x, float y, float radius, Color tint)
            {
                var points = new Vector2[64];
                for (var i = 0; i < points.Length; i++)
                {
                    var a = i * Mathf.PI * 2 / points.Length;
                    points[i] = new Vector2(x + Mathf.Cos(a) * radius, y + Mathf.Sin(a) * radius);
                }
                Polygon(tint, points);
            }
            void Polygon(Color tint, params Vector2[] points)
            {
                var first = mesh.currentVertCount;
                var rect = rectTransform.rect;
                var width = kind == Kind.Saved || kind == Kind.Empty ? 32 : 64;
                foreach (var point in points)
                    mesh.AddVert(new Vector3(rect.xMin + point.x / width * rect.width,
                        rect.yMin + point.y / 32 * rect.height), tint, Vector2.zero);
                for (var i = 1; i < points.Length - 1; i++) mesh.AddTriangle(first, first + i, first + i + 1);
            }
        }
    }
}
