using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHighDefinitionUiColdLoadSmokeTest
    {
        private static IEnumerator probe;
        private static AsyncOperation pending;
        private static double deadline;
        private static int exitCode;
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;

        // Use a fresh Editor process and omit -quit. The scoped Android index
        // exercises LoadAssetAsync even in the Editor, unlike AssetDatabase.
        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_UI_COLD_BUNDLE_ROOT");
            if (string.IsNullOrEmpty(root) || !File.Exists(Path.Combine(root, "unity-index.json")))
                throw new ArgumentException("Set LOVEPLUS_UI_COLD_BUNDLE_ROOT to the Android content directory or scoped bundle view.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            probe = Probe(root);
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode)
            {
                deadline = EditorApplication.timeSinceStartup + 30;
                EditorApplication.update += Tick;
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(exitCode);
            }
        }

        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("UI cold-load probe timed out.");
                if (pending != null && !pending.isDone) return;
                if (probe.MoveNext())
                {
                    pending = probe.Current as AsyncOperation;
                    return;
                }
            }
            catch (Exception error)
            {
                exitCode = 1;
                Debug.LogException(error);
            }
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }

        private static IEnumerator Probe(string root)
        {
            var mount = LovePlusResources.Mount(root);
            while (mount.MoveNext()) yield return mount.Current;
            var canvas = new GameObject("UI cold-load probe", typeof(Canvas));
            var samples = new[]
            {
                "Mail/mail_tex_jyusin_RGBA4", "Myroom/common_icon_MYdata_RGBA4", "Web/Web_Top_Spot"
            };
            var checks = samples.Select(resource => CreateGraphic(canvas.transform, resource, hd: true)).ToList();
            checks.Add(CreateGraphic(canvas.transform, "Option/Opt_Scn_BG", hd: false));
            yield return null;
            foreach (var (read, first) in checks)
                if (read() != first) throw new InvalidDataException("A UI graphic changed its sampled texture after its first draw.");
            Debug.Log("LOVEPLUS_UI_COLD_LOAD_OK: mail, Myroom, Web, and stable original fallback");
            var candidates = new List<LovePlusScheduleCandidate>();
            var centre = CreateIcon("Centre", canvas.transform);
            var observations = new List<(string Sample, int Width)>();
            foreach (var category in new byte[] { 5, 6 }) // Art 11 and 12.
            {
                var side = CreateIcon("Neighbour " + category, canvas.transform);
                var candidate = new LovePlusScheduleCandidate(LovePlusScheduleCandidateSource.Normal, new LovePlusScheduleAction(category));
                candidates.Add(candidate);
                side.Player.Show(candidate, animate: false);
                Sample(side.Image, "cold neighbour");
                centre.Player.Show(candidate, animate: true);
                Sample(centre.Image, "cold centre");
                var end = Time.unscaledTime + 1.1f;
                do
                {
                    yield return null;
                    Sample(centre.Image, "playback");
                } while (Time.unscaledTime < end);
                if (centre.Image.mainTexture.width != 512) throw new InvalidDataException("The HD bundle never supplied the texture.");
                Sample(side.Image, "warm neighbour");
            }
            foreach (var candidate in candidates)
            {
                centre.Player.Show(candidate, animate: true);
                Sample(centre.Image, "warm centre");
            }
            var distinct = observations.Distinct().Select(sample => sample.Sample + "=" + sample.Width);
            Debug.Log("LOVEPLUS_SCHEDULE_ICON_LOAD: " + string.Join(", ", distinct));
            if (observations.Any(sample => sample.Width != 512))
                throw new InvalidOperationException("A mounted HD schedule rendered an original texture while loading.");
            LovePlusHighDefinitionUi.SetEnabled(false);
            if (centre.Image.mainTexture != centre.Image.sprite.texture)
                throw new InvalidOperationException("Disabling HD must select the original animation texture.");
            Debug.Log("LOVEPLUS_SCHEDULE_ICON_COLD_LOAD_OK");

            void Sample(LovePlusHighDefinitionUiImage image, string phase) =>
                observations.Add(($"{phase} {image.sprite.texture.name}", image.mainTexture.width));
        }

        private static (Func<Texture> Read, Texture First) CreateGraphic(Transform parent, string resource, bool hd)
        {
            var original = LovePlusResources.Load<Sprite>("LovePlusDemo/UI/" + resource);
            if (original == null) throw new InvalidDataException("Missing UI fixture " + resource);
            var host = new GameObject(resource, typeof(RectTransform));
            host.transform.SetParent(parent, false);
            var image = host.AddComponent<LovePlusHighDefinitionUiImage>();
            image.sprite = original;
            var raw = new GameObject(resource + " Raw", typeof(RectTransform));
            raw.transform.SetParent(parent, false);
            var rawImage = raw.AddComponent<LovePlusHighDefinitionUiRawImage>();
            rawImage.texture = original.texture;
            var first = image.mainTexture;
            if ((hd ? first.width <= original.texture.width : first != original.texture) || rawImage.mainTexture != first)
                throw new InvalidDataException($"{resource} first draw was {first.width}px, original {original.texture.width}px.");
            return (() => image.mainTexture == rawImage.mainTexture ? image.mainTexture : null, first);
        }

        private static (LovePlusStoryScheduleIconPlayer Player, LovePlusHighDefinitionUiImage Image) CreateIcon(string name, Transform parent)
        {
            var icon = new GameObject(name, typeof(RectTransform));
            icon.transform.SetParent(parent, false);
            var image = icon.AddComponent<LovePlusHighDefinitionUiImage>();
            var player = icon.AddComponent<LovePlusStoryScheduleIconPlayer>();
            player.Initialize(image);
            return (player, image);
        }
    }
}
