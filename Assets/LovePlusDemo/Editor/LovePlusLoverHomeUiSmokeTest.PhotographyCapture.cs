using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static void CapturePhotographyView(string name)
        {
            // ScreenCapture has no backbuffer in batch mode. Render the actual
            // heroine camera, then the existing UI on the same portrait target.
            var canvas = Get<Canvas>("canvas");
            var world = Get<Camera>("worldCamera");
            var oldMode = canvas.renderMode; var oldCamera = canvas.worldCamera;
            var oldPlane = canvas.planeDistance; var oldActive = RenderTexture.active;
            var oldTarget = world.targetTexture; var oldAspect = world.aspect;
            var oldWorldMask = world.cullingMask;
            var uiObjects = canvas.GetComponentsInChildren<Transform>(true);
            var uiLayers = uiObjects.Select(value => value.gameObject.layer).ToArray();
            foreach (var height in new[] { 1280, 1592 })
            {
            var target = new RenderTexture(720, height, 24);
            var pixels = new Texture2D(720, height, TextureFormat.RGBA32, false);
            var cameraHost = new GameObject("Ordinary UI capture", typeof(Camera));
            var camera = cameraHost.GetComponent<Camera>();
            try
            {
                camera.enabled = false; camera.targetTexture = target;
                camera.clearFlags = CameraClearFlags.Depth;
                // External heroine renderers can remain on default layer0;
                // isolate only this capture's Canvas to avoid a second model
                // rendered with the UI camera's unrelated perspective.
                camera.cullingMask = 1 << 31;
                foreach (var item in uiObjects) item.gameObject.layer = 31;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1;
                canvas.GetComponent<CanvasScaler>().SendMessage("Update", SendMessageOptions.DontRequireReceiver);
                Canvas.ForceUpdateCanvases();
                world.targetTexture = target; world.aspect = 720f / height;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask &= ~(1 << 31);
                world.Render(); camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, height), 0, 0); pixels.Apply();
                File.WriteAllBytes(Path.Combine(output, name + "-" + height + ".png"), pixels.EncodeToPNG());
            }
            finally
            {
                world.targetTexture = oldTarget; world.aspect = oldAspect;
                Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
                world.cullingMask = oldWorldMask;
                for (var index = 0; index < uiObjects.Length; index++) uiObjects[index].gameObject.layer = uiLayers[index];
                canvas.renderMode = oldMode; canvas.worldCamera = oldCamera; canvas.planeDistance = oldPlane;
                RenderTexture.active = oldActive; camera.targetTexture = null;
                target.Release(); UnityEngine.Object.DestroyImmediate(cameraHost);
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
            }
        }
    }
}
