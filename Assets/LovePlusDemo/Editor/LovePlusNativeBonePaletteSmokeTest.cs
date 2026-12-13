using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeBonePaletteSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText("build/native-draw-order/bone-palettes.json"));
            if ((string)fixture["code_sha256"] != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c")
                throw new InvalidDataException("Unverified original palette fixture");
            var checks = 0;
            foreach (var row in fixture["cases"])
            {
                var root = new GameObject("Original controller palette regression");
                var mesh = new Mesh();
                try
                {
                    var sourceIds = row["source"].ToObject<int[]>();
                    var hostIds = row["host"].ToObject<int[]>();
                    var expected = row["expected"].ToObject<int[]>();
                    Transform Bone(string name)
                    {
                        var bone = new GameObject(name).transform;
                        bone.SetParent(root.transform, false);
                        return bone;
                    }
                    var source = sourceIds.Select((id, index) => Bone("source_" + index)).ToArray();
                    var host = hostIds.Select((id, index) => Bone("host_" + index)).ToArray();
                    var sourceMetadata = source.Select((bone, index) => (bone.name, id: sourceIds[index]))
                        .ToDictionary(pair => pair.name, pair => pair.id);
                    var hostMetadata = host.Select((bone, index) => (bone, id: hostIds[index]))
                        .ToDictionary(pair => pair.id, pair => pair.bone);
                    mesh.vertices = source.Select(value => Vector3.zero).ToArray();
                    mesh.boneWeights = source.Select((value, index) => new BoneWeight { boneIndex0 = index, weight0 = 1 }).ToArray();
                    var renderer = root.AddComponent<SkinnedMeshRenderer>();
                    renderer.sharedMesh = mesh;
                    renderer.bones = source;
                    var actual = LovePlusModelIdentity.ResolveSkinBones(renderer, sourceMetadata, hostMetadata, host[0]);
                    for (var index = 0; index < source.Length; index++)
                    {
                        if (actual[index] != host[expected[index]] ||
                            LovePlusModelIdentity.ResolveBone(source[index], sourceMetadata, hostMetadata, host[0]) != host[expected[index]])
                            throw new InvalidOperationException("Composite BONE palette differs from original ARM");
                        checks++;
                    }
                    // A second controller can supply IDs that the first
                    // resolved to its root. Keep the original donor palette
                    // through both the first and subsequent rebinds.
                    var references = source.Select(_ => Matrix4x4.identity).ToArray();
                    var replacement = sourceIds.ToDictionary(id => id, id => Bone("replacement_" + id));
                    LovePlusControllerSkinMesh.Bind(renderer, references);
                    renderer.bones = actual;
                    var remapped = LovePlusModelIdentity.ResolveSkinBones(renderer, sourceMetadata, replacement);
                    if (!remapped.SequenceEqual(sourceIds.Select(id => replacement[id])))
                        throw new InvalidOperationException("Rebind used the previous controller's palette");
                    LovePlusControllerSkinMesh.Bind(renderer, references);
                    renderer.bones = remapped;
                    if (!LovePlusModelIdentity.ResolveSkinBones(renderer, sourceMetadata, hostMetadata, host[0])
                            .SequenceEqual(actual))
                        throw new InvalidOperationException("Repeated rebind lost the donor's palette");
                    // Missing export identity is not an original missing-ID
                    // lookup. Even an explicit native fallback cannot hide it.
                    sourceMetadata.Remove(source[0].name);
                    var rejected = false;
                    try { LovePlusModelIdentity.ResolveSkinBones(renderer, sourceMetadata, hostMetadata, host[0]); }
                    catch (InvalidDataException) { rejected = true; }
                    if (!rejected) throw new InvalidOperationException("Missing weighted BONE metadata was hidden");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(mesh);
                    UnityEngine.Object.DestroyImmediate(root);
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_BONE_PALETTE_OK: entries=" + checks);
        }
    }
}
