using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace LovePlus.Models
{
    /// <summary>Warm only encountered native shaders with their real vertex declaration.</summary>
    public static class LovePlusNativeShaderPreparation
    {
        private static readonly Dictionary<Shader, HashSet<string>> Warmed = new Dictionary<Shader, HashSet<string>>();
        private static readonly HashSet<string> OffscreenWarmedPipelines = new HashSet<string>(StringComparer.Ordinal);
        private static RenderTexture warmupTarget;
        private static CommandBuffer warmupCommandBuffer;
        private static readonly Matrix4x4 WarmupView = Matrix4x4.TRS(new Vector3(0f, 0f, -2f), Quaternion.identity, Vector3.one).inverse;
        private static readonly Matrix4x4 WarmupProjection = Matrix4x4.Perspective(45f, 1f, 0.1f, 10f);

        private static Mesh ResolveMesh(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned) return skinned.sharedMesh;
            return renderer != null ? renderer.GetComponent<MeshFilter>()?.sharedMesh : null;
        }

        public static Task<bool> PrepareAsync(IEnumerable<SkinnedMeshRenderer> renderers, CancellationToken token) =>
            PrepareAsync((IEnumerable<Renderer>)renderers, token);

        public static async Task<bool> PrepareAsync(IEnumerable<Renderer> renderers, CancellationToken token)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || renderers == null) return false;
            var warmed = false;
            foreach (var renderer in renderers)
            {
                token.ThrowIfCancellationRequested();
                if (renderer == null || !renderer.enabled) continue;
                var mesh = ResolveMesh(renderer);
                if (mesh == null) continue;
                var declaration = mesh.GetVertexAttributes();
                var layout = string.Join(";", declaration.Select(attribute =>
                    $"{attribute.attribute}:{attribute.format}:{attribute.dimension}:{attribute.stream}"));
                foreach (var material in renderer.sharedMaterials)
                {
                    token.ThrowIfCancellationRequested();
                    var shader = material == null ? null : material.shader;
                    if (shader == null || !shader.name.StartsWith("LovePlus/Character Unlit", StringComparison.Ordinal)) continue;
                    var keywords = material.shaderKeywords.Concat(new[] { "FOG_LINEAR", "FOG_EXP", "FOG_EXP2" }
                        .Where(Shader.IsKeywordEnabled)).Distinct().OrderBy(value => value, StringComparer.Ordinal).ToArray();
                    var key = layout + "|" + string.Join(";", keywords);
                    if (!Warmed.TryGetValue(shader, out var entries)) Warmed.Add(shader, entries = new HashSet<string>());
                    if (entries.Contains(key)) continue;
                    // Yield between driver compilations; a single driver call
                    // is synchronous and cannot be made preemptible here.
                    await Task.Yield();
                    token.ThrowIfCancellationRequested();
                    var collection = new ShaderVariantCollection();
                    try
                    {
                        collection.Add(new ShaderVariantCollection.ShaderVariant(shader, PassType.Normal, keywords));
                        var timing = LovePlusModelLoadTiming.Start();
                        ShaderWarmup.WarmupShaderFromCollection(collection, shader,
                            new ShaderWarmupSetup { vdecl = declaration });
                        LovePlusModelLoadTiming.Mark(timing, "native-shader/prepare/" + shader.name);
                        entries.Add(key);
                        warmed = true;
                    }
                    finally
                    {
                        if (Application.isPlaying) UnityEngine.Object.Destroy(collection);
                        else UnityEngine.Object.DestroyImmediate(collection);
                    }
                }
            }
            WarmupOffscreenRender(renderers);
            return warmed;
        }

        /// <summary>
        /// Draws each newly-seen mesh/material combination once into a tiny offscreen
        /// RenderTexture using its finalized keywords and render queue so VBO/IBO upload
        /// and Vulkan/GLES PSO compilation happen before the object becomes visible.
        /// </summary>
        public static void WarmupOffscreenRender(IEnumerable<Renderer> renderers)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || renderers == null) return;
            var pendingDraws = new List<(Mesh mesh, Material material, int submesh)>();
            foreach (var renderer in renderers)
            {
                if (renderer == null || !renderer.enabled) continue;
                var mesh = ResolveMesh(renderer);
                if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount == 0) continue;
                var materials = renderer.sharedMaterials;
                if (materials == null || materials.Length == 0) continue;
                var layoutKey = $"{mesh.vertexAttributeCount}:{(int)mesh.indexFormat}";
                for (var submesh = 0; submesh < materials.Length && submesh < mesh.subMeshCount; submesh++)
                {
                    var material = materials[submesh];
                    if (material == null || material.shader == null) continue;
                    var keywords = material.shaderKeywords;
                    var keywordKey = keywords != null && keywords.Length > 0
                        ? string.Join(";", keywords.OrderBy(value => value, StringComparer.Ordinal))
                        : string.Empty;
                    // GPU PSO state depends on vertex layout + shader + renderQueue + keywords,
                    // never on per-outfit Mesh instance IDs.
                    var pipelineKey = $"{layoutKey}:{material.shader.GetInstanceID()}:{material.renderQueue}:{keywordKey}";
                    if (OffscreenWarmedPipelines.Add(pipelineKey))
                    {
                        pendingDraws.Add((mesh, material, submesh));
                    }
                }
            }
            if (pendingDraws.Count == 0) return;

            var timing = LovePlusModelLoadTiming.Start();
            if (warmupTarget == null || !warmupTarget.IsCreated())
            {
                warmupTarget = new RenderTexture(4, 4, 16, RenderTextureFormat.ARGB32)
                {
                    name = "LovePlus Shader Warmup RT",
                    hideFlags = HideFlags.HideAndDontSave
                };
                warmupTarget.Create();
            }
            warmupCommandBuffer ??= new CommandBuffer { name = "LovePlus Offscreen Shader Warmup" };
            warmupCommandBuffer.Clear();
            warmupCommandBuffer.SetRenderTarget(warmupTarget);
            warmupCommandBuffer.ClearRenderTarget(true, true, Color.clear);
            warmupCommandBuffer.SetViewProjectionMatrices(WarmupView, WarmupProjection);
            for (var i = 0; i < pendingDraws.Count; i++)
            {
                var draw = pendingDraws[i];
                warmupCommandBuffer.DrawMesh(draw.mesh, Matrix4x4.identity, draw.material, draw.submesh, 0);
            }
            Graphics.ExecuteCommandBuffer(warmupCommandBuffer);
            warmupCommandBuffer.Clear();
            LovePlusModelLoadTiming.Mark(timing, $"native-shader/offscreen-warmup/{pendingDraws.Count}");
        }

        public static void ClearWarmupResources()
        {
            if (warmupCommandBuffer != null)
            {
                warmupCommandBuffer.Dispose();
                warmupCommandBuffer = null;
            }
            if (warmupTarget != null)
            {
                warmupTarget.Release();
                if (Application.isPlaying) UnityEngine.Object.Destroy(warmupTarget);
                else UnityEngine.Object.DestroyImmediate(warmupTarget);
                warmupTarget = null;
            }
        }
    }
}
