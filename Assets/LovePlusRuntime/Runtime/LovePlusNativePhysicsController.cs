using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEngine;
using Document = LovePlus.Models.LovePlusNativePhysicsDocument;

namespace LovePlus.Models
{
    // Body and face animation must finish before the original cloth-owner pass.
    [DefaultExecutionOrder(10000)]
    public sealed class LovePlusNativePhysicsController : MonoBehaviour
    {
        // Original 3DS 0x5bd7e8 ticks 3D characters at 30 Hz (DAT_008ab390 = 2)
        // and at 0x5bd9b8 always passes a constant 50.0 ms (0.05 s) step into
        // 0x16a268 (5 substeps of dt = 0.01 s) regardless of real frame delta.
        private const float NativeTickIntervalSeconds = 1f / 30f;
        private const float NativeFixedStepSeconds = 0.05f;
        private sealed class BoundGroup
        {
            public LovePlusPhysicsGroup Definition;
            public Transform[] Bones;
            public Transform[] Spheres;
            public Transform[][] Capsules;
            public LovePlusNativePhysicsSolver Solver;
            public bool AnimationDriven;
            public bool PendingReset;
            public float TickAccumulator;
            public Vector3[] Targets, SphereTargets;
            public Vector3[][] CapsuleTargets;
            public Vector3[] PreviousOffsets, CurrentOffsets;
            public Transform[] ReferenceParents;
            public Matrix4x4[] ReferenceLocals;
        }

        private static Document database;
        private static Task databasePreparation;
        private static readonly Unity.Profiling.ProfilerMarker RequestMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.PhysicsRequest");
        private static readonly Unity.Profiling.ProfilerMarker CopyMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.PhysicsCopy");

        // Parse the immutable original parameter table before binding Unity
        // bones. Runtime callers can share preparation without moving any
        // Transform access or simulation work off the main thread.
        public static async Task PrepareAsync()
        {
            if (database != null) return;
            if (databasePreparation == null) databasePreparation = PrepareDatabaseAsync();
            try { await databasePreparation; }
            finally { databasePreparation = null; }
        }

        private static async Task PrepareDatabaseAsync()
        {
            var timing = LovePlusModelLoadTiming.Start();
            LovePlus.Content.LovePlusResourceRequest request;
            using (RequestMarker.Auto())
                request = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>("LovePlusDemo/NativePhysics");
            while (!request.isDone) await Task.Yield();
            var asset = request.asset as TextAsset;
            if (asset == null) throw new InvalidDataException("Original cloth-owner contract is missing.");
            // Copy native bytes without constructing a managed byte[]/UTF16
            // string. Own the copy across the await: unloading/reimporting the
            // Unity TextAsset must not invalidate the worker's read buffer.
            Document parsed;
            NativeArray<byte> ownedBytes;
            using (CopyMarker.Auto())
                ownedBytes = new NativeArray<byte>(asset.GetData<byte>(), Allocator.Persistent);
            using (var bytes = ownedBytes)
            {
                LovePlusModelLoadTiming.Mark(timing, "native-physics/read-table");
                parsed = await Task.Run(() =>
                {
                    using (var stream = new LovePlusReadOnlyNativeArrayStream(bytes))
                    using (var input = new StreamReader(stream, System.Text.Encoding.UTF8, true, 4096))
                        return ParseDatabaseReader(input);
                });
            }
            // A synchronous editor/embedded caller may have prepared it in
            // the meantime. Never replace an already published table.
            if (database == null) database = parsed;
            LovePlusModelLoadTiming.Mark(timing, "native-physics/parse-table-worker");
        }

        private static Document ParseDatabase(string json)
        {
            using (var input = json == null ? null : new StringReader(json))
                return ParseDatabaseReader(input);
        }

