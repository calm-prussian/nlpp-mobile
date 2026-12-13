using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusModelSkinning
    {
        // The packaged glTF JOINTS_0/WEIGHTS_0 vectors contain four original
        // influences. glTFast VertexBufferBones normalizes only the first N
        // weights at import time when QualitySettings.skinWeights is below 4.
        // Raising renderer quality afterwards cannot undo that data mutation.
        public static void PrepareImport()
        {
            if ((int)QualitySettings.skinWeights < (int)SkinWeights.FourBones)
                QualitySettings.skinWeights = SkinWeights.FourBones;
        }

        public static void Configure(GameObject root)
        {
            PrepareImport();
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                renderer.quality = SkinQuality.Bone4;
        }
    }
}
