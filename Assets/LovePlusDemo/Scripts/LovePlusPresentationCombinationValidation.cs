using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo
{
    // Opt-in development regression only. These are test inputs, never runtime
    // clothing mappings or overrides for original presentation policies.
    public static class LovePlusPresentationCombinationValidation
    {
        public static async Task Run(LovePlusExternalModelCommandSession session,
            Action<string> execute, Func<Func<bool>, Task> until, Func<Task> endOfFrame, string output,
            int[] clothing, int[] girls)
        {
            var report = new JObject { ["pixel_comparison_verified"] = false,
                ["scope"] = "V1/V2 live integration; B3 original same-frame comparison paused",
                ["faces"] = new JArray(), ["physics"] = new JArray() };
            void Save() => File.WriteAllText(Path.Combine(output, "combinations.json"), report.ToString());
            async Task Frames(int count)
            {
                var end = Time.frameCount + count;
                await until(() => Time.frameCount >= end);
                // Task.Yield resumes before LateUpdate. Inspect only after
                // the real gaze -> physics -> eyes -> palette publication.
                await endOfFrame();
            }
            async Task Load(int girl, int selector, int variant = 0)
            {
                execute($"fashionSetCloth(variant: {variant}, selector: {selector}, girl: {girl})\n" +
                    $"fashionClearItem(girl: {girl})\non(girl: {girl})\nmotion(blend: 0, selector: 1)");
                await until(() => !session.IsAppearanceLoading && session.HasLoadedExternalModel &&
                    !session.IsMotionStartPending);
                Require(!session.Status.StartsWith("ERROR:", StringComparison.Ordinal), session.Status);
                await Frames(2);
            }
            Save();
            var document = LovePlusPresentationDocument.FromJson(
                LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_presentation_v3").text);
            var skirts = new[] { 78, 161, 252 }; // Existing device regression fixtures.
            for (var girl = 0; girl < 3; girl++)
            {
                await Load(girl, skirts[girl]);
                var presentation = session.ActivePresentation;
                var character = LovePlusCharacterAxes.CharacterNameFromPresentationAxis(presentation.MotionCharacterAxis);
                var state = presentation.GazeState;
                var palettes = Palettes(session);
                var interrupted = 0;
                var intermediate = 0;
                var requests = 0;
                var blinkStart = state.Blink.CompletedCount;
                foreach (var preset in document.face_presets)
                {
                    execute($"setFace(selector: {preset.selector})");
                    Require(presentation.CurrentFaceSelector == preset.selector, "Live face request was not applied");
                    for (var open = 0; open < 6; open++)
                    {
                        // Cover released / camera / explicit eye modes, with
                        // head tracking both on and off during real mouth/blink updates.
                        execute($"turnFaceTowardCamera(enabled: {open % 2})\n" +
                            $"turnEyesTowardCamera(enabled: {(open % 3 == 1 ? 1 : 0)})\n" +
                            $"setEyeDirection(direction: {(open % 3 == 2 ? "17" : open % 3 == 1 ? "18" : "0xffffffff")})");
                        var mouth = state.Mouth;
                        var selected = mouth.Selected;
                        var source = mouth.Source;
                        var destination = mouth.Destination;
                        var oldWeight = mouth.Weight;
                        var elapsed = mouth.Elapsed;
                        var target = preset.assets_by_character[character].mouth_open_type_0_to_5[open];
                        presentation.SetMouthOpenType(open); // Same API used by the lip owner, not an audio-file test.
                        Require(mouth.Selected == target, "Live mouth selected the wrong original resource");
                        if (selected == target)
                            Require(mouth.Source == source && mouth.Destination == destination && mouth.Elapsed == elapsed,
                                "Repeated mouth selection restarted its history");
                        else if (selected != null)
                        {
                            // 0x22452c chooses the previous descriptor at the
                            // strict > .5 boundary; it does not snapshot a new pose.
                            Require(mouth.Source == (oldWeight > .5f ? destination : source) &&
                                mouth.Destination == target && mouth.Weight == 0 && mouth.Elapsed == 0 && mouth.Duration == 100,
                                "Interrupted live mouth did not retain native descriptor history");
                            if (oldWeight > 0 && oldWeight < 1) interrupted++;
                        }
                        await Frames(2);
                        Require(float.IsFinite(mouth.Weight) && mouth.Weight >= 0 && mouth.Weight <= 1,
                            "Invalid mouth blend weight");
                        if (mouth.Active)
                        {
                            Require(Math.Abs(mouth.Weight - Mathf.Clamp01(mouth.Elapsed / mouth.Duration)) < .00001f,
                                "Live mouth clock and blend weight disagree");
                            if (mouth.Weight > 0 && mouth.Weight < 1) intermediate++;
                        }
                        Require(state.HeadEnabled == (open % 2 != 0), "Head tracking command lost its owner");
                        Require(state.OverrideEyeMode == (open % 3 == 2 ? 17 : open % 3 == 1 ? 18 : -1),
                            "Eye override command lost its owner");
                        if (state.Blink.ActiveFace.HasValue)
                        {
                            var pair = document.face_presets[state.Blink.ActiveFace.Value].assets_by_character[character].eye_pose_pair;
                            Require(presentation.CurrentEyePrimaryClip == pair[0] && presentation.CurrentEyeSecondaryClip == pair[1],
                                "Live blink sampled another face's eye pair");
                        }
                        foreach (var palette in palettes) palette.Verify();
                        Require(presentation.MissingFaceClipCount == 0, "Combination used a missing face resource");
                        requests++;
                    }
                }
                Require(requests == document.face_presets.Length * 6 && intermediate > 0 && interrupted > 0,
                    "Face matrix did not cover live intermediate/interrupted mouth transitions");
                var allocations = MeasureEyes(session.ActiveVisual.GetComponent<LovePlusNativeGazeController>());
                ((JArray)report["faces"]).Add(new JObject { ["girl"] = girl, ["character"] = character,
                    ["requests"] = requests, ["intermediate_frames"] = intermediate,
                    ["interrupted_requests"] = interrupted, ["blink_completions"] = state.Blink.CompletedCount - blinkStart,
                    ["eye_allocation_samples_240_updates"] = allocations, ["palette_bindings"] = palettes.Length });
                Save();
                Debug.Log($"LOVEPLUS_COMBINATIONS_FACE_OK: girl={girl}, requests={requests}, intermediate={intermediate}, interrupted={interrupted}");
            }

            var background = UnityEngine.Object.FindObjectOfType<LovePlusBackgroundPresentationController>();
            Require(background != null, "Combination probe has no scene wind owner");
            var originalWind = background.WindStrength;
            try
            {
                for (var index = 0; index < clothing.Length; index++)
                {
                    await Load(girls[index], clothing[index], index == 3 ? 1 : 0);
                    var physics = session.ActiveVisual.GetComponent<LovePlusNativePhysicsController>();
                    var identity = session.ActiveVisual.GetComponent<LovePlusModelIdentity>();
                    var matrices = session.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>();
                    Require(physics != null && identity != null && matrices != null, "Missing live physics owner");
                    var bones = identity.BoneTransforms().Values.ToArray();
                    // Apply scale to an original skeleton ancestor, not the UI
                    // display adapter (whose scale must be excluded from native lighting).
                    var top = bones.Where(bone => !bones.Contains(bone.parent)).ToArray();
                    Require(top.Length > 0, "No original skeleton roots for scale validation");
                    var scales = top.Select(bone => bone.localScale).ToArray();
                    var palettes = Palettes(session);
                    var cases = 0;
                    try
                    {
                        foreach (var region in new[] { 0, 1, 2 })
                        {
                            execute($"motionLower(delay: 0, blend: 200, selector: {region})");
                            await until(() => !session.MotionRegions.HasPendingRequest &&
                                !session.MotionRegions.States[1].Pending && !session.MotionRegions.States[1].Transitioning &&
                                session.MotionRegions.States[1].Selector == region);
                            foreach (var scale in new[] { Vector3.one, new Vector3(.8f, 1.2f, 1.1f), new Vector3(1.3f, .9f, .7f) })
                            foreach (var wind in new uint[] { 0, 1, 2 })
                            foreach (var force in new[] { 0, 1, 2 })
                            {
                                // Animation owns these local channels each frame.
                                // Apply after Update, then explicitly sample the
                                // established restore/head/physics/eyes/publish order below.
                                execute($"changeWindVelocity(option_0: {wind})");
                                var acceleration = force == 1 ? new Vector3(250, -100, 75) : Vector3.zero;
                                if (force == 2) physics.UseSceneAcceleration(); else physics.SetExternalAcceleration(acceleration);
                                await Frames(3);
                                for (var bone = 0; bone < top.Length; bone++) top[bone].localScale = Vector3.Scale(scales[bone], scale);
                                var gaze = session.ActiveVisual.GetComponent<LovePlusNativeGazeController>();
                                matrices.ResetPose();
                                gaze.SampleHead(0);
                                physics.Sample(1f / 60);
                                gaze.SampleEyes(0);
                                matrices.Publish();
                                Require(!physics.HasPart(2) || physics.IsPartAnimationDriven(2) == session.MotionRegions.SkirtAnimationDriven,
                                    "Seated skirt and physics disagree about ownership");
                                for (var part = 0; part < 8; part++)
                                    Require(physics.ExternalAccelerationForPart(part) == (part == 7 ? Vector3.zero :
                                        force == 2 ? LovePlusNativePhysicsController.SceneAcceleration : acceleration),
                                        "Wind/external force did not reach the correct native part");
                                foreach (var bone in bones)
                                    for (var element = 0; element < 16; element++)
                                        Require(float.IsFinite(matrices.World(bone)[element]), "Non-finite scaled native bone matrix");
                                foreach (var palette in palettes) palette.Verify();
                                cases++;
                            }
                        }
                    }
                    finally
                    {
                        for (var bone = 0; bone < top.Length; bone++) top[bone].localScale = scales[bone];
                        physics.UseSceneAcceleration();
                        execute("motionLower(delay: 0, blend: 200, selector: 0)");
                    }
                    await until(() => session.MotionRegions.States[1].Descriptors[2] == null);
                    await Frames(3);
                    Require(!physics.HasPart(2) || !physics.IsPartAnimationDriven(2), "Seated release retained physics exclusion");
                    Require(cases == 81, "Incomplete physics combination coverage");
                    ((JArray)report["physics"]).Add(new JObject { ["girl"] = girls[index], ["clothing"] = clothing[index],
                        ["variant"] = index == 3 ? 1 : 0, ["cases"] = cases, ["skirt_part_present"] = physics.HasPart(2),
                        ["original_root_bones"] = top.Length, ["palette_bindings"] = palettes.Length });
                    Save();
                    Debug.Log($"LOVEPLUS_COMBINATIONS_PHYSICS_OK: girl={girls[index]}, clothing={clothing[index]}, cases={cases}");
                }
            }
            finally { background.SetWindStrength(originalWind); }
            report["passed"] = true;
            Save();
        }

        private static int MeasureEyes(LovePlusNativeGazeController gaze)
        {
            Require(gaze != null && gaze.IsBound, "Eye allocation check has no actual model binding");
            for (var i = 0; i < 32; i++) gaze.SampleEyes(0);
            var previous = UnityEngine.Profiling.Profiler.enabled;
            try
            {
                UnityEngine.Profiling.Profiler.enabled = true;
                using var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 4096,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached);
                GC.KeepAlive(new byte[4096]);
                Require(recorder.Valid && recorder.Count > 0, "Eye allocation positive control was not detected");
                recorder.Reset();
                recorder.Start();
                for (var i = 0; i < 240; i++) gaze.SampleEyes(0);
                recorder.Stop();
                Require(recorder.Count == 0, "Actual character eye update still allocates: " + recorder.Count);
                return recorder.Count;
            }
            finally { UnityEngine.Profiling.Profiler.enabled = previous; }
        }

        public static void VerifyPublishedPalettes(LovePlusExternalModelCommandSession session)
        {
            foreach (var palette in Palettes(session)) palette.Verify();
        }

        private static Palette[] Palettes(LovePlusExternalModelCommandSession session)
        {
            var result = session.ActiveVisual.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Where(renderer => renderer.enabled && renderer.sharedMaterials.Any(material => material != null &&
                    material.shader.name.StartsWith("LovePlus/Character Unlit", StringComparison.Ordinal)))
                .Select(renderer => new Palette(renderer, session.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>())).ToArray();
            Require(result.Length > 0, "No visible native palettes in combination");
            return result;
        }

        private sealed class Palette
        {
            private readonly SkinnedMeshRenderer renderer;
            private readonly LovePlusNativeBoneMatrices owner;
            private readonly LovePlusNativePresentationSpace space;
            private readonly Transform[] bones;
            private readonly Matrix4x4[] bindposes;
            private readonly int[] indices;
            private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
            public Palette(SkinnedMeshRenderer renderer, LovePlusNativeBoneMatrices owner)
            {
                this.renderer = renderer;
                this.owner = owner;
                space = renderer.GetComponentInParent<LovePlusNativePresentationSpace>(true);
                bones = renderer.bones;
                bindposes = renderer.sharedMesh.bindposes;
                using var weights = renderer.sharedMesh.GetAllBoneWeights();
                var used = new SortedSet<int>();
                foreach (var weight in weights) if (weight.weight > 0) used.Add(weight.boneIndex);
                indices = used.ToArray();
                Require(indices.Length > 0, "Empty native skin palette");
            }
            public void Verify()
            {
                renderer.GetPropertyBlock(block);
                var rows = block.GetVectorArray("_NativeVertexBoneRows");
                Require(block.GetFloat("_NativeVertexPath") == 1 && rows.Length >= indices.Length * 3,
                    "Live renderer lost native vertex publication");
                var ownerWorld = space == null ? owner.transform.localToWorldMatrix : space.LightingWorld(owner.transform);
                for (var i = 0; i < indices.Length; i++)
                {
                    var index = indices[i];
                    var expected = owner.SkinWorld(bones[index], ownerWorld, space) * bindposes[index];
                    for (var row = 0; row < 3; row++)
                        Require(Vector4.Distance(rows[i * 3 + row], expected.GetRow(row)) < .0001f,
                            "Live native palette differs from its final gaze/physics owner: " + renderer.name);
                }
            }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