        private static Document ParseDatabaseReader(TextReader input)
        {
            Document parsed = null;
            if (input != null)
                using (var reader = new JsonTextReader(input))
                    parsed = LovePlusCatalogJson.CreateSerializer().Deserialize<Document>(reader);
            if (parsed?.schema != "loveplus-native-physics-v1" || parsed.substeps < 1)
                throw new InvalidDataException("Original cloth-owner contract is missing.");
            return parsed;
        }
        private readonly List<BoundGroup> groups = new List<BoundGroup>();
        private bool reset = true;
        private bool freezeNextStep;
        private bool clampNextActiveStep = true;
        private int resumeStabilizeFrames;
        private int lastSampledFrame = -1;
        private int poseRestoredFrame = -1;
#if UNITY_EDITOR
        // Read-only diagnostic observer around the real solver step.
        public static event Action<LovePlusNativePhysicsController, int, float, bool, bool> EditorSolverStep;
#endif
        private Vector3 externalAcceleration;
        private bool externalAccelerationOverride;
        private LovePlusNativeBoneMatrices matrices;
        public static Vector3 SceneAcceleration { get; set; }
        public int GroupCount => groups.Count;
        public string ControllerReferenceSource { get; private set; }
        public bool HasPart(int part)
        {
            for (var i = 0; i < groups.Count; i++)
            {
                if (groups[i].Definition.part == part)
                    return true;
            }
            return false;
        }
        public bool IsPartAnimationDriven(int part)
        {
            for (var i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group.Definition.part == part && group.AnimationDriven)
                    return true;
            }
            return false;
        }

        // Native 0x5b8808 -> 0x16a758. Input uses the solver's centimetre
        // coordinate frame; do not reinterpret it as a Unity-space impulse.
        public void SetExternalAcceleration(Vector3 nativeAcceleration)
        {
            if (!float.IsFinite(nativeAcceleration.x) || !float.IsFinite(nativeAcceleration.y) ||
                !float.IsFinite(nativeAcceleration.z))
                throw new ArgumentOutOfRangeException(nameof(nativeAcceleration));
            externalAcceleration = nativeAcceleration;
            externalAccelerationOverride = true;
        }

        public void UseSceneAcceleration() => externalAccelerationOverride = false;

        public Vector3 ExternalAccelerationForPart(int part) =>
            part >= 0 && part < 7 ? (externalAccelerationOverride ? externalAcceleration : SceneAcceleration) : Vector3.zero;

        // 0x5bd7e8 switches skirt simulation off while 0x21fbe0 drives it;
        // 0x169b1c runs 0x70bdc8 (ResetPose) when returning to physics without
        // destroying the bound solver or its bind-pose spring rest lengths.
        public void SetPartAnimationDriven(int part, bool driven)
        {
            for (var i = 0; i < groups.Count; i++)
            {
                var group = groups[i];
                if (group.Definition.part != part)
                    continue;
                if (group.AnimationDriven && !driven)
                    group.PendingReset = true;
                group.AnimationDriven = driven;
            }
        }
        public IReadOnlyList<string> Sources => groups.Select(group => group.Definition.source).ToArray();

