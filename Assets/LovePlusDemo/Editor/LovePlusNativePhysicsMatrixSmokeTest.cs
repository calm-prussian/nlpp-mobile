using System;
using System.IO;
using System.Reflection;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativePhysicsMatrixSmokeTest
    {
        private static Matrix4x4 Matrix(JToken value)
        {
            var result = Matrix4x4.identity;
            for (var row = 0; row < 3; row++)
                for (var col = 0; col < 4; col++) result[row, col] = (float)value[row * 4 + col];
            return result;
        }
        public static void RunFromCommandLine()
        {
            var type = typeof(LovePlusNativePhysicsController).Assembly.GetType("LovePlus.Models.LovePlusNativeBoneMatrices");
            if (type == null) throw new InvalidOperationException("Original nonuniform physics matrix writeback has no runtime path");
            var method = type.GetMethod("SolveParentWorld", new[] { typeof(Matrix4x4), typeof(Matrix4x4), typeof(Vector3), typeof(Vector3) });
            var count = 0;
            foreach (var fixture in JArray.Parse(File.ReadAllText("build/native-physics/writeback-fixtures.json")))
            {
                var grandparent = Matrix(fixture["local"]["32"]);
                var parent = Matrix(fixture["local"]["33"]);
                var child = Matrix(fixture["local"][fixture["target"].ToString()]);
                var delta = fixture["direction"];
                var direction = new Vector3((float)delta[0], (float)delta[1], (float)delta[2]);
                if (direction == Vector3.zero) direction = (grandparent * parent).MultiplyVector(child.GetColumn(3));
                var actual = (Matrix4x4)method.Invoke(null, new object[] { grandparent, parent,
                    (Vector3)child.GetColumn(3), direction });
                var expected = Matrix(fixture["expected"]["33"]);
                for (var row = 0; row < 3; row++)
                    for (var col = 0; col < 4; col++)
                        if (Math.Abs(actual[row, col] - expected[row, col]) > .00003f)
                            throw new InvalidOperationException($"Native parent matrix differs: fixture={count}, row={row}, col={col}, actual={actual[row,col]}, native={expected[row,col]}");
                count++;
                VerifyFactor(expected);
                VerifySkin(fixture);
                VerifySkin(fixture, true);
            }
            var random = new System.Random(2731);
            for (var index = 0; index < 1000; index++)
            {
                var matrix = Matrix4x4.identity;
                for (var row = 0; row < 3; row++)
                    for (var col = 0; col < 4; col++) matrix[row, col] = (float)(random.NextDouble() * 4 - 2);
                VerifyFactor(matrix);
            }
            VerifyFactor(Matrix4x4.Scale(new Vector3(0, 2, 0)));
            VerifyFactor(Matrix4x4.zero);
            VerifyGazeMatrices();
            VerifyPublicationAllocations();
            Debug.Log("LOVEPLUS_NATIVE_PHYSICS_MATRIX_OK: " + count);
        }

        private static void VerifyPublicationAllocations()
        {
            var host = new GameObject("Affine publication allocations");
            var profiling = UnityEngine.Profiling.Profiler.enabled;
            try
            {
                var owner = LovePlusNativeBoneMatrices.Bind(host);
                var bone = new GameObject("Original bone").transform;
                bone.SetParent(host.transform, false);
                var renderer = host.AddComponent<SkinnedMeshRenderer>();
                renderer.bones = new[] { bone };
                var affine = Matrix4x4.Scale(new Vector3(2, .7f, 1.3f)) *
                    Matrix4x4.Rotate(Quaternion.Euler(23, 41, 7));
                affine.m01 += .13f;
                owner.SetLocal(bone, affine);
                for (var i = 0; i < 8; i++) owner.Publish();
                UnityEngine.Profiling.Profiler.enabled = true;
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached))
                {
                    GC.KeepAlive(new byte[4096]);
                    if (!recorder.Valid || !recorder.IsRunning || recorder.Count == 0)
                        throw new InvalidOperationException("Affine allocation recorder failed calibration");
                    recorder.Reset();
                    recorder.Start();
                    for (var i = 0; i < 120; i++) owner.Publish();
                    var samples = recorder.Count;
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0) throw new InvalidOperationException("Affine recorder stopped collecting");
                    if (samples != 0) throw new InvalidOperationException("Affine publication allocated in 120 steady-state frames");
                }
                owner.ReleaseSkinning();
                if (renderer.bones[0] != bone) throw new InvalidOperationException("Cached skinning did not release");
                owner.Publish();
                if (renderer.bones[0] == bone) throw new InvalidOperationException("Released skinning was not rebound");
                var replacement = new GameObject("Replacement skeleton bone").transform;
                replacement.SetParent(host.transform, false);
                renderer.bones = new[] { replacement };
                owner.RegisterRenderers(new[] { renderer });
                owner.Publish();
                owner.ReleaseSkinning();
                if (renderer.bones[0] != replacement)
                    throw new InvalidOperationException("Re-registering a renderer retained its old bone palette");
                var pending = new GameObject("Asynchronously imported renderer");
                pending.transform.SetParent(host.transform, false);
                var pendingRenderer = pending.AddComponent<SkinnedMeshRenderer>();
                owner.Publish();
                pendingRenderer.bones = new[] { bone };
                owner.Publish();
                if (pendingRenderer.bones[0] == bone)
                    throw new InvalidOperationException("Renderer discovered before its palette was ready never bound");
                Debug.Log("LOVEPLUS_AFFINE_PUBLICATION_ALLOCATIONS_OK: 120 frames + release/rebind/replacement");
            }
            finally
            {
                UnityEngine.Profiling.Profiler.enabled = profiling;
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyFactor(Matrix4x4 expected)
        {
            LovePlusNativeBoneMatrices.Factor(expected, out var position, out var left, out var scale, out var right);
            var actual = Matrix4x4.TRS(position, left, scale) * Matrix4x4.Rotate(right);
            for (var row = 0; row < 3; row++)
                for (var col = 0; col < 4; col++)
                    if (!float.IsFinite(actual[row, col]) || Mathf.Abs(expected[row, col] - actual[row, col]) > .00003f)
                        throw new InvalidOperationException($"Affine skin factors lost matrix: {expected} versus {actual}");
        }

        private static void VerifyGazeMatrices()
        {
            var count = 0;
            foreach (var fixture in JArray.Parse(File.ReadAllText("build/native-physics/gaze-skin-fixtures.json")))
            {
                var host = new GameObject("Native affine gaze regression");
                try
                {
                    var ids = new[] { 32, 33, 152, 153, 154 };
                    var bones = new Transform[ids.Length];
                    var names = new System.Collections.Generic.Dictionary<string, int>();
                    for (var i = 0; i < ids.Length; i++)
                    {
                        bones[i] = new GameObject("joint " + ids[i]).transform;
                        names.Add(bones[i].name, ids[i]);
                        bones[i].SetParent(i == 0 ? host.transform : bones[i == 1 ? 0 : 1], false);
                        var input = fixture["transforms"][i.ToString()];
                        var p = input["position"]; var q = input["rotation"]; var s = input["scale"];
                        bones[i].localPosition = new Vector3(-(float)p[0], (float)p[1], (float)p[2]) * .01f;
                        bones[i].localRotation = new Quaternion((float)q[0], -(float)q[1], -(float)q[2], (float)q[3]);
                        bones[i].localScale = new Vector3((float)s[0], (float)s[1], (float)s[2]);
                    }
                    var state = new LovePlusNativeGazeState();
                    // Hold the independent stochastic sway at zero during
                    // this matrix comparison. Its own ARM differential suite
                    // covers the RNG/timer/rotation; don't mix two fixtures.
                    typeof(LovePlusNativeGazeSolver).GetField("<EyeSwayRemaining>k__BackingField",
                        BindingFlags.Instance | BindingFlags.NonPublic).SetValue(state.Solver, 1000f);
                    state.SetHead(true, 0);
                    state.SetEyes(true, 0);
                    var gaze = LovePlusNativeGazeController.Bind(host, state, names);
                    gaze.TestTargetWorld = new Vector3(-(float)fixture["target"][0],
                        (float)fixture["target"][1], (float)fixture["target"][2]) * .01f;
                    var renderer = host.AddComponent<SkinnedMeshRenderer>();
                    renderer.bones = bones;
                    var matrices = host.GetComponent<LovePlusNativeBoneMatrices>();
                    foreach (var step in fixture["steps"])
                    {
                        gaze.RestoreAnimation();
                        gaze.SampleHead(.016f);
                        gaze.SampleEyes(.016f);
                        matrices.Publish();
                        for (var i = 0; i < ids.Length; i++)
                        {
                            var expected = Matrix(step["world"][ids[i].ToString()]);
                            var actual = LovePlusNativeBoneMatrices.Native(renderer.bones[i].localToWorldMatrix);
                            for (var row = 0; row < 3; row++)
                                for (var col = 0; col < 4; col++)
                                    if (Mathf.Abs(expected[row, col] - actual[row, col]) > .001f)
                                        throw new InvalidOperationException($"Actual affine gaze skin differs: frame={count}, bone={ids[i]}, row={row}, col={col}, native={expected[row,col]}, actual={actual[row,col]}");
                        }
                        count++;
                    }
                }
                finally { UnityEngine.Object.DestroyImmediate(host); }
            }
            Debug.Log("LOVEPLUS_NATIVE_AFFINE_GAZE_SKIN_OK: " + count);
        }

        private static void VerifySkin(JToken fixture, bool detached = false)
        {
            var host = new GameObject("Native affine skin regression");
            var meshRoot = detached ? new GameObject("Separately owned clothing mesh") : host;
            var mesh = new Mesh();
            var baked = new Mesh();
            try
            {
                var owner = LovePlusNativeBoneMatrices.Bind(host);
                var ids = new[] { 32, 33, 152, 153, 154 };
                var bones = new Transform[ids.Length];
                for (var index = 0; index < ids.Length; index++)
                {
                    bones[index] = new GameObject("joint " + ids[index]).transform;
                    bones[index].SetParent(index == 0 ? host.transform : bones[index == 1 ? 0 : 1], false);
                    var local = Matrix(fixture["local"][ids[index].ToString()]);
                    // Supply the original animated local matrix directly; it
                    // need not be representable by one Unity Transform.
                    owner.SetLocal(bones[index], local);
                }
                var direction = new Vector3((float)fixture["direction"][0],
                    (float)fixture["direction"][1], (float)fixture["direction"][2]);
                SampleController(host, owner, bones, direction, Array.IndexOf(ids, (int)fixture["target"]));
                var vertices = new Vector3[ids.Length];
                var weights = new BoneWeight[ids.Length];
                var binds = new Matrix4x4[ids.Length];
                for (var i = 0; i < ids.Length; i++)
                {
                    vertices[i] = new Vector3(.13f, .17f, .23f);
                    weights[i] = new BoneWeight { boneIndex0 = i, weight0 = 1 };
                    binds[i] = Matrix4x4.identity;
                }
                mesh.vertices = vertices;
                mesh.boneWeights = weights;
                mesh.bindposes = binds;
                mesh.triangles = new[] { 0, 1, 2 };
                var renderer = meshRoot.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = bones;
                if (detached) owner.RegisterRenderers(new[] { renderer });
                owner.Publish();
                renderer.BakeMesh(baked);
                var actual = baked.vertices;
                for (var i = 0; i < ids.Length; i++)
                {
                    var expected = LovePlusNativeBoneMatrices.Unity(Matrix(fixture["expected"][ids[i].ToString()]));
                    if (Vector3.Distance(actual[i], expected.MultiplyPoint3x4(vertices[i])) > .00003f)
                        throw new InvalidOperationException("Actual native affine skin differs at bone " + ids[i]);
                    if (bones[i].localRotation != Quaternion.identity)
                        throw new InvalidOperationException("Rendering changed animation input");
                }
                owner.ReleaseSkinning();
                for (var i = 0; i < ids.Length; i++)
                    if (renderer.bones[i] != bones[i]) throw new InvalidOperationException("Skin release lost original bones");
            }
            finally
            {
                if (detached) UnityEngine.Object.DestroyImmediate(meshRoot);
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(baked);
            }
        }

        private static void SampleController(GameObject host, LovePlusNativeBoneMatrices matrices,
            Transform[] bones, Vector3 direction, int childIndex)
        {
            // The explicit seam is the native solver's completed points. Both
            // implementations execute their actual controller writeback, not
            // just a math helper that production might fail to call.
            var type = typeof(LovePlusNativePhysicsController);
            var database = type.GetField("database", BindingFlags.Static | BindingFlags.NonPublic);
            if (database.GetValue(null) == null)
                database.SetValue(null, Newtonsoft.Json.JsonConvert.DeserializeObject(
                    LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativePhysics").text, database.FieldType));
            var controller = host.AddComponent<LovePlusNativePhysicsController>();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            type.GetField("matrices", flags).SetValue(controller, matrices);
            type.GetField("reset", flags).SetValue(controller, false);
            var definition = new LovePlusPhysicsGroup
            {
                part = 2,
                bones = new[] { new LovePlusPhysicsBone { id = 33, @lock = true }, new LovePlusPhysicsBone { id = 150 + childIndex } },
                springs = Array.Empty<LovePlusPhysicsSpring>(),
                spheres = Array.Empty<LovePlusPhysicsCollider>(), capsules = Array.Empty<LovePlusPhysicsCollider>()
            };
            var origin = (Vector3)matrices.World(bones[1]).GetColumn(3);
            var solver = new LovePlusNativePhysicsSolver(definition,
                new[] { origin, (Vector3)matrices.World(bones[childIndex]).GetColumn(3) });
            solver.Positions[1] = origin + direction;
            var boundType = type.GetNestedType("BoundGroup", BindingFlags.NonPublic);
            var bound = Activator.CreateInstance(boundType, true);
            boundType.GetField("Definition").SetValue(bound, definition);
            boundType.GetField("Bones").SetValue(bound, new[] { bones[1], bones[childIndex] });
            boundType.GetField("Spheres").SetValue(bound, Array.Empty<Transform>());
            boundType.GetField("Capsules").SetValue(bound, Array.Empty<Transform[]>());
            boundType.GetField("Targets").SetValue(bound, new Vector3[2]);
            boundType.GetField("SphereTargets").SetValue(bound, Array.Empty<Vector3>());
            boundType.GetField("CapsuleTargets").SetValue(bound, Array.Empty<Vector3[]>());
            boundType.GetField("Solver").SetValue(bound, solver);
            ((System.Collections.IList)type.GetField("groups", flags).GetValue(controller)).Add(bound);
            controller.Sample(0);
        }
    }
}
