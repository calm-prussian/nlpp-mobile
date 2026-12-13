using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static void VerifyTownMapLayoutCapacity()
        {
            var bounds = new Rect(-132, -157, 264, 314);
            foreach (var anchor in new[] { Vector2.zero, new Vector2(130, 155), new Vector2(-130, -155) })
            {
                var occupied = new List<Rect> { new Rect(-131, -157, 72, 36), new Rect(61.5f, 144.5f, 69, 31) };
                // Densest native area: fourteen location rows plus four NPCs.
                for (var index = 0; index < 18; index++)
                {
                    var size = index < 4 ? new Vector2(24, 28) : new Vector2(84, 22);
                    Require(LovePlusTownMapLabelLayout.TryPlace(anchor, size, bounds, occupied, out var position),
                        "Dense map cluster could not retain every marker.");
                    var rect = new Rect(position - size / 2, size);
                    Require(rect.xMin >= bounds.xMin && rect.xMax <= bounds.xMax &&
                        rect.yMin >= bounds.yMin && rect.yMax <= bounds.yMax, "Dense map cluster escaped bounds.");
                    Require(occupied.All(other => !rect.Overlaps(other)), "Dense map cluster overlaps a control.");
                    occupied.Add(rect);
                }
            }
        }

        private static void VerifyTownMapLabels(GameObject panel)
        {
            VerifyTownMapLayoutCapacity();
            Canvas.ForceUpdateCanvases();
            var map = panel.GetComponentInChildren<LovePlusTownMapPresentation>();
            var buttons = panel.GetComponentsInChildren<Button>().Where(button =>
                button.name.StartsWith("Town Map Marker ") || button.name.StartsWith("Town Map Area ")).ToArray();
            Require(buttons.Length > 0, "Map has no visible markers.");
            var rectangles = new List<Rect>();
            var canvas = panel.GetComponentInParent<Canvas>().rootCanvas;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            // Match TryClick's render barrier. AUTO creates a new bubble after
            // OFF; ForceUpdateCanvases alone may leave its Graphic.depth at -1
            // until the UI camera renders (the 3D map camera is separate).
            if (camera != null) camera.Render();
            foreach (var button in buttons)
            {
                var rect = (RectTransform)button.transform;
                var bounds = new Rect(rect.anchoredPosition - rect.sizeDelta / 2, rect.sizeDelta);
                Require(((RectTransform)map.transform).rect.Contains(bounds.min) &&
                    ((RectTransform)map.transform).rect.Contains(bounds.max), button.name + " is clipped.");
                Require(rectangles.All(other => !other.Overlaps(bounds)), button.name + " overlaps another hit target.");
                rectangles.Add(bounds);
                var pointer = new PointerEventData(EventSystem.current)
                { position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center)) };
                var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
                // Speech balloons are allowed to overlap fixed labels.
                var firstFixedHit = hits.Select(hit => hit.gameObject.GetComponentInParent<Button>())
                    .FirstOrDefault(hit => hit == null || !hit.name.StartsWith("Town Map NPC "));
                Require(firstFixedHit == button,
                    button.name + " cannot receive a tap at its center " + pointer.position + "; hits=" +
                    string.Join(",", hits.Select(hit => hit.gameObject.name)) + "; graphicDepth=" +
                    button.GetComponent<Graphic>().depth + "; culled=" + button.GetComponent<Graphic>().canvasRenderer.cull);
                if (button.name.StartsWith("Town Map Marker "))
                {
                    var text = button.transform.Find("Label").GetComponent<Text>();
                    Require(text.fontSize == 9 && ((RectTransform)button.transform.Find("Label Plate")).rect.height == 18, "Place reverted to oversized menu control.");
                    Require(button.transform.Find("Shadow") == null, "Place reused the generic menu artwork.");
                }
            }
            var bootstrap = panel.GetComponentInParent<LovePlusDemoBootstrap>();
            if (bootstrap == null) bootstrap = UnityEngine.Object.FindObjectOfType<LovePlusDemoBootstrap>();
            foreach (var name in new[] { "townMapMarkers", "townMapSpeechMarkers" })
            {
                var markers = (IEnumerable)typeof(LovePlusDemoBootstrap).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(bootstrap);
                foreach (var marker in markers)
                {
                    var type = marker.GetType();
                    var rect = (RectTransform)type.GetField("Rect").GetValue(marker);
                    if (!rect.gameObject.activeSelf) continue;
                    var original = (float[])type.GetField("Position").GetValue(marker);
                    var projected = map.Project(original);
                    Require(((RectTransform)map.transform).rect.Contains(projected),
                        rect.name + " is visible without its original projected anchor in the viewport.");
                }
            }
            Debug.Log("LOVEPLUS_TOWN_MAP_LABELS_OK: " + buttons.Length + " visible native markers; no clipping/overlap; fixed-label raycasts and original anchor visibility verified.");
        }
    }
}
