using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativePhysicsSmokeTest
    {
        private sealed class Fixture
        {
            public LovePlusPhysicsGroup group;
            public float[][] positions, targets, spheres;
            public float[][][] capsules, expected;
            public float[][] external_forces;
            public float seconds;
        }

        private sealed class RotationFixture
        {
            public float[] a, b, matrix;
        }

        public static void RunFromCommandLine()
        {
            VerifyOverrideProjection();
            foreach (var rotation in JsonConvert.DeserializeObject<RotationFixture[]>(File.ReadAllText("build/native-physics/rotation-fixtures.json")))
            {
                var matrix = Matrix4x4.Rotate(LovePlusNativePhysicsController.FromTo(Vector(rotation.a), Vector(rotation.b)));
                for (var row = 0; row < 4; row++)
                    for (var column = 0; column < 4; column++)
                        if (Mathf.Abs(matrix[row, column] - rotation.matrix[row * 4 + column]) > 0.00001f)
                            throw new InvalidOperationException("Native from-to rotation matrix mismatch");
            }
            var fixtures = JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText("build/native-physics/arm-fixtures.json"))
                .Concat(JObject.Parse(File.ReadAllText("build/native-physics/input-fixtures.json"))["fixtures"]
                    .ToObject<Fixture[]>()).ToArray();
            var maximumError = 0f;
            foreach (var fixture in fixtures)
            {
                var solver = new LovePlusNativePhysicsSolver(fixture.group, fixture.positions.Select(Vector).ToArray());
                for (var frame = 0; frame < fixture.expected.Length; frame++)
                {
                    solver.Advance(fixture.seconds, fixture.targets.Select(Vector).ToArray(),
                        fixture.spheres.Select(Vector).ToArray(),
                        fixture.capsules.Select(pair => pair.Select(Vector).ToArray()).ToArray(), 5,
                        fixture.external_forces == null ? Vector3.zero : Vector(fixture.external_forces[frame]));
                    for (var index = 0; index < solver.Positions.Length; index++)
                    {
                        var expected = Vector(fixture.expected[frame][index]);
                        var error = Vector3.Distance(solver.Positions[index], expected);
                        maximumError = Mathf.Max(maximumError, error);
                        if (!float.IsFinite(error) || error > 0.002f)
                            throw new InvalidOperationException($"Native physics part={fixture.group.part} frame={frame} bone={index}: " +
                                $"got {solver.Positions[index].ToString("F6")}, expected {expected.ToString("F6")}, error={error}");
                    }
                }
            }
            VerifyMotionReset(fixtures.First(f => f.group.part == 2));
            VerifySteadyStateAllocations(fixtures[0]);
            RunResumeStabilizationFromCommandLine();
            var host = new GameObject("Native external force routing");
            try
            {
                var controller = host.AddComponent<LovePlusNativePhysicsController>();
                controller.SetExternalAcceleration(new Vector3(123, -45, 6));
                for (var part = 0; part < 8; part++)
                    if (controller.ExternalAccelerationForPart(part) != (part < 7 ? new Vector3(123, -45, 6) : Vector3.zero))
                        throw new InvalidOperationException("Native external force part boundary changed");
                controller.SetExternalAcceleration(Vector3.zero);
                if (controller.ExternalAccelerationForPart(0) != Vector3.zero)
                    throw new InvalidOperationException("Native external force was not cleared");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            Debug.Log($"LOVEPLUS_NATIVE_PHYSICS_OK:{fixtures.Length}, maximumError={maximumError}");
        }

        private static void VerifyMotionReset(Fixture fixture)
        {
            var group = fixture.group;
            var initial = fixture.positions.Select(Vector).ToArray();
            var oldSpheres = fixture.spheres.Select(Vector).ToArray();
            var oldCapsules = fixture.capsules.Select(p => p.Select(Vector).ToArray()).ToArray();
            var solver = new LovePlusNativePhysicsSolver(group, initial);
            var displaced = initial.Select(p => p + new Vector3(200, 50, -100)).ToArray();
            for (var frame = 0; frame < 12; frame++)
                solver.Advance(1f / 60, displaced, oldSpheres, oldCapsules, 5);
            var offset = new Vector3(-20, 10, 5);
            var newPose = initial.Select(p => p + offset).ToArray();
            var spheres = oldSpheres.Select(p => p + offset).ToArray();
            var capsules = oldCapsules.Select(pair => pair.Select(p => p + offset).ToArray()).ToArray();
            var fresh = new LovePlusNativePhysicsSolver(group, newPose);
            solver.ResetPose(newPose, spheres, capsules);
            for (var frame = 0; frame < 12; frame++)
            {
                solver.Advance(1f / 60, newPose, spheres, capsules, 5);
                fresh.Advance(1f / 60, newPose, spheres, capsules, 5);
                for (var i = 0; i < newPose.Length; i++)
                    if (Vector3.Distance(solver.Positions[i], fresh.Positions[i]) > .002f)
                        throw new InvalidOperationException("Instant motion retained old particle/collider history");
            }
            var lengths = typeof(LovePlusNativePhysicsSolver).GetField("lengths",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            var before = ((float[])lengths.GetValue(solver)).ToArray();
            solver.ResetPose(newPose.Select(p => p * 2).ToArray(), spheres, capsules);
            if (!before.SequenceEqual((float[])lengths.GetValue(solver)))
                throw new InvalidOperationException("Motion reset changed bound spring rest lengths");
        }

        private static Vector3 Vector(float[] value) => new Vector3(value[0], value[1], value[2]);

        private static void VerifyOverrideProjection()
        {
            var json = File.ReadAllText("Assets/LovePlusContent/LovePlusDemo/NativePhysics.json");
            var parse = typeof(LovePlusNativePhysicsController).GetMethod("ParseDatabase",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var parsed = parse.Invoke(null, new object[] { json });
            Debug.Log($"LOVEPLUS_PHYSICS_TABLE_PARSE: {clock.Elapsed.TotalMilliseconds:F1} ms, {json.Length} chars");
            var baseline = JsonConvert.DeserializeObject(json, parse.ReturnType);
            if (!JToken.DeepEquals(JToken.FromObject(baseline), JToken.FromObject(parsed)))
                throw new InvalidOperationException("Physics reader changed the full native parameter table");
            VerifyStaticFields(parse.ReturnType, new System.Collections.Generic.HashSet<Type>(),
                new LovePlusCatalogJson());
            var document = JObject.Parse(json);
            var expected = document["defaults"].ToObject<LovePlusPhysicsGroup[]>();
            var actual = expected.Select(value => value.Copy()).ToArray();
            var count = 0;
            foreach (var model in ((JObject)document["models"]).Properties())
                foreach (var group in model.Value["groups"])
                {
                    var part = (int)group["part"];
                    var update = group["overrides"];
                    ApplyJsonOverrides(expected[part], update);
                    update.ToObject<LovePlusPhysicsOverrides>(LovePlusCatalogJson.CreateSerializer()).Apply(actual[part]);
                    if (!JToken.DeepEquals(JToken.FromObject(expected[part]), JToken.FromObject(actual[part])))
                        throw new InvalidOperationException("Typed physics overrides changed descriptor inheritance: " + model.Name);
                    count++;
                }
            var partial = JObject.Parse("{\"gravity\":0,\"bone\":[{\"recover\":0},{\"lock\":false}],\"spring\":[{}, {\"damper\":0}],\"capsule\":[{\"radius\":0}]}");
            ApplyJsonOverrides(expected[0], partial);
            partial.ToObject<LovePlusPhysicsOverrides>(LovePlusCatalogJson.CreateSerializer()).Apply(actual[0]);
            if (!JToken.DeepEquals(JToken.FromObject(expected[0]), JToken.FromObject(actual[0])))
                throw new InvalidOperationException("Missing physics fields were confused with explicit zero/false");
            var copy = actual[0].Copy();
            if (ReferenceEquals(copy.bones[0], actual[0].bones[0]) ||
                ReferenceEquals(copy.springs[0], actual[0].springs[0]) ||
                ReferenceEquals(copy.capsules[0], actual[0].capsules[0]))
                throw new InvalidOperationException("Physics template copy retained mutable rows");
            Debug.Log($"LOVEPLUS_PHYSICS_OVERRIDES_OK: {count} native descriptor updates + partial/zero fields");
        }

        private static void VerifyStaticFields(Type type, System.Collections.Generic.HashSet<Type> seen,
            LovePlusCatalogJson resolver)
        {
            if (type.IsArray) { VerifyStaticFields(type.GetElementType(), seen, resolver); return; }
            if (type.IsGenericType)
            {
                foreach (var argument in type.GetGenericArguments()) VerifyStaticFields(argument, seen, resolver);
                return;
            }
            if (type.Assembly != typeof(LovePlusPhysicsGroup).Assembly || !type.IsClass || !seen.Add(type)) return;
            var contract = (JsonObjectContract)resolver.ResolveContract(type);
            foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
            {
                var property = contract.Properties.Single(value => value.UnderlyingName == field.Name);
                if (property.ValueProvider.GetType().DeclaringType != typeof(LovePlusCatalogJson))
                    throw new InvalidOperationException("Physics field still uses reflection: " + type.Name + "." + field.Name);
                VerifyStaticFields(field.FieldType, seen, resolver);
            }
        }

        private static void ApplyJsonOverrides(LovePlusPhysicsGroup group, JToken update)
        {
            if (update["gravity"] != null) group.gravity = (float)update["gravity"];
            if (update["attenuation"] != null) group.attenuation = (float)update["attenuation"];
            Populate(group.bones, update["bone"]);
            Populate(group.springs, update["spring"]);
            if (group.part == 1) return;
            Populate(group.spheres, update["sphere"]);
            Populate(group.capsules, update["capsule"]);
        }

        private static void Populate<T>(T[] rows, JToken update)
        {
            if (!(update is JArray values)) return;
            for (var index = 0; index < Math.Min(rows.Length, values.Count); index++)
                JsonConvert.PopulateObject(values[index].ToString(), rows[index]);
        }

        private static void VerifySteadyStateAllocations(Fixture fixture)
        {
            var solver = new LovePlusNativePhysicsSolver(fixture.group, fixture.positions.Select(Vector).ToArray());
            var targets = fixture.targets.Select(Vector).ToArray();
            var spheres = fixture.spheres.Select(Vector).ToArray();
            var capsules = fixture.capsules.Select(pair => pair.Select(Vector).ToArray()).ToArray();
            for (var frame = 0; frame < 8; frame++)
                solver.Advance(fixture.seconds, targets, spheres, capsules, 5, new Vector3(25, -10, 5));
            var profiling = UnityEngine.Profiling.Profiler.enabled;
            UnityEngine.Profiling.Profiler.enabled = true;
            try
            {
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached))
                {
                    if (!recorder.Valid || !recorder.IsRunning)
                        throw new InvalidOperationException("GC allocation recorder is unavailable");
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0)
                        throw new InvalidOperationException("GC allocation recorder did not detect its control allocation");
                    recorder.Reset();
                    recorder.Start();
                    for (var frame = 0; frame < 120; frame++)
                        solver.Advance(fixture.seconds, targets, spheres, capsules, 5, new Vector3(25, -10, 5));
                    var samples = recorder.Count;
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0)
                        throw new InvalidOperationException("GC allocation recorder stopped collecting after reset");
                    if (samples != 0)
                        throw new InvalidOperationException("Steady-state native cloth solver allocated in 120 frames");
                }
            }
            finally { UnityEngine.Profiling.Profiler.enabled = profiling; }
        }

        public static void RunResumeStabilizationFromCommandLine()
        {
            const System.Reflection.BindingFlags privateInstance =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            const System.Reflection.BindingFlags privateStatic =
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;

            var jsonPath = File.Exists("unity-assets/bootstrap/LovePlusDemo/NativePhysics.json")
                ? "unity-assets/bootstrap/LovePlusDemo/NativePhysics.json"
                : "Assets/LovePlusContent/LovePlusDemo/NativePhysics.json";
            var parse = typeof(LovePlusNativePhysicsController).GetMethod("ParseDatabase", privateStatic);
            var doc = (LovePlusNativePhysicsDocument)parse.Invoke(null, new object[] { File.ReadAllText(jsonPath) });
            var dbField = typeof(LovePlusNativePhysicsController).GetField("database", privateStatic);
            var prevDb = dbField.GetValue(null);
            var host = new GameObject("iOS Resume Hair Stabilization Smoke");
            try
            {
                dbField.SetValue(null, doc);
                const string hairModelKey = "Package_00240/m_00_001";
                var part0 = doc.defaults[0].Copy();
                doc.models[hairModelKey].groups.First(g => g.part == 0).overrides.Apply(part0);

                var allGroups = doc.defaults.Concat(doc.character_groups).ToArray();
                var requiredIds = allGroups.SelectMany(g => g.bones.Select(b => b.id)
                        .Concat(g.spheres.Select(s => s.a))
                        .Concat(g.capsules.SelectMany(c => new[] { c.a, c.b })))
                    .Concat(doc.controller_references[hairModelKey].Select(r => r.parent))
                    .Distinct().ToArray();

                var boneTransforms = requiredIds.ToDictionary(id => id, id =>
                {
                    var t = new GameObject("bone_" + id).transform;
                    t.SetParent(host.transform, false);
                    return t;
                });
                // Parent each free hair bone to its preceding bone in the chain, sticking horizontally in bind pose
                // so gravity settles it visibly downward without colliding with unrelated chains.
                for (var i = 0; i < part0.bones.Length; i++)
                {
                    var b = boneTransforms[part0.bones[i].id];
                    if (part0.bones[i].@lock)
                    {
                        b.SetParent(host.transform, false);
                        b.localPosition = new Vector3(i * 0.05f, 1.50f, 0f);
                    }
                    else
                    {
                        b.SetParent(boneTransforms[part0.bones[i - 1].id], false);
                        b.localPosition = new Vector3(0f, 0f, 0.04f);
                    }
                }
                foreach (var c in part0.capsules)
                {
                    boneTransforms[c.a].localPosition = new Vector3(0f, -2.0f, -2.0f);
                    boneTransforms[c.b].localPosition = new Vector3(0f, -2.5f, -2.0f);
                }

                var identity = host.AddComponent<LovePlusModelIdentity>();
                identity.InitializeDocument(new JObject
                {
                    ["nodes"] = new JArray(requiredIds.Select(id => new JObject
                    {
                        ["name"] = "bone_" + id,
                        ["extras"] = new JObject { ["globalBoneId"] = id }
                    })),
                    ["extras"] = new JObject { ["sourceBone"] = hairModelKey + ".bone" }
                });

                // Clear controller_references for synthetic bone layout so bind pose is horizontal localPositions.
                var savedRefs = doc.controller_references;
                doc.controller_references = null;
                LovePlusNativePhysicsController controller;
                try
                {
                    controller = LovePlusNativePhysicsController.Configure(host, new[] { identity }, 0);
                }
                finally
                {
                    doc.controller_references = savedRefs;
                }

                controller.Sample(0f);
                var groups = ((System.Collections.IEnumerable)typeof(LovePlusNativePhysicsController)
                    .GetField("groups", privateInstance).GetValue(controller)).Cast<object>().ToArray();
                var hairBound = groups.First(g =>
                    ((LovePlusPhysicsGroup)g.GetType().GetField("Definition").GetValue(g)).part == 0);
                var solver = (LovePlusNativePhysicsSolver)hairBound.GetType().GetField("Solver").GetValue(hairBound);
                var freeIdx = Array.FindIndex(part0.bones, b => !b.@lock);
                var bindPos = solver.Positions[freeIdx];

                for (var frame = 0; frame < 180; frame++)
                {
                    controller.RestoreAnimatedPose();
                    controller.Sample(1f / 60f);
                }
                var settledPos = solver.Positions[freeIdx];
                var sagDistance = Vector3.Distance(bindPos, settledPos);
                if (sagDistance < 0.5f)
                    throw new InvalidOperationException($"Hair fixture did not settle away from bind pose (sag={sagDistance:F4} cm)");

                // Simulate iOS background -> foreground (OnApplicationPause) followed later by OnApplicationFocus(true).
                var onPause = typeof(LovePlusNativePhysicsController).GetMethod("OnApplicationPause", privateInstance);
                var onFocus = typeof(LovePlusNativePhysicsController).GetMethod("OnApplicationFocus", privateInstance);
                onPause.Invoke(controller, new object[] { true });
                onPause.Invoke(controller, new object[] { false });
                var resetField = typeof(LovePlusNativePhysicsController).GetField("reset", privateInstance);
                if ((bool)resetField.GetValue(controller))
                    throw new InvalidOperationException("OnApplicationPause scheduled a destructive bind-pose reset");

                controller.RestoreAnimatedPose();
                controller.Sample(1f / 60f);
                var afterPauseResumeError = Vector3.Distance(settledPos, solver.Positions[freeIdx]);
                if (afterPauseResumeError > 0.05f)
                    throw new InvalidOperationException(
                        $"Hair snapped/bounced on pause resume: delta={afterPauseResumeError:F4} cm (bind sag={sagDistance:F4} cm)");

                // Simulate delayed iOS applicationDidBecomeActive -> OnApplicationFocus(true) with minor 0.2cm idle breathing.
                foreach (var b in part0.bones.Where(x => x.@lock))
                    boneTransforms[b.id].localPosition += new Vector3(0f, 0.002f, 0f);
                onFocus.Invoke(controller, new object[] { true });
                if ((bool)resetField.GetValue(controller))
                    throw new InvalidOperationException("OnApplicationFocus(true) scheduled a destructive bind-pose reset");

                controller.RestoreAnimatedPose();
                controller.Sample(1f / 60f);
                var expectedShifted = settledPos + new Vector3(0f, 0.2f, 0f);
                var afterFocusError = Vector3.Distance(expectedShifted, solver.Positions[freeIdx]);
                if (afterFocusError > 0.1f)
                    throw new InvalidOperationException(
                        $"Hair snapped/bounced on iOS focus gain: delta={afterFocusError:F4} cm");

                // Simulate large cross-scene teleport (>15cm) while disabled -> must fall back to full bind-pose reset.
                foreach (var b in part0.bones.Where(x => x.@lock))
                    boneTransforms[b.id].localPosition += new Vector3(0f, 0.30f, 0f);
                onFocus.Invoke(controller, new object[] { true });
                controller.RestoreAnimatedPose();
                controller.Sample(1f / 60f);
                var expectedTeleportedBind = bindPos + new Vector3(0f, 30.2f, 0f);
                var teleportResetError = Vector3.Distance(expectedTeleportedBind, solver.Positions[freeIdx]);
                if (teleportResetError > 0.01f)
                    throw new InvalidOperationException(
                        $"Large anchor teleport (>15cm) did not fall back to full reset: delta={teleportResetError:F4} cm");

                Debug.Log($"LOVEPLUS_PHYSICS_RESUME_STABILIZATION_OK: sag={sagDistance:F2}cm, pauseDelta={afterPauseResumeError:F4}cm, focusDelta={afterFocusError:F4}cm");
            }
            finally
            {
                dbField.SetValue(null, prevDb);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
