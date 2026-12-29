using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Models;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCharacterDrawSubmission
    {
        // Only the existing character submission owner tree. The caller must
        // combine separately published scene9 auxiliaries using their real order.
        public IReadOnlyList<LovePlusPhotographySceneDepth.Draw> PhotographyDraws(
            out Vector4 nativeRange, out Vector4 nativeEyePlane,
            Transform auxiliaryTransform = null, IReadOnlyList<Renderer> auxiliaryDraws = null)
        {
            if (camera == null || owners.Length == 0)
                throw new InvalidOperationException("摄影缺少已发布的人物绘制状态。");
            suppressRegularOutline = true;
            BeforeCamera(camera);
            try
            {
                var material = savedClips.Keys.FirstOrDefault();
                if (material == null)
                    throw new InvalidOperationException("摄影没有可用的人物相机裁切范围。");
                nativeRange = material.GetVector("_NativeCharacterClipRange");
                nativeEyePlane = material.GetVector("_NativeCharacterClipPlane");
                if (nativeRange.z == 0 || nativeRange.x <= 0 || nativeRange.y <= nativeRange.x)
                    throw new InvalidOperationException("摄影未绑定原人物相机。");
                var order = LastOwnerOrder;
                if (auxiliaryDraws != null && auxiliaryDraws.Count > 0)
                {
                    if (auxiliaryTransform == null) throw new InvalidOperationException("摄影房间绘制缺少原独立宿主。");
                    var queue = owners.Select(owner => new LovePlusNativeSceneQueue.Owner
                    {
                        Parent = owner.Parent, CameraPriority = true, WorldPosition = owner.Transform.position
                    }).ToArray();
                    var roots = Enumerable.Range(0, owners.Length).Where(index => owners[index].Parent < 0)
                        .Select(index => new LovePlusNativeSceneQueue.Visit(0, index)).ToArray();
                    var auxiliary = new LovePlusNativeSceneQueue.Owner
                    { Parent = -1, CameraPriority = true, WorldPosition = auxiliaryTransform.position };
                    if (!LovePlusPhotographySceneMerge.TryResolve(queue, roots, auxiliary, camera.transform.position,
                        out order, out var candidates))
                        throw new InvalidOperationException("摄影宿主的原绘制顺序无法唯一确定。");
                }
                var result = new List<LovePlusPhotographySceneDepth.Draw>();
                foreach (var index in order)
                foreach (var renderer in index == owners.Length ? auxiliaryDraws : draws[index])
                {
                    if (renderer == null || !renderer.enabled || renderer.forceRenderingOff ||
                        !renderer.gameObject.activeInHierarchy || (index != owners.Length && (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0))
                        continue;
                    var original = renderer.sharedMaterial;
                    var depthShader = DepthShader(original.shader.name);
                    result.Add(new LovePlusPhotographySceneDepth.Draw(renderer, 0, original, depthShader));
                }
                return result;
            }
            finally { suppressRegularOutline = false; Restore(); }
        }

        internal static bool TryGetDepthShader(Shader original, out Shader depthShader)
        {
            depthShader = null;
            if (original == null) return false;
            string asset;
            switch (original.name)
            {
                case "LovePlus/Character Unlit Cutout": asset = "CharacterUnlitPhotographyDepth"; break;
                case "LovePlus/Character Unlit Eye": asset = "CharacterUnlitEyePhotographyDepth"; break;
                case "LovePlus/Character Unlit Hair": asset = "CharacterUnlitHairPhotographyDepth"; break;
                case "LovePlus/Character Unlit Face Overlay": asset = "CharacterUnlitFaceOverlayPhotographyDepth"; break;
                default: return false;
            }
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + asset);
            if (shader == null || !shader.isSupported) return false;
            depthShader = shader;
            return true;
        }

        private static Shader DepthShader(string original)
        {
            string asset;
            switch (original)
            {
                case "LovePlus/Character Unlit Cutout": asset = "CharacterUnlitPhotographyDepth"; break;
                case "LovePlus/Character Unlit Eye": asset = "CharacterUnlitEyePhotographyDepth"; break;
                case "LovePlus/Character Unlit Hair": asset = "CharacterUnlitHairPhotographyDepth"; break;
                case "LovePlus/Character Unlit Face Overlay": asset = "CharacterUnlitFaceOverlayPhotographyDepth"; break;
                default: throw new InvalidDataException("摄影未恢复此原材质的深度通道：" + original);
            }
            var shader = LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + asset);
            if (shader == null || !shader.isSupported)
                throw new InvalidDataException("摄影深度着色器不可用：" + asset);
            return shader;
        }
    }
}
