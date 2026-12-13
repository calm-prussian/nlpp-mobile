using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static double obentoProbeStarted;
        private static int obentoProbeSample;
        private static readonly List<object> obentoProbeRows = new List<object>();

        private static void ResetDeferredObentoProbe()
        {
            obentoProbeStarted = 0; obentoProbeSample = 0; obentoProbeRows.Clear();
        }

        // Optional isolated diagnosis. Only the automation's next dialogue click
        // is delayed. Actual motion, VM data, resource identities and transforms
        // are observed; render-only variants are synchronously restored.
        private static void ProbeDeferredObento(ScenarioRuntime vm, LovePlusLoverFoodManagerState manager,
            LovePlusLoverFoodPresenter presenter, bool replay)
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_DEFERRED_OBENTO_PROBE") != "1" || replay ||
                obentoProbeSample >= 4 || presenter == null || !deferredObentoPlaced.Contains(vm) ||
                !manager.IsLunchBox || !manager.FoodsetPresentationReady || !manager.FoodsetVisible ||
                vm.PendingTicket?.Kind != ScenarioTicketKind.Dialogue ||
                Get<UnityScenarioScreenSink>("screenPresentation").OverlayAlpha > .01f) return;
            var now = EditorApplication.timeSinceStartup;
            if (obentoProbeStarted == 0)
            {
                obentoProbeStarted = now;
                deferredReady = now + 3.5;
            }
            if (now - obentoProbeStarted < obentoProbeSample) return;
            var scene = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            var actor = scene.ActiveVisual;
            var matrices = LovePlusNativeBoneMatrices.Bind(actor);
            var bone = actor.GetComponent<LovePlusModelIdentity>().BoneTransforms()[(int)manager.FoodsetBone];
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot", Private).GetValue(presenter);
            var renderers = root.GetComponentsInChildren<Renderer>().Where(r => r.enabled && r.gameObject.activeInHierarchy).ToArray();
            obentoProbeRows.Add(new { sample = obentoProbeSample, seconds = now - obentoProbeStarted,
                ticket = vm.PendingTicket.Id, scene.CurrentMotionSelector, scene.MotionPhaseFrame,
                phase = scene.MotionOwner?.Phase, ownerFrame = scene.MotionOwner?.Frame,
                actor = Matrix(actor.transform.localToWorldMatrix), bone = Matrix(matrices.World(bone)),
                food = Matrix(root.localToWorldMatrix), localFood = Matrix(Matrix4x4.TRS(root.localPosition, root.localRotation, root.localScale)),
                parentFood = Matrix(root.parent.localToWorldMatrix),
                renderers = renderers.Select(r => new { r.name, center = ObentoVector(r.bounds.center), size = ObentoVector(r.bounds.size) }).ToArray() });
            LovePlusScenarioCapture.Capture(host, output, "obento-probe-time-" + obentoProbeSample, 720, 1592);
            if (++obentoProbeSample == 4) ProbeObentoLayers(vm, scene, renderers);
            File.WriteAllText(Path.Combine(output, "obento-probe.json"), JsonConvert.SerializeObject(obentoProbeRows, Formatting.Indented));
        }

        private static float[] Matrix(Matrix4x4 value) => Enumerable.Range(0, 16).Select(i => value[i / 4, i % 4]).ToArray();

        private static void ProbeObentoLayers(ScenarioRuntime vm, LovePlusExternalModelCommandSession scene, Renderer[] food)
        {
            var before = JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot());
            var camera = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var framing = (bool)typeof(LovePlusCameraPresentationController).GetField("fullActivityFraming", Private).GetValue(camera);
            var canvas = Get<Canvas>("canvas");
            var group = canvas.GetComponent<CanvasGroup>(); var added = group == null;
            if (added) group = canvas.gameObject.AddComponent<CanvasGroup>();
            var alpha = group.alpha;
            var actors = scene.PublishedDrawOwners.SelectMany(o => o.Renderers).Distinct().ToArray();
            var actorFlags = actors.Select(r => r.forceRenderingOff).ToArray();
            var foodFlags = food.Select(r => r.forceRenderingOff).ToArray();
            try
            {
                group.alpha = 0;
                camera.SetFullActivityFraming(true);
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-wide-both", 720, 1592);
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-native-aperture-both", 400, 240,
                    c => c.fieldOfView = camera.OriginalFieldOfViewDegrees);
                foreach (var renderer in actors) renderer.forceRenderingOff = true;
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-wide-food", 720, 1592);
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-native-aperture-food", 400, 240,
                    c => c.fieldOfView = camera.OriginalFieldOfViewDegrees);
                for (var i = 0; i < actors.Length; i++) actors[i].forceRenderingOff = actorFlags[i];
                foreach (var renderer in food) renderer.forceRenderingOff = true;
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-wide-actor", 720, 1592);
                foreach (var renderer in actors) renderer.forceRenderingOff = true;
                LovePlusScenarioCapture.Capture(host, output, "obento-probe-wide-background", 720, 1592);
            }
            finally
            {
                for (var i = 0; i < actors.Length; i++) actors[i].forceRenderingOff = actorFlags[i];
                for (var i = 0; i < food.Length; i++) food[i].forceRenderingOff = foodFlags[i];
                group.alpha = alpha;
                if (added) UnityEngine.Object.DestroyImmediate(group);
                camera.SetFullActivityFraming(framing);
            }
            Require(before == JsonConvert.SerializeObject(vm.GameState.CaptureSnapshot()), "Obento render probe changed VM/RNG state.");
        }
    }
}
