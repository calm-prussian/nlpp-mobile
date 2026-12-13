using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusQuestRewardUiSmokeTest
    {
        public static void RunFromCommandLine()
        {
            const BindingFlags privateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
            var output = Path.GetFullPath("build/friend-quest-outing-command-completion-20261117");
            var saveRoot = Path.Combine(output, "ui-fixture-" + Guid.NewGuid().ToString("N"));
            var holder = new GameObject("Isolated ToDo reward host");
            holder.SetActive(false);
            var canvasRoot = new GameObject("ToDo reward canvas", typeof(Canvas));
            var cameraRoot = new GameObject("ToDo reward camera", typeof(Camera));
            var target = new RenderTexture(720, 1278, 24);
            var pixels = new Texture2D(720, 1278, TextureFormat.RGBA32, false);
            var previousTarget = RenderTexture.active;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(saveRoot), "fixture",
                    () => new DateTime(2026, 11, 17));
                LovePlusQuestCommands.SetPendingRewardMask(session.ScenarioState, 0x3fu);
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", privateInstance).SetValue(host, session);
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                typeof(LovePlusDemoBootstrap).GetField("uiFont", privateInstance).SetValue(host, font);
                var canvas = canvasRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 426);
                canvasRoot.AddComponent<Image>().color = new Color(.92f, .95f, .97f);
                var camera = cameraRoot.GetComponent<Camera>();
                camera.enabled = false;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.orthographicSize = 213;
                camera.clearFlags = CameraClearFlags.SolidColor;
                canvas.worldCamera = camera;
                var show = typeof(LovePlusDemoBootstrap).GetMethod("ShowQuestRewardNotice", privateInstance);
                if (!(bool)show.Invoke(host, new object[] { canvasRoot, null }))
                    throw new InvalidOperationException("The pending rewards must open the existing information dialog.");
                var dialog = canvasRoot.GetComponentInChildren<LovePlusInformationDialog>();
                var labels = dialog.GetComponentsInChildren<Text>().Select(label => label.text).ToArray();
                if (!labels.Any(label => label.Contains("25、50、100、200、400、500")) || !labels.Contains("确定") ||
                    dialog.GetComponentsInChildren<Button>().Length != 1 ||
                    LovePlusQuestCommands.PendingRewardMask(session.ScenarioState) != 0x3fu)
                    throw new InvalidOperationException("Reward notice labels or presentation state differ.");
                Canvas.ForceUpdateCanvases();
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1278), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory(output);
                File.WriteAllBytes(Path.Combine(output, "quest-reward-notice.png"), pixels.EncodeToPNG());
                Debug.Log("LOVEPLUS_QUEST_REWARD_UI_OK existing information dialog with six thresholds");
            }
            finally
            {
                RenderTexture.active = previousTarget;
                Object.DestroyImmediate(cameraRoot);
                Object.DestroyImmediate(canvasRoot);
                Object.DestroyImmediate(holder);
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}
