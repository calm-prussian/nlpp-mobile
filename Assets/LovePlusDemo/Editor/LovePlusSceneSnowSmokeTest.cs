using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Models;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    // Run from the actual weather-page review, with the original snowy scene live.
    public sealed class LovePlusSceneSnowSmokeTest /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => -40;
        public void OnPreprocessBuild(BuildReport report) => ValidateResource();

        public static void ValidateResource()
        {
            const string path = "Assets/Resources/LovePlusDemo/SceneEffects/snow.png";
            using var hash = SHA256.Create();
            var digest = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (digest != LovePlusSceneSnowRules.TextureSha256 || texture == null || texture.width != 32 || texture.height != 32)
                throw new BuildFailedException("Original scene snow texture is missing or changed.");
            Debug.Log("LOVEPLUS_SCENE_SNOW_RESOURCE_OK: original 32x32 snow texture, source SHA verified");
        }

        internal static void Verify(LovePlusBackgroundPresentationController background, Camera camera,
            string output, Action<string, int, int> capture)
        {
            ValidateResource();
            var root = camera.transform.Find("Original scene snow");
            Require(root != null && root.gameObject.activeInHierarchy, "Snow weather has no active snow layer.");
            var renderer = root.GetComponent<MeshRenderer>();
            var mesh = root.GetComponent<MeshFilter>().sharedMesh;
            Require(mesh.vertexCount == 400 && renderer.sharedMaterial.GetFloat("_SceneTexturedParticle") == 1, "Snow particle/shader contract differs.");
            capture("weather-debug-snow", 720, 1592);
            renderer.enabled = false;
            try { capture("weather-debug-snow-tint-only", 720, 1592); }
            finally { renderer.enabled = true; }
            var visible = Read(Path.Combine(output, "weather-debug-snow.png"));
            var tinted = Read(Path.Combine(output, "weather-debug-snow-tint-only.png"));
            var changed = visible.Where((value, i) => value.r != tinted[i].r || value.g != tinted[i].g || value.b != tinted[i].b).Count();
            Require(changed > 200, "Snow mesh exists but no visible flakes reach the image: " + changed);
            var material = renderer.sharedMaterial;
            var previousFade = material.GetFloat("_FadeAmount");
            material.SetFloat("_FadeAmount", 1);
            try { capture("weather-debug-snow-faded", 720, 1592); }
            finally { material.SetFloat("_FadeAmount", previousFade); }
            var faded = Read(Path.Combine(output, "weather-debug-snow-faded.png"));
            Require(faded.SequenceEqual(tinted), "Snow did not fade out completely.");

            var effects = typeof(LovePlusBackgroundPresentationController).GetField("sceneWeatherEffects", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(background);
            var snow = effects.GetType().GetField("snow", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(effects);
            var advance = snow.GetType().GetMethod("Advance", BindingFlags.Instance | BindingFlags.NonPublic);
            var before = mesh.vertices;
            for (var i = 0; i < 15; i++) advance.Invoke(snow, new object[] { 1f / 30, new Vector3(100, 0, 0), true, 0f });
            capture("weather-debug-snow-motion", 720, 1592);
            var after = mesh.vertices;
            Require(Enumerable.Range(0, 100).Count(i => after[i * 4].y < before[i * 4].y) > 80, "Snow is not falling.");
            Require(Enumerable.Range(0, 100).Count(i => after[i * 4].x < before[i * 4].x) > 80, "Scene wind did not move snow sideways.");
            background.SetBackgroundVisible(false);
            Require(!root.gameObject.activeInHierarchy, "Hidden background leaked snow.");
            background.SetBackgroundVisible(true);
            Require(root.gameObject.activeInHierarchy, "Snow did not resume with background.");
            capture("weather-debug-snow-720x1280", 720, 1280);
            capture("weather-debug-snow-768x1024", 768, 1024);
            Debug.Log("LOVEPLUS_SCENE_SNOW_RENDER_OK: visiblePixels=" + changed + "; falling, wind, fade, hide/resume, three viewports");
        }

        private static Color32[] Read(string path)
        {
            var texture = new Texture2D(2, 2);
            try { texture.LoadImage(File.ReadAllBytes(path)); return texture.GetPixels32(); }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
