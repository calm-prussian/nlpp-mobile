using UnityEngine;
using UnityEngine.Rendering;

namespace LovePlus.Demo
{
    // Keep input, layout and camera queries in screen coordinates. Only redirect the
    // full-screen world camera after gameplay updates, before the built-in render loop.
    [DefaultExecutionOrder(30000)]
    [RequireComponent(typeof(Camera))]
    public sealed class LovePlusWorldResolution : MonoBehaviour
    {
        public static int CurrentResolutionPercent { get; private set; } = 100;
        public static int CurrentWorldSamples { get; private set; } = 1;
        public static event System.Action GraphicsScaleChanged;

        public static void SetGlobalQuality(int resolutionPercent, int worldSamples)
        {
            var clampedPercent = LovePlusGameSettingsState.ValidScale(resolutionPercent) ? resolutionPercent : 100;
            var clampedSamples = (worldSamples == 2 || worldSamples == 4) ? worldSamples : 1;
            if (CurrentResolutionPercent == clampedPercent && CurrentWorldSamples == clampedSamples)
                return;
            CurrentResolutionPercent = clampedPercent;
            CurrentWorldSamples = clampedSamples;
            GraphicsScaleChanged?.Invoke();
        }

        internal static int SupportedSamples(RenderTextureDescriptor desc, int requested)
        {
            if (requested <= 1) return 1;
            desc.msaaSamples = requested;
            int supported = SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc);
            return supported > 0 && supported <= requested ? supported : 1;
        }

        internal static string SampleLabel(int requested, int active) =>
            requested == active ? $"AA{active}x" : $"AA{requested}x→{active}x";

        private Camera world;
        private Camera output;
        private RenderTexture surface;
        private CommandBuffer present;
        private int samples = 1;
        internal int ActiveSamples => ActiveSize == Vector2Int.zero ? 1 : surface.antiAliasing;
        private bool originalMSAA, redirected;
        private int percent = 100;
        internal Vector2Int ActiveSize => output != null && output.enabled && surface != null && surface.IsCreated()
            ? new Vector2Int(surface.width, surface.height) : Vector2Int.zero;

        public void Initialize(Camera source)
        {
            world = source;
            output = GetComponent<Camera>();
            output.enabled = false;
            output.clearFlags = CameraClearFlags.Nothing;
            output.cullingMask = 0;
            output.useOcclusionCulling = false;
            output.allowHDR = false;
            output.allowMSAA = false;
            output.depth = source.depth + 1f;
            LovePlus.Models.LovePlusNativeLighting.IgnoreCamera(output);
        }

        public void Configure(int value, int requestedSamples)
        {
            percent = LovePlusGameSettingsState.ValidScale(value) ? value : 100;
            if (requestedSamples != samples) ReleaseSurface();
            samples = requestedSamples;
            enabled = percent < 100 || samples > 1;
        }

        private void LateUpdate()
        {
            RestoreWorld();
            if (world == null || !world.isActiveAndEnabled || world.targetTexture != null ||
                world.rect != new Rect(0, 0, 1, 1) || world.pixelWidth < 2 || world.pixelHeight < 2)
            {
                output.enabled = false;
                return;
            }

            int width = Mathf.RoundToInt(world.pixelWidth * percent / 100f);
            int height = Mathf.RoundToInt(world.pixelHeight * percent / 100f);
            if (surface == null || surface.width != width || surface.height != height || !surface.IsCreated())
            {
                ReleaseSurface();
                var desc = new RenderTextureDescriptor(width, height, RenderTextureFormat.Default, 24);
                int supported = SupportedSamples(desc, samples);
                desc.msaaSamples = supported;
                if (Application.isMobilePlatform && !Application.isEditor)
                {
                    // Keep depth/stencil and multisample buffers in on-chip TBDR tile memory on Metal/Vulkan;
                    // only the resolved 1x color buffer is blitted to the display camera target.
                    desc.memoryless = supported > 1
                        ? (RenderTextureMemoryless.Depth | RenderTextureMemoryless.MSAA)
                        : RenderTextureMemoryless.Depth;
                }
                surface = new RenderTexture(desc)
                {
                    name = "Scaled World",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                if (!surface.Create())
                {
                    Debug.LogWarning("World render texture unavailable. Using native resolution.");
                    enabled = false;
                    return;
                }
                Debug.Log($"World MSAA {SystemInfo.graphicsDeviceType} requested={samples} supported={supported} texture={surface.antiAliasing}");
                present = new CommandBuffer { name = "Upscale World Before Overlay UI" };
                present.Blit(surface, BuiltinRenderTextureType.CameraTarget);
                output.AddCommandBuffer(CameraEvent.AfterEverything, present);
            }
            originalMSAA = world.allowMSAA;
            redirected = true;
            world.allowMSAA = surface.antiAliasing > 1;
            world.targetTexture = surface;
            output.enabled = true;
        }

        // Unity renders cameras targeting textures before cameras targeting the display.
        // The display camera blits only the world. ScreenSpaceOverlay draws afterwards.
        private void OnPreCull() => RestoreWorld();

        private void RestoreWorld()
        {
            if (redirected && world != null) world.allowMSAA = originalMSAA;
            redirected = false;
            if (world != null && surface != null && world.targetTexture == surface)
                world.targetTexture = null;
        }

        private void OnDisable() => ReleaseSurface();

        private void ReleaseSurface()
        {
            RestoreWorld();
            if (output != null) output.enabled = false;
            if (present != null)
            {
                if (output != null) output.RemoveCommandBuffer(CameraEvent.AfterEverything, present);
                present.Release();
                present = null;
            }
            if (surface == null) return;
            surface.Release();
            if (Application.isPlaying) Destroy(surface);
            else DestroyImmediate(surface);
            surface = null;
        }
    }
}
