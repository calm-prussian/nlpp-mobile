using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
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
            Debug.Log("LOVEPLUS_NATIVE_PHYSICS_RESET_OK: " + count + " ARM cases; ordered matrices, untouched descendants, particle/collider history, spring lengths and legacy content.");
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

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