        public static LovePlusNativePhysicsController Configure(GameObject host,
            IEnumerable<LovePlusModelIdentity> sources, int storyGirl, ISet<string> hiddenHostRoles = null)
        {
            var timing = LovePlusModelLoadTiming.Start();
            if (database == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativePhysics");
                database = ParseDatabase(asset == null ? null : asset.text);
            }
            var controller = host.GetComponent<LovePlusNativePhysicsController>() ?? host.AddComponent<LovePlusNativePhysicsController>();
            controller.RestoreAnimatedPose();
            controller.matrices = LovePlusNativeBoneMatrices.Bind(host);
            controller.groups.Clear();
            var identity = host.GetComponent<LovePlusModelIdentity>();
            var bones = identity.BoneTransforms();
            controller.matrices.RegisterBones(bones.Values);
            var selected = new Dictionary<int, LovePlusPhysicsGroup>();
            var spheres = new Dictionary<int, LovePlusPhysicsCollider>();
            var capsules = new Dictionary<int, LovePlusPhysicsCollider>();
            Document.ReferenceBone[] reference = null;
            string referenceSource = null;
            void SelectReference(string bonePath)
            {
                if (string.IsNullOrEmpty(bonePath)) return;
                var key = ModelKey(bonePath);
                if (database.controller_references != null && database.controller_references.TryGetValue(key, out var value))
                {
                    if (referenceSource != null && referenceSource != key)
                        throw new InvalidDataException($"Multiple active hair controllers: {referenceSource}, {key}.");
                    reference = value;
                    referenceSource = key;
                }
            }
            foreach (var source in sources)
            {
                var extras = source.Document["extras"];
                foreach (var component in extras?["components"] ?? new JArray())
                {
                    if (source == identity && hiddenHostRoles?.Contains((string)component["role"]) == true) continue;
                    AddSource((string)component["sourceBone"], selected, spheres, capsules);
                    SelectReference((string)component["sourceBone"]);
                }
                AddSource((string)extras?["sourceBone"], selected, spheres, capsules);
                SelectReference((string)extras?["sourceBone"]);
            }
            if (reference == null)
                Debug.LogWarning("LOVEPLUS_PHYSICS_LEGACY_REFERENCE: original hair-controller reset matrices are unavailable; retaining legacy animation-target reset until content is updated.");
            controller.ControllerReferenceSource = referenceSource;
            var referenceById = reference?.ToDictionary(row => row.id);
            if (storyGirl < 0 || storyGirl >= database.character_groups.Length)
                throw new InvalidDataException("Original cloth owner requires a valid story girl.");
            var characterGroup = database.character_groups[storyGirl].Copy();
            characterGroup.spheres = ShareColliders(characterGroup.spheres, spheres);
            characterGroup.capsules = ShareColliders(characterGroup.capsules, capsules);
            selected[characterGroup.part] = characterGroup;
            foreach (var definition in selected.Values.OrderBy(group => group.part))
            {
                var required = definition.bones.Select(bone => bone.id)
                    .Concat(definition.spheres.Select(sphere => sphere.a))
                    .Concat(definition.capsules.SelectMany(capsule => new[] { capsule.a, capsule.b }));
                var missing = required.Where(id => !bones.ContainsKey(id)).Distinct().ToArray();
                if (missing.Length > 0)
                    throw new InvalidDataException($"Cloth {definition.source} lacks original BONE IDs: {string.Join(",", missing)}");
                var referenceRows = referenceById == null ? null : definition.bones.Select(bone =>
                {
                    if (!referenceById.TryGetValue(bone.id, out var row) || !bones.ContainsKey(row.parent))
                        throw new InvalidDataException($"Controller {referenceSource} lacks physics reference/parent for {bone.id}.");
                    return row;
                }).ToArray();
                var boundBones = definition.bones.Select(bone => bones[bone.id]).ToArray();
                var referenceParents = referenceRows?.Select(row => bones[row.parent]).ToArray();
                var referenceLocals = referenceRows?.Select(row => ReferenceMatrix(row.local)).ToArray();
                var boundTargets = new Vector3[boundBones.Length];
                if (referenceLocals != null)
                {
                    RebuildResetPose(controller.matrices, boundBones, referenceParents, referenceLocals);
                    for (var index = 0; index < boundBones.Length; index++)
                        boundTargets[index] = controller.NativePosition(boundBones[index]);
                    controller.matrices.ResetPose();
                }
                else
                {
                    for (var index = 0; index < boundBones.Length; index++)
                        boundTargets[index] = controller.NativePosition(boundBones[index]);
                }
                controller.groups.Add(new BoundGroup
                {
                    Definition = definition,
                    Bones = boundBones,
                    Spheres = definition.spheres.Select(sphere => bones[sphere.a]).ToArray(),
                    Capsules = definition.capsules.Select(capsule => new[] { bones[capsule.a], bones[capsule.b] }).ToArray(),
                    // 0x168f70 -> 0x169330 -> 0x16999c establishes spring rest
                    // lengths from the bind pose before animation or 0x70bdc8.
                    Solver = new LovePlusNativePhysicsSolver(definition, boundTargets),
                    PendingReset = true,
                    Targets = boundTargets,
                    PreviousOffsets = new Vector3[boundBones.Length],
                    CurrentOffsets = new Vector3[boundBones.Length],
                    ReferenceParents = referenceParents,
                    ReferenceLocals = referenceLocals,
                    SphereTargets = new Vector3[definition.spheres.Length],
                    CapsuleTargets = definition.capsules.Select(capsule => new Vector3[2]).ToArray()
                });
            }
            var restore = host.GetComponent<LovePlusNativePhysicsPoseRestore>() ?? host.AddComponent<LovePlusNativePhysicsPoseRestore>();
            restore.Owner = controller;
            controller.reset = true;
            controller.enabled = true;
            Debug.Log($"LOVEPLUS_NATIVE_PHYSICS_BOUND: groups={controller.groups.Count}, sources={string.Join(";", controller.Sources)}");
            LovePlusModelLoadTiming.Mark(timing, "native-physics/bind");
            return controller;
        }

