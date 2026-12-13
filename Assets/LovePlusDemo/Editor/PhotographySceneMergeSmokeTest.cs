using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class PhotographySceneMergeSmokeTest
    {
        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_scene_merge_native.json")));
            foreach (var row in document["cases"])
            {
                var owners = row["owners"].Select(Owner).ToArray();
                var priorities = owners.Select(owner => owner.Priority).ToArray();
                var visits = new[] { new LovePlusNativeSceneQueue.Visit(0, 0) };
                var okay = LovePlusPhotographySceneMerge.TryResolve(owners, visits, Owner(row["auxiliary"]),
                    Vector(row["camera"]), out var order, out var candidates);
                Need(okay == (bool)row["unambiguous"], "Native scene9 root insertion ambiguity differs.");
                for (var index = 0; index < candidates.Length; index++)
                    Need(candidates[index].SequenceEqual(row["candidates"][index].Select(value => (int)value)),
                        "Actual ARM complete queue order differs.");
                Need(okay ? order.SequenceEqual(candidates[0]) : order.Length == 0,
                    "Unproven scene9 ordering was published.");
                Need(priorities.SequenceEqual(owners.Select(owner => owner.Priority)),
                    "Candidate enumeration mutated the published owner priorities.");
            }
            return document["cases"].Count();
        }
        public static void RunFromCommandLine()
        {
            var count = Verify(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_SCENE_MERGE_PASS: " + count + " controlled actual ARM queues; original root insertion history is required only when candidate draw orders differ.");
        }
        private static LovePlusNativeSceneQueue.Owner Owner(JToken row) => new LovePlusNativeSceneQueue.Owner
        {
            Parent = row["parent"].Type == JTokenType.Null ? -1 : (int)row["parent"],
            State = (uint)row["state"], Eligible = (bool)row["eligible"],
            CameraPriority = (bool)row["callback"], Priority = (float)row["priority"],
            WorldPosition = Vector(row["world_position"])
        };
        private static Vector3 Vector(JToken row) => new Vector3((float)row[0], (float)row[1], (float)row[2]);
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
