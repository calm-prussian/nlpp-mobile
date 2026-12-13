using System;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeTevSmokeTest
    {
        // Expected values come from original ARM GPU registers, not screenshots.
        public static void RunFromCommandLine()
        {
            foreach (var textureName in new[] { "Textures__m_00_000_ha1", "Textures__r_00_200_ha1", "Textures__nene_hairA4_alb" })
            {
                Check("LovePlus/Character Unlit Hair", textureName, 0.1f, 0.16f, false);
                Check("LovePlus/Character Unlit Hair", textureName, 0.75f, 0.4f, false);
            }
            Check("LovePlus/Character Unlit Face Overlay", "Textures__r_face_col", 0.1f, 0.32f, true);
            foreach (var model in new[] { "Package_00312/m_00_607", "Package_00970/n_00_607", "Package_01584/r_00_607" })
                Check("LovePlus/Character Unlit Hair", "Textures__r_00_216_ha1", 0.1f, 0.1f, false, model);
            Debug.Log("LOVEPLUS_NATIVE_TEV_GPU_OK");
        }

        private static void Check(string shaderName, string textureName, float texel, float expected, bool face, string model = null)
        {
            var source = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true) { name = textureName };
            var detail = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            var material = new Material(Shader.Find(shaderName));
            var target = new RenderTexture(4, 4, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixels = new Texture2D(4, 4, TextureFormat.RGBAFloat, false, true);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var cameraObject = new GameObject("TEV GPU oracle camera");
            var camera = cameraObject.AddComponent<Camera>();
            Mesh testMesh = null;
            var previous = RenderTexture.active;
            try
            {
                source.SetPixel(0, 0, new Color(texel, texel, texel, 0.4f));
                source.Apply();
                detail.SetPixel(0, 0, new Color(0.8f, 0.8f, 0.8f, 0.25f));
                detail.Apply();
                material.SetColor(face ? "_FaceConstant1" : "_HairColor", new Color(0.2f, 0.2f, 0.2f, 1));
                material.SetColor(face ? "_FaceFragmentPrimary" : "_HairFragmentPrimary", new Color(1, 1, 1, 0.9f));
                if (face) material.SetTexture("_FaceDetailTex", detail);
                if (model == null) LovePlusNativeMaterialState.ConfigureTextureProgram(material, source);
                else LovePlusNativeMaterialState.ConfigureModelProgram(material, model, 0);
                material.mainTexture = source;
                var mesh = quad.GetComponent<MeshFilter>().sharedMesh;
                var vertexColors = new Color[mesh.vertexCount];
                var vertexAlpha = model == null ? 1f : 0.5f;
                for (var index = 0; index < vertexColors.Length; index++) vertexColors[index] = new Color(1, 1, 1, vertexAlpha);
                // Use a cloned mesh, not Unity's shared primitive asset.
                testMesh = UnityEngine.Object.Instantiate(mesh);
                testMesh.colors = vertexColors;
                quad.GetComponent<MeshFilter>().sharedMesh = testMesh;
                quad.layer = 31;
                quad.GetComponent<Renderer>().sharedMaterial = material;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.clear;
                camera.orthographic = true;
                camera.orthographicSize = 0.5f;
                camera.transform.position = new Vector3(0, 0, -2);
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
                pixels.Apply();
                var actual = pixels.GetPixel(2, 2);
                var expectedAlpha = 0.4f * vertexAlpha;
                if (Mathf.Abs(actual.r - expected) > 0.003f || Mathf.Abs(actual.a - expectedAlpha) > 0.003f)
                    throw new InvalidOperationException($"Native TEV mismatch {textureName} texel={texel}: {actual}, expected RGB={expected}, alpha={expectedAlpha}");
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(source);
                UnityEngine.Object.DestroyImmediate(detail);
                UnityEngine.Object.DestroyImmediate(material);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                if (testMesh != null) UnityEngine.Object.DestroyImmediate(testMesh);
                UnityEngine.Object.DestroyImmediate(quad);
                UnityEngine.Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
