using System;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Checks the actual ordinary-dialogue panes, never their transparent layout canvases.</summary>
    public static class LovePlusOrdinaryEyesGeometrySmokeTest
    {
        public static float Verify(LovePlusDemoBootstrap bootstrap)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            T Read<T>(string name) => (T)typeof(LovePlusDemoBootstrap).GetField(name, flags).GetValue(bootstrap);
            var eyes = Read<GameObject>("ordinaryDialogueEyesRoot");
            var camera = Read<Button>("storyPhotographyButton");
            var canvas = Read<Canvas>("canvas");
            if (eyes?.activeInHierarchy != true || camera?.gameObject.activeInHierarchy != true ||
                camera.targetGraphic?.isActiveAndEnabled != true)
                throw new InvalidOperationException("Ordinary eyes and the real HD camera entrance must both be visible for alignment coverage.");

            var pictures = eyes.GetComponentsInChildren<Graphic>()
                .Where(graphic => graphic.isActiveAndEnabled && graphic.color.a > .001f).ToArray();
            if (pictures.Length == 0 || pictures.Any(graphic => graphic.raycastTarget))
                throw new InvalidOperationException("The ordinary indicator has no visible non-interactive picture panes.");
            var bottom = float.PositiveInfinity;
            var top = float.NegativeInfinity;
            foreach (var picture in pictures)
            {
                // Pixel-adjusted picture geometry is at most 60x44 before the
                // .55 portrait scale. RootPane's 320x240/240x400 is excluded.
                var rect = picture.GetPixelAdjustedRect();
                foreach (var point in new[] { rect.min, rect.max })
                {
                    var y = canvas.transform.InverseTransformPoint(picture.rectTransform.TransformPoint(point)).y;
                    bottom = Mathf.Min(bottom, y);
                    top = Mathf.Max(top, y);
                }
            }
            var button = camera.targetGraphic;
            var cameraCenter = canvas.transform.InverseTransformPoint(
                button.rectTransform.TransformPoint(button.GetPixelAdjustedRect().center)).y;
            var delta = Mathf.Abs((bottom + top) * .5f - cameraCenter);
            if (delta > .05f)
                throw new InvalidOperationException("Ordinary eyes/crowd and camera visual centers differ: " +
                    delta + " design units; eyes=" + ((bottom + top) * .5f) + ", camera=" + cameraCenter);
            return delta;
        }
    }
}
