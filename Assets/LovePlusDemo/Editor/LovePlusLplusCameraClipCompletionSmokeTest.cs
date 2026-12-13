using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLplusCameraClipCompletionSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private static int checks;
        private static GameObject destructionOwner, destructionCamera, destructionRoot;
        private static LovePlusCameraPresentationController destructionController;
        private static LovePlusCharacterClipContext destructionContext;
        private static Action<bool> destructionGate;
        private static int destructionFrame;
        private static float destructionDeadline;
        private static bool destructionRequested;
        public static void RunFromCommandLine()
        { RunLogicChecks(); ActualCameraAndFactories(); Debug.Log("LOVEPLUS_LPLUS_CAMERA_CLIP_HOST_PASS checks=" + checks + " actual-camera-generation/fresh32/table-native485486/activity/standalone-retirement/retired-task/explicit-cleanup-entry; automatic-OnDestroy=PlayMode-proof; pixels=0 device=0"); }

        //Called only by the real PlayMode harness. Do not invoke OnDestroy:
        //Destroy schedules the engine lifecycle; Poll waits for a later frame.
        public static void BeginPlayModeDestructionProof()
        {
            if (!Application.isPlaying) throw new InvalidOperationException("Camera lifecycle proof requires actual PlayMode.");
            if (destructionGate != null) throw new InvalidOperationException("Camera lifecycle proof is already pending.");
            destructionOwner = new GameObject("PlayMode native camera lifecycle owner");
            destructionCamera = new GameObject("PlayMode native camera lifecycle camera");
            destructionRoot = new GameObject("PlayMode native camera lifecycle root");
            var camera = destructionCamera.AddComponent<Camera>(); camera.enabled = false;
            destructionController = destructionOwner.AddComponent<LovePlusCameraPresentationController>();
            destructionController.Initialize(camera, destructionRoot.transform, new LovePlusCameraPresetDocument(), 0);
            destructionContext = camera.GetComponent<LovePlusCharacterClipContext>();
            destructionGate = destructionController.CaptureNativeTableClipGate(); destructionGate(true);
            Need(destructionOwner.activeInHierarchy && destructionController.isActiveAndEnabled && destructionContext.UseHorizontalReference,
                "PlayMode destruction proof did not bind an actual active camera manager.");
            destructionFrame = Time.frameCount; destructionDeadline = Time.realtimeSinceStartup + 10;
            destructionRequested = false;
        }

        public static bool PollPlayModeDestructionProof()
        {
            if (destructionGate == null) throw new InvalidOperationException("Camera lifecycle proof has not begun.");
            if (!Application.isPlaying) throw new InvalidOperationException("Camera lifecycle proof left PlayMode before the actual destruction.");
            if (!destructionRequested && Time.frameCount > destructionFrame)
            {
                Need(destructionController != null && destructionController.isActiveAndEnabled,
                    "PlayMode camera manager did not survive its first active frame.");
                destructionRequested = true; destructionFrame = Time.frameCount;
                UnityEngine.Object.Destroy(destructionController);
                return false;
            }
            if (Time.frameCount <= destructionFrame || destructionController != null)
            {
                if (Time.realtimeSinceStartup > destructionDeadline) throw new TimeoutException("Actual camera manager destruction was not dispatched within10seconds.");
                return false;
            }
            try
            {
                Need(destructionContext != null && !destructionContext.UseHorizontalReference,
                    "Actual PlayMode OnDestroy did not clear its live camera context.");
                destructionGate(true);
                Need(!destructionContext.UseHorizontalReference, "A late callback revived the actually destroyed PlayMode camera manager.");
                Debug.Log("LOVEPLUS_LPLUS_CAMERA_LIFECYCLE_PLAYMODE_PASS actual-Object.Destroy/deferred-frame/automatic-OnDestroy/late-callback");
                return true;
            }
            finally
            {
                UnityEngine.Object.Destroy(destructionOwner); UnityEngine.Object.Destroy(destructionCamera); UnityEngine.Object.Destroy(destructionRoot);
                destructionOwner = null; destructionCamera = null; destructionRoot = null;
                destructionController = null; destructionContext = null; destructionGate = null;
            }
        }
        public static string RunLogicChecks()
        {
            checks = 0;
            //CPU runner supplies the same existing verified policy asset;
            //this sets no gameplay state, camera result or original fixture.
            var policy = typeof(LovePlusNativeCharacterCamera).GetField("policy", BindingFlags.NonPublic | BindingFlags.Static);
            if (policy.GetValue(null) == null)
                policy.SetValue(null, JsonConvert.DeserializeObject(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativeCharacterCamera.json"), policy.FieldType));
            var original = JObject.Parse(File.ReadAllText("tools/data/lplus_camera_clip_native.json"));
            Need((string)original["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong original camera revision.");
            Vector3 Vector(JToken row) => new((float)row[0], (float)row[1], (float)row[2]);
            foreach (var collection in new[] { "clips", "photography_clips" })
            foreach (var row in original[collection])
            {
                Vector3? reference = row["observed_binding_reference"].Type == JTokenType.Null ? null : Vector(row["observed_binding_reference"]);
                var actual = LovePlusNativeCharacterCamera.Resolve(Vector(row["camera"]), reference, (float)row["radius"], (int)row["selector"],
                    (int)row["flag"] != 0, collection == "photography_clips");
                Need(Math.Abs(actual.x - (float)row["near"]) < .0001f && Math.Abs(actual.y - (float)row["far"]) < .0001f,
                    "Original+278 reference/near/far differs: " + row);
            }
            foreach (var row in original["table_lifecycle"])
            {
                var gates = new System.Collections.Generic.List<int>(); var loads = new System.Collections.Generic.List<uint>();
                using var task = new LovePlusLplusTableTask(resource => { loads.Add(resource); return Task.CompletedTask; }, () => { }, enabled => gates.Add(enabled ? 1 : 0));
                if ((bool)row["existing"]) task.Replace(3);
                gates.Clear(); loads.Clear();
                switch ((uint)row["function"])
                {
                    case 0x1f6b3c: task.ReplaceActivity(unchecked((sbyte)(int)row["argument"])); break;
                    case 0x1f6bfc: task.Replace(unchecked((uint)(long)row["argument"])); break;
                    case 0x1f6d1c: task.Release(); break;
                }
                Need(gates.SequenceEqual(row["gates"].Values<int>()) && loads.SequenceEqual(row["loaded_resources"].Values<uint>()),
                    "Original script/activity/release gate lifetime differs: " + row);
            }
            return "LOVEPLUS_LPLUS_CAMERA_CLIP_LOGIC_PASS checks=" + checks + " original24-ordinary+24-special-clip/88-lifecycle; pixels=0 device=0";
        }
        private sealed class Wait : LovePlusLplusHomeSession.IDialog { public bool Complete => true; public int Result => 0; }
        private sealed class Host : LovePlusLplusHomeSession.IHost
        {
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context c) => new Wait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context c) => new Wait();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new Wait();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int id, int buttons) => new Wait();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context c) => new Wait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context c) => 0;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context c, LovePlusLplusHomeSession.Playback p) => new Wait();
            public void Release(LovePlusLplusHomeSession.Context c) { }
        }
        private static void ActualCameraAndFactories()
        {
            var hostNode = new GameObject("Lplus camera clip host"); hostNode.SetActive(false);
            //Only Bootstrap remains cold to suppress its game startup. The
            //real camera manager lives on an active object; Unity2022.3 only
            //sends OnDestroy to objects that have previously been active.
            var cameraOwner = new GameObject("Active original camera manager");
            var cameraA = new GameObject("Original manager camera A").AddComponent<Camera>(); cameraA.enabled = false;
            var cameraB = new GameObject("Replacement manager camera B").AddComponent<Camera>(); cameraB.enabled = false;
            var root = new GameObject("Original coordinate root");
            try
            {
                var controller = cameraOwner.AddComponent<LovePlusCameraPresentationController>();
                Need(cameraOwner.activeInHierarchy && controller.isActiveAndEnabled,
                    "Camera manager destruction fixture has never been active.");
                var absent = controller.CaptureNativeTableClipGate();
                Need(controller.NativeDirectPadEnabled == true, "Original fresh32 flag is not1.");
                var database = LovePlusCameraPresetDocument.FromJson(File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/unity_camera_presets_v1.json"));
                controller.Initialize(cameraA, root.transform, database, 0);
                var gateA = controller.CaptureNativeTableClipGate(); var contextA = cameraA.GetComponent<LovePlusCharacterClipContext>();
                gateA(true); controller.SetNativeDirectPadEnabled(false);
                controller.Initialize(cameraA, root.transform, database, 0);
                Need(controller.NativeDirectPadEnabled == false && contextA.UseHorizontalReference, "Repeated binding reset a live native Manager.");
                absent(false); Need(contextA.UseHorizontalReference, "An absent Manager callback latched onto a later owner.");
                controller.Initialize(cameraB, root.transform, database, 0);
                var contextB = cameraB.GetComponent<LovePlusCharacterClipContext>(); var gateB = controller.CaptureNativeTableClipGate();
                Need(controller.NativeDirectPadEnabled == true && !contextA.UseHorizontalReference && !contextB.UseHorizontalReference,
                    "Fresh actual Manager did not reset32 and retire the old clip binding.");
                gateB(true); gateA(false);
                Need(contextB.UseHorizontalReference && !contextB.RequiresModelReference, "Old Manager cleanup changed a replacement owner or required BONE33.");
                cameraB.transform.position = root.transform.TransformPoint(new Vector3(0, 1.4f, 2.5f));
                contextB.Evaluate(cameraB, (Vector3?)null, out var range, out _);
                Need(Math.Abs(range.x - 150) < .0001 && Math.Abs(range.y - 350) < .0001,
                    "Actual clip context did not consume the model-free horizontal reference.");
                controller.SetPhotographyCamera(0); controller.BeginPhotographyCoordinates();
                Need(!contextB.SpecialPhotographyProjection, "Task88 pose8 coordinate scope incorrectly selected164488.");
                controller.BeginPhotographyPose(LovePlusPhotographyFraming.For(0, 0), Vector3.zero);
                Need(contextB.SpecialPhotographyProjection, "Actual non-8/9 photography pose did not select164488.");
                cameraB.transform.position = root.transform.TransformPoint(new Vector3(0, 1.4f, 2.5f));
                contextB.Evaluate(cameraB, (Vector3?)null, out range, out _);
                var special = LovePlusNativeCharacterCamera.Resolve(new Vector3(0, 140, 250), null, 100, 0, true, true);
                Need(Math.Abs(range.x - special.x) < .0001 && Math.Abs(range.y - special.y) < .0001 && range.x > 150,
                    "Special photography incorrectly used ordinary horizontal reference.");
                controller.EndPhotographyPose(); controller.EndPhotographyCoordinates();
                Need(!contextB.SpecialPhotographyProjection && contextB.UseHorizontalReference,
                    "Photography exit failed to retire its projection independently of the actual+278 byte.");

                var demo = hostNode.AddComponent<LovePlusDemoBootstrap>();
                Set(demo, "cameraPresentation", controller); Set(demo, "originalCharacterCoordinateRoot", root.transform);
                var state = new ScenarioGameState(); LovePlusLplusHomeSession.InitializeNewSave(state);
                using var session = new LovePlusLplusHomeSession(0, state, new Host(), () => new DateTime(2026, 11, 16),
                    at => new LovePlusLplusTimetable(0, at, 0, _ => 0), _ => Array.Empty<ushort>(), _ => 0, _ => { }, () => (0u, (short)0));
                Set(demo, "lplusHomeSession", session);
                Set(demo, "lplusSceneObjects", new LovePlusLplusSceneObjectPresenter(root.transform, null, null));
                var task = (LovePlusLplusTableTask)Invoke(demo, "EnsureLplusTableTask");
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
                LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs { LplusPresent = true, Lplus = task });
                Need(vm.Start(Program(Call(485, 10, 0x10003))) == ScenarioRuntimeStatus.Completed && task.Resource == 0 && contextB.UseHorizontalReference,
                    "Actual Root factory did not preserve485=1 for an unknown/no-model selector.");
                Need(vm.Start(Program(Call(486, 10))) == ScenarioRuntimeStatus.Completed && !contextB.UseHorizontalReference,
                    "Actual Root486 did not clear its live camera gate.");
                Invoke(demo, "PrepareLplusActivitySceneObjectAsync", 0, (sbyte)0);
                Need(!contextB.UseHorizontalReference, "Ordinary no-model activity used script485's unconditional gate.");
                task.Replace(0); Set(demo, "lplusTableTask", null);
                var next = (LovePlusLplusTableTask)Invoke(demo, "EnsureLplusTableTask"); next.Replace(0); task.Dispose();
                Need(contextB.UseHorizontalReference, "Retired Root task cleanup cleared the next table's actual camera gate.");
                next.Dispose(); Set(demo, "lplusTableTask", null);

                var owner = (LovePlusLplusStandaloneTable)Invoke(demo, "EnsureStandaloneLplusTable");
                LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs { Standalone = owner });
                Need(vm.Start(Program(Call(485, 10, 0))) == ScenarioRuntimeStatus.Completed && contextB.UseHorizontalReference,
                    "Actual standalone factory failed its no-model gate.");
                Need(vm.Start(Program(Call(486, 10))) == ScenarioRuntimeStatus.Completed && contextB.UseHorizontalReference && owner.Current.RetirementRequested,
                    "Standalone486 destructed its gate before scheduled retirement.");
                owner.Tick(); Need(owner.Current == null && !contextB.UseHorizontalReference, "Actual standalone retirement did not clear its gate.");
                owner.GetOrCreate().Replace(0); Set(demo, "standaloneLplusTable", null);
                var replacement = (LovePlusLplusStandaloneTable)Invoke(demo, "EnsureStandaloneLplusTable"); replacement.GetOrCreate().Replace(0); owner.Dispose();
                Need(contextB.UseHorizontalReference, "Retired standalone owner cleared the replacement table's gate.");
                Invoke(demo, "DisposeStandaloneLplusTable"); Need(!contextB.UseHorizontalReference, "Parent disposal leaked standalone gate.");
                gateB(true); Invoke(demo, "ClearLplusCameraTableGate"); Need(!contextB.UseHorizontalReference, "Actual parent exit helper did not clear gate.");
                //Edit-mode -executeMethod does not run this non-ExecuteAlways
                //component's gameplay lifecycle. Test the real cleanup entry
                //explicitly here; automatic dispatch is proved across actual
                //frames by Begin/PollPlayModeDestructionProof above.
                gateB(true); Invoke(controller, "OnDestroy");
                Need(!contextB.UseHorizontalReference, "Actual manager cleanup entry leaked the clip reference.");
                UnityEngine.Object.DestroyImmediate(controller);
                gateB(true); Need(!contextB.UseHorizontalReference, "Late Manager callback revived a destroyed owner.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hostNode); UnityEngine.Object.DestroyImmediate(cameraOwner);
                UnityEngine.Object.DestroyImmediate(cameraA.gameObject);
                UnityEngine.Object.DestroyImmediate(cameraB.gameObject); UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static object Invoke(object owner, string name, params object[] arguments) => owner.GetType().GetMethods(Private)
            .Single(method => method.Name == name && method.GetParameters().Length == arguments.Length).Invoke(owner, arguments);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
