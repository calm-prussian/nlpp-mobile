using System;
using System.IO;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverHomeAvailabilitySmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        public static void RunFromCommandLine()
        {
            var holder = new GameObject("Primary Home QA"); holder.SetActive(false);
            var canvasObject = new GameObject("Primary Home Canvas", typeof(RectTransform), typeof(Canvas));
            var previous = LovePlusHighDefinitionUi.Enabled;
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-primary-" + Guid.NewGuid().ToString("N"));
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(240, 530);
                Set(host, "canvas", canvas); Set(host, "safeAreaRoot", (RectTransform)canvasObject.transform);
                Set(host, "uiFont", LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 10, 1, LovePlusOriginalCalendarDateSeed.Id));
                persistent.Progression.OpeningProfile.SetRoomStyle(1); Set(host, "persistentSession", persistent);
                Call(host, "CreateLoverOriginalHome");
                var bar = Get(host, "loverHomePrimaryBar");
                var barType = bar.GetType();
                var shared = (LovePlusIconMenuItem)barType.GetField("SharedItem").GetValue(bar);
                var icon = shared.IconTransform.GetComponent<RawImage>();
                var text = shared.Label;
                var animator = (LovePlusMyroomButtonAnimator)barType.GetField("Animator").GetValue(bar);
                var before = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                Check("created", icon, text);
                foreach (var hd in new[] { false, true, false })
                {
                    LovePlusHighDefinitionUi.SetEnabled(hd);
                    foreach (var enabled in new[] { true, false, true })
                    {
                        Set(host, "loverHomeNativeActionsAvailable", enabled);
                        Call(host, "RefreshLoverHomeNativeAvailability", new DateTime(2026, 10, 30, 23, 27, 0));
                        foreach (var height in new[] { 1280, 1592 }) Capture(canvas, height, "schedule-" + hd + "-" + enabled);
                        if (animator.Interactable != enabled) throw new InvalidOperationException("Visual repair changed the native input gate.");
                        if (!enabled) animator.ConfirmForAutomation();
                        Check("refresh hd=" + hd + " enabled=" + enabled, icon, text);
                        animator.ResetVisual(); Check("reset", icon, text);
                        if (enabled) { animator.OnPointerDown(null); animator.OnPointerExit(null); Check("press/cancel", icon, text); }
                    }
                }
                var after = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, persistent.Revision, DateTimeOffset.UnixEpoch, persistent.StoryMode));
                if (before != after) throw new InvalidOperationException("Home presentation or blocked click changed game state.");
                Debug.Log("LOVEPLUS_LOVER_HOME_AVAILABILITY_OK real refresh, disable/enable, press/cancel, blocked input, source unchanged, original/HD two ratios");
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previous);
                UnityEngine.Object.DestroyImmediate(canvasObject); UnityEngine.Object.DestroyImmediate(holder);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }
        private static void Check(string phase, RawImage icon, Text text)
        {
            if (icon.texture == null || string.IsNullOrEmpty(text.text) ||
                !icon.gameObject.activeInHierarchy || !text.gameObject.activeInHierarchy ||
                icon.color.a < .1f || text.color.a < .1f || icon.rectTransform.rect.width < 1)
                throw new InvalidOperationException("Shared Home content disappeared after " + phase);
        }
        private static void Capture(Canvas canvas, int height, string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            typeof(LovePlusLoverHomeHeaderSmokeTest).GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { canvas, height, "primary-" + name });
        }
        private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static void Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
    }
}
