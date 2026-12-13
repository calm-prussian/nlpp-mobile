using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    // Diagnostic only. Geometry is the captured, already-posed view-space
    // triangle. No replacement shader, fabricated pose, or full-frame claim.
    public static class LovePlusProductionTriangleValidation
    {
        public static int Run(Material material, JToken row, string derivativeModel)
        {
            var previousView = Camera.main != null ? Camera.main.worldToCameraMatrix : Matrix4x4.identity;
            var previousTarget = RenderTexture.active;
            var fog = RenderSettings.fog;
            var cameraObject = new GameObject("Captured production triangle camera");
            var meshObject = new GameObject("Captured production triangle");
            var mesh = new Mesh();
            var target = new RenderTexture((int)row["extent"][0], (int)row["extent"][1], 24,
                RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            try
            {
                if (!LovePlusNativeFragmentValidation.ProductionShaders.Contains(material.shader.name))
                    throw new InvalidDataException("Expected a production character shader.");
                var vertices = row["vertices"].ToArray();
                if (vertices.Length != 3 || vertices.Any(v => v["view_normal"] == null))
                    throw new InvalidDataException("Original SHBIN normals must accompany the triangle.");
                foreach (var unit in row["texture_units"])
                    if (vertices.Any(v => !JToken.DeepEquals(v["uv"][(int)unit["coordinate_index"]], v["uv"][0])))
                        throw new InvalidDataException("This view-space fixture requires identical used UV channels.");
                mesh.vertices = vertices.Select(v => -(Vector3)Vector(v["view"])).ToArray();
                mesh.normals = vertices.Select(v => (Vector3)Vector(v["view_normal"])).ToArray();
                mesh.uv = vertices.Select(v => new Vector2((float)v["uv"][0][0], 1 - (float)v["uv"][0][1])).ToArray();
                mesh.colors = vertices.Select(v => (Color)Vector(v["color"])).ToArray();
                mesh.SetUVs(1, vertices.Select(v => (Vector3)Vector(v["view_normal"])).ToList());
                mesh.SetUVs(2, Enumerable.Repeat(Vector4.zero, 3).ToList());
                mesh.SetUVs(3, Enumerable.Repeat(new Vector4(1, 0, 0, 0), 3).ToList());
                mesh.SetUVs(4, Enumerable.Repeat((Vector3)Vector(vertices[0]["view_normal"]), 3).ToList());
                mesh.SetUVs(5, Enumerable.Repeat(Vector4.zero, 3).ToList());
                mesh.SetUVs(6, Enumerable.Repeat(new Vector4(1, 0, 0, 0), 3).ToList());
                mesh.triangles = new[] { 0, 2, 1 };
                mesh.RecalculateBounds();
                meshObject.layer = 31;
                meshObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                meshObject.AddComponent<MeshRenderer>().sharedMaterial = material;
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 31;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(-10, -10, -10, -10);
                camera.targetTexture = target;
                var projection = new Matrix4x4();
                for (var r = 0; r < 4; r++) for (var c = 0; c < 4; c++)
                    projection[r, c] = (float)row["captured_depth"]["projection"][r][c];
                // PICA near Z=0, far Z=-W; Unity's canonical projection uses
                // near Z=-W, far Z=+W. Unity applies the platform conversion.
                projection.SetRow(2, -2 * projection.GetRow(2) - projection.GetRow(3));
                camera.projectionMatrix = projection;
                var fragment = row["fragment"];
                var lightCamera = Matrix4x4.identity;
                for (var r = 0; r < 3; r++) for (var c = 0; c < 4; c++)
                    lightCamera[r, c] = (float)fragment["camera"][r * 4 + c];
                camera.worldToCameraMatrix = lightCamera;
                var inverseView = lightCamera.inverse;
                // Use the captured camera for the ordinary onPreCull light
                // update too. An identity camera would overwrite its directions.
                mesh.vertices = vertices.Select(v => inverseView.MultiplyPoint3x4(-(Vector3)Vector(v["view"]))).ToArray();
                mesh.RecalculateBounds();
                LovePlusNativeLighting.SetCameraView(lightCamera);
                LovePlusCapturedOutputMergerValidation.RestorePreDepthState(material);
                material.SetFloat("_Cutoff", 0);
                material.SetVector("_NativeCharacterClipRange", Vector4.zero);
                material.SetFloat("_NativeVertexPath", 1);
                var palette = new Vector4[192];
                palette[0] = inverseView.GetRow(0);
                palette[1] = inverseView.GetRow(1);
                palette[2] = inverseView.GetRow(2);
                material.SetVectorArray("_NativeVertexBoneRows", palette);
                material.SetVectorArray("_NativeTevConstants", fragment["constants"].Select(Vector).ToArray());
                material.SetVector("_NativeConstant0", Vector(fragment["constants"][0]));
                if (material.HasProperty("_HairColor")) material.SetVector("_HairColor", Vector(fragment["constants"][1]));
                if (material.HasProperty("_FaceConstant0")) material.SetVector("_FaceConstant0", Vector(fragment["constants"][0]));
                if (material.HasProperty("_FaceConstant1")) material.SetVector("_FaceConstant1", Vector(fragment["constants"][1]));
                RenderSettings.fog = false;
                target.Create();
                var count = 0;
                foreach (var preset in fragment["preset_candidates"])
                {
                    LovePlusNativeLighting.ConfigureProgram(material, (int)fragment["program"], (int)preset);
                    camera.Render();
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect((int)row["pixel"][0], (int)row["pixel"][1], 1, 1), 0, 0);
                    pixel.Apply();
                    var actual = pixel.GetPixel(0, 0);
                    var expected = Vector(fragment["expected"][derivativeModel]);
                    if (!LovePlusNativeFragmentValidation.WithinTolerance(actual, expected, .0005f))
                        throw new InvalidOperationException($"Production triangle differs: shader={material.shader.name}, {row["model"]}/{row["slot"]}, draw={row["trigger_index"]}, preset={preset}: {actual.ToString("F7")} != {expected.ToString("F7")}");
                    count++;
                }
                if (count == 0) throw new InvalidDataException("No original lighting candidate checked.");
                return count;
            }
            finally
            {
                LovePlusNativeLighting.SetCameraView(previousView);
                RenderSettings.fog = fog;
                RenderTexture.active = previousTarget;
                target.Release();
                foreach (var value in new UnityEngine.Object[] { meshObject, cameraObject, mesh, target, pixel })
                    UnityEngine.Object.DestroyImmediate(value);
            }
        }

        private static Vector4 Vector(JToken value) => new Vector4((float)value[0], (float)value[1],
            value.Count() > 2 ? (float)value[2] : 0, value.Count() > 3 ? (float)value[3] : 0);
    }
}
