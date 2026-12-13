using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSuntanMaterialSmokeTest
    {
        [MenuItem("LovePlus/Demo/Run Suntan Material Smoke Test")]
        public static void Run()
        {
            var root = new GameObject("LovePlus suntan material smoke");
            var materials = new List<Material>();
            var textures = new List<Texture2D>();
            try
            {
                for (var girl = 0; girl < 3; girl++)
                for (var usage = 0; usage < 4; usage++)
                {
                    var shader = Shader.Find(usage == 2 ? "LovePlus/Character Unlit Face Overlay" : "LovePlus/Character Unlit Cutout");
                    Require(shader != null, "Native material shader is unavailable");
                    var material = AddRenderer(root, shader, $"girl {girl} usage {usage}",
                        "No_texture_name_skin_heuristic", materials, textures);
                    material.SetOverrideTag("LovePlusConstant0Usage", usage.ToString());
                    material.SetOverrideTag("LovePlusStoryGirl", girl.ToString());
                    var property = usage == 2 ? "_FaceConstant0" : usage == 3 ? "_NativeConstant0" : "_Color";
                    foreach (var level in new uint[] { 0, 1, 3 })
                    {
                        LovePlus.Models.LovePlusNativeMaterialState.Apply(material, level == 0 ? 0u : 1u, level);
                        var expected = usage == 0 ? Color.white :
                            LovePlus.Models.LovePlusNativeMaterialState.Constant0(girl, level == 0 ? 0u : 1u, level);
                        Require(ColorClose(material.GetColor(property), expected),
                            $"Original constant-0 routing failed: girl={girl}, usage={usage}, level={level}");
                    }
                    LovePlus.Models.LovePlusNativeMaterialState.Apply(material, 0, null);
                    Require(ColorClose(material.GetColor(property), usage == 0 ? Color.white :
                        LovePlus.Models.LovePlusNativeMaterialState.Constant0(girl, 0, null)),
                        "Original level-zero palette did not restore");
                }

                var controller = root.AddComponent<
                    LovePlusFashionPresentationController>();
                for (uint girl = 0; girl < 3; girl++)
                {
                    controller.SetSuntan(1, null, girl);
                    var defaultState = controller.CaptureState(girl);
                    Require(
                        defaultState.SuntanMode == 1 &&
                        defaultState.SuntanStrength == 1,
                        $"Girl {girl} did not apply the native default level 1.");

                    controller.SetSuntan(1, 9, girl);
                    var clampedState = controller.CaptureState(girl);
                    Require(
                        clampedState.SuntanMode == 1 &&
                        clampedState.SuntanStrength == 3,
                        $"Girl {girl} did not clamp suntan level to 3.");

                    controller.SetSuntan(0xff, null, girl);
                    var preservedState = controller.CaptureState(girl);
                    Require(
                        preservedState.SuntanMode == uint.MaxValue &&
                        preservedState.SuntanStrength == 0,
                        $"Girl {girl} did not retain the signed owner mode. Saved-mode resolution belongs to the command handler.");

                    controller.SetSuntan(0, null, girl);
                    var resetState = controller.CaptureState(girl);
                    Require(
                        resetState.SuntanMode == 0 &&
                        resetState.SuntanStrength == 0,
                        $"Girl {girl} did not reset suntan to 0/0.");
                }

                Debug.Log(
                    "LOVEPLUS_SUNTAN_MATERIAL_SMOKE_COMPLETE: " +
                    "manaka/rinko/nene state plus face, hand, and leg " +
                    "materials passed");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                foreach (var material in materials)
                {
                    UnityEngine.Object.DestroyImmediate(material);
                }
                foreach (var texture in textures)
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
        }

        public static void RunFromCommandLine()
        {
            Run();
            EditorApplication.Exit(0);
        }

        private static Material AddRenderer(
            GameObject root,
            Shader shader,
            string name,
            string textureName,
            ICollection<Material> materials,
            ICollection<Texture2D> textures)
        {
            var child = new GameObject(name);
            child.transform.SetParent(root.transform, false);
            var renderer = child.AddComponent<MeshRenderer>();
            var texture = new Texture2D(1, 1)
            {
                name = textureName,
            };
            texture.SetPixel(0, 0, Color.white);
            texture.Apply();
            var material = new Material(shader)
            {
                name = name,
                mainTexture = texture,
                color = Color.white,
            };
            renderer.sharedMaterial = material;
            materials.Add(material);
            textures.Add(texture);
            return material;
        }

        private static bool ColorClose(Color left, Color right) =>
            Mathf.Abs(left.r - right.r) < 0.001f &&
            Mathf.Abs(left.g - right.g) < 0.001f &&
            Mathf.Abs(left.b - right.b) < 0.001f &&
            Mathf.Abs(left.a - right.a) < 0.001f;

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }
    }
}
