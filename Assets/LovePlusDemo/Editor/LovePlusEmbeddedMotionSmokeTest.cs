using System;
using System.Linq;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusEmbeddedMotionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var database = LovePlusPresentationDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/Runtime/unity_presentation_v3").text);
            var characters = new[] { "manaka", "nene", "rinko" };
            var frames = 0;
            for (var axis = 0; axis < 3; axis++)
            {
                var resource = "LovePlusDemo/Characters/" + characters[axis] + "_opening_presentation_animated";
                var prefab = LovePlus.Content.LovePlusResources.Load<GameObject>(resource);
                Require(prefab != null, "Missing embedded model " + resource);
                var root = new GameObject("Native embedded motion test");
                try
                {
                    var presentation = root.AddComponent<LovePlusCharacterPresentationController>();
                    presentation.MotionCharacterAxis = axis;
                    var storyGirl = Enumerable.Range(0, 3).First(girl =>
                        LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl) == axis);
                    var item = Newtonsoft.Json.Linq.JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeAutoUpper").text)
                        ["items"].Select(row => (uint)row["selector"]).First(value =>
                            LovePlusNativeAutoUpperPolicy.SelectItems(storyGirl, new[] { value }) == 2);
                    var bootstrap = root.AddComponent<LovePlusDemoBootstrap>();
                    const System.Reflection.BindingFlags binding = System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance;
                    typeof(LovePlusDemoBootstrap).GetField("characterPresentation", binding).SetValue(bootstrap, presentation);
                    var itemSlots = new uint?[7];
                    itemSlots[0] = item;
                    typeof(LovePlusDemoBootstrap).GetMethod("OnFashionItemVisualStateRequested", binding).Invoke(bootstrap,
                        new object[] { new LovePlusFashionItemVisualState((uint)storyGirl, itemSlots, Array.Empty<uint>()) });
                    var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
                    avatar.Initialize(presentation, null);
                    var clips = LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resource);
                    avatar.LoadBaseVisual(prefab, resource, clips);
                    presentation.SetDatabase(database);
                    var runtime = presentation.EmbeddedMotion;
                    Require(runtime != null && runtime.Owner == null, "Import invented a startup motion");
                    if (storyGirl == 2) VerifyNextMotionWithoutCurrent(root, presentation, runtime);
                    presentation.RequestFace(new LovePlusFaceCommand(9, false, new uint[] { 25, 0, 9 }));
                    var faceOwner = presentation.GazeState.FaceColor;
                    Require(faceOwner.Target == .25f && faceOwner.Duration == 100f,
                        "Embedded immediate face lost its optional strength or native blend");
                    avatar.LoadBaseVisual(prefab, resource, clips);
                    Require(ReferenceEquals(faceOwner, presentation.GazeState.FaceColor) &&
                        faceOwner.Target == .25f && presentation.CurrentFaceSelector == 9,
                        "Embedded replacement reset the face request strength or owner");
                    presentation.TickNativePresentation(0);
                    Require(runtime.Regions.AutomaticUpper.Ready && runtime.Regions.AutomaticUpper.Descriptor != null,
                        "Fashion event before embedded model creation lost the automatic overlay");
                    var identities = LovePlusNativeGazeSolver.EmbeddedBones(resource);
                    var bones = avatar.ActiveVisual.GetComponentsInChildren<Transform>(true)
                        .Where(bone => identities.ContainsKey(bone.name)).ToArray();
                    var reference = bones.Select(bone => bone.localRotation).ToArray();
                    presentation.RequestMotion(1, false, new uint[] { 0, 1 });
                    Require(runtime.HasDelayedStart && runtime.Owner == null,
                        "Zero-delay motion started inside the command instead of the native owner update");
                    presentation.TickNativePresentation(0);
                    var target = LovePlusNativeMotionCatalog.Target(1, axis, 0);
                    Require(runtime.ClipName == target.phase_groups[0].primary, "Embedded selector uses old package ordinal");
                    Require(presentation.CurrentFaceSelector == LovePlusNativeMotionCatalog.StartFace(target, null),
                        "Embedded motion omitted Script2Motion's default face");
                    var expected = new LovePlusNativeMotionOwnerState(target.property_raw_u16,
                        phase => target.phase_groups[phase - 1].native_duration);
                    // Until the first wait phase, the manager never releases.
                    for (var frame = 0; frame < 20; frame++)
                    {
                        presentation.TickNativePresentation(.016f);
                        expected.Tick(.016f * 1000);
                        Require(runtime.Owner.Phase == expected.Phase && Math.Abs(runtime.Owner.Frame - expected.Frame) < .0001f,
                            "Embedded MOT clock diverged from native owner");
                        frames++;
                    }
                    Require(presentation.IsModelTaskReady && presentation.IsMotionResourceReady(1) &&
                        ScenarioMotionWaitRules.IsComplete(new ScenarioAsyncTicket(ScenarioTicketKind.Motion, 1,
                            motionWaitKind: ScenarioMotionWaitKind.ModelTask), presentation),
                        "A bound real MOT resource waited for its body phase to finish.");
                    Require(bones.Where((bone, index) => Quaternion.Angle(bone.localRotation, reference[index]) > .05f).Any(),
                        "Embedded runtime did not animate actual GLB bones");
                    var repeatedOwner = runtime.Owner;
                    presentation.RequestMotion(1, false, new uint[] { 0, 1 });
                    Require(!runtime.HasDelayedStart && ReferenceEquals(repeatedOwner, runtime.Owner),
                        "Repeating the same native motion unexpectedly restarted it");
                    presentation.RequestFace(new LovePlusFaceCommand(9, false, new uint[] { 25, 0, 9 }));
                    Require(faceOwner.Target == .25f && faceOwner.Duration == 100f,
                        "Unchanged body request incorrectly delayed an immediate face");
                    presentation.RequestMotion(161, false, new uint[] { 200, 161 });
                    presentation.RequestFace(new LovePlusFaceCommand(9, false, new uint[] { 75, 0, 9 }));
                    Require(runtime.HasDelayedStart && faceOwner.Target == .25f,
                        "A same-batch face was applied before the zero-delay body start");
                    presentation.TickNativePresentation(.016f);
                    Require(faceOwner.Target == .75f && faceOwner.Duration == 500f,
                        "Same-batch body/face did not use native pending-face strength and blend");
                    var owner = runtime.Owner;
                    var first = owner.Frame;
                    var previous = owner.PreviousFrame;
                    var weight = owner.PreviousWeight;
                    Require(owner.Blending && owner.HasPrevious, "No embedded outgoing phase");
                    avatar.LoadBaseVisual(prefab, resource, clips);
                    Require(ReferenceEquals(runtime, presentation.EmbeddedMotion) && ReferenceEquals(owner, runtime.Owner),
                        "Embedded replacement discarded motion history");
                    Require(first == owner.Frame && previous == owner.PreviousFrame && weight == owner.PreviousWeight,
                        "Embedded replacement changed descriptor clocks");
                    presentation.RequestMotion(1, true, new uint[] { 0, 100, 1 });
                    presentation.RequestMotion(0, true, new uint[] { 0, 50, 0 });
                    Require(runtime.HasQueued && runtime.QueuedSelector == 0, "Embedded nextMotion did not replace its queue slot");
                    presentation.SetMotionRegionControl(ScenarioMotionRegion.Lower, new uint[] { 0, 0, 1 });
                    for (var frame = 0; frame < 20; frame++) presentation.TickNativePresentation(.016f);
                    Require(runtime.Regions.SkirtAnimationDriven, "Embedded seated skirt is still omitted");
                    var gaze = avatar.ActiveVisual.GetComponent<LovePlusNativeGazeController>();
                    Require(gaze != null && gaze.IsBound && ReferenceEquals(gaze.State, presentation.GazeState),
                        "Embedded gaze owner is disconnected");
                    Require(avatar.ActiveVisual.GetComponentsInChildren<Transform>(true).All(bone =>
                        float.IsFinite(bone.localRotation.w) && float.IsFinite(bone.localPosition.y)), "Embedded pose is nonfinite");
                    presentation.RequestMotion(0, false, new uint[] { 0, 0 });
                    for (var frame = 0; runtime.Owner.Blending && frame < 100; frame++) presentation.TickNativePresentation(.05f);
                    presentation.TickNativePresentation(.05f);
                    presentation.RequestFace(8, false);
                    presentation.RequestMotion(2, false, new uint[] { 200, 100, 2 });
                    Require(runtime.HasDelayedStart && ScenarioMotionWaitRules.IsComplete(
                        new ScenarioAsyncTicket(ScenarioTicketKind.Motion, 2, motionWaitKind: ScenarioMotionWaitKind.ModelTask), presentation),
                        "A prepared real model task waited for a distinct motion's delayed start.");
                    owner = runtime.Owner;
                    first = owner.Frame;
                    presentation.TickNativePresentation(.05f);
                    Require(runtime.HasDelayedStart && ReferenceEquals(owner, runtime.Owner) && owner.Frame > first,
                        "Embedded delayed start froze/replaced the outgoing owner");
                    Require(!presentation.FaceCommands.PendingSelector.HasValue,
                        "An earlier immediate face was incorrectly retained as a motion override");
                    // Native 0x1fc670 only records +d0 when the body start is
                    // already pending. A face sent BEFORE motion is not an override.
                    presentation.RequestFace(8, false);
                    var remaining = runtime.DelayRemainingMilliseconds;
                    avatar.LoadBaseVisual(prefab, resource, clips);
                    Require(ReferenceEquals(owner, runtime.Owner) && remaining == runtime.DelayRemainingMilliseconds,
                        "Embedded rebind restarted a delayed command");
                    presentation.TickNativePresentation(.2f);
                    Require(!runtime.HasDelayedStart && !ReferenceEquals(owner, runtime.Owner) && runtime.Owner.Blending,
                        "Embedded delayed command never began its native blend");
                    Require(presentation.CurrentFaceSelector == 8, "Delayed/rebound motion lost its explicit face override");
                    for (var frame = 0; frame < 4; frame++) presentation.TickNativePresentation(.05f);
                    presentation.RequestMotion(1, false, new uint[] { 0, 1 });
                    presentation.RequestFace(new LovePlusFaceCommand(9, true, new uint[] { 25, 9 }));
                    presentation.RequestMotion(2, true, new uint[] { 100, 50, 2 });
                    var queuedDuringPendingStart = false;
                    for (var frame = 0; (runtime.HasQueued || runtime.HasDelayedStart) && frame < 500; frame++)
                    {
                        presentation.TickNativePresentation(.05f);
                        if (!runtime.HasQueued && runtime.HasDelayedStart && !queuedDuringPendingStart)
                        {
                            queuedDuringPendingStart = true;
                            presentation.RequestFace(new LovePlusFaceCommand(1, true, new uint[] { 75, 1 }));
                        }
                    }
                    Require(!runtime.HasQueued && runtime.Selector == 2 && runtime.Owner.HasPrevious,
                        "Embedded wait/exit did not dispatch nextMotion with its outgoing fragment");
                    Require(presentation.CurrentFaceSelector == 9, "Motion table default overrode setNextFace");
                    Require(presentation.GazeState.FaceColor.Target == .25f &&
                        presentation.GazeState.FaceColor.Duration == 500f,
                        "Embedded queued face lost its strength or native motion-start blend");
                    Require(queuedDuringPendingStart && presentation.FaceCommands.QueuedSelector == 1,
                        "A next-face request during pending body start replaced the face already prepared for that body");
                    for (var frame = 0; frame < 4; frame++) presentation.TickNativePresentation(.05f);
                    Require(!runtime.Owner.HasPrevious && !runtime.Owner.Blending,
                        "Embedded completed blend retained an outgoing fragment");
                    presentation.RequestMotion(0, false, new uint[] { 0, 0 });
                    presentation.TickNativePresentation(0);
                    var faceBeforeStandby = presentation.CurrentFaceSelector;
                    for (var frame = 0; (runtime.Selector == 0 || runtime.HasDelayedStart) && frame < 500; frame++) presentation.TickNativePresentation(.05f);
                    Require(runtime.Selector == LovePlusNativeMotionCatalog.NativeDefaults.standby_selector,
                        "Embedded first completion lost the native constructor standby history");
                    Require(presentation.GazeState.IdleEnabled, "Native standby did not enable automatic gaze");
                    Require(presentation.CurrentFaceSelector == faceBeforeStandby,
                        "Automatic standby replaced the retained face with its motion table default");
                    if (storyGirl == 2) VerifyRestaurantNextMotion(root, presentation, runtime);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            Debug.Log("LOVEPLUS_EMBEDDED_NATIVE_MOTION_OK: girls=3, frames=" + frames + ", rebind, queue, skirt, gaze");
        }

        private static void VerifyNextMotionWithoutCurrent(GameObject root,
            LovePlusCharacterPresentationController presentation, LovePlusEmbeddedMotionRuntime runtime)
        {
            var sink = root.AddComponent<UnityScenarioPresentationSink>();
            try
            {
                sink.FaceCommandRequested += presentation.RequestFace;
                sink.MotionCommandRequested += presentation.RequestMotion;
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink));
                var commands = LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(
                    LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(52, 0, 0, 72),
                    LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(52, 0, 0, 530),
                    LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(54, 25, 15));
                Require(vm.Start(commands) == ScenarioRuntimeStatus.Completed,
                    "Idle nextMotion and setNextFace must complete synchronously.");
                Require(runtime.QueuedSelector == 530 && !runtime.HasDelayedStart && runtime.Owner == null &&
                    presentation.FaceCommands.QueuedSelector == 15,
                    "Idle nextMotion must replace the queued slot without preparing an action or a face.");
                presentation.TickNativePresentation(.05f);
                Require(runtime.QueuedSelector == 530 && !runtime.HasDelayedStart && runtime.Owner == null &&
                    presentation.FaceCommands.QueuedSelector == 15 && presentation.CurrentFaceSelector == 0,
                    "Original actor update must leave the queue intact until a current body motion exists.");
                presentation.CancelNativePlayback();
                presentation.SetPlaybackPaused(false);
                Debug.Log("LOVEPLUS_EMBEDDED_NEXT_MOTION_IDLE_OK");
            }
            finally { UnityEngine.Object.DestroyImmediate(sink); }
        }

        private static void VerifyRestaurantNextMotion(GameObject root,
            LovePlusCharacterPresentationController presentation, LovePlusEmbeddedMotionRuntime runtime)
        {
            presentation.CancelNativePlayback();
            presentation.SetPlaybackPaused(false);
            presentation.RequestMotion(72, false, new uint[] { 0, 72 });
            presentation.TickNativePresentation(0);
            Require(runtime.ClipName == "m_00062_00" && presentation.CurrentFaceSelector == 1,
                "Nene restaurant opening must use its own body clip and motion-default face.");

            var sink = root.AddComponent<UnityScenarioPresentationSink>();
            sink.FaceCommandRequested += presentation.RequestFace;
            sink.MotionCommandRequested += presentation.RequestMotion;
            var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(sink));
            var commands = new[]
            {
                LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(53, 15),
                LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(52, 0, 0, 636),
                LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(52, 0, 0, 530),
                LovePlus.Scenario.Editor.LoverDateScriptSmokeTest.Call(54, 25, 15),
            };
            Require(vm.Start(LovePlus.Scenario.Editor.NativeAsyncRegistrationSmokeTest.Program(commands)) ==
                ScenarioRuntimeStatus.Completed, "Nene's explicit face and next-motion calls must complete synchronously.");
            Require(runtime.HasQueued && runtime.QueuedSelector == 530 &&
                presentation.CurrentBrowClip == "n__brow__n_brow_03",
                "Immediate setFace or queued nextMotion did not reach Nene's presentation.");

            for (var frame = 0; (runtime.HasQueued || runtime.HasDelayedStart) && frame < 500; frame++)
                presentation.TickNativePresentation(.05f);
            Require(!runtime.HasQueued && !runtime.HasDelayedStart && runtime.Selector == 530 &&
                runtime.ClipName == "m_00002_40" && runtime.Target.native_motion_list_index == 1 &&
                runtime.Target.runtime_group == 2,
                "Nene nextMotion(530) must start from her raw story-girl row.");
            Require(presentation.CurrentFaceSelector == 15 &&
                presentation.CurrentBrowClip == "n__brow__n_brow_03" &&
                presentation.GazeState.FaceColor.Target == .25f &&
                presentation.GazeState.FaceColor.Duration == 500f,
                "Queued setNextFace did not override the native motion-default face at playback.");
            Debug.Log("LOVEPLUS_NENE_NEXT_MOTION_OK: nextMotion(530) uses m_00002_40 and queued Nene face 15");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
