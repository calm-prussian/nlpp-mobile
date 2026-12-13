using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusEventGalleryReplaySmokeTest
    {
        private static int capsuleStaffProbeMode = -1, capsuleStaffProbeStep;
        private static double capsuleStaffProbeNext;
        private static bool capsuleStaffProbeStopped, capsuleStaffProbeVisible;
        private static readonly List<object> capsuleStaffProbeFrames = new List<object>();

        private static void ConfigureCapsuleStaffProbe()
        {
            capsuleStaffProbeMode = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_STAFF_PROBE_MODE"), out var mode) ? mode : -1;
            if (capsuleStaffProbeMode < -1 || capsuleStaffProbeMode > 1) throw new ArgumentOutOfRangeException("Staff probe mode");
            capsuleStaffProbeStep = 0; capsuleStaffProbeStopped = capsuleStaffProbeVisible = false;
            capsuleStaffProbeFrames.Clear();
        }

        private static bool ObserveCapsuleStaffProbe(int mode)
        {
            if (capsuleStaffProbeMode < 0) return false;
            if (capsuleStaffProbeStep == 0)
            {
                if (mode != capsuleStaffProbeMode) return false;
                CaptureStaffProbe(); capsuleStaffProbeStep = 1;
                capsuleStaffProbeNext = EditorApplication.timeSinceStartup + .3;
                return true;
            }
            if (capsuleStaffProbeStep >= 3) return true;
            if (EditorApplication.timeSinceStartup < capsuleStaffProbeNext) return true;
            CaptureStaffProbe();
            if (++capsuleStaffProbeStep < 3)
            { capsuleStaffProbeNext = EditorApplication.timeSinceStartup + 1; return true; }
            NeedCapsule(!Get<Button>(host, "eventGallerySkipButton").gameObject.activeInHierarchy &&
                Get<Button>(host, "capsuleExitButton") == null, "credits run without dialogue playback controls");
            var runtime = Get<ScenarioRuntimeDriver>(host, "scenarioDriver").Runtime;
            var ticket = runtime.PendingTicket;
            Call("FinishCapsulePlayback", LovePlusCapsulePlaybackSession.ExitKind.StartStop, null, true);
            if (ticket != null && runtime.Status == ScenarioRuntimeStatus.Suspended) runtime.Resume(ticket);
            capsuleStaffProbeStopped = Get<LovePlusCapsulePlaybackSession>(host, "capsulePlayback") == null;
            stage = 2;
            NeedCapsule(capsuleStaffProbeStopped && capsuleStaffProbeVisible, "staff credits render before the owner retires");
            return true;
        }

        private static void CaptureStaffProbe()
        {
            var name = $"staff-probe-{capsuleStaffProbeMode}-{capsuleStaffProbeStep}";
            var canvas = Get<Canvas>(host, "canvas");
            var graphics = new List<object>();
            LovePlusScenarioCapture.Capture(host, output, name, 720, 1280, verify: () =>
            {
                foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true).Where(g =>
                    g.name.StartsWith("Credit ")))
                {
                    var owner = graphic.canvas;
                    graphics.Add(new { graphic.name, text = (graphic as Text)?.text, font = (graphic as Text)?.fontSize,
                        color = new[] { graphic.color.r, graphic.color.g, graphic.color.b, graphic.color.a },
                        active = graphic.gameObject.activeInHierarchy, graphic.canvasRenderer.cull,
                        alpha = graphic.canvasRenderer.GetAlpha(), inheritedAlpha = graphic.canvasRenderer.GetInheritedAlpha(),
                        material = graphic.materialForRendering?.name, texture = graphic.mainTexture?.name,
                        order = owner.sortingOrder, owner.overrideSorting,
                        rect = new[] { graphic.rectTransform.rect.x, graphic.rectTransform.rect.y, graphic.rectTransform.rect.width, graphic.rectTransform.rect.height } });
                }
            });
            capsulePngs++;
            var image = new Texture2D(2, 2);
            int creditWhite;
            try
            {
                NeedCapsule(image.LoadImage(File.ReadAllBytes(Path.Combine(output, name + ".png"))), "staff pixel frame loaded");
                creditWhite = image.GetPixels(0, 0, 720, 400).Count(c => c.a > .9f && c.r > .7f && c.g > .7f && c.b > .7f);
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
            if (capsuleStaffProbeStep == 2) capsuleStaffProbeVisible = creditWhite > 100;
            capsuleStaffProbeFrames.Add(new { mode = capsuleStaffProbeMode, step = capsuleStaffProbeStep, creditWhite, graphics });
            File.WriteAllText(Path.Combine(output, "staff-probe.json"), JsonConvert.SerializeObject(capsuleStaffProbeFrames, Formatting.Indented));
        }
    }
}
