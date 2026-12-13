using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusHairParticleSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LPLUS_HAIR_PARTICLES_OK: " + Verify(Directory.GetCurrentDirectory()));

        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lplus_hair_particle_native.json")));
            var checks = 0;
            Vector3[] V(JToken value) => value.Select(row => new Vector3((float)row[0], (float)row[1], (float)row[2])).ToArray();
            foreach (var row in document["rows"])
            {
                var initial = row["initial"];
                var group = initial["definition"].ToObject<LovePlusPhysicsGroup>();
                var solver = new LovePlusNativePhysicsSolver(group, V(initial["positions"]));
                void Copy(string field, Array values)
                {
                    var target = (Array)typeof(LovePlusNativePhysicsSolver).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(solver);
                    Array.Copy(values, target, values.Length);
                }
                Copy("previous", V(initial["previous"]));
                Copy("velocity", V(initial["velocity"]));
                Copy("target", V(initial["targets"]));
                Copy("lengths", initial["springLengths"].ToObject<float[]>());
                var targets = V(initial["targets"]);
                var spheres = V(initial["spheres"]);
                var capsules = initial["capsules"].Select(V).ToArray();
                var frame = 0;
                foreach (var expectedRow in row["expected"])
                {
                    solver.Advance((float)row["seconds"], targets, spheres, capsules, 5);
                    var expected = V(expectedRow);
                    for (var i = 0; i < expected.Length; i++)
                    {
                        var error = (expected[i] - solver.Positions[i]).magnitude;
                        if (error > .003f)
                            throw new InvalidOperationException($"Original L+ hair particle mismatch: entry{row["entry"]} part{group.part} frame{frame} bone{group.bones[i].id} error{error}");
                        checks++;
                    }
                    frame++;
                }
            }
            return checks;
        }
    }
}
