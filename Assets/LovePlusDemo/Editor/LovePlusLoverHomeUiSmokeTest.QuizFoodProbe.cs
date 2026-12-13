using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo.Editor
{
    //Opt-in bounded diagnostic. It stops at the held meal dialogue and does not
    //claim a completed quiz. No renderer or command buffer survives this call.
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static void ProbeQuizFoodOcclusion(Camera camera)
        {
            var target = camera.targetTexture;
            var previous = RenderTexture.active;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var clear = new CommandBuffer { name = "QA scene9 depth boundary" };
            Color32 Sample()
            {
                camera.Render(); RenderTexture.active = target;
                pixel.ReadPixels(new Rect(target.width * .2f, target.height * .6f, 1, 1), 0, 0);pixel.Apply();
                return pixel.GetPixels32()[0];
            }
            string PathOf(Transform value) => value.parent == null ? value.name : PathOf(value.parent) + "/" + value.name;
            try
            {
                var before = Sample();
                var rows = new System.Collections.Generic.List<object>();
                foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>().Where(value =>
                    value.enabled && value.gameObject.activeInHierarchy && !value.forceRenderingOff &&
                    (camera.cullingMask & 1 << value.gameObject.layer) != 0))
                {
                    Color32 after;
                    try { renderer.forceRenderingOff = true; after = Sample(); }
                    finally { renderer.forceRenderingOff = false; }
                    var difference = Math.Abs(before.r - after.r) + Math.Abs(before.g - after.g) + Math.Abs(before.b - after.b);
                    if (difference > 3) rows.Add(new { path = PathOf(renderer.transform), difference,
                        color = new[] { (int)after.r, after.g, after.b }, materials = renderer.sharedMaterials.Select(value =>
                            new { value.name, shader = value.shader.name, cull = value.GetFloat("_NativeCull"), value.renderQueue }).ToArray() });
                }
                clear.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                clear.ClearRenderTarget(true, false, Color.clear, 1);
                camera.AddCommandBuffer(CameraEvent.BeforeForwardAlpha, clear);
                try { camera.Render(); ReadQuizPhoto(target, "quiz-food-with-scene9-clear"); }
                finally { camera.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha, clear); }
                File.WriteAllText(System.IO.Path.Combine(output, "food-occlusion.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                    { sample = new[] { (int)before.r, before.g, before.b }, rows }, Newtonsoft.Json.Formatting.Indented));
            }
            finally
            {
                RenderTexture.active = previous; clear.Release(); UnityEngine.Object.DestroyImmediate(pixel);
            }
        }
    }
}
