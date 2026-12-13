using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLocationCapture
    {
        private const string SchoolAssetPath =
            "Assets/LovePlusDemo/Source/Locations/School/bgks_00.dae";

        public static void CaptureSchoolCandidates()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SchoolAssetPath);
            if (prefab == null)
            {
                throw new InvalidOperationException($"Could not load original location model: {SchoolAssetPath}");
            }

            var root = UnityEngine.Object.Instantiate(prefab);
            root.name = "Original LovePlus School Location";
            ApplyUnlitMaterials(root);

            var renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                throw new InvalidOperationException("The original location model has no renderers.");
            }

            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
            {
                bounds.Encapsulate(renderers[index].bounds);
            }

            var cameraObject = new GameObject("Location Capture Camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.77f, 0.9f, 0.94f, 1f);
            camera.nearClipPlane = 0.1f;
            camera.farClipPlane = 2500f;
            camera.fieldOfView = 48f;
            camera.allowHDR = false;
            camera.allowMSAA = true;

            var center = bounds.center;
            var eyeHeight = Mathf.Lerp(bounds.min.y, bounds.max.y, 0.52f);
            var subjectHeight = Mathf.Lerp(bounds.min.y, bounds.max.y, 0.40f);

            var views = new[]
            {
                new CaptureView("north", new Vector3(center.x, eyeHeight, bounds.min.z + bounds.size.z * 0.22f), new Vector3(center.x, subjectHeight, bounds.max.z - bounds.size.z * 0.12f)),
                new CaptureView("south", new Vector3(center.x, eyeHeight, bounds.max.z - bounds.size.z * 0.22f), new Vector3(center.x, subjectHeight, bounds.min.z + bounds.size.z * 0.12f)),
                new CaptureView("east", new Vector3(bounds.max.x - bounds.size.x * 0.22f, eyeHeight, center.z), new Vector3(bounds.min.x + bounds.size.x * 0.12f, subjectHeight, center.z)),
                new CaptureView("west", new Vector3(bounds.min.x + bounds.size.x * 0.22f, eyeHeight, center.z), new Vector3(bounds.max.x - bounds.size.x * 0.12f, subjectHeight, center.z)),
                new CaptureView("north-east", new Vector3(center.x + bounds.size.x * 0.18f, eyeHeight, center.z - bounds.size.z * 0.18f), new Vector3(center.x - bounds.size.x * 0.1f, subjectHeight, center.z + bounds.size.z * 0.12f)),
                new CaptureView("south-west", new Vector3(center.x - bounds.size.x * 0.18f, eyeHeight, center.z + bounds.size.z * 0.18f), new Vector3(center.x + bounds.size.x * 0.1f, subjectHeight, center.z - bounds.size.z * 0.12f)),
            };

            var outputDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/location-candidates"));
            Directory.CreateDirectory(outputDirectory);

            foreach (var view in views)
            {
                cameraObject.transform.position = view.Position;
                cameraObject.transform.LookAt(view.Target, Vector3.up);
                Capture(camera, Path.Combine(outputDirectory, $"bgks-{view.Name}.png"), 720, 1280);
            }

            Debug.Log($"LOVEPLUS_LOCATION_CAPTURE_COMPLETE: bounds={bounds}, output={outputDirectory}");
            UnityEngine.Object.DestroyImmediate(cameraObject);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static void ApplyUnlitMaterials(GameObject root)
        {
            var shader = Shader.Find("LovePlus/Character Unlit Cutout");
            if (shader == null)
            {
                throw new InvalidOperationException("LovePlus unlit shader is unavailable.");
            }

            var converted = new Dictionary<Material, Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var sourceMaterials = renderer.sharedMaterials;
                var materials = new Material[sourceMaterials.Length];
                for (var index = 0; index < sourceMaterials.Length; index++)
                {
                    var source = sourceMaterials[index];
                    if (source == null)
                    {
                        continue;
                    }

                    if (!converted.TryGetValue(source, out var material))
                    {
                        material = new Material(shader)
                        {
                            name = $"{source.name} (location capture)",
                            mainTexture = FindTexture(source),
                            color = Color.white,
                        };
                        material.SetFloat("_Cutoff", 0.02f);
                        converted.Add(source, material);
                    }

                    materials[index] = material;
                }

                renderer.sharedMaterials = materials;
            }
        }

        private static Texture FindTexture(Material material)
        {
            if (material.mainTexture != null)
            {
                return material.mainTexture;
            }

            foreach (var propertyName in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(propertyName);
                if (texture != null)
                {
                    return texture;
                }
            }

            return Texture2D.whiteTexture;
        }

        private static void Capture(Camera camera, string path, int width, int height)
        {
            var renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                antiAliasing = 4,
            };
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var previousActive = RenderTexture.active;
            var previousTarget = camera.targetTexture;

            camera.targetTexture = renderTexture;
            RenderTexture.active = renderTexture;
            camera.Render();
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());

            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            UnityEngine.Object.DestroyImmediate(texture);
            UnityEngine.Object.DestroyImmediate(renderTexture);
        }

        private readonly struct CaptureView
        {
            public CaptureView(string name, Vector3 position, Vector3 target)
            {
                Name = name;
                Position = position;
                Target = target;
            }

            public string Name { get; }
            public Vector3 Position { get; }
            public Vector3 Target { get; }
        }
    }
}