        private static void AddSource(string bonePath, IDictionary<int, LovePlusPhysicsGroup> groups,
            IDictionary<int, LovePlusPhysicsCollider> spheres, IDictionary<int, LovePlusPhysicsCollider> capsules)
        {
            if (string.IsNullOrEmpty(bonePath)) return;
            var model = ModelKey(bonePath);
            if (!database.models.TryGetValue(model, out var configuration)) return;
            // The native loader calls 0x169b74 in descriptor/archive order;
            // each referenced file updates that part's existing owner fields.
            foreach (var source in configuration.groups)
            {
                if (!groups.TryGetValue(source.part, out var group))
                {
                    group = database.defaults[source.part].Copy();
                    group.spheres = ShareColliders(group.spheres, spheres);
                    group.capsules = ShareColliders(group.capsules, capsules);
                    groups.Add(source.part, group);
                }
                group.source = source.source;
                source.overrides.Apply(group);
            }
        }

        private static string ModelKey(string bonePath) =>
            Path.GetFileName(Path.GetDirectoryName(bonePath)) + "/" + Path.GetFileNameWithoutExtension(bonePath);

        private static Matrix4x4 ReferenceMatrix(float[] values)
        {
            if (values == null || values.Length != 12 || values.Any(value => !float.IsFinite(value)))
                throw new InvalidDataException("Original physics reference matrix is invalid.");
            var result = Matrix4x4.identity;
            for (var row = 0; row < 3; row++)
                for (var column = 0; column < 4; column++) result[row, column] = values[row * 4 + column];
            return result;
        }

        // 70bdc8 writes the current node only, in particle-table order. A later
        // particle may read a parent that this pass has already reconstructed.
        public static void RebuildResetPose(LovePlusNativeBoneMatrices owner, Transform[] bones,
            Transform[] parents, Matrix4x4[] referenceLocals)
        {
            if (bones.Length != parents.Length || bones.Length != referenceLocals.Length)
                throw new ArgumentException("Physics reference palette length differs.");
            for (var index = 0; index < bones.Length; index++)
                owner.SetWorld(bones[index],
                    owner.World(parents[index]) * owner.ApplyHairGrowth(bones[index], referenceLocals[index]), false);
        }

        private static LovePlusPhysicsCollider[] ShareColliders(LovePlusPhysicsCollider[] source,
            IDictionary<int, LovePlusPhysicsCollider> shared) => source.Select(collider =>
        {
            if (!shared.TryGetValue(collider.index, out var value)) shared.Add(collider.index, value = collider);
            return value;
        }).ToArray();

        // Original 0x5b8aac/0x5bd6f4 set owner+0x79c for a blend below
        // one millisecond. Consume it after animation, before physics, just
        // as 0x5bd7e8 does; do not reset against the outgoing pose here.
        public void OnBodyMotionStarted(int blendMilliseconds)
        {
            if (blendMilliseconds >= 1) return;
            reset = true;
            foreach (var group in groups) group.PendingReset = true;
        }

        private void OnEnable()
        {
            freezeNextStep = true;
            clampNextActiveStep = true;
            resumeStabilizeFrames = Math.Max(resumeStabilizeFrames, 2);
        }

        private void RequestResumeStabilization()
        {
            RestoreAnimatedPose();
            freezeNextStep = true;
            clampNextActiveStep = true;
            resumeStabilizeFrames = Math.Max(resumeStabilizeFrames, 6);
        }

        public void RestoreAnimatedPose()
        {
            matrices?.ResetPose();
            if (Application.isPlaying) poseRestoredFrame = Time.frameCount;
        }

