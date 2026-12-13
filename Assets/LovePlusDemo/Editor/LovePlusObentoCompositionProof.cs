using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Same-frame, un-clamped full-box and face geometry against actual expanded UI.</summary>
    internal static class LovePlusObentoCompositionProof
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        internal static bool Enabled => Environment.GetEnvironmentVariable("LOVEPLUS_OBENTO_COMPOSITION_QA") == "1";

        internal static void Inspect(LovePlusDemoBootstrap host, LovePlusLoverFoodPresenter presenter,
            Camera camera, string output, string name, int width, int height)
        {
            if (!Enabled) return;
            T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Private).GetValue(host);
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot", Private).GetValue(presenter);
            var food = root.GetComponentsInChildren<Renderer>().Where(Visible).ToArray();
            var fashion = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var actor = fashion.ActiveVisual;
            // External glTF renderers use source primitive names rather than the
            // embedded avatar's "face" prefix. Match the actual bound face TEXI,
            // as the existing model-inspection page does; never invent a head rect.
            var face = fashion.PublishedDrawOwners.SelectMany(o => o.Renderers).Distinct().Where(r => Visible(r) && r.sharedMaterials.Any(m =>
                m?.mainTexture != null && m.mainTexture.name.IndexOf("_face_", StringComparison.Ordinal) >= 0)).ToArray();
            Require(food.Length > 0 && face.Length > 0, "Composition requires the actual box and face renderers: " + food.Length + "/" + face.Length);
            var canvas = Get<Canvas>("canvas");
            var dialogue = Get<GameObject>("dialogueRoot").transform;
            var window = dialogue.Find("Original Dialogue Window");
            var speaker = dialogue.Find("Dialogue Speaker Layer");
            var status = dialogue.Find("Original Status Bar");
            var top = dialogue.Find("Original Top Bar");
            Require(window != null && window.gameObject.activeInHierarchy && speaker != null &&
                speaker.gameObject.activeInHierarchy && status != null && status.gameObject.activeInHierarchy,
                "Composition must keep the expanded dialogue, name layer and status visible.");
            var blockers = dialogue.GetComponentsInChildren<Graphic>().Where(g => g.enabled &&
                g.gameObject.activeInHierarchy && g.color.a * g.canvasRenderer.GetInheritedAlpha() > .001f &&
                (g.transform.IsChildOf(window) || g.transform.IsChildOf(speaker) ||
                 g.transform.IsChildOf(status) || top != null && g.transform.IsChildOf(top)))
                .Select(g => new { name = g.name, rect = ScreenRect(g.rectTransform, canvas.worldCamera) }).ToArray();
            var line = Get<Text>("dialogueLineText");
            var advance = Get<Button>("dialogueAdvanceButton");
            Require(line != null && !string.IsNullOrEmpty(line.text) && line.gameObject.activeInHierarchy &&
                advance != null && advance.gameObject.activeInHierarchy && advance.interactable,
                "Composition must preserve the live text and advance control.");
            var foodPoints = Project(camera, food);
            var facePoints = Project(camera, face);
            var foodRect = Bounds(foodPoints, width, height);
            var faceRect = Bounds(facePoints, width, height);
            var errors = new List<string>();
            if (foodPoints.Any(Outside)) errors.Add("Full box has un-clamped corners outside the actual viewport.");
            if (facePoints.Any(Outside)) errors.Add("Face has un-clamped corners outside the actual viewport.");
            foreach (var blocker in blockers)
            {
                if (foodRect.Overlaps(blocker.rect)) errors.Add("Full box overlaps " + blocker.name);
                if (faceRect.Overlaps(blocker.rect)) errors.Add("Face overlaps " + blocker.name);
            }
            var proof = JObject.FromObject(new { name, width, height, passed = errors.Count == 0, errors,
                fieldOfView = camera.fieldOfView, viewport = RectValues(camera.rect),
                fullBox = RectValues(foodRect), face = RectValues(faceRect),
                fullBoxRendererCount = food.Length, faceRendererCount = face.Length,
                foodPoints = foodPoints.Select(Vector).ToArray(), facePoints = facePoints.Select(Vector).ToArray(),
                blockers = blockers.Select(b => new { b.name, bounds = RectValues(b.rect) }).ToArray(),
                text = line.text, lineSize = new[] { line.rectTransform.rect.width, line.rectTransform.rect.height },
                foodMatrix = Matrix(root.localToWorldMatrix), actorMatrix = Matrix(actor.transform.localToWorldMatrix) });
            File.WriteAllText(Path.Combine(output, name + "-composition.json"), proof.ToString(Formatting.Indented));
            // Keep the actual failed frame: the caller asserts after Capture writes its PNG.
        }

        internal static void RequirePassed(string output, string name)
        {
            if (!Enabled) return;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(output, name + "-composition.json")));
            Require(proof.Value<bool>("passed"), "Obento composition failed: " + proof["errors"]);
        }

        internal static void RequireReleased(LovePlusDemoBootstrap host)
        {
            if (!Enabled) return;
            var controller = (LovePlusCameraPresentationController)typeof(LovePlusDemoBootstrap)
                .GetField("cameraPresentation", Private).GetValue(host);
            var leases = (System.Collections.IEnumerable)typeof(LovePlusCameraPresentationController)
                .GetField("activityFramingLeases", Private).GetValue(controller);
            Require(!leases.Cast<object>().Any() && !(bool)typeof(LovePlusCameraPresentationController)
                .GetField("fullActivityFraming", Private).GetValue(controller), "Returned activity retained a framing request.");
        }

        private static bool Visible(Renderer r) => r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy;
        private static Vector3[] Project(Camera camera, IEnumerable<Renderer> renderers) => renderers.SelectMany(r =>
            Enumerable.Range(0, 8).Select(i => camera.WorldToViewportPoint(r.bounds.center + Vector3.Scale(r.bounds.extents,
                new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1))))).ToArray();
        private static bool Outside(Vector3 p) => p.z <= 0 || p.x < 0 || p.x > 1 || p.y < 0 || p.y > 1;
        private static Rect Bounds(Vector3[] p, int width, int height) =>
            Rect.MinMaxRect(p.Min(v => v.x) * width, p.Min(v => v.y) * height, p.Max(v => v.x) * width, p.Max(v => v.y) * height);
        private static Rect ScreenRect(RectTransform rect, Camera camera)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners);
            var points = corners.Select(c => RectTransformUtility.WorldToScreenPoint(camera, c)).ToArray();
            return Rect.MinMaxRect(points.Min(p => p.x), points.Min(p => p.y), points.Max(p => p.x), points.Max(p => p.y));
        }
        private static float[] RectValues(Rect r) => new[] { r.xMin, r.yMin, r.xMax, r.yMax };
        private static float[] Vector(Vector3 v) => new[] { v.x, v.y, v.z };
        private static float[] Matrix(Matrix4x4 m) => Enumerable.Range(0, 16).Select(i => m[i / 4, i % 4]).ToArray();
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
