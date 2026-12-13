using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDebugOverlaySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = new GameObject("Acceptance Canvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = root.GetComponent<Canvas>();
                canvas.sortingOrder = 10;
                var safe = new GameObject("Safe Area", typeof(RectTransform));
                safe.transform.SetParent(root.transform, false);
                var page = new GameObject("Opaque Room", typeof(RectTransform), typeof(Image));
                page.transform.SetParent(root.transform, false);
                var create = typeof(LovePlusDemoBootstrap).GetMethod("CreateScenarioDebugOverlay",
                    BindingFlags.NonPublic | BindingFlags.Static);
                if (create == null) throw new InvalidOperationException("DEBUG has no overlay above sibling full-screen pages");
                var overlay = (GameObject)create.Invoke(null, new object[] { safe.transform, canvas });
                var overlayCanvas = overlay.GetComponent<Canvas>();
                if (overlay.transform.parent != safe.transform || overlayCanvas == null ||
                    !overlayCanvas.overrideSorting || overlayCanvas.sortingOrder <= canvas.sortingOrder ||
                    overlay.GetComponent<GraphicRaycaster>() == null)
                    throw new InvalidOperationException("DEBUG must retain safe-area layout but render and raycast above later root siblings");
                CheckFrameRateOverlay();
                Debug.Log("LOVEPLUS_DEBUG_OVERLAY_OK");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CheckFrameRateOverlay()
        {
            var host = new GameObject("FPS Acceptance Host");
            host.SetActive(false);
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            Canvas canvas = null;
            try
            {
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                var type = typeof(LovePlusDemoBootstrap);
                type.GetMethod("CreateCanvas", flags).Invoke(bootstrap, null);
                canvas = (Canvas)type.GetField("canvas", flags).GetValue(bootstrap);
                var safeArea = (RectTransform)type.GetField("safeAreaRoot", flags).GetValue(bootstrap);
                var fpsRoot = (RectTransform)safeArea.Find("Debug Frame Rate");
                var corner = new Vector2(1f, 0f);
                var overlay = fpsRoot != null ? fpsRoot.GetComponent<Canvas>() : null;
                var label = fpsRoot != null ? fpsRoot.GetComponentInChildren<Text>() : null;
                if (overlay == null || label == null || label.font == null || label.raycastTarget ||
                    fpsRoot.GetComponent<GraphicRaycaster>() != null || !overlay.overrideSorting ||
                    overlay.sortingOrder != short.MaxValue || fpsRoot.anchorMin != corner ||
                    fpsRoot.anchorMax != corner || fpsRoot.pivot != corner ||
                    fpsRoot.anchoredPosition.x >= 0 || fpsRoot.anchoredPosition.y <= 0)
                    throw new InvalidOperationException("FPS must draw inside the safe-area bottom-right without intercepting input");

                var sampler = fpsRoot.GetComponent("LovePlusDebugFrameRate");
                var sample = sampler.GetType().GetMethod("SampleFrame", flags);
                for (var i = 0; i < 49; i++) sample.Invoke(sampler, new object[] { .02 });
                sample.Invoke(sampler, new object[] { .08 });
                if (label.text != "47 FPS  |  max 80 ms")
                    throw new InvalidOperationException("FPS must include the slow frame in its average and report its full duration");
            }
            finally
            {
                if (canvas != null) UnityEngine.Object.DestroyImmediate(canvas.gameObject);
                UnityEngine.Object.DestroyImmediate(host);
            }
        }
    }
}