        // Recomputes spring rest lengths when hair growth variant (0..3) changes
        // after Configure() so grown hair strands do not fight un-grown rest lengths.
        public void RefreshHairGrowthRestLengths()
        {
            if (matrices == null || groups.Count == 0) return;
            matrices.ResetPose();
            var updated = false;
            foreach (var group in groups)
            {
                if (group.Solver == null || group.ReferenceLocals == null) continue;
                RebuildResetPose(matrices, group.Bones, group.ReferenceParents, group.ReferenceLocals);
                var boundTargets = new Vector3[group.Bones.Length];
                for (var index = 0; index < group.Bones.Length; index++)
                    boundTargets[index] = NativePosition(group.Bones[index]);
                group.Solver.RecomputeRestLengths(boundTargets);
                group.PendingReset = true;
                updated = true;
            }
            matrices.ResetPose();
            if (updated) reset = true;
        }

        //169310(owner,part) looks up the resource's part field (not a
        //display-list index or mask) and runs70bdc8 immediately for that group.
        public void ResetNativePart(int part)
        {
            if ((uint)part >= 8) return;
            foreach (var group in groups)
            {
                if (group.Definition.part != part) continue;
                for (var index = 0; index < group.Bones.Length; index++)
                    group.Targets[index] = NativePosition(group.Bones[index]);
                group.Solver ??= new LovePlusNativePhysicsSolver(group.Definition, group.Targets);
                if (group.ReferenceLocals != null)
                    RebuildResetPose(matrices, group.Bones, group.ReferenceParents, group.ReferenceLocals);
                for (var index = 0; index < group.Bones.Length; index++)
                    group.Targets[index] = NativePosition(group.Bones[index]);
                for (var index = 0; index < group.Spheres.Length; index++)
                    group.SphereTargets[index] = NativePosition(group.Spheres[index]);
                for (var index = 0; index < group.Capsules.Length; index++)
                {
                    group.CapsuleTargets[index][0] = NativePosition(group.Capsules[index][0]);
                    group.CapsuleTargets[index][1] = NativePosition(group.Capsules[index][1]);
                }
                group.Solver.ResetPose(group.Targets, group.SphereTargets, group.CapsuleTargets);
                SyncGroupOffsets(group, zeroOffsets: true);
                group.PendingReset = false;
            }
        }

        private Vector3 NativePosition(Transform bone)
        {
            if (matrices != null) return matrices.World(bone).GetColumn(3);
            var position = transform.InverseTransformPoint(bone.position) * 100f;
            return new Vector3(-position.x, position.y, position.z);
        }

        private void LateUpdate()
        {
            if (Application.isPlaying)
            {
                if (lastSampledFrame == Time.frameCount) return;
                if (poseRestoredFrame != Time.frameCount) matrices?.ResetPose();
            }
            var rawDt = Time.unscaledDeltaTime;
            if (Application.isPlaying && rawDt > 0.1f)
            {
                freezeNextStep = true;
                resumeStabilizeFrames = Math.Max(resumeStabilizeFrames, 4);
            }
            var dt = Application.isPlaying ? Mathf.Min(rawDt, 1f / 30f) : rawDt;
            if (resumeStabilizeFrames > 0)
            {
                resumeStabilizeFrames--;
                dt = Mathf.Min(dt, 1f / 60f);
            }
            if (clampNextActiveStep)
            {
                clampNextActiveStep = false;
                dt = Mathf.Min(dt, 1f / 60f);
            }
            Sample(dt);
        }

