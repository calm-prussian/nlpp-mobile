using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>One stable page image bends around a moving cylindrical fold, revealing the ready next sheet.</summary>
    public sealed class LovePlusAlbumPageTurn : MaskableGraphic
    {
        private RenderTexture snapshot;
        private LovePlusAlbumPageBack back;
        private LovePlusAlbumPageShadow shadow;
        private float progress;
        private int direction;
        public override UnityEngine.Texture mainTexture => snapshot;
        public float Progress => progress;

        public void Initialize(RenderTexture image, int turnDirection)
        {
            snapshot = image; direction = turnDirection; raycastTarget = false;
            var shade = LovePlusPhotoAlbumView.Rect("Fold Shadow", transform, Vector2.zero, Vector2.zero);
            Stretch(shade); shadow = shade.gameObject.AddComponent<LovePlusAlbumPageShadow>(); shadow.Owner = this; shadow.raycastTarget = false;
            // Shadow is behind both faces; siblings order is controlled by separate rects.
            shade.SetParent(transform.parent, false); shade.SetAsFirstSibling();
            var reverse = LovePlusPhotoAlbumView.Rect("Paper Back", transform, Vector2.zero, Vector2.zero);
            Stretch(reverse); back = reverse.gameObject.AddComponent<LovePlusAlbumPageBack>(); back.Owner = this; back.raycastTarget = false;
            SetProgress(0);
        }
        public void SetProgress(float value)
        {
            progress = Mathf.Clamp01(value); SetVerticesDirty();
            if (back != null) back.SetVerticesDirty(); if (shadow != null) shadow.SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh) { Populate(mesh, false); }
        internal void Populate(VertexHelper mesh, bool reverse)
        {
            mesh.Clear();
            var rect = rectTransform.rect; var width = rect.width; var radius = width * .075f;
            var eased = Mathf.SmoothStep(0, 1, progress);
            var fold = Mathf.Lerp(width, -radius * 1.05f, eased);
            var split = Mathf.Clamp(fold + radius * Mathf.PI / 2, 0, width);
            const int segments = 96;
            for (var i = 0; i < segments; i++)
            {
                var a = width * i / segments; var b = width * (i + 1) / segments;
                if (reverse) a = Mathf.Max(a, split); else b = Mathf.Min(b, split);
                if (b <= a) continue;
                Edge(rect, a, fold, radius, reverse, out var bottomA, out var topA, out var tintA);
                Edge(rect, b, fold, radius, reverse, out var bottomB, out var topB, out var tintB);
                var uA = direction > 0 ? a / width : 1 - a / width;
                var uB = direction > 0 ? b / width : 1 - b / width;
                var start = mesh.currentVertCount;
                mesh.AddVert(bottomA, tintA, new Vector2(uA, 0)); mesh.AddVert(topA, tintA, new Vector2(uA, 1));
                mesh.AddVert(topB, tintB, new Vector2(uB, 1)); mesh.AddVert(bottomB, tintB, new Vector2(uB, 0));
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
        private void Edge(Rect rect, float u, float fold, float radius, bool reverse, out Vector3 bottom, out Vector3 top, out Color tint)
        {
            var angle = Mathf.Clamp((u - fold) / radius, 0, Mathf.PI);
            var x = u <= fold ? u : u <= fold + Mathf.PI * radius
                ? fold + radius * Mathf.Sin(angle) : fold - (u - fold - Mathf.PI * radius);
            var bend = Mathf.Sin(angle);
            x = direction > 0 ? rect.xMin + x : rect.xMax - x;
            var inset = bend * rect.height * .012f;
            bottom = new Vector3(x, rect.yMin + inset); top = new Vector3(x, rect.yMax - inset);
            var light = 1 - bend * (reverse ? .18f : .14f);
            tint = reverse ? new Color(.98f * light, .965f * light, .93f * light, 1) : new Color(light, light, light, 1);
        }
        internal void PopulateShadow(VertexHelper mesh)
        {
            mesh.Clear(); var rect = rectTransform.rect; var radius = rect.width * .075f;
            var fold = Mathf.Lerp(rect.width, -radius * 1.05f, Mathf.SmoothStep(0, 1, progress));
            var strength = Mathf.Sin(progress * Mathf.PI) * .22f;
            const int steps = 12;
            for (var i = 0; i < steps; i++)
            {
                var a = Mathf.Clamp(fold + radius * i / steps * 2, 0, rect.width);
                var b = Mathf.Clamp(fold + radius * (i + 1) / steps * 2, 0, rect.width);
                if (a == b) continue;
                var xA = direction > 0 ? rect.xMin + a : rect.xMax - a; var xB = direction > 0 ? rect.xMin + b : rect.xMax - b;
                var start = mesh.currentVertCount; var alpha = strength * (1 - i / (float)steps);
                mesh.AddVert(new Vector3(xA, rect.yMin), new Color(0, 0, 0, alpha), Vector2.zero);
                mesh.AddVert(new Vector3(xA, rect.yMax), new Color(0, 0, 0, alpha), Vector2.zero);
                mesh.AddVert(new Vector3(xB, rect.yMax), new Color(0, 0, 0, alpha - strength / steps), Vector2.zero);
                mesh.AddVert(new Vector3(xB, rect.yMin), new Color(0, 0, 0, alpha - strength / steps), Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2); mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
        protected override void OnDestroy()
        {
            if (snapshot != null) { snapshot.Release(); if (Application.isPlaying) Destroy(snapshot); else DestroyImmediate(snapshot); snapshot = null; }
            base.OnDestroy();
        }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }

        // Capture only the complete sheet, with a dedicated camera away from every gameplay camera.
        // All transforms/layers are restored before rendering another frame, even if capture fails.
        internal static RenderTexture Capture(RectTransform sheet, Vector2 size)
        {
            var activeTarget = RenderTexture.active;
            var parent = sheet.parent; var sibling = sheet.GetSiblingIndex();
            var min = sheet.anchorMin; var max = sheet.anchorMax; var pivot = sheet.pivot;
            var position = sheet.anchoredPosition; var dimensions = sheet.sizeDelta;
            var scale = sheet.localScale; var rotation = sheet.localRotation;
            var transforms = sheet.GetComponentsInChildren<Transform>(true); var layers = new int[transforms.Length];
            var canvas = sheet.GetComponentInParent<Canvas>();
            var root = new GameObject("Album Snapshot", typeof(RectTransform), typeof(Canvas));
            var captureCanvas = root.GetComponent<Canvas>(); captureCanvas.renderMode = RenderMode.WorldSpace;
            captureCanvas.scaleFactor = canvas == null ? 3 : Mathf.Max(3, canvas.scaleFactor);
            root.transform.position = new Vector3(-20000, -20000, -20000);
            ((RectTransform)root.transform).sizeDelta = size;
            var cameraObject = new GameObject("Album Snapshot Camera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.transform.position = root.transform.position + new Vector3(0, 0, -10);
            camera.orthographic = true; camera.orthographicSize = size.y / 2; camera.cullingMask = 1 << 31;
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.clear; camera.allowHDR = false;
            var width = Mathf.Clamp(Mathf.CeilToInt(size.x * captureCanvas.scaleFactor), 480, 1080);
            var image = new RenderTexture(width, Mathf.Clamp(Mathf.RoundToInt(width * size.y / size.x), 1, 2400), 24, RenderTextureFormat.ARGB32);
            image.name = "Album Stable Page";
            try
            {
                root.layer = 31;
                for (var i = 0; i < transforms.Length; i++) { layers[i] = transforms[i].gameObject.layer; transforms[i].gameObject.layer = 31; }
                sheet.SetParent(root.transform, false); sheet.anchorMin = sheet.anchorMax = sheet.pivot = new Vector2(.5f, .5f);
                sheet.sizeDelta = size; sheet.anchoredPosition = Vector2.zero; sheet.localScale = Vector3.one; sheet.localRotation = Quaternion.identity;
                image.Create(); camera.targetTexture = image; Canvas.ForceUpdateCanvases(); camera.Render(); return image;
            }
            catch { image.Release(); if (Application.isPlaying) Destroy(image); else DestroyImmediate(image); throw; }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = activeTarget;
                sheet.SetParent(parent, false); sheet.SetSiblingIndex(sibling); sheet.anchorMin = min; sheet.anchorMax = max; sheet.pivot = pivot;
                sheet.sizeDelta = dimensions; sheet.anchoredPosition = position; sheet.localScale = scale; sheet.localRotation = rotation;
                for (var i = 0; i < transforms.Length; i++) transforms[i].gameObject.layer = layers[i];
                LovePlusPhotoAlbumView.Remove(root); LovePlusPhotoAlbumView.Remove(cameraObject);
                Canvas.ForceUpdateCanvases();
            }
        }
    }
    public sealed class LovePlusAlbumPageBack : MaskableGraphic
    {
        internal LovePlusAlbumPageTurn Owner;
        protected override void OnPopulateMesh(VertexHelper mesh) { if (Owner != null) Owner.Populate(mesh, true); else mesh.Clear(); }
    }
    public sealed class LovePlusAlbumPageShadow : MaskableGraphic
    {
        internal LovePlusAlbumPageTurn Owner;
        protected override void OnPopulateMesh(VertexHelper mesh) { if (Owner != null) Owner.PopulateShadow(mesh); else mesh.Clear(); }
    }
}
