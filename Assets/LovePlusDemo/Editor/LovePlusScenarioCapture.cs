using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Render the actual world camera and UI separately in batch mode.
    /// UI-only Home captures must not render default-layer actors with their own camera.</summary>
    public static class LovePlusScenarioCapture
    {
        public static void Capture(LovePlusDemoBootstrap host, string folder, string name, int width, int height,
            System.Action<Camera> inspect = null, System.Action verify = null, System.Action reflow = null)
        {
            T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(host);
            var canvas = Get<Canvas>("canvas"); var world = Get<Camera>("worldCamera");
            var presentation = Get<LovePlusCameraPresentationController>("cameraPresentation");
            var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera; var oldPlane = canvas.planeDistance;
            var oldActive = RenderTexture.active; var oldTarget = world.targetTexture; var oldAspect = world.aspect;
            var oldMask = world.cullingMask;
            Transform[] objects = null;
            int[] layers = null;
            var target = new RenderTexture(width, height, 24);
            // Native face materials use framebuffer alpha as a TEV mask.
            // The composed screen is opaque, so export only its displayed RGB.
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var cameraHost = new GameObject("Scenario UI Capture", typeof(Camera)); var camera = cameraHost.GetComponent<Camera>();
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.Depth; camera.cullingMask = 1 << 31;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                typeof(LovePlusDemoBootstrap).GetMethod("UpdateTitleFullscreenLayout",
                    BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, null);
                Canvas.ForceUpdateCanvases();
                reflow?.Invoke();
                // Resizing may create UI graphics. Isolate the final hierarchy,
                // preserving each object's own layer for success and failure.
                objects = canvas.GetComponentsInChildren<Transform>(true);
                layers = objects.Select(value => value.gameObject.layer).ToArray();
                foreach (var item in objects) item.gameObject.layer = 31;
                verify?.Invoke();
                world.targetTexture = target; world.aspect = (float)width / height; presentation.RefreshViewport(); background?.RefreshViewport();
                world.cullingMask &= ~(1 << 31); inspect?.Invoke(world); world.Render(); camera.Render();
                RenderTexture.active = target; pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                try
                {
                    world.targetTexture = oldTarget; world.aspect = oldAspect; presentation.RefreshViewport(); background?.RefreshViewport(); world.cullingMask = oldMask;
                    if (objects != null)
                        for (var index = 0; index < objects.Length; index++)
                            if (objects[index] != null) objects[index].gameObject.layer = layers[index];
                    canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                    canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                    Canvas.ForceUpdateCanvases();
                    typeof(LovePlusDemoBootstrap).GetMethod("UpdateTitleFullscreenLayout",
                        BindingFlags.Instance | BindingFlags.NonPublic).Invoke(host, null);
                }
                finally
                {
                    RenderTexture.active = oldActive; camera.targetTexture = null; target.Release();
                    Object.DestroyImmediate(cameraHost); Object.DestroyImmediate(target); Object.DestroyImmediate(pixels);
                }
            }
        }
    }
}
