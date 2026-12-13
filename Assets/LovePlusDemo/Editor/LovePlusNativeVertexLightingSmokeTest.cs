using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using Unity.Profiling;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeVertexLightingSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/native-vertex-lighting/fixtures.json"));
            var material = new Material(Shader.Find("Hidden/LovePlus Native Vertex Lighting Probe"));
            var mesh = new Mesh { vertices = new[] { new Vector3(-1,-1,0), new Vector3(3,-1,0), new Vector3(-1,3,0) }, triangles = new[] { 0,1,2 } };
            var target = new RenderTexture(3, 3, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(3, 3, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var count = 0;
            try
            {
                target.Create();
                foreach (var fixture in fixtures["triangles"])
                {
                    mesh.normals = fixture["normals"].Select(n => new Vector3((float)n[0], (float)n[1], (float)n[2])).ToArray();
                    mesh.SetUVs(0, Enumerable.Repeat(mesh.normals[0], 3).ToArray());
                    RenderTexture.active = target;
                    GL.Clear(false, true, Color.clear);
                    material.SetPass(0);
                    Graphics.DrawMeshNow(mesh, Matrix4x4.identity);
                    pixels.ReadPixels(new Rect(0,0,3,3), 0,0); pixels.Apply();
                    var actual = pixels.GetPixel(1,1);
                    for (var channel = 0; channel < 4; channel++)
                        if (Mathf.Abs(actual[channel] - (float)fixture["expected"][channel]) > .0001f)
                            throw new InvalidOperationException($"Original vertex quaternion interpolation: triangle={count}, channel={channel}, actual={actual[channel]}, expected={fixture["expected"][channel]}");
                    count++;
                }
                Debug.Log("LOVEPLUS_NATIVE_VERTEX_QUATERNION_GPU_OK: " + count);
                VerifyProduction(fixtures);
            }
            finally
            {
                RenderTexture.active = previous;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(material);
            }
        }

        public static void RunPresentationScaleFromCommandLine()
        {
            var fixtures = JObject.Parse(File.ReadAllText("build/native-vertex-lighting/fixtures.json"));
            VerifyProduction(fixtures, new Vector3(1.55f, 1.55f, 1.55f));
            VerifyProduction(fixtures, new Vector3(.8f, 1.2f, .9f));
            Debug.Log("LOVEPLUS_NATIVE_PRESENTATION_SCALE_GPU_OK");
        }

        private static void VerifyProduction(JObject fixtures, Vector3? layoutScale = null)
        {
            var root = new GameObject("Original vertex production test") { layer = 30 };
            if (layoutScale.HasValue)
            {
                root.AddComponent<LovePlusNativePresentationSpace>();
                root.transform.localScale = layoutScale.Value;
            }
            var bone = new GameObject("Palette bone");
            bone.transform.SetParent(root.transform, false);
            var renderer = root.AddComponent<SkinnedMeshRenderer>();
            renderer.updateWhenOffscreen = true;
            renderer.bones = new[] { bone.transform };
            renderer.rootBone = bone.transform;
            var cameraObject = new GameObject("Original vertex production camera");
            var camera = cameraObject.AddComponent<Camera>();
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 1;
            camera.aspect = 1;
            camera.transform.position = new Vector3(0, 0, -10);
            camera.cullingMask = 1 << 30;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.magenta;
            var target = new RenderTexture(3, 3, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            target.Create();
            camera.targetTexture = target;
            var pixels = new Texture2D(3, 3, TextureFormat.RGBAFloat, false, true);
            var previous = RenderTexture.active;
            var count = 0;
            var matrixOwner = LovePlusNativeBoneMatrices.Bind(root);
            var measuredAffineAllocations = false;
            var extraBones = Enumerable.Range(0, 4).Select(i => new GameObject("Affine palette " + i).transform).ToArray();
            foreach (var item in extraBones) item.SetParent(root.transform, false);
            try
            {
                foreach (var shaderName in new[] { "LovePlus/Character Unlit Cutout", "LovePlus/Character Unlit Hair",
                    "LovePlus/Character Unlit Face Overlay", "LovePlus/Character Unlit Eye" })
                {
                    var shader = Shader.Find(shaderName);
                    if (shader == null || !shader.isSupported) throw new InvalidOperationException("Missing formal vertex shader: " + shaderName);
                    var material = new Material(shader);
                    renderer.sharedMaterial = material;
                    material.SetInt("_NativeTevCount", 1);
                    material.SetVectorArray("_NativeTevOperations", Enumerable.Repeat(new Vector4(0,0,1,1), 6).ToArray());
                    material.SetVectorArray("_NativeTevRgbSources", Enumerable.Repeat(new Vector4(1,1,1,0), 6).ToArray());
                    material.SetVectorArray("_NativeTevAlphaSources", Enumerable.Repeat(new Vector4(1,1,1,0), 6).ToArray());
                    material.SetVectorArray("_NativeTevRgbOperands", new Vector4[6]);
                    material.SetVectorArray("_NativeTevAlphaOperands", new Vector4[6]);
                    material.SetFloat("_NativeLighting", 1);
                    material.SetVectorArray("_NativeLightingLutParameters", new Vector4[7]);
                    material.SetVectorArray("_NativeLightDiffuse", new[] { Vector4.one, Vector4.zero });
                    material.SetVectorArray("_NativeLightAmbient", new Vector4[2]);
                    material.SetVectorArray("_NativeLightSpecular0", new Vector4[2]);
                    material.SetVectorArray("_NativeLightSpecular1", new Vector4[2]);
                    material.SetVector("_NativeLightingAmbient", Vector4.zero);
                    material.SetFloat("_NativeCull", 0);
                    material.SetFloat("_NativeZTest", 8);
                    material.SetFloat("_NativeAlphaTest", 0);
                    try
                    {
                        foreach (var fixture in fixtures["triangles"].Concat(fixtures["skin_triangles"]))
                        {
                            var affine = fixture["bones"] != null;
                            matrixOwner.ReleaseSkinning();
                            renderer.bones = affine ? extraBones : new[] { bone.transform };
                            var matrices = affine ? fixture["bones"].Select(value =>
                            {
                                var matrix = Matrix4x4.identity;
                                for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++) matrix[r,c] = (float)value[r][c];
                                return matrix;
                            }).ToArray() : new[] { Matrix4x4.identity };
                            var weights = affine ? fixture["weights"].Select(w => new BoneWeight
                            {
                                boneIndex0=0, boneIndex1=1, boneIndex2=2, boneIndex3=3,
                                weight0=(float)w[0], weight1=(float)w[1], weight2=(float)w[2], weight3=(float)w[3]
                            }).ToArray() : Enumerable.Repeat(new BoneWeight { boneIndex0 = 0, weight0 = 1 }, 3).ToArray();
                            var positions = new[] { new Vector3(-1,-1,0), new Vector3(3,-1,0), new Vector3(-1,3,0) };
                            if (affine)
                            {
                                for (var v = 0; v < 3; v++)
                                {
                                    var blended = new Matrix4x4();
                                    for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++)
                                        for (var k = 0; k < 4; k++) blended[r,c] += matrices[k][r,c] * (float)fixture["weights"][v][k];
                                    positions[v] = blended.inverse.MultiplyPoint3x4(positions[v]);
                                }
                                for (var i = 0; i < extraBones.Length; i++)
                                    matrixOwner.SetWorld(extraBones[i], LovePlusNativeBoneMatrices.Native(matrices[i]), false);
                            }
                            var mesh = new Mesh
                            {
                                vertices = positions,
                                triangles = new[] { 0,1,2 },
                                normals = fixture["normals"].Select(n => new Vector3((float)n[0], (float)n[1], (affine ? 1 : -1)*(float)n[2])).ToArray(),
                                uv = new Vector2[3],
                                boneWeights = weights,
                                bindposes = Enumerable.Repeat(Matrix4x4.identity, affine ? 4 : 1).ToArray()
                            };
                            renderer.sharedMesh = mesh;
                            matrixOwner.RegisterRenderers(new[] { renderer });
                            matrixOwner.Publish();
                            if (affine && !measuredAffineAllocations)
                            {
                                VerifyAllocations(matrixOwner);
                                measuredAffineAllocations = true;
                            }
                            {
                                if (Environment.GetEnvironmentVariable("LOVEPLUS_NATIVE_VERTEX_DISABLE") == "1")
                                {
                                    var block = new MaterialPropertyBlock();
                                    renderer.GetPropertyBlock(block);
                                    block.SetFloat("_NativeVertexPath", 0);
                                    renderer.SetPropertyBlock(block);
                                }
                                for (var axis = 0; axis < 3; axis++)
                                {
                                    var direction = Vector4.zero;
                                    direction[axis] = (float)fixture["expected"][axis] < 0 ? -1 : 1;
                                    material.SetVectorArray("_NativeLightDirection", new[] { direction, new Vector4(0,0,1,0) });
                                    camera.Render();
                                    RenderTexture.active = target;
                                    pixels.ReadPixels(new Rect(0,0,3,3),0,0);
                                    pixels.Apply();
                                    var actual = pixels.GetPixel(1,1);
                                    var expected = Mathf.Floor(Mathf.Abs((float)fixture["expected"][axis]) * 255 + .5f) / 255;
                                    if (Mathf.Abs(actual.r - expected) > .005f || Mathf.Abs(actual.g - expected) > .005f ||
                                        Mathf.Abs(actual.b - expected) > .005f || Mathf.Abs(actual.a - 1) > .005f)
                                        throw new InvalidOperationException($"Formal native quaternion pixels: shader={shaderName}, sample={count}, axis={axis}, actual={actual}, expected={expected}");
                                    count++;
                                }
                            }
                            matrixOwner.ReleaseSkinning();
                            if (renderer.sharedMesh != mesh) throw new InvalidOperationException("Native vertex release did not restore the imported mesh");
                            UnityEngine.Object.DestroyImmediate(mesh);
                        }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(material); }
                }
                Debug.Log("LOVEPLUS_NATIVE_VERTEX_FORMAL_GPU_OK: " + count);
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifyAllocations(LovePlusNativeBoneMatrices owner)
        {
            for (var i = 0; i < 8; i++) owner.Publish();
            var profiling = UnityEngine.Profiling.Profiler.enabled;
            UnityEngine.Profiling.Profiler.enabled = true;
            try
            {
                using (var recorder = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC.Alloc", 1,
                    ProfilerRecorderOptions.CollectOnlyOnCurrentThread | ProfilerRecorderOptions.StartImmediately |
                    ProfilerRecorderOptions.WrapAroundWhenCapacityReached))
                {
                    GC.KeepAlive(new byte[4096]);
                    if (!recorder.Valid || !recorder.IsRunning || recorder.Count == 0)
                        throw new InvalidOperationException("Native vertex allocation recorder failed calibration");
                    recorder.Reset();
                    recorder.Start();
                    for (var i = 0; i < 120; i++) owner.Publish();
                    var samples = recorder.Count;
                    GC.KeepAlive(new byte[4096]);
                    if (recorder.Count == 0) throw new InvalidOperationException("Native vertex allocation recorder stopped collecting");
                    if (samples != 0) throw new InvalidOperationException("Native vertex palette publication allocated in 120 warmed frames");
                }
                Debug.Log("LOVEPLUS_NATIVE_VERTEX_ALLOCATION_OK: 120 frames, calibrated before/after");
            }
            finally { UnityEngine.Profiling.Profiler.enabled = profiling; }
        }
    }
}
