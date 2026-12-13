using System.Collections.Generic;
using UnityEngine;

namespace LovePlus.Models
{
    public sealed class LovePlusNativeFaceColorController : MonoBehaviour
    {
        private readonly List<Material> materials = new List<Material>();
        private readonly List<Material> highlightMaterials = new List<Material>();
        private readonly List<Vector4> constants = new List<Vector4>(6);
        private LovePlusNativeGazeState state;
        private Vector4 previous;
        private bool published;
        private int previousHighlight = -1;

        public static void Bind(GameObject root, Material material)
        {
            var controller = root.GetComponent<LovePlusNativeFaceColorController>() ??
                root.AddComponent<LovePlusNativeFaceColorController>();
            if (!controller.materials.Contains(material)) controller.materials.Add(material);
            controller.published = false;
            controller.Publish();
        }

        // Native 0x223ddc..0x223ef0 writes Manaka/Nene eye highlight TEV Constant 4.
        public static void BindBlinkHighlight(GameObject root, Material material)
        {
            var controller = root.GetComponent<LovePlusNativeFaceColorController>() ??
                root.AddComponent<LovePlusNativeFaceColorController>();
            if (!controller.highlightMaterials.Contains(material)) controller.highlightMaterials.Add(material);
            controller.previousHighlight = -1;
            controller.PublishHighlight();
        }

        public void UseState(LovePlusNativeGazeState value)
        {
            Release();
            state = value;
            if (state != null)
            {
                state.FaceColorSampled += Publish;
                state.BlinkSampled += PublishHighlight;
            }
            published = false;
            previousHighlight = -1;
            Publish();
            PublishHighlight();
        }

        private void Publish()
        {
            if (materials.Count == 0) return;
            var color = (state?.FaceColor ?? new LovePlusNativeFaceColorState()).Constant;
            if (published && previous == color) return;
            foreach (var material in materials)
            {
                if (material == null) continue;
                // Preserve other constant owners (skin, hair, eye MANM, blink highlight).
                material.GetVectorArray("_NativeTevConstants", constants);
                constants[2] = color;
                material.SetVectorArray("_NativeTevConstants", constants);
            }
            previous = color;
            published = true;
        }

        private void PublishHighlight()
        {
            if (highlightMaterials.Count == 0 || state == null) return;
            var highlight = state.Blink.HighlightState;
            if (!highlight.HasValue || highlight.Value == previousHighlight) return;
            var color = LovePlusNativeBlinkState.HighlightConstant(highlight.Value);
            foreach (var material in highlightMaterials)
            {
                if (material == null) continue;
                material.GetVectorArray("_NativeTevConstants", constants);
                if (constants.Count < 5) continue;
                constants[4] = color;
                material.SetVectorArray("_NativeTevConstants", constants);
            }
            previousHighlight = highlight.Value;
        }

        public void Release()
        {
            if (state != null)
            {
                state.FaceColorSampled -= Publish;
                state.BlinkSampled -= PublishHighlight;
            }
            state = null;
        }
        private void OnDestroy() => Release();
    }
}
