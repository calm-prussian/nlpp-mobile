using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativePhysicsResetSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

        private static Matrix4x4 Matrix(JToken values, bool columnMajor = false)
        {
            var result = Matrix4x4.identity;
            for (var row = 0; row < 3; row++)
                for (var column = 0; column < 4; column++)
                    result[row, column] = (float)values[columnMajor ? column * 4 + row : row * 4 + column];
            return result;
        }

        public static void RunFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("tools/data/physics_reset_native.json"));
            var count = 0;
            foreach (var fixture in fixtures["cases"])
            {
                var host = new GameObject("Original 70bdc8 ordered reset");
                try
                {
                    var owner = LovePlusNativeBoneMatrices.Bind(host);
                    var bones = BuildBones(host, fixture);
                    foreach (var row in fixture["bones"])
                        owner.SetWorld(bones[(int)row["id"]], Matrix(row["world"], true), false);
                    var references = fixture["reference"].ToDictionary(row => (int)row["id"]);
                    var ids = fixture["order"].Select(row => (int)row).ToArray();
                    var ordered = ids.Select(id => bones[id]).ToArray();
                    var initial = ordered.Select(bone => (Vector3)owner.World(bone).GetColumn(3)).ToArray();
                    var group = new LovePlusPhysicsGroup
                    {
                        bones = ids.Select(id => new LovePlusPhysicsBone { id = id }).ToArray(),
                        springs = new[] { new LovePlusPhysicsSpring { a = ids[0], b = ids[1] } }
                    };
                    var solver = new LovePlusNativePhysicsSolver(group, initial);
                    var lengths = (float[])typeof(LovePlusNativePhysicsSolver).GetField("lengths", Private).GetValue(solver);
                    var restLength = lengths[0];
                    LovePlusNativePhysicsController.RebuildResetPose(owner, ordered,
                        ids.Select(id => bones[(int)references[id]["parent"]]).ToArray(),
                        ids.Select(id => Matrix(references[id]["local"])).ToArray());
                    foreach (var row in fixture["expected"])
                    {
                        var actual = owner.World(bones[(int)row["id"]]);
                        var expected = Matrix(row["world"]);
                        for (var r = 0; r < 3; r++)
                            for (var c = 0; c < 4; c++)
                                Require(Mathf.Abs(actual[r, c] - expected[r, c]) < .00015f,
                                    $"{fixture["label"]}: bone {row["id"]}, matrix {r},{c}: {actual[r,c]} != {expected[r,c]}");
                    }
                    var reset = ordered.Select(bone => (Vector3)owner.World(bone).GetColumn(3)).ToArray();
                    foreach (var name in new[] { "previous", "velocity", "increment", "acceleration" })
                    {
                        var values = (Vector3[])typeof(LovePlusNativePhysicsSolver).GetField(name, Private).GetValue(solver);
                        for (var i = 0; i < values.Length; i++) values[i] = Vector3.one * 13;
                    }
                    var spheres = new[] { new Vector3(7, 8, 9) };
                    var capsules = new[] { new[] { Vector3.left, Vector3.up } };
                    solver.ResetPose(reset, spheres, capsules);
                    for (var i = 0; i < reset.Length; i++)
                    {
                        var p = fixture["positions"][i];
                        Require(Vector3.Distance(reset[i], new Vector3((float)p[0], (float)p[1], (float)p[2])) < .0002f,
                            "Particle reset differs from original 70bdc8.");
                        Require(solver.Positions[i] == reset[i] && solver.PreviousPosition(i) == reset[i], "Particle history was not reset.");
                    }
                    foreach (var name in new[] { "velocity", "increment", "acceleration" })
                        Require(((Vector3[])typeof(LovePlusNativePhysicsSolver).GetField(name, Private).GetValue(solver)).All(v => v == Vector3.zero),
                            "Reset retained particle motion history.");
                    Require(lengths[0] == restLength, "Reset changed binding spring length.");
                    spheres[0] = Vector3.zero;
                    Require(((Vector3[])typeof(LovePlusNativePhysicsSolver).GetField("spherePositions", Private).GetValue(solver))[0] == new Vector3(7, 8, 9),
                        "Collider reset aliased caller storage.");
                    count++;
                }
                finally { UnityEngine.Object.DestroyImmediate(host); }
            }
            VerifyContentCompatibility(fixtures["cases"][0]);
            VerifySkirtAnimationDrivenAndReversalRecovery();
            VerifyIssue47SoftSkirtInversionAndHitchRecovery();
            VerifyPortraitKissHoldCameraAndStationaryRay();
            Debug.Log("LOVEPLUS_NATIVE_PHYSICS_RESET_OK: " + count + " ARM cases; ordered matrices, untouched descendants, particle/collider history, spring lengths and legacy content.");
        }

        public static void RunSkirtAndKissHoldRegressionFromCommandLine()
        {
            VerifySkirtAnimationDrivenAndReversalRecovery();
            VerifyIssue47SoftSkirtInversionAndHitchRecovery();
            VerifyPortraitKissHoldCameraAndStationaryRay();
            VerifyPost2189RetrospectPersonEyesAndCalendar();
            Debug.Log("LOVEPLUS_SKIRT_AND_KISS_HOLD_REGRESSION_OK");
        }

        private static Dictionary<int, Transform> BuildBones(GameObject host, JToken fixture)
        {
            var bones = fixture["bones"].ToDictionary(row => (int)row["id"], row => new GameObject("bone_" + row["id"]).transform);
            foreach (var row in fixture["bones"])
            {
                var parent = (int)row["parent"];
                bones[(int)row["id"]].SetParent(parent < 0 ? host.transform : bones[parent], false);
            }
            return bones;
        }

        private static void VerifyContentCompatibility(JToken fixture)
        {
            var databaseField = typeof(LovePlusNativePhysicsController).GetField("database", BindingFlags.Static | BindingFlags.NonPublic);
            var previous = databaseField.GetValue(null);
            try
            {
                foreach (var legacy in new[] { false, true })
                {
                    var host = new GameObject("Physics resource compatibility");
                    try
                    {
                        BuildBones(host, fixture);
                        var identity = host.AddComponent<LovePlusModelIdentity>();
                        identity.InitializeDocument(new JObject
                        {
                            ["nodes"] = new JArray(fixture["bones"].Select(row => new JObject
                            {
                                ["name"] = "bone_" + row["id"], ["extras"] = new JObject { ["globalBoneId"] = (int)row["id"] }
                            })),
                            ["extras"] = new JObject { ["sourceBone"] = "Package_00239/m_00_000.bone" }
                        });
                        var data = JsonConvert.DeserializeObject<LovePlusNativePhysicsDocument>(File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativePhysics.json"));
                        if (legacy) data.controller_references = null;
                        databaseField.SetValue(null, data);
                        var controller = LovePlusNativePhysicsController.Configure(host, new[] { identity }, 0);
                        Require((controller.ControllerReferenceSource == null) == legacy, "Reference selection did not respect legacy content.");
                        controller.Sample(0);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(host); }
                }
            }
            finally { databaseField.SetValue(null, previous); }
        }

        private static void VerifySkirtAnimationDrivenAndReversalRecovery()
        {
            var databaseField = typeof(LovePlusNativePhysicsController).GetField("database", BindingFlags.Static | BindingFlags.NonPublic);
            var previous = databaseField.GetValue(null);
            var host = new GameObject("Nene Skirt Physics Regression");
            try
            {
                var data = JsonConvert.DeserializeObject<LovePlusNativePhysicsDocument>(
                    File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativePhysics.json"));
                databaseField.SetValue(null, data);
                var reference = data.controller_references["Package_00899/n_00_000"];
                var refById = reference.ToDictionary(row => row.id);
                var charGroup = data.character_groups[2];
                var allGroups = data.defaults.Select(d => d.Copy()).ToList();
                allGroups.Add(charGroup);
                foreach (var key in new[] { "Package_00899/n_00_000", "Package_01335/n_03_001" })
                    if (data.models.TryGetValue(key, out var cfg))
                        foreach (var src in cfg.groups)
                            src.overrides.Apply(allGroups[src.part]);
                var allBoneIds = new HashSet<int>(refById.Keys);
                foreach (var row in reference)
                    if (row.parent >= 0) allBoneIds.Add(row.parent);
                foreach (var grp in allGroups)
                {
                    foreach (var b in grp.bones) allBoneIds.Add(b.id);
                    foreach (var s in grp.spheres) allBoneIds.Add(s.a);
                    foreach (var c in grp.capsules) { allBoneIds.Add(c.a); allBoneIds.Add(c.b); }
                }
                var bones = allBoneIds.ToDictionary(id => id, id => new GameObject("bone_" + id).transform);
                foreach (var id in allBoneIds)
                {
                    var parentId = refById.TryGetValue(id, out var row) ? row.parent : -1;
                    bones[id].SetParent(parentId >= 0 && bones.ContainsKey(parentId) ? bones[parentId] : host.transform, false);
                }
                // Position bones at their reference bind locals in Unity space (reflect X, 0.01m/cm).
                foreach (var row in reference)
                {
                    if (!bones.TryGetValue(row.id, out var bone)) continue;
                    bone.localPosition = new Vector3(-row.local[3], row.local[7], row.local[11]) * 0.01f;
                }
                var identity = host.AddComponent<LovePlusModelIdentity>();
                identity.InitializeDocument(new JObject
                {
                    ["nodes"] = new JArray(allBoneIds.Select(id => new JObject
                    {
                        ["name"] = "bone_" + id,
                        ["extras"] = new JObject { ["globalBoneId"] = id }
                    })),
                    ["extras"] = new JObject
                    {
                        ["sourceBone"] = "Package_00899/n_00_000.bone",
                        ["components"] = new JArray(new JObject
                        {
                            ["role"] = "skirt",
                            ["sourceBone"] = "Package_01335/n_03_001.bone"
                        })
                    }
                });

                var controller = LovePlusNativePhysicsController.Configure(host, new[] { identity }, 2);
                Require(controller.HasPart(2) && controller.Sources.Contains("Package_01335/n_03_001_skirt.yaml"),
                    "Nene pleated skirt n_03_001_skirt.yaml was not bound on part 2.");
                var groups = (System.Collections.IEnumerable)typeof(LovePlusNativePhysicsController)
                    .GetField("groups", Private).GetValue(controller);
                object skirtGroup = null;
                foreach (var item in groups)
                {
                    var def = (LovePlusPhysicsGroup)item.GetType().GetField("Definition").GetValue(item);
                    if (def.part == 2) { skirtGroup = item; break; }
                }
                Require(skirtGroup != null, "Bound skirt group not found.");
                var solverField = skirtGroup.GetType().GetField("Solver");
                var initialSolver = (LovePlusNativePhysicsSolver)solverField.GetValue(skirtGroup);
                Require(initialSolver != null, "Configure must bind Solver before animations overwrite bind-pose transforms.");
                var lengthsField = typeof(LovePlusNativePhysicsSolver).GetField("lengths", Private);
                var bindLengths = ((float[])lengthsField.GetValue(initialSolver)).ToArray();
                Require(bindLengths.Length > 0 && bindLengths.Any(l => l > 0.1f),
                    "Bind-pose skirt spring rest lengths were degenerate.");

                // 1. Simulate seated L+ Mode 0 (AnimationDriven = true), deform skirt bones,
                //    and run Sample so controller-wide reset is consumed while part 2 is skipped.
                controller.SetPartAnimationDriven(2, true);
                var skirtBones = (Transform[])skirtGroup.GetType().GetField("Bones").GetValue(skirtGroup);
                var skirtDef = (LovePlusPhysicsGroup)skirtGroup.GetType().GetField("Definition").GetValue(skirtGroup);
                var matrices = host.GetComponent<LovePlusNativeBoneMatrices>();
                for (var i = 0; i < skirtBones.Length; i++)
                    if (!skirtDef.bones[i].@lock)
                        skirtBones[i].localPosition *= 3.5f;
                matrices.ResetPose();
                controller.Sample(1f / 60f);

                // 2. Transition back to physics (SetPartAnimationDriven(2, false), e.g. standing Mode 2):
                //    Solver instance and bind-pose spring rest lengths must remain intact while PendingReset resets pose.
                controller.SetPartAnimationDriven(2, false);
                matrices.ResetPose();
                controller.Sample(1f / 60f);
                var afterSolver = (LovePlusNativePhysicsSolver)solverField.GetValue(skirtGroup);
                Require(ReferenceEquals(initialSolver, afterSolver),
                    "SetPartAnimationDriven(2, false) must preserve the bound Solver rather than recreating from animated pose.");
                var afterLengths = (float[])lengthsField.GetValue(afterSolver);
                Require(bindLengths.SequenceEqual(afterLengths),
                    "Transitioning out of AnimationDriven corrupted bind-pose spring rest lengths.");

                // 3. Re-running Configure while bones are animated/stretched must still
                //    establish bind-pose spring rest lengths from ReferenceLocals.
                for (var i = 0; i < skirtBones.Length; i++)
                    if (!skirtDef.bones[i].@lock)
                        skirtBones[i].localPosition *= 2.5f;
                matrices.ResetPose();
                var reconfigured = LovePlusNativePhysicsController.Configure(host, new[] { identity }, 2);
                var reconfiguredGroups = (System.Collections.IEnumerable)typeof(LovePlusNativePhysicsController)
                    .GetField("groups", Private).GetValue(reconfigured);
                object reconfiguredSkirt = null;
                foreach (var item in reconfiguredGroups)
                {
                    var def = (LovePlusPhysicsGroup)item.GetType().GetField("Definition").GetValue(item);
                    if (def.part == 2) { reconfiguredSkirt = item; break; }
                }
                var reconfiguredSolver = (LovePlusNativePhysicsSolver)reconfiguredSkirt.GetType().GetField("Solver").GetValue(reconfiguredSkirt);
                var reconfiguredLengths = (float[])lengthsField.GetValue(reconfiguredSolver);
                for (var i = 0; i < bindLengths.Length; i++)
                    Require(Mathf.Abs(bindLengths[i] - reconfiguredLengths[i]) < 0.001f,
                        $"Configure while animated corrupted bind-pose rest length [{i}]: {reconfiguredLengths[i]} != {bindLengths[i]}");

                // 4. High-FPS (105/114 FPS) controller stepping must match the original
                //    3DS 30 Hz x 50 ms physics contract (0x5bd9b8 -> 0x16a268) on both
                //    soft-bind winter coats under wind and bind=0 Santa skirts walking fast.
                LovePlusNativePhysicsController BuildPart2Host(string hostName, string clothKey, out GameObject outHost,
                    out Dictionary<int, Transform> outBones, out LovePlusNativePhysicsSolver outSolver)
                {
                    outHost = new GameObject(hostName);
                    var grp = data.defaults[2].Copy();
                    data.models[clothKey].groups[0].overrides.Apply(grp);
                    var ids = new HashSet<int>(refById.Keys);
                    foreach (var row in reference) if (row.parent >= 0) ids.Add(row.parent);
                    foreach (var g in data.defaults.Concat(new[] { charGroup }))
                    {
                        foreach (var b in g.bones) ids.Add(b.id);
                        foreach (var s in g.spheres) ids.Add(s.a);
                        foreach (var c in g.capsules) { ids.Add(c.a); ids.Add(c.b); }
                    }
                    outBones = ids.ToDictionary(id => id, id => new GameObject("b_" + id).transform);
                    foreach (var id in ids)
                    {
                        var pid = refById.TryGetValue(id, out var r) ? r.parent : -1;
                        outBones[id].SetParent(pid >= 0 && outBones.ContainsKey(pid) ? outBones[pid] : outHost.transform, false);
                    }
                    foreach (var row in reference)
                        if (outBones.TryGetValue(row.id, out var tr))
                            tr.localPosition = new Vector3(-row.local[3], row.local[7], row.local[11]) * 0.01f;
                    var idComp = outHost.AddComponent<LovePlusModelIdentity>();
                    idComp.InitializeDocument(new JObject
                    {
                        ["nodes"] = new JArray(ids.Select(id => new JObject
                        {
                            ["name"] = "b_" + id,
                            ["extras"] = new JObject { ["globalBoneId"] = id }
                        })),
                        ["extras"] = new JObject
                        {
                            ["sourceBone"] = "Package_00899/n_00_000.bone",
                            ["components"] = new JArray(new JObject
                            {
                                ["role"] = "skirt",
                                ["sourceBone"] = clothKey + ".bone"
                            })
                        }
                    });
                    var ctrl = LovePlusNativePhysicsController.Configure(outHost, new[] { idComp }, 2);
                    var boundGroups = (System.Collections.IEnumerable)typeof(LovePlusNativePhysicsController)
                        .GetField("groups", Private).GetValue(ctrl);
                    object p2 = null;
                    foreach (var item in boundGroups)
                        if (((LovePlusPhysicsGroup)item.GetType().GetField("Definition").GetValue(item)).part == 2) { p2 = item; break; }
                    Require(p2 != null, $"Bound part 2 group missing for {clothKey}");
                    outSolver = (LovePlusNativePhysicsSolver)p2.GetType().GetField("Solver").GetValue(p2);
                    return ctrl;
                }

                // 4a. Winter coat (n_01_300) under Christmas Eve wind (-150 cm/s^2) at 30 FPS vs 105 FPS.
                GameObject coatHost30 = null, coatHost105 = null, santaHost30 = null, santaHost114 = null;
                try
                {
                    var ctrl30 = BuildPart2Host("Coat30", "Package_01122/n_01_300", out coatHost30, out _, out var solver30);
                    var ctrl105 = BuildPart2Host("Coat105", "Package_01122/n_01_300", out coatHost105, out _, out var solver105);
                    var wind = new Vector3(-150f, 0f, 0f);
                    ctrl30.SetExternalAcceleration(wind);
                    ctrl105.SetExternalAcceleration(wind);
                    ctrl30.Sample(0f);
                    ctrl105.Sample(0f);
                    for (var f = 0; f < 30; f++) { ctrl30.RestoreAnimatedPose(); ctrl30.Sample(1f / 30f); }
                    for (var f = 0; f < 105; f++) { ctrl105.RestoreAnimatedPose(); ctrl105.Sample(1f / 105f); }
                    for (var i = 0; i < solver30.Positions.Length; i++)
                    {
                        var delta = Vector3.Distance(solver30.Positions[i], solver105.Positions[i]);
                        Require(delta < 0.05f,
                            $"105 FPS coat physics drifted from 30 FPS at bone index {i}: delta={delta:F3} cm");
                    }

                    // 4b. Manaka Santa skirt (m_01_203, bind=0.0) rapid lateral walk (90 cm/s) at 30 FPS vs 114 FPS.
                    var sCtrl30 = BuildPart2Host("Santa30", "Package_00441/m_01_203", out santaHost30, out var sBones30, out var sSolver30);
                    var sCtrl114 = BuildPart2Host("Santa114", "Package_00441/m_01_203", out santaHost114, out var sBones114, out var sSolver114);
                    var roots30 = sBones30.Values.Where(b => b.parent == santaHost30.transform).ToArray();
                    var roots114 = sBones114.Values.Where(b => b.parent == santaHost114.transform).ToArray();
                    var initRoots30 = roots30.Select(b => b.localPosition).ToArray();
                    var initRoots114 = roots114.Select(b => b.localPosition).ToArray();
                    sCtrl30.Sample(0f);
                    sCtrl114.Sample(0f);
                    for (var f = 1; f <= 30; f++)
                    {
                        var dx = f * (0.90f / 30f);
                        for (var r = 0; r < roots30.Length; r++) roots30[r].localPosition = initRoots30[r] + new Vector3(dx, 0f, 0f);
                        sCtrl30.RestoreAnimatedPose();
                        sCtrl30.Sample(1f / 30f);
                    }
                    for (var f = 1; f <= 114; f++)
                    {
                        var dx = f * (0.90f / 114f);
                        for (var r = 0; r < roots114.Length; r++) roots114[r].localPosition = initRoots114[r] + new Vector3(dx, 0f, 0f);
                        sCtrl114.RestoreAnimatedPose();
                        sCtrl114.Sample(1f / 114f);
                    }
                    for (var i = 0; i < sSolver30.Positions.Length; i++)
                    {
                        var delta = Vector3.Distance(sSolver30.Positions[i], sSolver114.Positions[i]);
                        Require(delta < 2.0f,
                            $"114 FPS Santa skirt physics drifted from 30 FPS at bone index {i}: delta={delta:F2} cm");
                    }
                }
                finally
                {
                    if (coatHost30 != null) UnityEngine.Object.DestroyImmediate(coatHost30);
                    if (coatHost105 != null) UnityEngine.Object.DestroyImmediate(coatHost105);
                    if (santaHost30 != null) UnityEngine.Object.DestroyImmediate(santaHost30);
                    if (santaHost114 != null) UnityEngine.Object.DestroyImmediate(santaHost114);
                }
            }
            finally
            {
                databaseField.SetValue(null, previous);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyIssue47SoftSkirtInversionAndHitchRecovery()
        {
            var databaseField = typeof(LovePlusNativePhysicsController).GetField("database", BindingFlags.Static | BindingFlags.NonPublic);
            var previous = databaseField.GetValue(null);
            var host = new GameObject("Nene n_01_026 Issue47 Regression");
            try
            {
                var data = JsonConvert.DeserializeObject<LovePlusNativePhysicsDocument>(
                    File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/NativePhysics.json"));
                databaseField.SetValue(null, data);
                var reference = data.controller_references["Package_00899/n_00_000"];
                var refById = reference.ToDictionary(row => row.id);
                var charGroup = data.character_groups[2];
                var ids = new HashSet<int>(refById.Keys);
                foreach (var row in reference) if (row.parent >= 0) ids.Add(row.parent);
                foreach (var g in data.defaults.Concat(new[] { charGroup }))
                {
                    foreach (var b in g.bones) ids.Add(b.id);
                    foreach (var s in g.spheres) ids.Add(s.a);
                    foreach (var c in g.capsules) { ids.Add(c.a); ids.Add(c.b); }
                }
                var bones = ids.ToDictionary(id => id, id => new GameObject("b_" + id).transform);
                foreach (var id in ids)
                {
                    var pid = refById.TryGetValue(id, out var r) ? r.parent : -1;
                    bones[id].SetParent(pid >= 0 && bones.ContainsKey(pid) ? bones[pid] : host.transform, false);
                }
                foreach (var row in reference)
                    if (bones.TryGetValue(row.id, out var tr))
                        tr.localPosition = new Vector3(-row.local[3], row.local[7], row.local[11]) * 0.01f;
                var identity = host.AddComponent<LovePlusModelIdentity>();
                identity.InitializeDocument(new JObject
                {
                    ["nodes"] = new JArray(ids.Select(id => new JObject
                    {
                        ["name"] = "b_" + id,
                        ["extras"] = new JObject { ["globalBoneId"] = id }
                    })),
                    ["extras"] = new JObject
                    {
                        ["sourceBone"] = "Package_00899/n_00_000.bone",
                        ["components"] = new JArray(new JObject
                        {
                            ["role"] = "clothing_body",
                            ["sourceBone"] = "Package_01019/n_01_026.bone"
                        })
                    }
                });

                var controller = LovePlusNativePhysicsController.Configure(host, new[] { identity }, 2);
                Require(controller.HasPart(2) && controller.Sources.Contains("Package_01019/n_01_026_skirt.yaml"),
                    "Nene n_01_026_skirt.yaml was not bound on part 2.");
                var groups = (System.Collections.IEnumerable)typeof(LovePlusNativePhysicsController)
                    .GetField("groups", Private).GetValue(controller);
                object skirtGroup = null;
                foreach (var item in groups)
                    if (((LovePlusPhysicsGroup)item.GetType().GetField("Definition").GetValue(item)).part == 2)
                    { skirtGroup = item; break; }
                Require(skirtGroup != null, "Bound part 2 group missing for n_01_026.");
                var solver = (LovePlusNativePhysicsSolver)skirtGroup.GetType().GetField("Solver").GetValue(skirtGroup);
                var lengthsField = typeof(LovePlusNativePhysicsSolver).GetField("lengths", Private);
                var bindLengths = ((float[])lengthsField.GetValue(solver)).ToArray();

                // 1. Steady-state stepping must never falsely trigger reversal recovery.
                var recoveries = 0;
                void ObserveStep(LovePlusNativePhysicsController c, int part, float dt, bool resetOrRecovered, bool post)
                {
                    if (ReferenceEquals(c, controller) && part == 2 && post && resetOrRecovered)
                        recoveries++;
                }
                LovePlusNativePhysicsController.EditorSolverStep += ObserveStep;
                try
                {
                    controller.Sample(0f); // initial reset
                    recoveries = 0;
                    for (var f = 0; f < 30; f++)
                    {
                        controller.RestoreAnimatedPose();
                        controller.Sample(1f / 30f);
                    }
                    Require(recoveries == 0, $"Steady-state n_01_026 triggered unexpected skirt resets: {recoveries}");

                    // 2. Simulate an upward-flipped FR skirt chain (bones 87/321/322 hiked above 320):
                    //    generalized Part 2 HasReversedClothSegment must recover before rendering
                    //    while keeping bind-pose spring rest lengths intact.
                    var prevField = typeof(LovePlusNativePhysicsSolver).GetField("previous", Private);
                    var prevPos = (Vector3[])prevField.GetValue(solver);
                    // Index 20 is locked FR anchor (id=320); 21..23 are unlocked FR chain (87, 321, 322).
                    var anchorFr = solver.Positions[20];
                    solver.Positions[21] = anchorFr + new Vector3(0f, 10f, 4f);
                    solver.Positions[22] = anchorFr + new Vector3(0f, 20f, 6f);
                    solver.Positions[23] = anchorFr + new Vector3(0f, 30f, 8f);
                    Array.Copy(solver.Positions, prevPos, prevPos.Length);

                    controller.RestoreAnimatedPose();
                    controller.Sample(1f / 30f);
                    Require(recoveries == 1, $"Inverted n_01_026 FR skirt chain did not recover: recoveries={recoveries}");
                    Require(solver.Positions[23].y < anchorFr.y - 10f,
                        $"Recovered n_01_026 FR hem remained elevated: hem.y={solver.Positions[23].y:F2}, anchor.y={anchorFr.y:F2}");
                    var afterLengths = (float[])lengthsField.GetValue(solver);
                    for (var i = 0; i < bindLengths.Length; i++)
                        Require(Mathf.Abs(bindLengths[i] - afterLengths[i]) < 0.001f,
                            $"Skirt reversal recovery corrupted spring rest length [{i}].");
                }
                finally
                {
                    LovePlusNativePhysicsController.EditorSolverStep -= ObserveStep;
                }

                // 3. TryFreezeMotion must reject hitches that leave a skirt chain inverted or
                //    inside a swept thigh capsule, while accepting a genuinely stationary hitch.
                var targets = (Vector3[])skirtGroup.GetType().GetField("Targets").GetValue(skirtGroup);
                var spheres = (Vector3[])skirtGroup.GetType().GetField("SphereTargets").GetValue(skirtGroup);
                var capsules = (Vector3[][])skirtGroup.GetType().GetField("CapsuleTargets").GetValue(skirtGroup);
                // Stationary hitch: all particles settled outside colliders and non-inverted.
                var settledCapsules = capsules.Select(pair => new[] { pair[0], pair[1] }).ToArray();
                solver.ResetPose(targets, spheres, settledCapsules);
                for (var step = 0; step < 6; step++)
                    solver.Advance(0.05f, targets, spheres, settledCapsules, 5, default, enforcePostSpringCollision: false);
                Require(solver.TryFreezeMotion(targets, spheres, settledCapsules),
                    "TryFreezeMotion unexpectedly rejected a settled stationary pause/resume hitch.");

                // Swept thigh capsule penetrating FR hem particle during a hitch must be rejected!
                var sweptCapsules = settledCapsules.Select(pair => new[] { pair[0], pair[1] }).ToArray();
                sweptCapsules[0][0] = solver.Positions[22];
                sweptCapsules[0][1] = solver.Positions[23];
                Require(!solver.TryFreezeMotion(targets, spheres, sweptCapsules),
                    "TryFreezeMotion accepted a hitch where a swept thigh capsule penetrated skirt particles.");
            }
            finally
            {
                databaseField.SetValue(null, previous);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        private static void VerifyPortraitKissHoldCameraAndStationaryRay()
        {
            var presets = JsonConvert.DeserializeObject<LovePlusCameraPresetDocument>(
                File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/Runtime/unity_camera_presets_v1.json"));
            uint[] renewalKissCameras = { 17, 102, 184, 18, 103, 185, 63, 146, 230 };
            foreach (var selector in renewalKissCameras.Concat(new uint[] { 15, 16, 100, 101, 182, 183 }))
                for (var axis = 0; axis < 3; axis++)
                    Require(LovePlusCameraPresentationController.ResolveNativeCameraOrientationRow(selector, axis) == 0,
                        $"Kiss camera selector {selector} with axis {axis} did not resolve portrait row 0.");

            float[] nativeLipHeightsCm = { 139.5f, 133.5f, 143.0f };
            var screenSizes = new[] { new Vector2Int(1536, 2048), new Vector2Int(1170, 2532) };
            foreach (var screen in screenSizes)
            {
                var rt = new RenderTexture(screen.x, screen.y, 16);
                for (var girl = 0; girl < 3; girl++)
                {
                    var root = new GameObject("KissHoldRegressionRoot_" + girl);
                    var cameraGo = new GameObject("KissHoldRegressionCamera_" + girl);
                    var modelGo = new GameObject("KissHoldRegressionModel_" + girl);
                    try
                    {
                        modelGo.transform.SetParent(root.transform, false);
                        var shapes = LovePlusRenewalCollisionCatalog.ForGirl(girl);
                        var bonesById = new Dictionary<int, Transform>();
                        foreach (var id in shapes.Select(s => s.OriginalBoneId).Distinct())
                        {
                            var bone = new GameObject("bone_" + id).transform;
                            bone.SetParent(modelGo.transform, false);
                            bonesById[id] = bone;
                        }
                        var lipShape = shapes.First(s => s.Region == 3);
                        var lipCenterMeters = new Vector3(0f, nativeLipHeightsCm[girl] * 0.01f, 0.0633f);
                        bonesById[33].localPosition = lipCenterMeters - (lipShape.A + lipShape.B) * 0.5f;

                        modelGo.AddComponent<LovePlusModelIdentity>().InitializeDocument(new JObject
                        {
                            ["nodes"] = new JArray(bonesById.Keys.Select(id => new JObject
                            {
                                ["name"] = "bone_" + id,
                                ["extras"] = new JObject { ["globalBoneId"] = id }
                            }))
                        });
                        var resolver = new LovePlusRenewalCollisionResolver(modelGo.transform, root.transform, girl);
                        var cam = cameraGo.AddComponent<Camera>();
                        cam.targetTexture = rt;
                        cam.aspect = (float)screen.x / screen.y;
                        var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl);
                        var controller = cameraGo.AddComponent<LovePlusCameraPresentationController>();
                        controller.Initialize(cam, root.transform, presets, axis);
                        controller.ConfigureStoryFraming(() => true);
                        controller.ConfigureNativeXReflection(() => false);

                        // Apply mode 0 idle kiss camera (17 / 102 / 184) and acquire stationary mouth touch point.
                        var mode0 = renewalKissCameras[0 * 3 + girl];
                        var mode2 = renewalKissCameras[2 * 3 + girl];
                        controller.MoveInteractionCamera(mode0, 0);
                        var lipScreenPoint = cam.WorldToScreenPoint(root.transform.TransformPoint(lipCenterMeters));
                        var stationaryFinger = new Vector2(lipScreenPoint.x, lipScreenPoint.y);
                        var initialHit = resolver.Resolve(cam.ScreenPointToRay(stationaryFinger), LovePlusRenewalSkinshipStage.Kiss);
                        Require(initialHit == 3 || initialHit == 4,
                            $"Girl {girl} ({screen.x}x{screen.y}) initial mouth ray missed lips: region={initialHit}");

                        // Capture exact mode 0 (17/102/184) and mode 2 (63/146/230) poses from the real controller.
                        var currentPoseField = typeof(LovePlusCameraPresentationController).GetField("currentPose", Private);
                        var renderPoseMethod = typeof(LovePlusCameraPresentationController).GetMethod("RenderPose", Private);
                        var poseType = currentPoseField.FieldType;
                        var posField = poseType.GetField("PositionCentimeters");
                        var lookField = poseType.GetField("LookAtCentimeters");
                        var fovField = poseType.GetField("FieldOfViewDegrees");

                        controller.MoveInteractionCamera(mode2, 0);
                        var targetPose = currentPoseField.GetValue(controller);
                        var pos2 = (Vector3)posField.GetValue(targetPose);
                        var look2 = (Vector3)lookField.GetValue(targetPose);
                        var fov2 = (float)fovField.GetValue(targetPose);
                        // Verify mode 2 did NOT resolve to an unauthored Z=150cm waist-up stub!
                        Require(pos2.z < 100f, $"Girl {girl} mode 2 camera {mode2} resolved to Z={pos2.z}cm stub instead of Z=83cm close-up.");

                        controller.MoveInteractionCamera(mode0, 0);
                        var startPose = currentPoseField.GetValue(controller);
                        var pos0 = (Vector3)posField.GetValue(startPose);
                        var look0 = (Vector3)lookField.GetValue(startPose);
                        var fov0 = (float)fovField.GetValue(startPose);

                        // Simulate a 2.1s stationary finger hold across the mode 0 -> mode 2 (63/146/230) zoom.
                        var kissInput = new LovePlusRenewalKissInput();
                        var sawCharge = false;
                        var sawLongKiss = false;
                        const double dt = 1.0 / 60.0;
                        for (var frame = 0; frame < 126; frame++)
                        {
                            var t = Mathf.Clamp01((float)((frame * dt) / 1.5));
                            var amount = LovePlusCameraPresentationController.OriginalMoveEnvelope(t);
                            var blendedPose = Activator.CreateInstance(poseType);
                            posField.SetValue(blendedPose, Vector3.LerpUnclamped(pos0, pos2, amount));
                            lookField.SetValue(blendedPose, Vector3.LerpUnclamped(look0, look2, amount));
                            fovField.SetValue(blendedPose, Mathf.LerpUnclamped(fov0, fov2, amount));
                            currentPoseField.SetValue(controller, blendedPose);
                            renderPoseMethod.Invoke(controller, new[] { blendedPose });

                            var hit = resolver.Resolve(cam.ScreenPointToRay(stationaryFinger), LovePlusRenewalSkinshipStage.Kiss);
                            Require(hit == 3 || hit == 4,
                                $"Girl {girl} ({screen.x}x{screen.y}) stationary finger lost lip contact at frame {frame}: region={hit}");
                            kissInput.Step(true, false, hit, dt);
                            if (kissInput.Gesture == 2) sawCharge = true;
                            if (kissInput.Gesture == 4 && kissInput.ClassifyAttempt(4) == 4) sawLongKiss = true;
                        }
                        Require(sawCharge && sawLongKiss,
                            $"Girl {girl} ({screen.x}x{screen.y}) stationary 2.1s hold failed: charge={sawCharge}, longKiss={sawLongKiss}");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(cameraGo);
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                }
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void VerifyPost2189RetrospectPersonEyesAndCalendar()
        {
            LovePlusTitleNativeDocument.PrepareResourceData(
                File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/TitleNative.json"));
            var supplementField = typeof(LovePlusLoverCalendar).GetField("supplement", BindingFlags.Static | BindingFlags.NonPublic);
            var supplementRowMapField = typeof(LovePlusLoverCalendar).GetField("supplementRowMap", BindingFlags.Static | BindingFlags.NonPublic);
            var supplementDescMapField = typeof(LovePlusLoverCalendar).GetField("supplementDescriptorMap", BindingFlags.Static | BindingFlags.NonPublic);
            var previousSupplement = supplementField.GetValue(null);
            var previousRows = supplementRowMapField.GetValue(null);
            var previousDescs = supplementDescMapField.GetValue(null);
            try
            {
                // Ensure LoverCalendarNative.json is loaded even without mounted LovePlusResources.
                if (previousSupplement == null)
                {
                    var supplementType = typeof(LovePlusLoverCalendar).GetNestedType("Supplement", BindingFlags.NonPublic);
                    var loaded = JsonConvert.DeserializeObject(
                        File.ReadAllText("unity-assets/bootstrap/LovePlusDemo/LoverCalendarNative.json"), supplementType);
                    var rowsArray = (Array)supplementType.GetField("rows").GetValue(loaded);
                    var descsArray = (Array)supplementType.GetField("descriptors").GetValue(loaded);
                    var rowDict = new Dictionary<(int year, int query), LovePlusTitleNativeDocument.CalendarRow>();
                    foreach (LovePlusTitleNativeDocument.CalendarRow r in rowsArray) rowDict[(r.year, r.query)] = r;
                    var descDict = new Dictionary<uint, LovePlusTitleNativeDocument.DateDescriptor>();
                    foreach (LovePlusTitleNativeDocument.DateDescriptor d in descsArray) descDict[d.argument] = d;
                    supplementRowMapField.SetValue(null, rowDict);
                    supplementDescMapField.SetValue(null, descDict);
                    supplementField.SetValue(null, loaded);
                }

                var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
                var calendar = new LovePlusLoverCalendar(profile, new DateTime(2189, 12, 20), 2);
                var retrospectDay7 = new DateTime(2190, 1, 1, 9, 0, 0);

                // 1. Reproduce exact Android crash: t055/object4 background change on 2190-01-01
                //    querying SpotMoodCalendarQueries (115, 121, 127, 117, 112, 128, 3) and travel/school queries.
                foreach (var query in new[] { 115, 121, 127, 111, 117, 112, 128, 3, 74, 75, 129, 148, 150, 198 })
                {
                    Require(calendar.TryIsDay(retrospectDay7, query, out var match) && !match,
                        $"Post-2189 Today::Rtm::IsDay query {query} failed or returned true on 2190-01-01.");
                }
                var eyes = LovePlusRenewalEnvironment.ResolveProcessPersonEyes(52, retrospectDay7,
                    q => calendar.TryIsDay(retrospectDay7, q, out var res) ? res :
                        throw new NotSupportedException("App GlobalToday person-eye query is unavailable: " + q),
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(retrospectDay7),
                    _ => new LovePlusSpotScheduleContext(-1, 3));
                Require(eyes >= 0 && eyes <= 4, "ResolveProcessPersonEyes returned out-of-range value on 2190-01-01.");
                Require(!calendar.IsSchoolHoliday(retrospectDay7), "2190-01-01 IsSchoolHoliday must return false per 0x3ca8ec.");
                Require(calendar.ScheduleDayKind(retrospectDay7) == (int)retrospectDay7.DayOfWeek,
                    "2190-01-01 ScheduleDayKind must fall back to DayOfWeek.");
                for (uint sel = 1; sel <= 6; sel++)
                    Require(!calendar.IsTodaySpecial(retrospectDay7, sel), $"2190-01-01 IsTodaySpecial({sel}) must return false.");

                // 2. Native 1119 travel ticket writer leaves byte flags untouched outside 1900..2189.
                var state = new ScenarioGameState();
                state.WriteU8Flag(0x0400088a, 77);
                Require(!LovePlusTravelTicketValidity.Apply(state, retrospectDay7) && state.ReadU8Flag(0x0400088a) == 77,
                    "LovePlusTravelTicketValidity.Apply altered flags or threw on 2190-01-01.");

                // 3. Unknown profile/anniversary/query must still report unavailable (false).
                var unknown = new LovePlusLoverCalendar(null, null, -1);
                Require(!unknown.TryIsDay(retrospectDay7, 74, out _) &&
                        !unknown.TryIsDay(retrospectDay7, 75, out _) &&
                        !unknown.TryIsDay(retrospectDay7, -1, out _) &&
                        !unknown.TryIsDay(retrospectDay7, 9999, out _),
                    "Out-of-range year masked an unknown profile/anniversary/query.");
            }
            finally
            {
                if (previousSupplement == null)
                {
                    supplementField.SetValue(null, null);
                    supplementRowMapField.SetValue(null, previousRows);
                    supplementDescMapField.SetValue(null, previousDescs);
                }
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
