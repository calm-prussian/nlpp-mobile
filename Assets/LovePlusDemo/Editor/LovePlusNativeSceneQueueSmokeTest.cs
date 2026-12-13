using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeSceneQueueSmokeTest
    {
        public static void RunCapturedFromCommandLine()
        {
            var count = 0;
            var partial = 0;
            foreach (var character in new[] { "manaka", "nene", "rinko" })
            {
                var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/" + character + "-actual-queues.json"));
                if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                    throw new InvalidDataException("Unverified captured queue fixture.");
                foreach (var row in fixture["queues"])
                {
                    if (!(bool)row["reset_observed"] || !(bool)row["submitted"]) { partial++; continue; }
                    var root = (uint)row["root_owner"];
                    var enqueues = row["enqueues"].Where(value => (bool)value["eligible"]).ToArray();
                    var identities = enqueues.Select(value => (uint)value["owner"]).Distinct().ToArray();
                    var cameraMethod = (uint)row["camera_priority_function"];
                    if (cameraMethod != 0x741528 && cameraMethod != 0x741684)
                        throw new InvalidDataException("Unverified captured camera priority function.");
                    Vector3 Position(JToken value) => new Vector3((float)value[0], (float)value[1], (float)value[2]);
                    // These are actual post-traversal enqueues/world positions,
                    // not a claim to recreate the preceding owner geometry or
                    // hierarchy update from a flattened list.
                    var owners = identities.Select(identity =>
                    {
                        var before = row["before"].First(value => (uint)value["owner"] == identity);
                        return new LovePlusNativeSceneQueue.Owner
                        {
                            Priority = (float)before["priority"], WorldPosition = Position(before["world_position"]),
                            CameraPriority = row["callbacks"].Any(value => (uint)value["owner"] == identity)
                        };
                    }).ToArray();
                    var visits = enqueues.Select(value => new LovePlusNativeSceneQueue.Visit((int)value["bucket"],
                        Array.IndexOf(identities, (uint)value["owner"]))).ToArray();
                    var rootPriority = (float)row["before"].First(value => (uint)value["owner"] == root)["priority"];
                    var result = LovePlusNativeSceneQueue.Evaluate(owners, visits, Position(row["camera_position"]),
                        cameraMethod == 0x741528, (int)row["root_count"], rootPriority);
                    uint Identity(int index) => index < 0 ? root : identities[index];
                    if (!result.Linked.Select(Identity).SequenceEqual(row["linked"].ToObject<uint[]>()) ||
                        !result.Sorted.Select(Identity).SequenceEqual(row["ordered"].ToObject<uint[]>()))
                        throw new InvalidOperationException("Captured native queue differs: " + character + "/" + row["pass_index"]);
                    var linked = row["linked"].ToObject<uint[]>();
                    for (var i = 0; i < owners.Length; i++)
                        if (owners[i].Priority != (float)row["priorities"][Array.IndexOf(linked, identities[i])])
                            throw new InvalidOperationException("Captured native camera priority differs: " + character + "/" + identities[i]);
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_CAPTURED_QUEUE_OK: queues=" + count + "; partialBoundariesExcluded=" + partial);
        }

        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/scene-queue.json"));
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Unverified queue fixture.");
            Vector4 Vector(JToken token) => new Vector4((float)token[0], (float)token[1], (float)token[2], token.Count() > 3 ? (float)token[3] : 0);
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var owners = row["nodes"].Select(node => new LovePlusNativeSceneQueue.Owner
                {
                    Parent = node["parent"].Type == JTokenType.Null ? -1 : (int)node["parent"],
                    State = (uint)node["state"], Eligible = (bool)node["eligible"],
                    CameraPriority = (bool)node["callback"], Priority = (float)node["priority"],
                    WorldPosition = Vector(node["world_position"]),
                    LocalTint = Vector(node["tint"]), EffectiveTint = Vector(node["tint"])
                }).ToArray();
                var visits = row["visits"].Select(visit => new LovePlusNativeSceneQueue.Visit((int)visit[0], (int)visit[1])).ToArray();
                var actual = LovePlusNativeSceneQueue.Evaluate(owners, visits, Vector(row["camera"]), (bool)row["ui"]);
                var expected = row["expected"];
                void Check(int[] values, string name)
                {
                    if (!values.SequenceEqual(expected[name].ToObject<int[]>()))
                        throw new InvalidOperationException($"Native queue {name} differs in case {count}: actual={string.Join(",", values)}; expected={expected[name]}");
                }
                Check(actual.Linked, "linked"); Check(actual.Sorted, "draws");
                Check(actual.Updates, "updates"); Check(actual.Callbacks, "callbacks");
                for (var i = 0; i < owners.Length; i++)
                {
                    if (owners[i].Priority != (float)expected["priorities"][i] || !owners[i].EffectiveTint.Equals(Vector(expected["tints"][i])))
                        throw new InvalidOperationException($"Native queue state differs: case={count}, owner={i}");
                }
                count++;
            }
            Debug.Log("LOVEPLUS_NATIVE_SCENE_QUEUE_OK: cases=" + count);
        }
    }
}