        public void Sample(float seconds)
        {
            if (Application.isPlaying) lastSampledFrame = Time.frameCount;
            seconds = Mathf.Min(seconds, database.maximum_frame_milliseconds * 0.001f);
            foreach (var group in groups)
            {
                if (group.AnimationDriven) continue;
                for (var index = 0; index < group.Bones.Length; index++)
                    group.Targets[index] = NativePosition(group.Bones[index]);
                for (var index = 0; index < group.Spheres.Length; index++)
                    group.SphereTargets[index] = NativePosition(group.Spheres[index]);
                for (var index = 0; index < group.Capsules.Length; index++)
                {
                    group.CapsuleTargets[index][0] = NativePosition(group.Capsules[index][0]);
                    group.CapsuleTargets[index][1] = NativePosition(group.Capsules[index][1]);
                }
                var initialize = group.Solver == null;
                var resetGroup = reset || group.PendingReset;
                group.PendingReset = false;
                var frozeMotion = false;
                if (!initialize && !resetGroup && freezeNextStep)
                {
                    frozeMotion = group.Solver.TryFreezeMotion(group.Targets, group.SphereTargets, group.CapsuleTargets);
                    resetGroup = !frozeMotion;
                }
#if UNITY_EDITOR
                EditorSolverStep?.Invoke(this, group.Definition.part, seconds, resetGroup || initialize, false);
#endif
                // Binding establishes spring rest lengths before 70bdc8; a
                // reset must retain those lengths even when it changes nodes.
                if (initialize) group.Solver = new LovePlusNativePhysicsSolver(group.Definition, group.Targets);
                if ((initialize || resetGroup) && group.ReferenceLocals != null)
                {
                    RebuildResetPose(matrices, group.Bones, group.ReferenceParents, group.ReferenceLocals);
                    for (var index = 0; index < group.Bones.Length; index++)
                        group.Targets[index] = NativePosition(group.Bones[index]);
                    for (var index = 0; index < group.Spheres.Length; index++)
                        group.SphereTargets[index] = NativePosition(group.Spheres[index]);
                    for (var index = 0; index < group.Capsules.Length; index++)
                    {
                        group.CapsuleTargets[index][0] = NativePosition(group.Capsules[index][0]);
                        group.CapsuleTargets[index][1] = NativePosition(group.Capsules[index][1]);
                    }
                    group.Solver.ResetPose(group.Targets, group.SphereTargets, group.CapsuleTargets);
                    SyncGroupOffsets(group, zeroOffsets: true);
                }
                else if (initialize || resetGroup)
                {
                    if (!initialize) group.Solver.ResetPose(group.Targets, group.SphereTargets, group.CapsuleTargets);
                    SyncGroupOffsets(group, zeroOffsets: true);
                }
                else if (frozeMotion || group.PreviousOffsets == null || group.PreviousOffsets.Length != group.Bones.Length)
                {
                    SyncGroupOffsets(group, zeroOffsets: false);
                }
                var skirtRecovered = false;
                if (!initialize && !resetGroup && seconds > 0f)
                {
                    group.TickAccumulator += seconds;
                    var ticks = 0;
                    while (group.TickAccumulator >= NativeTickIntervalSeconds - 1e-5f && ticks < 2)
                    {
                        Array.Copy(group.CurrentOffsets, group.PreviousOffsets, group.CurrentOffsets.Length);
                        // Original 3DS 0x70b528 runs collision push-out BEFORE spring bind
                        // constraints (never after). On soft Part 2 skirts (e.g. recover=10,
                        // bind=0.05, thigh capsule radius=11.0), a second post-spring collision
                        // pass ratchets hip/front skirt chains up over the thigh capsule.
                        group.Solver.Advance(NativeFixedStepSeconds, group.Targets, group.SphereTargets,
                            group.CapsuleTargets, database.substeps, ExternalAccelerationForPart(group.Definition.part),
                            enforcePostSpringCollision: group.Definition.part != 2);
                        group.TickAccumulator = Mathf.Max(0f, group.TickAccumulator - NativeTickIntervalSeconds);
                        ticks++;
                        // Soft skirts/aprons can turn against their animated chain on
                        // abrupt transitions or slow frames. Discard any inverted Part 2
                        // pose before rendering it, keeping the original spring rest lengths.
                        if (group.Definition.part == 2 && HasReversedClothSegment(group))
                        {
                            group.Solver.ResetPose(group.Targets, group.SphereTargets, group.CapsuleTargets);
                            SyncGroupOffsets(group, zeroOffsets: true);
                            skirtRecovered = true;
                            break;
                        }
                        for (var index = 0; index < group.Bones.Length; index++)
                            group.CurrentOffsets[index] = group.Definition.bones[index].@lock
                                ? Vector3.zero
                                : group.Solver.Positions[index] - group.Targets[index];
                    }
                }
#if UNITY_EDITOR
                EditorSolverStep?.Invoke(this, group.Definition.part, seconds, resetGroup || initialize || skirtRecovered, true);
#endif
                var interpolationAlpha = Mathf.Clamp01(group.TickAccumulator / NativeTickIntervalSeconds);
                for (var index = 0; index < group.Bones.Length; index++)
                {
                    if (group.Definition.bones[index].@lock) continue;
                    var bone = group.Bones[index];
                    var point = DisplayPosition(group, index, interpolationAlpha);
                    if (group.Definition.part == 7)
                    {
                        // 0x69d330 writes only this bone's world translation;
                        // unlike the rotation branch it does not rebuild children.
                        var world = matrices.World(bone);
                        world.SetColumn(3, new Vector4(point.x, point.y, point.z, 1));
                        matrices.SetWorld(bone, world, false);
                        continue;
                    }
                    if (index == 0 || bone.parent == null)
                        throw new InvalidDataException("Original cloth chain lacks its preceding anchor.");
                    var parent = bone.parent;
                    var parentPoint = DisplayPosition(group, index - 1, interpolationAlpha);
                    var direction = point - parentPoint;
                    if (Small(direction)) direction = group.Solver.PreviousPosition(index) - parentPoint;
                    if (Small(direction)) direction = new Vector3(-bone.localPosition.x, bone.localPosition.y, bone.localPosition.z) * 100f;
                    // 0x16a268 strips scale/translation from the inverse parent
                    // frame, aligns the child translation, then appends that
                    // rotation to the animated parent's local transform.
                    var worldMatrix = LovePlusNativeBoneMatrices.SolveParentWorld(
                        matrices.World(parent.parent), matrices.Local(parent), matrices.World(parent),
                        matrices.Local(bone).GetColumn(3), direction);
                    matrices.SetPhysicsParent(bone, worldMatrix);
                }
            }
            reset = false;
            freezeNextStep = false;
        }

