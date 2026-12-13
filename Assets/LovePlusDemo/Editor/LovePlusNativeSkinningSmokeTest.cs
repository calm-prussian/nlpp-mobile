using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // Final deformed geometry against raw SMES and original ARM matrix calls,
    // not a second invocation of the Unity sampler as the expected result.
    public static class LovePlusNativeSkinningSmokeTest
    {
        public static async Task RunAsync()
        {
            var document = JObject.Parse(File.ReadAllText("build/native-motion/skinning-fixtures.json"));
            var vertexCount = 0;
            var maximumError = 0f;
            foreach (var model in document["models"])
            {
                var root = new GameObject("Native vertex comparison");
                LovePlusModelSkinning.PrepareImport();
                using (var importer = new GltfImport(materialGenerator: new LovePlusModelMaterialGenerator()))
                {
                    try
                    {
                        var bytes = new byte[(int)model["length"]];
                        using (var stream = File.OpenRead("build/model-debug-all/v2/model-assets.pack"))
                        {
                            stream.Position = (long)model["offset"];
                            var read = 0;
                            while (read < bytes.Length)
                            {
                                var count = stream.Read(bytes, read, bytes.Length - read);
                                if (count == 0) throw new EndOfStreamException();
                                read += count;
                            }
                        }
                        if (!await importer.LoadGltfBinary(bytes, null, new ImportSettings
                        {
                            NodeNameMethod = NameImportMethod.Original,
                            AnimationMethod = AnimationMethod.Legacy
                        }) || !await importer.InstantiateMainSceneAsync(root.transform))
                            throw new InvalidOperationException("Could not import native skin fixture");
                        LovePlusModelSkinning.Configure(root);
                        var slots = model["ids"].Select(value => (int)value).ToArray();
                        foreach (var motion in document["motions"])
                        {
                            var path = (string)motion;
                            using (var sampler = LovePlusAnimationRuntimePlayer.Create(
                                new LovePlusAnimationPackEntry { format = "MOT", id = "mot:" + path },
                                File.ReadAllBytes(Path.Combine("extracted/partition0/romfs/Image", path))))
                            {
                                sampler.Bind(root, slots);
                                sampler.SamplePose(0, (bone, position, rotation, scale) =>
                                {
                                    bone.localPosition = position;
                                    bone.localRotation = rotation;
                                    bone.localScale = scale;
                                });
                                sampler.Dispose(false);
                            }
                        }
                        var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                        foreach (var mesh in model["meshes"])
                        {
                            var name = (string)mesh["name"];
                            var renderer = renderers.Single(value => value.name == (string)mesh["node"]);
                            var baked = new Mesh();
                            try
                            {
                                renderer.BakeMesh(baked);
                                var vertices = baked.vertices;
                                var expected = mesh["vertices"];
                                if (vertices.Length != expected.Count())
                                    throw new InvalidOperationException("Native vertex count changed: " + name);
                                for (var i = 0; i < vertices.Length; i++)
                                {
                                    var source = expected[i];
                                    var target = new Vector3((float)source[0], (float)source[1], (float)source[2]);
                                    var actual = root.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertices[i]));
                                    var error = Vector3.Distance(actual, target);
                                    maximumError = Mathf.Max(maximumError, error);
                                    // Includes the native 256-step interpolated trig LUT versus
                                    // Unity trig and the decimal DAE export; tolerance is 0.2 mm.
                                    if (error > .0002f)
                                        throw new InvalidOperationException($"Native skin mismatch {model["id"]}/{name} vertex={i}: " +
                                            $"actual={actual:F6}, expected={target:F6}, error={error}");
                                    vertexCount++;
                                }
                            }
                            finally { UnityEngine.Object.DestroyImmediate(baked); }
                        }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(root); }
                }
            }
            Debug.Log($"LOVEPLUS_NATIVE_SKINNING_OK: models=3, vertices={vertexCount}, maximumErrorMeters={maximumError}");
        }
    }
}
