using System;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class EventBackgroundLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build", "event-background-lifecycle-cases.json")));
            Require((string)fixture["code_sha256"] == LovePlusEventBackgroundLifecycleTable.CodeSha256,
                "EventBg fixture uses the locked original binary");
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var model = new LovePlusEventBackgroundLifecycle((int)row["initial"][0],
                    (uint)row["initial"][1], (float)row["initial"][2]);
                var before = model.ResourceId;
                var events = new JArray();
                switch ((string)row["op"])
                {
                    case "start":
                        Require(model.Start((uint)row["selector"]) == (bool)row["expected"]["accepted"],
                            "native start acceptance " + count);
                        if (before != model.ResourceId)
                        {
                            if (before != 0) events.Add(new JArray("release", before));
                            events.Add(new JArray("load", model.ResourceId));
                        }
                        break;
                    case "end": model.End(); break;
                    case "tick":
                        model.Tick((long)row["nanoseconds"], (bool)row["ready"]);
                        if (before != 0 && model.ResourceId == 0) events.Add(new JArray("release", before));
                        break;
                }
                var expectedEvents = new JArray(row["expected"]["events"].Where(value => (string)value[0] != "visible"));
                Require(JToken.DeepEquals(events, expectedEvents), "native resource calls " + count);
                Compare(model.Phase, model.ResourceId, model.Alpha, row["expected"], "case " + count);
                Require(Math.Abs(model.LinearOpacity - (float)row["expected"]["linear"]) < 0.000002f,
                    "native linear opacity " + count);
                count++;
            }
            foreach (var sequence in fixture["sequences"]) RunControllerSequence((JArray)sequence);
            VerifyRejectedRequests();
            Debug.Log("LOVEPLUS_EVENT_BACKGROUND_LIFECYCLE_OK cases=" + count +
                " sequence_steps=" + fixture["sequences"].Sum(value => value.Count()));
        }

        private static void RunControllerSequence(JArray sequence)
        {
            var host = new GameObject("EventBg original ARM sequence");
            var canvas = new GameObject("EventBg canvas", typeof(RectTransform));
            try
            {
                var controller = host.AddComponent<LovePlusEventBackgroundSpritePresentationController>();
                controller.Initialize((RectTransform)canvas.transform);
                var visible = false;
                foreach (var step in sequence)
                {
                    switch ((string)step["op"])
                    {
                        case "start": controller.StartEventBackgroundSprite((uint)step["value"]); break;
                        case "end": controller.EndEventBackgroundSprite(); break;
                        case "tick": controller.AdvancePresentationFrame((long)step["value"]); break;
                    }
                    foreach (var ev in step["expected"]["events"])
                        if ((string)ev[0] == "visible") visible = (int)ev[1] != 0;
                    Compare(controller.NativePhase, controller.CurrentResourceId ?? 0, controller.Opacity,
                        step["expected"], "controller " + step["op"]);
                    Require(controller.IsVisible == visible, "native renderer visibility on real Unity canvas");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private static void Compare(int phase, uint resource, float alpha, JToken expected, string context)
        {
            Require(phase == (int)expected["phase"] && resource == (uint)expected["resource"],
                context + " native phase/resource: actual=" + phase + "/" + resource + " expected=" + expected);
            Require(Math.Abs(alpha - (float)expected["alpha"]) < 0.000002f,
                context + " native alpha: actual=" + alpha + " expected=" + expected);
        }

        private static void VerifyRejectedRequests()
        {
            var host = new GameObject("EventBg phase regression");
            var canvas = new GameObject("EventBg canvas", typeof(RectTransform));
            try
            {
                var controller = host.AddComponent<LovePlusEventBackgroundSpritePresentationController>();
                controller.Initialize((RectTransform)canvas.transform);
                controller.StartEventBackgroundSprite(0);
                controller.StartEventBackgroundSprite(1);
                Require(controller.CurrentSelector == 0,
                    "Original phase3 rejects a second resource before the first has loaded");
                controller.EndEventBackgroundSprite();
                Require(controller.CurrentSelector == 0,
                    "Original end command is a no-op in loading phase3");
                controller.ResetForScenarioBoundary();
                Require(controller.NativePhase == 1 && !controller.CurrentResourceId.HasValue && !controller.IsVisible,
                    "Host teardown must release even when native end command is ignored");
                controller.StartEventBackgroundSprite(1);
                Require(controller.CurrentSelector == 1 && controller.NativePhase == 3,
                    "A new scene can start without inheriting an abandoned load phase");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
