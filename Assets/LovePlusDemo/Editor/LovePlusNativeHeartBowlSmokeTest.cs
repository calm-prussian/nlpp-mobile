using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Demo.Editor
{
    // Full default native dispatch -> real host -> production Bootstrap handler
    // -> original layout/BCLAN. Expected native cases come from the ARM audit.
    public static class LovePlusNativeHeartBowlSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int checks;

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_NATIVE_HEART_BOWL_PASS checks=" + checks +
                    " native1172 ARM24; retail282/407/408; real Bootstrap/uGUI/BCLAN; render; session/RNG unchanged; natural_scene=0 device=0");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        private static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var state = new ScenarioGameState();
            foreach (var id in new[] { 282, 407, 408, 1172 }) state.WriteNativeValue((uint)id, 99);
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            foreach (var id in new[] { 282, 407, 408 })
                for (var arity = 0; arity < 7; arity++)
                    Need(Execute(vm, Call(id, Enumerable.Range(0, arity).Select(i => (uint)i).ToArray())) == arity,
                        "Retail no-op changed arity or waited: " + id);

            var root = new GameObject("Native1172 canvas", typeof(RectTransform), typeof(Canvas));
            var cameraRoot = new GameObject("Native1172 camera", typeof(Camera));
            var bootstrapRoot = new GameObject("Inactive production handler fixture");
            bootstrapRoot.SetActive(false); // Do not start the complete game.
            var target = new RenderTexture(720, 1280, 24);
            var pixels = new Texture2D(720, 1280, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var progress = new LovePlusProgressionState();
            progress.LoverMode.CompleteConfession(0, progress.Relationship(0),
                new LovePlusOriginalCalendarDate(2026, 11, 12, LovePlusOriginalCalendarDateSeed.Id));
            using var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 0, _ => { });
            try
            {
                var camera = cameraRoot.GetComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true; camera.orthographicSize = 1280 / 6f;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.gray;
                camera.targetTexture = target; camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
                ((RectTransform)root.transform).sizeDelta = new Vector2(240, 1280 / 3f);
                var viewRoot = new GameObject("Original feedback", typeof(RectTransform));
                viewRoot.transform.SetParent(root.transform, false);
                var view = viewRoot.AddComponent<LovePlusRenewalFeedbackUi>();
                var sounds = new List<uint>();
                var random = new LovePlusRenewalVoiceCatalog(2);
                view.Initialize(random, sounds.Add);
                var bootstrap = bootstrapRoot.AddComponent<LovePlusDemoBootstrap>();
                Set(bootstrap, "loverRenewalHost", host);
                Set(bootstrap, "loverRenewalFeedback", view);
                Set(bootstrap, "loverRenewalVoices", random);
                Action<bool> Handler(string name) => (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>),
                    bootstrap, typeof(LovePlusDemoBootstrap).GetMethod(name, Private));
                host.NativeHeartBowlVisibilityChanged += Handler("OnNativeRenewalHeartBowlVisibility");
                host.NativeFeedbackVisibilityChanged += Handler("OnNativeRenewalFeedbackVisibility");
                var art = view.GetComponent<LovePlusOriginalLayoutUi>();
                var gauge = Get<RectTransform>(view, "heartHud");
                var icons = Get<RectTransform[]>(view, "animatedHearts");
                var players = Get<LovePlusBclanPanePlayer[]>(view, "heartPlayers");
                var raw = Get<RawImage[]>(view, "hearts");
                var touch = new LovePlusRenewalTouchOwner(0, 0, 0, false, random);
                var kiss = new LovePlusRenewalTutorialKissSession(0, random);
                var sessionBefore = JsonConvert.SerializeObject(new { touch = touch.Snapshot, kiss, host.Hearts,
                    host.TotalResult, rng = random.RandomState });
                var proof = JObject.Parse(File.ReadAllText("build/interaction-command-review-20261112/evidence.json"));
                Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                    "Wrong original code evidence.");
                foreach (var row in proof["native"]["hearts"])
                {
                    var arguments = row["arguments"].Values<uint>().ToArray();
                    var valid = (bool)row["process"] && (bool)row["manager"] && arguments.Length > 0;
                    vm.LoverSkinshipHost = (bool)row["process"] && (bool)row["manager"] ? host : null;
                    var soundCount = sounds.Count;
                    Need(Execute(vm, Call(1172, arguments)) == (uint)row["result"], "1172 differs from original opcode result.");
                    Need(sounds.Count == soundCount + (valid ? 1 : 0), "1172 played sound without its owner/argument.");
                    if (!valid) continue;
                    var visible = (((int)row["flags"][0]) & 1) != 0;
                    Need(gauge.gameObject.activeSelf == visible && icons.All(icon => icon == null ? !visible : icon.gameObject.activeSelf == visible),
                        "1172 did not update the container and all five icons.");
                    Need(sounds.Last() == row["services"].Last().Values<uint>().ElementAt(1), "1172 changed original cue.");
                    view.Present(0, 0, null, null, null);
                    typeof(LovePlusRenewalFeedbackUi).GetMethod("Update", Private).Invoke(view, null);
                    Need(gauge.gameObject.activeSelf == visible && icons.All(icon => icon == null ? !visible : icon.gameObject.activeSelf == visible),
                        "Ordinary rendering overwrote native1172 visibility.");
                }
                vm.LoverSkinshipHost = host;
                Execute(vm, Call(1172, 1));
                // Original act00 keeps the lip pane hidden until frame118.
                art.Advance(2.4f);
                var oldClock = Get<object>(players[0], "clock");
                var shown = Capture("shown");
                var countBefore = sounds.Count;
                Execute(vm, Call(1172, 256));
                Need(Get<object>(players[0], "clock") != oldClock && sounds.Count == countBefore + 1 && raw.All(i => !i.enabled),
                    "Repeated1172 must restart the original acts exactly once, without fallback bitmaps.");
                Execute(vm, Call(1172, 0));
                var hidden = Capture("hidden");
                Need(shown.Zip(hidden, (a, b) => a.Equals(b) ? 0 : 1).Sum() > 100,
                    "Native visibility did not change rendered pixels.");
                Execute(vm, Call(1172, 1));
                view.ReleaseNativeHeartBowlVisibility();
                view.Present(0, 0, touch, null, null);
                Need(gauge.gameObject.activeSelf && icons.All(i => !i.gameObject.activeSelf), "New stage retained five tutorial icons.");
                Set(bootstrap, "loverRenewalKiss", kiss);
                view.Present(0, 0, null, null, kiss);
                Execute(vm, Call(1172, 1));
                Need(icons.All(i => i.gameObject.activeSelf), "Tutorial kiss center-slot mapping swallowed four1172 graphics.");
                Execute(vm, Call(1142));
                Need(!viewRoot.activeSelf, "Destroy feedback left a visible heart bowl.");
                Execute(vm, Call(1172, 1));
                Need(!viewRoot.activeInHierarchy, "Child1172 resurrected destroyed feedback.");
                Execute(vm, Call(1141));
                Need(viewRoot.activeSelf && !gauge.gameObject.activeSelf && raw.Count(i => i.gameObject.activeSelf) == 1,
                    "Recreate feedback retained1172 display state instead of the actual kiss stage.");
                Need(JsonConvert.SerializeObject(new { touch = touch.Snapshot, kiss, host.Hearts,
                    host.TotalResult, rng = random.RandomState }) == sessionBefore, "Display command changed gameplay/RNG.");
                Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Four commands wrote generic native/save state.");
                host.Dispose();
                try { host.SetNativeHeartBowlVisibility(true); throw new InvalidOperationException("Retired host accepted1172."); }
                catch (ObjectDisposedException) { checks++; }

                Color32[] Capture(string name)
                {
                    foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases(); camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); pixels.Apply();
                    Directory.CreateDirectory("build/native-heart-bowl-20261112");
                    File.WriteAllBytes("build/native-heart-bowl-20261112/" + name + ".png", pixels.EncodeToPNG());
                    return pixels.GetPixels32();
                }
            }
            finally
            {
                host.Dispose();
                cameraRoot.GetComponent<Camera>().targetTexture = null; RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(bootstrapRoot); UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraRoot); UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
    }
}
