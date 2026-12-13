using System;
using System.IO;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDatePreparationHeartComparison
    {
        public static void Capture(Font font, string folder)
        {
            var root = new GameObject("Ability Heart Comparison", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var cameraObject = new GameObject("Heart Comparison Camera", typeof(Camera));
            var target = new RenderTexture(1200, 600, 24);
            var pixels = new Texture2D(1200, 600, TextureFormat.RGBA32, false);
            var oldActive = RenderTexture.active;
            try
            {
                var camera = cameraObject.GetComponent<Camera>(); camera.enabled = false;
                camera.transform.position = new Vector3(0, 0, -10); camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(241, 247, 246, 255);
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera; canvas.planeDistance = 1;
                var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(400, 200); scaler.matchWidthOrHeight = 0;
                Text("Original Heading", "原版贴图：未选／点亮", -99, 84, 180, 13);
                Text("Redraw Heading", "代码高清绘制：未选／点亮", 99, 84, 190, 13);
                var suffixes = new[] { "Mv", "Kw", "Sn", "Cm" };
                var names = new[] { "运动", "知识", "感性", "魅力" };
                var alpha = new byte[] { 110, 120, 90, 140 };
                for (var axis = 0; axis < 4; axis++)
                for (var column = 0; column < 2; column++)
                {
                    var x = column == 0 ? -99 : 99; var y = 48 - axis * 34;
                    var row = Rect(names[axis] + " Comparison " + column, root.transform, new Vector2(x, y), new Vector2(180, 30));
                    var frame = row.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                    frame.Configure(5); frame.color = new Color32(30, 42, 44, 255); frame.raycastTarget = false;
                    Text(names[axis] + " Label " + column, names[axis], x - 57, y, 52, 12, Color.white);
                    for (var selected = 0; selected < 2; selected++)
                    {
                        var holder = Rect("Heart " + column + " " + axis + " " + selected, row,
                            new Vector2(2 + selected * 47, 0), new Vector2(26, 24));
                        if (column == 0)
                        {
                            var texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Schedule/Scd_Status_Heart_" + suffixes[axis]);
                            if (texture == null) throw new InvalidOperationException("Original comparison heart missing: " + suffixes[axis]);
                            var image = holder.gameObject.AddComponent<RawImage>(); image.texture = texture;
                            image.color = new Color32(255, 255, 255, selected == 0 ? alpha[axis] : axis == 2 ? (byte)239 : (byte)255);
                            image.raycastTarget = false;
                        }
                        else
                        {
                            var graphic = holder.gameObject.AddComponent<LovePlusDatePowerHeartGraphic>();
                            graphic.Configure(axis, selected != 0); graphic.raycastTarget = false;
                        }
                    }
                }
                foreach (var item in root.GetComponentsInChildren<Transform>(true)) item.gameObject.layer = 30;
                Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1200, 600), 0, 0); pixels.Apply();
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, "ability-hearts-original-vs-redraw.png"), pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = oldActive;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }

            void Text(string name, string value, float x, float y, float width, int size, Color? tint = null)
            {
                var label = Rect(name, root.transform, new Vector2(x, y), new Vector2(width, 24)).gameObject.AddComponent<Text>();
                LovePlusFonts.Bind(label, font); label.text = value; label.fontSize = size;
                label.alignment = TextAnchor.MiddleCenter; label.color = tint ?? new Color32(46, 62, 64, 255);
                label.raycastTarget = false; label.supportRichText = false;
            }
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false); rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size; return rect;
        }
    }
}