        private static void SyncGroupOffsets(BoundGroup group, bool zeroOffsets)
        {
            var count = group.Bones.Length;
            if (group.PreviousOffsets == null || group.PreviousOffsets.Length != count)
                group.PreviousOffsets = new Vector3[count];
            if (group.CurrentOffsets == null || group.CurrentOffsets.Length != count)
                group.CurrentOffsets = new Vector3[count];
            group.TickAccumulator = 0f;
            if (zeroOffsets)
            {
                Array.Clear(group.PreviousOffsets, 0, count);
                Array.Clear(group.CurrentOffsets, 0, count);
                return;
            }
            for (var index = 0; index < count; index++)
            {
                var offset = group.Definition.bones[index].@lock
                    ? Vector3.zero
                    : group.Solver.Positions[index] - group.Targets[index];
                group.PreviousOffsets[index] = offset;
                group.CurrentOffsets[index] = offset;
            }
        }

        private static Vector3 DisplayPosition(BoundGroup group, int index, float alpha) =>
            group.Definition.bones[index].@lock
                ? group.Targets[index]
                : group.Targets[index] + Vector3.Lerp(group.PreviousOffsets[index], group.CurrentOffsets[index], alpha);

        private static bool HasReversedClothSegment(BoundGroup group)
        {
            for (var index = 1; index < group.Targets.Length; index++)
            {
                if (group.Definition.bones[index].@lock) continue;
                var fromAnimation = group.Targets[index] - group.Targets[index - 1];
                var fromSimulation = group.Solver.Positions[index] - group.Solver.Positions[index - 1];
                if (Vector3.Dot(fromAnimation, fromSimulation) < 0f) return true;
            }
            return false;
        }

        private static bool Small(Vector3 value) => Mathf.Abs(value.x) < 1e-5f && Mathf.Abs(value.y) < 1e-5f && Mathf.Abs(value.z) < 1e-5f;

        public static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            var a = from.normalized;
            var b = to.normalized;
            var cross = Vector3.Cross(a, b);
            var dot = Vector3.Dot(a, b);
            if (Small(cross) && Vector3.Dot(from, to) < 0)
            {
                cross = Vector3.Cross(from, Vector3.up);
                if (Small(cross)) cross = Vector3.Cross(from, Vector3.right);
                return Quaternion.AngleAxis(Mathf.Acos(Mathf.Clamp(dot, -1f, 1f)) * Mathf.Rad2Deg, cross.normalized);
            }
            var scale = Mathf.Sqrt((dot + 1f) * 2f);
            return new Quaternion(cross.x / scale, cross.y / scale, cross.z / scale, scale * 0.5f);
        }

        private void OnDisable() => RequestResumeStabilization();
        private void OnApplicationPause(bool paused) => RequestResumeStabilization();
        private void OnApplicationFocus(bool hasFocus) => RequestResumeStabilization();
    }
}
