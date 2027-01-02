using System;
using System.IO;
using System.Runtime.CompilerServices;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Resolves BGParam variants and routes static or recovered dynamic backgrounds.</summary>
    public sealed partial class LovePlusBackgroundPresentationController : MonoBehaviour,
        IScenarioBackgroundSink,
        IScenarioBackgroundImageVariantSink,
        IScenarioBackgroundIdentitySource,
        IScenarioBackgroundSituationSource,
        IScenarioBackgroundFadeSink,
        IScenarioProcessBackgroundFadeSink,
        IScenarioBackgroundMotionSink,
        IScenarioBackgroundSpeedSink,
        IScenarioMovingBackgroundOffsetSink,
        IScenarioBackgroundVisibilitySink,
        IScenarioSecondaryBackgroundSink,
        IScenarioEnvironmentSink,
        IScenarioTicketCompletionSource
    {
        private const float BackgroundDistance = 18f;
        private const float OriginalPortraitWidth = 240f;
        private const float OriginalPortraitHeight = 400f;
        private const float MinutesPerNanosecond = 1.6666666e-11f;
        public const float SourceRotationDegrees = 90f;
        public const float CameraEffectOverscan = 1.08f;
        public const float FarOutpaintedBackdropStartCentimeters = 215f;
        public const float FarOutpaintedBackdropFullCentimeters = 320f;
        public const float FarOutpaintedBackdropMaxScaleMultiplier = 1.12f;
        public const float FarOutpaintedBackdropHorizonShiftFraction = -0.025f;

        private readonly struct VibrationProfile
        {
            public VibrationProfile(
                float xCyclesPerMinute,
                int xAmplitude,
                float yCyclesPerMinute,
                int yAmplitude)
            {
                XCyclesPerMinute = xCyclesPerMinute;
                XAmplitude = xAmplitude;
                YCyclesPerMinute = yCyclesPerMinute;
                YAmplitude = yAmplitude;
            }

            public float XCyclesPerMinute { get; }
            public int XAmplitude { get; }
            public float YCyclesPerMinute { get; }
            public int YAmplitude { get; }
        }

        private sealed class BackgroundFadeChannel
        {
            public byte Variant;
            public float Amount;
            public float DurationSeconds;
            public bool Running;
            public Color Color = Color.black;
        }

        private static readonly VibrationProfile[] VibrationProfiles =
        {
            default,
            new VibrationProfile(60f, 1, 110f, 2),
            new VibrationProfile(240f, 3, 120f, 2),
            new VibrationProfile(10f, 1, 90f, 1),
            new VibrationProfile(60f, 0, 30f, 1),
        };

        private Camera worldCamera;
        private LovePlusBackgroundDocument database;
        private SpriteRenderer spriteRenderer;
        private Material spriteMaterial;
        private LovePlusDynamicBackgroundPresentationController dynamicPresentation;
        private LovePlusBackgroundContentLibrary externalContent;
        private Texture2D externalTexture;
        private Sprite externalSprite;
        private Sprite solidColorSprite;
        private readonly BackgroundFadeChannel[] backgroundFadeChannels =
        {
            new BackgroundFadeChannel(),
            new BackgroundFadeChannel(),
        };
        private uint backgroundFadeTargetState;
        private uint lastBackgroundFadeMode;
        private uint lastBackgroundFadeDuration;
        private Color backgroundFadeColor = Color.black;
        private float backgroundFadeAmount;
        private bool backgroundVisible = true;
        private bool backgroundMovementEnabled = true;
        private uint backgroundVibrationPreset;
        private float backgroundVibrationPhaseMinutes;
        private Vector2 backgroundVibrationOffset;
        private Vector2 cameraEffectViewportOffset;
        private Vector2 staticBackgroundPixelOffset;
        private uint runtimeContextMask;
        // Original dynamic background constructor 0x1d1870 initializes +0x178
        // to zero. This state is distinct from BGParam's seasonal variant bits.
        private int nativeLightingEnvironment;
        private uint scriptWeather;
        public int NativeLightingEnvironment => nativeLightingEnvironment;
        public void SetScriptWeather(uint selector)
        {
            scriptWeather = selector;
            if (selector < 4 && Current != null) ApplySceneWeather();
        }

        private void ApplySceneWeather()
        {
            if (Current == null || spriteMaterial == null) return;
            var weather = scriptWeather < 4 ? scriptWeather : (uint)nativeLightingEnvironment;
            var resource = Current.Resource;
            // Original14b324 adjusts the static bitmap, never a solid plate or
            // the actor's materials. Dynamic scenes retain their own palette.
            spriteMaterial.SetVector("_SceneWeatherHsv", resource.status == "static_jpeg"
                ? LovePlus.Models.LovePlusSceneWeatherRules.HsvOffset((int)resource.background_id, weather)
                : Vector4.zero);
            sceneWeatherEffects?.Select(resource.background_id, (int)weather);
            sceneWeatherEffects?.SetVisible(backgroundVisible, backgroundFadeAmount);
        }
        private LovePlus.Models.LovePlusNativeWindState wind;
        private static LovePlusBackgroundPresentationController accelerationOwner;
        public LovePlus.Models.LovePlusNativeWindState Wind => wind ?? (wind = new LovePlus.Models.LovePlusNativeWindState());
        public uint WindStrength => Wind.Strength;
        public void SetWindStrength(uint selector) => Wind.SetStrength(selector);

        // A development replay owns its own wind clock and weather history.
        // Restoring references also preserves the live wind's phase, not just its strength.
        internal IDisposable AcquireWeatherPreviewScope() => new WeatherPreviewScope(this);
        private sealed class WeatherPreviewScope : IDisposable
        {
            private LovePlusBackgroundPresentationController owner;
            private readonly LovePlus.Models.LovePlusNativeWindState wind;
            private readonly uint weather;
            private readonly int lighting;
            internal WeatherPreviewScope(LovePlusBackgroundPresentationController owner)
            {
                this.owner = owner; wind = owner.wind; weather = owner.scriptWeather;
                lighting = owner.nativeLightingEnvironment;
                owner.wind = new LovePlus.Models.LovePlusNativeWindState();
            }
            public void Dispose()
            {
                if (owner == null) return;
                owner.wind = wind; owner.nativeLightingEnvironment = lighting;
                owner.SetScriptWeather(weather); owner = null;
            }
        }
        private int roomStyle = -1;
        private int state0 = -1;
        private int state1 = -1;
        private int state2 = -1;
        // E9 constructor14d354. This belongs to the background owner, not to
        // a script root or a particular gallery entry.
        private uint imageVariantKey = 1;
        private sealed class ImageVariantOwner { public uint Key = 1; }
        private readonly ConditionalWeakTable<object, ImageVariantOwner> imageVariantOwners = new();
        private ImageVariantOwner imageVariantOwner;
        private bool useHighDefinitionAssets;
        private bool currentStaticImageIsUpright;
        private bool currentStaticImageIsHighDefinition;
        private uint staticImageBackgroundId;
        private Func<bool> seatedRoomCamera;
        private Func<Vector2> seatedTableViewportShift;
        private Func<float> cameraSubjectDistanceCentimeters;
        private bool roomBackdropReframed;

        private Coroutine staticImageLoad;
        private Func<bool> deferScriptBackground;
        private Func<DateTime?> backgroundClock;
        private bool keepStaticUntilDynamicReady;

        internal void BindSeatedRoomCamera(Func<bool> active) => seatedRoomCamera = active;
        public void BindSeatedTableViewportShift(Func<Vector2> shiftResolver) =>
            seatedTableViewportShift = shiftResolver;
        internal void BindCameraSubjectDistance(Func<float> distanceResolver) =>
            cameraSubjectDistanceCentimeters = distanceResolver;
        public void BindScriptBackgroundLoading(Func<bool> defer) => deferScriptBackground = defer;
        public void BindBackgroundClock(Func<DateTime?> clock) => backgroundClock = clock;

        public LovePlusBackgroundResolution Current { get; private set; }
        public LovePlusSecondaryBackgroundState SecondaryBackground { get; } = new LovePlusSecondaryBackgroundState();
        // E9 +240/+244 are shared between its two planes in native pixel units.
        public Vector2 SecondaryBackgroundVibrationOffset => SecondaryBackground.Selector < 0
            ? Vector2.zero : backgroundVibrationOffset;
        public int CurrentSituationBackground => CurrentRawBackground;
        public int CurrentScriptBackground => Current == null ? -1 :
            LovePlusFriendSpotVisitCommands.CurrentBackground(Current.RequestedSelector, Current.Resource.background_id);
        public bool IsInitialized => database != null && spriteRenderer != null;

        public bool IsBackgroundFading =>
            backgroundFadeChannels[0].Running ||
            backgroundFadeChannels[1].Running;
        public bool IsLoading =>
            staticImageLoad != null || dynamicPresentation?.IsLoading == true || sceneObjectLoad?.IsCompleted == false;
        public bool HasPublishedBackground => backgroundVisible &&
            (spriteRenderer?.sprite != null || dynamicPresentation?.HasPublishedScene == true);
        public uint BackgroundFadeTargetState => backgroundFadeTargetState;
        public uint LastBackgroundFadeMode => lastBackgroundFadeMode;
        public uint LastBackgroundFadeDuration => lastBackgroundFadeDuration;
        public Color BackgroundFadeColor => backgroundFadeColor;
        public float BackgroundFadeAmount => backgroundFadeAmount;
        public float BackgroundFadeChannel0Amount =>
            backgroundFadeChannels[0].Amount;
        public float BackgroundFadeChannel1Amount =>
            backgroundFadeChannels[1].Amount;
        public uint BackgroundFadeChannel0Variant =>
            backgroundFadeChannels[0].Variant;
        public uint BackgroundFadeChannel1Variant =>
            backgroundFadeChannels[1].Variant;
        public bool BackgroundVisible => backgroundVisible;
        public bool BackgroundMovementEnabled => backgroundMovementEnabled;
        public uint BackgroundVibrationPreset => backgroundVibrationPreset;
        public Vector2 BackgroundVibrationOffset => backgroundVibrationOffset;
        public Vector2 CameraEffectViewportOffset => cameraEffectViewportOffset;
        public Vector2 StaticBackgroundPixelOffset => staticBackgroundPixelOffset;
        public bool UseHighDefinitionAssets => useHighDefinitionAssets;
        public bool IsUsingHighDefinitionAsset =>
            currentStaticImageIsHighDefinition && spriteRenderer?.sprite != null;

        /// <summary>Returns true when a static background sprite is already authored/decoded upright
        /// (HD replacements or 90° CCW pre-rotated 672x512 / 992x512 ROM backgrounds), and false
        /// only for legacy sideways 3DS ROM JPEGs (512x672 / 512x992, width &lt; height).</summary>
        public static bool IsUprightStaticSprite(Sprite sprite, bool isHighDefinition = false) =>
            isHighDefinition || sprite == null || sprite.rect.width >= sprite.rect.height;

        public event Action<bool, uint, uint, uint> BackgroundFadeRequested;

        public void Initialize(
            Camera camera,
            LovePlusBackgroundDocument backgroundDatabase,
            LovePlusDynamicBackgroundPresentationController dynamicBackground = null)
        {
            worldCamera = camera != null ? camera : throw new ArgumentNullException(nameof(camera));
            database = backgroundDatabase ?? throw new ArgumentNullException(nameof(backgroundDatabase));
            dynamicPresentation = dynamicBackground;
            runtimeContextMask = database.default_context_mask;

            var spriteObject = new GameObject("Recovered LovePlus Background", typeof(SpriteRenderer));
            spriteObject.transform.SetParent(worldCamera.transform, false);
            spriteObject.transform.localPosition = new Vector3(0f, 0f, BackgroundDistance);
            spriteObject.transform.localRotation =
                Quaternion.Euler(0f, 0f, SourceRotationDegrees);
            spriteRenderer = spriteObject.GetComponent<SpriteRenderer>();
            spriteRenderer.sortingOrder = -100;
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/CharacterUnlit");
            if (shader == null)
            {
                throw new InvalidOperationException(
                    "The recovered LovePlus background fade shader is unavailable.");
            }
            spriteMaterial = new Material(shader)
            {
                name = "Recovered LovePlus Background Material"
            };
            spriteRenderer.sharedMaterial = spriteMaterial;
            ApplyBackgroundFade();
        }

        public void SetBackgroundVisible(bool visible)
        {
            backgroundVisible = visible;
            sceneWeatherEffects?.SetVisible(visible, backgroundFadeAmount);
            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = visible;
            }
            dynamicPresentation?.SetVisible(visible);
            dynamicPresentation?.SetRoomAuxiliaryBackgroundVisible(visible);
            RefreshSecondaryBackground();
            UpdateSceneObject();
        }

        public void SetSecondaryBackground(uint rawSelector)
        {
            if (spriteRenderer != null) SecondaryBackground.SelectFromScript(rawSelector);
        }

        public void SetBackgroundLowerLcdRequested(bool enabled)
        {
            if (spriteRenderer == null) return;
            SecondaryBackground.SetLowerLcdRequested(enabled);
            if (secondaryViewport != null) SecondaryBackground.ResetPatternPhase();
            RefreshSecondaryBackground();
        }

        public void RetireSecondaryBackground()
        {
            SecondaryBackground.Retire();
            RefreshSecondaryBackground();
        }

        public void ConfigureRuntimeContext(uint contextMask)
        {
            if ((contextMask & 0x0Fu) == 0 || (contextMask & 0x70u) == 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(contextMask),
                    "LovePlus BGParam context needs a variant bit and a time-slot bit.");
            }
            runtimeContextMask = contextMask;
        }

        public void ConfigureNativeLightingEnvironment(int value)
        {
            if (value < 0 || value > 3) throw new ArgumentOutOfRangeException(nameof(value));
            nativeLightingEnvironment = value;
        }

        public int RoomStyle => roomStyle;

        public void ConfigureRoomStyle(int value)
        {
            // Reuse the resolver state's validation so presentation and data
            // layers accept exactly the same native domain.
            roomStyle = new LovePlusBackgroundRuntimeState(roomStyle: value).RoomStyle;
        }

        public void ConfigureStateBytes(int first, int second, int third)
        {
            var state = new LovePlusBackgroundRuntimeState(
                roomStyle, first, second, third);
            state0 = state.State0;
            state1 = state.State1;
            state2 = state.State2;
        }

        public void BindImageVariantOwner(object sceneOwner)
        {
            if (sceneOwner == null) throw new ArgumentNullException(nameof(sceneOwner));
            imageVariantOwner = imageVariantOwners.GetValue(sceneOwner, _ => new ImageVariantOwner());
            // The portable component survives scene changes. E9 does not:
            // select this actual B5 owner's key before its first55, without
            // reloading a previous owner's still-retiring image.
            imageVariantKey = imageVariantOwner.Key;
        }

        public void ConfigureImageVariantKey(uint variantKey)
        {
            //14b6f4 stores0..2 and immediately reselects the existing plane.
            imageVariantKey = variantKey >= 3 ? 2u : variantKey;
            if (imageVariantOwner != null) imageVariantOwner.Key = imageVariantKey;
            if (Current?.Resource.status != "static_jpeg" ||
                !database.TryResolveImageVariant(Current.Resource.background_id, imageVariantKey, out var resource) ||
                resource.image_resource_id == Current.Resource.image_resource_id) return;
            Current = Current.WithResource(resource);
            ApplyStaticBackgroundImage(resource);
            ApplyBackgroundVibration();
            CapturePhotographyBackgroundContext();
            Debug.Log($"LOVEPLUS_BACKGROUND_IMAGE_VARIANT: backgroundId={resource.background_id}, " +
                $"imageVariantKey={imageVariantKey}, asset={resource.asset}", this);
        }

        public void SetViewport(Rect normalizedViewport)
        {
            if (worldCamera == null)
            {
                return;
            }
            worldCamera.rect = normalizedViewport;
        }

        public void ConfigureExternalContent(LovePlusBackgroundContentLibrary library)
        {
            externalContent = library ??
                throw new ArgumentNullException(nameof(library));
        }

        public void SetUseHighDefinitionAssets(bool enabled)
        {
            if (useHighDefinitionAssets == enabled)
            {
                return;
            }
            useHighDefinitionAssets = enabled;
            if (Current != null && Current.Resource.status == "static_jpeg")
            {
                // A quality change is not another background command: keep
                // the resolved row, both option masks, lighting and motion.
                ApplyStaticBackgroundImage(Current.Resource);
                ApplyBackgroundVibration();
            }
        }

        public void SetBackground(uint selector, uint optionMask) =>
            SetBackground(selector, optionMask, 0u);

        public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
        {
            if (database == null || spriteRenderer == null)
            {
                throw new InvalidOperationException("LovePlus background controller is not initialized.");
            }
            CancelStaticImageLoad();
            keepStaticUntilDynamicReady = false;
            // The native ABI truncates the selector to signed 16-bit. A -1
            // result is forwarded to the background owner to remove the
            // current scene; it is not an invalid BGParam lookup.
            if (selector == uint.MaxValue || selector == ushort.MaxValue)
            {
                SelectSceneObject(0);
                sceneWeatherEffects?.Select(0, 0);
                ResetBackgroundMotionEffects();
                Current = null;
                spriteRenderer.sprite = null;
                SetStaticImageOrientation(false);
                ReleaseExternalImage();
                dynamicPresentation?.Clear();
                spriteRenderer.enabled = backgroundVisible;
                ApplyBackgroundFade();
                ApplyBackgroundVibration();
                Debug.Log("LOVEPLUS_BACKGROUND_CLEARED: selector=-1", this);
                return;
            }
            var optionMask = optionMask0 | optionMask1;
            if (!database.TryResolve(
                    selector, optionMask0, optionMask1, runtimeContextMask,
                    new LovePlusBackgroundRuntimeState(roomStyle, state0, state1, state2),
                    out var resolved))
            {
                throw new InvalidOperationException(
                    $"LovePlus background selector {selector} requires native runtime state " +
                    "that has not been configured.");
            }

            var resource = resolved.Resource;
            if (resource.status == "static_jpeg" &&
                database.TryResolveImageVariant(
                    resource.background_id, imageVariantKey, out var variantResource))
            {
                resource = variantResource;
                resolved = resolved.WithResource(resource);
            }
            ResetBackgroundMotionEffects();
            Current = resolved;
            SelectSceneObject(resource.background_id);
            if (resource.status != "static_jpeg" && resource.status != "dynamic_special")
            {
                ReleaseExternalImage();
                SetStaticImageOrientation(false);
            }
            spriteMaterial.SetColor("_Color", Color.white);
            Wind.SetBackground(checked((int)resource.background_id));
            // 0x3626e8 maps the native clock slots to 0x10/0x20/0x40.
            // Static BGParam rows already encode their own preset; the clock
            // is additionally consumed by the original dynamic override path.
            var clockSlot = (resolved.ContextMask & 0x10) != 0 ? 0 :
                (resolved.ContextMask & 0x20) != 0 ? 1 : (resolved.ContextMask & 0x40) != 0 ? 2 : 3;
            LovePlus.Models.LovePlusNativeLighting.SetScenePreset(
                LovePlus.Models.LovePlusNativeSceneLighting.ResolvePreset(
                    checked((int)resource.background_id), clockSlot, nativeLightingEnvironment));
            // 0x3eab44 calls 0x5b119c above BEFORE 0x5b0de8 writes dynamic
            // owner +178. A weather command alone does not change this history.
            // Original 0x005b119c routes these through the static owner;
            // 0x0014a690 draws 11104 black and 11105 white without an image.
            // They are intentional solid backgrounds, not missing dynamic scenes.
            if (resource.background_id == 11104u || resource.background_id == 11105u)
            {
                dynamicPresentation?.Clear();
                if (solidColorSprite == null)
                {
                    var texture = Texture2D.whiteTexture;
                    solidColorSprite = Sprite.Create(texture,
                        new Rect(0f, 0f, texture.width, texture.height),
                        new Vector2(0.5f, 0.5f), 100f);
                    solidColorSprite.name = "Original solid background";
                }
                spriteRenderer.sprite = solidColorSprite;
                spriteMaterial.SetColor("_Color",
                    resource.background_id == 11104u ? Color.black : Color.white);
                ScaleToCover(solidColorSprite);
            }
            else if (resource.status == "no_static_image")
            {
                spriteRenderer.sprite = null;
                dynamicPresentation?.Clear();
            }
            else if (resource.status == "dynamic_special")
            {
                var retainPublishedScene = deferScriptBackground?.Invoke() == true;
                // 30000 has a special portable presenter but takes the native static E9 branch.
                if (resource.background_id != 30000u) SecondaryBackground.SelectForDynamicScene();
                if (dynamicPresentation == null ||
                    !dynamicPresentation.Present(
                        resource.background_id, resolved.ContextMask, nativeLightingEnvironment, retainPublishedScene,
                        backgroundClock?.Invoke() ?? photographyScriptClock?.Invoke()))
                {
                    Debug.LogWarning(
                        $"LovePlus special background {resource.background_id} " +
                        "has no portable dynamic presentation yet.",
                        this);
                }
                keepStaticUntilDynamicReady = retainPublishedScene &&
                    dynamicPresentation?.IsLoading == true && spriteRenderer.sprite != null;
                if (!keepStaticUntilDynamicReady) RetireStaticImage();
            }
            else if (resource.status == "static_jpeg")
            {
                ApplyStaticBackgroundImage(resource);
            }
            else
            {
                throw new NotSupportedException(
                    $"LovePlus background resource {resource.background_id} uses unsupported status {resource.status}.");
            }
            if (scriptWeather < 4) nativeLightingEnvironment = (int)scriptWeather;
            ApplySceneWeather();
            CapturePhotographyBackgroundContext();

            Debug.Log(
                $"LOVEPLUS_BACKGROUND_APPLIED: requested={selector}, option0=0x{optionMask0:x2}, " +
                $"option1=0x{optionMask1:x2}, options=0x{optionMask:x2}, " +
                $"logical={resolved.LogicalSelector}, context=0x{resolved.ContextMask:x2}, " +
                $"row={resolved.SelectionRow}, backgroundId={resource.background_id}, " +
                $"imageVariantKey={imageVariantKey}, asset={resource.asset ?? resource.status}", this);
            spriteRenderer.enabled = backgroundVisible;
            dynamicPresentation?.SetVisible(backgroundVisible);
            ApplyBackgroundFade();
            ApplyBackgroundVibration();
        }

        private void ApplyStaticBackgroundImage(LovePlusBackgroundResourceData resource)
        {
            CancelStaticImageLoad();
            var highDefinitionPath = HighDefinitionResourcePath("Backgrounds", resource.asset);
            if (deferScriptBackground?.Invoke() == true &&
                (LovePlus.Content.LovePlusResources.IsExternalAvailable(resource.unity_resource_path) ||
                 useHighDefinitionAssets && highDefinitionPath != null &&
                 LovePlus.Content.LovePlusResources.IsExternalAvailable(highDefinitionPath)))
            {
                staticImageLoad = StartCoroutine(LoadStaticBackground(resource, highDefinitionPath));
                return;
            }
            ApplyStaticBackgroundImageImmediate(resource, highDefinitionPath);
        }

        private System.Collections.IEnumerator LoadStaticBackground(
            LovePlusBackgroundResourceData resource, string highDefinitionPath)
        {
            try
            {
                // 55 may rebind the image variant during the same VM tick.
                // Submit only the last selection.
                yield return null;
                var usesHighDefinition = useHighDefinitionAssets && highDefinitionPath != null &&
                    LovePlus.Content.LovePlusResources.IsExternalAvailable(highDefinitionPath);
                var request = LovePlus.Content.LovePlusResources.LoadAsync<Sprite>(
                    usesHighDefinition ? highDefinitionPath : resource.unity_resource_path);
                yield return request;
                if (request.asset is Sprite sprite)
                {
                    ReleaseExternalImage();
                    PublishStaticImage(sprite, IsUprightStaticSprite(sprite, usesHighDefinition),
                        resource.background_id, usesHighDefinition);
                }
                else ApplyStaticBackgroundImageImmediate(resource, highDefinitionPath);
                ApplyBackgroundVibration();
            }
            finally { staticImageLoad = null; }
        }

        private void CancelStaticImageLoad()
        {
            if (staticImageLoad == null) return;
            StopCoroutine(staticImageLoad);
            staticImageLoad = null;
        }

        private void RetireStaticImage()
        {
            ReleaseExternalImage();
            spriteRenderer.sprite = null;
            currentStaticImageIsHighDefinition = false;
            SetStaticImageOrientation(false);
        }

        private void ApplyStaticBackgroundImageImmediate(
            LovePlusBackgroundResourceData resource, string highDefinitionResource)
        {
            ReleaseExternalImage();
            var sprite = useHighDefinitionAssets && highDefinitionResource != null
                ? LovePlus.Content.LovePlusResources.Load<Sprite>(highDefinitionResource)
                : null;
            var usesHighDefinitionAsset = sprite != null;
            sprite ??= LovePlus.Content.LovePlusResources.Load<Sprite>(resource.unity_resource_path);
            if (sprite == null && externalContent != null &&
                externalContent.TryGetVerifiedImagePath(
                    resource.image_resource_id, out var externalPath))
            {
                sprite = LoadExternalImage(externalPath, resource.asset);
            }
            if (sprite == null)
            {
                throw new InvalidOperationException(
                    $"Staged LovePlus background is missing: {resource.unity_resource_path}.");
            }
            PublishStaticImage(sprite, IsUprightStaticSprite(sprite, usesHighDefinitionAsset),
                resource.background_id, usesHighDefinitionAsset);
        }

        private void PublishStaticImage(Sprite sprite, bool upright, uint backgroundId, bool isHighDefinition = false)
        {
            staticImageBackgroundId = backgroundId;
            currentStaticImageIsHighDefinition = isHighDefinition;
            if (dynamicPresentation?.CurrentScene != null) dynamicPresentation.Clear();
            SetStaticImageOrientation(upright);
            spriteRenderer.sprite = sprite;
            ScaleToCover(sprite);
        }

        private Sprite LoadExternalImage(string path, string assetName)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false)
            {
                name = assetName,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            if (!texture.LoadImage(File.ReadAllBytes(path), !Application.isEditor))
            {
                Destroy(texture);
                throw new InvalidDataException(
                    "Invalid verified external LovePlus background JPEG: " + path);
            }
            externalTexture = texture;
            externalSprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, texture.width, texture.height),
                new Vector2(0.5f, 0.5f),
                100f);
            externalSprite.name = Path.GetFileNameWithoutExtension(assetName);
            return externalSprite;
        }

        private static string HighDefinitionResourcePath(
            string category,
            string assetName) =>
            $"LovePlusDemo/HighDefinition/{category}/" +
            Path.GetFileNameWithoutExtension(assetName);

        private void SetStaticImageOrientation(bool upright)
        {
            currentStaticImageIsUpright = upright;
            ApplyStoryPhotographyBackdropPose();
        }

        private void ReleaseExternalImage()
        {
            if (externalSprite != null)
            {
                if (Application.isPlaying) Destroy(externalSprite);
                else DestroyImmediate(externalSprite);
                externalSprite = null;
            }
            if (externalTexture != null)
            {
                if (Application.isPlaying) Destroy(externalTexture);
                else DestroyImmediate(externalTexture);
                externalTexture = null;
            }
        }

        //Original native1059 / 3f3748 resets model +f4 (Z), not fade.
        public void ResetPhotographyPositions()
        {
            var current = Current;
            var child = dynamicPresentation?.CurrentScene;
            if (current?.Resource.status != "dynamic_special" || child == null ||
                child.BackgroundId != current.Resource.background_id ||
                !LovePlusDynamicBackgroundResolver.TryResolve(current.Resource.background_id, current.ContextMask, out var model) ||
                !LovePlusPhotographySession.ResetsBackgroundPositions(model.Native.scene_type, child.Native.scene_type)) return;
            dynamicPresentation.ResetPhotographyPositions();
        }

        public void SetBackgroundMovement(bool enabled)
        {
            if (!HasCurrentMovingBackground()) return;
            backgroundMovementEnabled = enabled;
            dynamicPresentation.SetMovementEnabled(enabled);
        }

        private bool HasCurrentMovingBackground()
        {
            // 5b1804 and 5b10a8 gate on the native type, not the generated ID.
            var scene = dynamicPresentation?.CurrentScene;
            return scene != null && scene.BackgroundId == Current?.Resource.background_id &&
                scene.Native.scene_type >= 300 && scene.Native.scene_type <= 321;
        }

        public void SetBackgroundSpeed(int speed)
        {
            if (HasCurrentMovingBackground()) dynamicPresentation.SetMovementSpeed(speed);
        }

        public void ResetMovingBackgroundOffset()
        {
            if (HasCurrentMovingBackground()) dynamicPresentation.ResetPhotographyPositions();
        }

        public void SetBackgroundVibration(uint preset)
        {
            if (spriteRenderer == null) return;
            backgroundOffset.ResetForVibration();
            backgroundVibrationPreset = preset & 0xFFu;
            backgroundVibrationPhaseMinutes = 0f;
            // 5b0ee4 resets the slide mode and the sample phase. The next
            // update replaces the previous X/Y vibration offsets.
            ApplyBackgroundVibration();
        }

        public void SetCameraEffectViewportOffset(Vector2 viewportOffset)
        {
            cameraEffectViewportOffset = viewportOffset;
            ApplyBackgroundVibration();
        }

        public static Vector2 ViewportOffsetToRenderTargetPixels(
            Vector2 viewportOffset,
            float targetWidth,
            float targetHeight) =>
            new Vector2(
                viewportOffset.x * targetWidth,
                viewportOffset.y * targetHeight);

        public void AdvanceBackgroundVibration(float deltaTime)
        {
            if (!float.IsFinite(deltaTime) || deltaTime < 0f) return;
            if (backgroundVibrationPreset == 0u || backgroundVibrationPreset >= (uint)VibrationProfiles.Length)
            {
                if (backgroundVibrationOffset != Vector2.zero)
                {
                    backgroundVibrationOffset = Vector2.zero;
                    ApplyBackgroundVibration();
                }
                return;
            }

            var elapsedNanoseconds = (ulong)(deltaTime * 1000000000.0);
            backgroundVibrationPhaseMinutes += (float)elapsedNanoseconds * MinutesPerNanosecond;
            if (backgroundVibrationPhaseMinutes > 1f) backgroundVibrationPhaseMinutes -= 1f;

            // 69b574 -> 6325b8 reads the cosine column of the native table.
            var profile = VibrationProfiles[checked((int)backgroundVibrationPreset)];
            backgroundVibrationOffset = new Vector2(
                OriginalRound(Wind.CosRadians(backgroundVibrationPhaseMinutes * profile.XCyclesPerMinute * (2f * Mathf.PI)) * profile.XAmplitude),
                OriginalRound(Wind.CosRadians(backgroundVibrationPhaseMinutes * profile.YCyclesPerMinute * (2f * Mathf.PI)) * profile.YAmplitude));
            ApplyBackgroundVibration();
        }

        // Ordinary ScriptProcess +30b is zero. Original start/stop/exit
        // (3f4180/3f3f1c/3f4e90) call 3ef3c0(duration=1, mode=2).
        // Reuse the previous target selection, including non-dispatching 3/4;
        // changing an image or returning from a nested script is not this boundary.
        public void ResetAtPortableBoundary()
        {
            FadeBackground(false, 2u, 1u);
            SetWindStrength(0);
        }

        public void FadeBackground(bool fadeOut, uint mode, uint durationMilliseconds) =>
            FadeBackground(fadeOut, mode, durationMilliseconds, fadeOut
                ? LovePlusLoverScriptProcessState.BackgroundFadeTargetForMode(mode)
                : backgroundFadeTargetState);

        private bool HasStaticBackgroundFadePlane => spriteRenderer != null &&
            (Current?.Resource.status != "dynamic_special" ||
             Current.Resource.background_id == 11104u || Current.Resource.background_id == 11105u ||
             Current.Resource.background_id == 30000u);

        public void FadeBackground(bool fadeOut, uint mode, uint durationMilliseconds, uint targetState)
        {
            if (mode >= 13u)
            {
                mode = 0u;
            }
            if (unchecked((int)durationMilliseconds) < 0)
            {
                durationMilliseconds = 500u;
            }
            else if (durationMilliseconds == 0)
            {
                durationMilliseconds = 1u;
            }

            lastBackgroundFadeMode = mode;
            lastBackgroundFadeDuration = durationMilliseconds;
            var requestedColor =
                mode == 1u || mode == 3u || mode == 9u
                    ? Color.white
                    : Color.black;

            backgroundFadeTargetState = targetState;
            BackgroundFadeRequested?.Invoke(
                fadeOut, mode, durationMilliseconds, backgroundFadeTargetState);

            // Original states 3 and 4 retain the selection but do not dispatch
            // either of the two background fade targets.
            if (!HasStaticBackgroundFadePlane || targetState > 2u)
            {
                return;
            }

            backgroundFadeColor = requestedColor;
            var variant = fadeOut
                ? (requestedColor == Color.white ? (byte)4 : (byte)1)
                : (requestedColor == Color.white ? (byte)6 : (byte)3);
            if (backgroundFadeTargetState < 2u)
            {
                StartBackgroundFadeChannel(
                    0, variant, durationMilliseconds);
            }
            if (backgroundFadeTargetState == 1u ||
                backgroundFadeTargetState == 2u)
            {
                StartBackgroundFadeChannel(
                    1, variant, durationMilliseconds);
            }
            RefreshCompositeBackgroundFade();
        }

        public ScenarioAsyncTicket CreateWaitTicket() =>
            dynamicPresentation?.CreateWaitTicket();

        public bool IsComplete(ScenarioAsyncTicket ticket) =>
            dynamicPresentation != null && dynamicPresentation.IsComplete(ticket);

        private void LateUpdate()
        {
            if (keepStaticUntilDynamicReady && dynamicPresentation.IsLoading == false)
            {
                keepStaticUntilDynamicReady = false;
                if (dynamicPresentation.IsReady) RetireStaticImage();
            }
            RefreshViewport();
            UpdateBackgroundBlur(Mathf.Min(Time.unscaledDeltaTime, 0.05f));
            UpdateSceneObject();
            // The companion band follows HUD changes made by the scenario this frame.
            AdvanceSecondaryBackground(unchecked((ulong)(Time.unscaledDeltaTime * 1000000000.0)));
        }

        public void RefreshViewport()
        {
            if (spriteRenderer != null && spriteRenderer.sprite != null)
            {
                ScaleToCover(spriteRenderer.sprite);
            }
        }

        private void Update()
        {
            var clampedDt = Mathf.Min(Time.unscaledDeltaTime, 1f / 15f);
            Wind.Tick(clampedDt);
            accelerationOwner = this;
            LovePlus.Models.LovePlusNativePhysicsController.SceneAcceleration = Wind.Acceleration;
            sceneWeatherEffects?.Advance(clampedDt, Wind.Acceleration,
                backgroundVisible, backgroundFadeColor,
                HasStaticBackgroundFadePlane ? backgroundFadeAmount : 0f);
            AdvanceBackgroundFade(Time.unscaledDeltaTime);
            AdvanceBackgroundVibration(Time.unscaledDeltaTime);
            var elapsedNanoseconds = unchecked((ulong)(Time.unscaledDeltaTime * 1000000000.0));
            AdvanceBackgroundOffset(elapsedNanoseconds);
        }

        private void ScaleToCover(Sprite sprite)
        {
            var activeCameraHeight = worldCamera.orthographic
                ? worldCamera.orthographicSize * 2f
                : 2f * BackgroundDistance * Mathf.Tan(worldCamera.fieldOfView * Mathf.Deg2Rad * 0.5f);
            var pixelRect = worldCamera.pixelRect;
            var viewportAspect = pixelRect.height > 0f
                ? pixelRect.width / pixelRect.height
                : worldCamera.aspect;
            var activeCameraWidth = activeCameraHeight * viewportAspect;
            var backdropMagnification = sprite != solidColorSprite ? CurrentPhotographyBackdropScale : 1f;
            var cameraHeight = activeCameraHeight * backdropMagnification;
            var cameraWidth = activeCameraWidth * backdropMagnification;
            // Original JPEGs are stored sideways. HD replacements are authored upright.
            var visibleWidth = currentStaticImageIsUpright
                ? sprite.bounds.size.x
                : sprite.bounds.size.y;
            var visibleHeight = currentStaticImageIsUpright
                ? sprite.bounds.size.y
                : sprite.bounds.size.x;
            var scale = Mathf.Max(cameraWidth / visibleWidth, cameraHeight / visibleHeight) *
                CameraEffectOverscan;
            scale = CoverStoryPhotographyBackdrop(activeCameraWidth, activeCameraHeight, visibleWidth, visibleHeight, scale);
            // Travel banquet spread 10898 (bs_6380_90_00 + table_016) uses dual-screen
            // book-mode split (E9+0x205=1): center the right character screen (+160/672)
            // behind the heroine and align its painted tablecloth edge behind 3D table_016.
            var isBanquetDualScreenTable = staticImageBackgroundId == 10898u &&
                Current?.Resource.background_id == staticImageBackgroundId &&
                sprite != solidColorSprite && storyPhotographyViewRotation.Equals(Quaternion.identity);
            // Tobu World Square Egypt Pyramid 20020 (bs_9200_90_00) is authored from a 672x512
            // dual-screen spread with the camel saddle on the right character screen (+0.225W).
            var isPyramidCamelDualScreen = staticImageBackgroundId == 20020u &&
                Current?.Resource.background_id == staticImageBackgroundId &&
                sprite != solidColorSprite && storyPhotographyViewRotation.Equals(Quaternion.identity);
            var isSeatedRoomTable = staticImageBackgroundId is 10103u or 10104u or 10105u &&
                Current?.Resource.background_id == staticImageBackgroundId &&
                HasVisibleSceneObject &&
                sprite != solidColorSprite && storyPhotographyViewRotation.Equals(Quaternion.identity) &&
                seatedRoomCamera?.Invoke() == true;
            if (isBanquetDualScreenTable)
            {
                const float rightScreenCenterFraction = 160f / 672f;
                const float rightScreenHalfMarginFraction = 0.5f - rightScreenCenterFraction;
                scale = Mathf.Max(scale,
                    0.5f * cameraWidth * CameraEffectOverscan / (rightScreenHalfMarginFraction * visibleWidth));
                var yOffset = 0f;
                if (sceneObjectCoordinates != null && sceneObjectModel != null)
                {
                    var rear = worldCamera.WorldToViewportPoint(SceneObjectRearEdge);
                    var rearY = .5f + (rear.y - .5f) / backdropMagnification;
                    if (rear.z > 0f && rearY > 0f && rearY < 0.6f)
                    {
                        var top = 0.5f + 0.5f * CameraEffectOverscan;
                        var isOutpaintedPortraitHd = currentStaticImageIsHighDefinition &&
                            sprite.rect.height > sprite.rect.width;
                        var paintedEdgeFromTop = isOutpaintedPortraitHd ? 0.574f : 0.707f;
                        scale = Mathf.Max(scale, (top - rearY + 0.015f) * cameraHeight /
                            (paintedEdgeFromTop * visibleHeight));
                        scale = Mathf.Max(scale, (rearY + 0.005f) * cameraHeight /
                            ((1f - paintedEdgeFromTop) * visibleHeight));
                        yOffset = (rearY - 0.515f) * cameraHeight +
                            (paintedEdgeFromTop - 0.5f) * visibleHeight * scale;
                    }
                }
                var xOffset = -rightScreenCenterFraction * visibleWidth * scale;
                spriteRenderer.transform.localPosition = new Vector3(xOffset, yOffset, BackgroundDistance);
                roomBackdropReframed = true;
            }
            else if (isPyramidCamelDualScreen)
            {
                const float camelSaddleCenterFraction = 0.225f;
                const float camelRightMarginFraction = 0.5f - camelSaddleCenterFraction;
                scale = Mathf.Max(scale,
                    0.5f * cameraWidth * CameraEffectOverscan / (camelRightMarginFraction * visibleWidth));
                var isOutpaintedPortraitHd = currentStaticImageIsHighDefinition &&
                    sprite.rect.height > sprite.rect.width;
                var xOffset = -camelSaddleCenterFraction * visibleWidth * scale;
                var yOffset = isOutpaintedPortraitHd ? 0.035f * visibleHeight * scale : 0f;
                spriteRenderer.transform.localPosition = new Vector3(xOffset, yOffset, BackgroundDistance);
                roomBackdropReframed = true;
            }
            // Both room images already contain the table. Frame the portion above
            // its painted rear edge when the matching 3D tabletop is in front.
            else if (isSeatedRoomTable)
            {
                var rear = worldCamera.WorldToViewportPoint(SceneObjectRearEdge);
                var rearY = .5f + (rear.y - .5f) / backdropMagnification;
                if (rear.z > 0f && rearY > 0f && rearY < .5f)
                {
                    var top = .5f + .5f * CameraEffectOverscan;
                    var isOutpaintedPortraitHd = currentStaticImageIsHighDefinition &&
                        sprite.rect.height > sprite.rect.width;
                    var paintedEdgeFromTop = isOutpaintedPortraitHd ? .50f : .70f;
                    // Keep the source aspect and the overscan margin at the top.
                    scale = Mathf.Max(scale, (top - rearY + .015f) * cameraHeight /
                        (paintedEdgeFromTop * visibleHeight));
                    spriteRenderer.transform.localPosition = new Vector3(0f,
                        (top - .5f) * cameraHeight - .5f * visibleHeight * scale, BackgroundDistance);
                    roomBackdropReframed = true;
                }
                else RestoreRoomBackdropPose();
            }
            else if (HasVisibleSceneObject &&
                     sprite != solidColorSprite &&
                     !ReferenceEquals(sprite, dokodemoCustomSprite) &&
                     storyPhotographyViewRotation.Equals(Quaternion.identity) &&
                     seatedTableViewportShift != null)
            {
                var tableShift = seatedTableViewportShift() / Mathf.Max(0.01f, backdropMagnification);
                if (Mathf.Abs(tableShift.x) > 0.001f || Mathf.Abs(tableShift.y) > 0.001f)
                {
                    var leftShiftWorld = tableShift.x * cameraWidth;
                    var downShiftWorld = tableShift.y * cameraHeight;
                    scale = Mathf.Max(scale,
                        (cameraWidth * CameraEffectOverscan + 2f * Mathf.Abs(leftShiftWorld)) / visibleWidth);
                    scale = Mathf.Max(scale,
                        (cameraHeight * CameraEffectOverscan + 2f * Mathf.Abs(downShiftWorld)) / visibleHeight);
                    spriteRenderer.transform.localPosition = new Vector3(
                        -leftShiftWorld,
                        -downShiftWorld,
                        BackgroundDistance);
                    roomBackdropReframed = true;
                }
                else RestoreRoomBackdropPose();
            }
            else if (currentStaticImageIsHighDefinition &&
                     sprite != solidColorSprite &&
                     sprite.rect.height > sprite.rect.width &&
                     storyPhotographyViewRotation.Equals(Quaternion.identity) &&
                     cameraSubjectDistanceCentimeters != null)
            {
                var subjectDistanceCm = cameraSubjectDistanceCentimeters();
                var farT = Mathf.InverseLerp(
                    FarOutpaintedBackdropStartCentimeters,
                    FarOutpaintedBackdropFullCentimeters,
                    subjectDistanceCm);
                var farWeight = farT * farT * (3f - 2f * farT);
                if (farWeight > 0.001f)
                {
                    scale *= Mathf.Lerp(1f, FarOutpaintedBackdropMaxScaleMultiplier, farWeight);
                    var yOffset = FarOutpaintedBackdropHorizonShiftFraction * farWeight * visibleHeight * scale;
                    spriteRenderer.transform.localPosition = new Vector3(0f, yOffset, BackgroundDistance);
                    roomBackdropReframed = true;
                }
                else RestoreRoomBackdropPose();
            }
            else RestoreRoomBackdropPose();
            spriteRenderer.transform.localScale = new Vector3(scale, scale, 1f);
            if (backgroundOffset.Value != 0f)
            {
                ApplyBackgroundVibration();
            }
        }

        private void RestoreRoomBackdropPose()
        {
            if (!roomBackdropReframed) return;
            roomBackdropReframed = false;
            ApplyStoryPhotographyBackdropPose();
        }

        public void AdvanceBackgroundFade(float deltaTime)
        {
            if (deltaTime <= 0f)
            {
                return;
            }

            var changed = false;
            foreach (var channel in backgroundFadeChannels)
            {
                if (!channel.Running)
                {
                    continue;
                }
                // 14a2e8 applies a per-update linear increment, with a
                // fixed step during a clock gap of at least 500 ms.
                // 1 ms instant fades (e.g. p800 bgFadeOut(0, 1)) must complete
                // in a single update even after a loading frame hitch.
                var step = deltaTime >= 0.5f && channel.DurationSeconds > 0.001f
                    ? 0.1f
                    : deltaTime / channel.DurationSeconds;
                var fadeOut = channel.Variant == 1 || channel.Variant == 4;
                channel.Amount += fadeOut ? step : -step;
                if (fadeOut ? channel.Amount >= 1f : channel.Amount <= 0f)
                {
                    CompleteBackgroundFadeChannel(channel);
                }
                changed = true;
            }
            if (changed)
            {
                RefreshCompositeBackgroundFade();
            }
        }

        private void StartBackgroundFadeChannel(
            int channelIndex,
            byte variant,
            uint durationMilliseconds)
        {
            var channel = backgroundFadeChannels[channelIndex];

            // Original 0x0014c850 keeps completed same-color fade-outs and an
            // already-transparent fade-in as successful no-ops.
            if ((channel.Variant == 0 && (variant == 3 || variant == 6)) ||
                (channel.Variant == 2 && variant == 1) ||
                (channel.Variant == 5 && variant == 4))
            {
                return;
            }

            channel.Variant = variant;
            channel.Color = variant >= 4 ? Color.white : Color.black;
            channel.Amount = variant == 1 || variant == 4 ? 0f : 1f;
            channel.DurationSeconds = durationMilliseconds / 1000f;
            channel.Running = true;
        }

        private static void CompleteBackgroundFadeChannel(
            BackgroundFadeChannel channel)
        {
            channel.Running = false;
            if (channel.Variant == 1)
            {
                channel.Variant = 2;
                channel.Amount = 1f;
            }
            else if (channel.Variant == 4)
            {
                channel.Variant = 5;
                channel.Amount = 1f;
            }
            else
            {
                channel.Variant = 0;
                channel.Amount = 0f;
            }
        }

        private void RefreshCompositeBackgroundFade()
        {
            var first = backgroundFadeChannels[0];
            var second = backgroundFadeChannels[1];
            backgroundFadeAmount = Mathf.Max(first.Amount, second.Amount);
            if (first.Amount > second.Amount)
            {
                backgroundFadeColor = first.Color;
            }
            else if (second.Amount > first.Amount)
            {
                backgroundFadeColor = second.Color;
            }
            ApplyBackgroundFade();
        }

        private void ApplyBackgroundFade()
        {
            if (spriteMaterial != null)
            {
                spriteMaterial.SetColor("_FadeColor", backgroundFadeColor);
                spriteMaterial.SetFloat("_FadeAmount", backgroundFadeAmount);
            }
            dynamicPresentation?.SetBackgroundFade(
                backgroundFadeColor,
                HasStaticBackgroundFadePlane ? backgroundFadeAmount : 0f);
        }

        private void ResetBackgroundMotionEffects()
        {
            backgroundMovementEnabled = true;
            dynamicPresentation?.SetMovementEnabled(true);
            backgroundVibrationOffset = Vector2.zero;
            SetBackgroundVibration(0u);
        }

        // 14c32c..14c398 displaces only the retained static pane's matrices.
        private void ApplyBackgroundVibration()
        {
            var vibrationRenderTargetOffset = backgroundVibrationOffset;
            var cameraRenderTargetOffset = Vector2.zero;
            if (worldCamera != null)
            {
                var targetTexture = worldCamera.targetTexture;
                var targetWidth = targetTexture != null
                    ? targetTexture.width
                    : Screen.width;
                var targetHeight = targetTexture != null
                    ? targetTexture.height
                    : Screen.height;
                vibrationRenderTargetOffset = new Vector2(
                    backgroundVibrationOffset.x * targetWidth /
                        OriginalPortraitWidth,
                    backgroundVibrationOffset.y * targetHeight /
                        OriginalPortraitHeight);
                cameraRenderTargetOffset = ViewportOffsetToRenderTargetPixels(
                    cameraEffectViewportOffset,
                    targetWidth,
                    targetHeight);
            }
            staticBackgroundPixelOffset =
                vibrationRenderTargetOffset + cameraRenderTargetOffset + BackgroundOffsetPixels();

            if (spriteMaterial != null)
            {
                spriteMaterial.SetVector(
                    "_BackgroundPixelOffset",
                    new Vector4(
                        staticBackgroundPixelOffset.x,
                        staticBackgroundPixelOffset.y,
                        0f,
                        0f));
            }
        }

        private static int OriginalRound(float value) =>
            value >= 0f
                ? Mathf.FloorToInt(value + 0.5f)
                : Mathf.CeilToInt(value - 0.5f);

        private void OnDestroy()
        {
            ReleaseBackgroundBlur();
            DestroySecondaryBackground();
            sceneObject?.Dispose();
            sceneWeatherEffects?.Dispose();
            if (sceneObjectRoot != null)
            {
                if (Application.isPlaying) Destroy(sceneObjectRoot.gameObject);
                else DestroyImmediate(sceneObjectRoot.gameObject);
            }
            ReleaseExternalImage();
            if (solidColorSprite != null)
            {
                if (Application.isPlaying) Destroy(solidColorSprite);
                else DestroyImmediate(solidColorSprite);
                solidColorSprite = null;
            }
            if (spriteMaterial == null)
            {
                return;
            }
            if (Application.isPlaying)
            {
                Destroy(spriteMaterial);
            }
            else
            {
                DestroyImmediate(spriteMaterial);
            }
            spriteMaterial = null;
        }

        private void OnDisable()
        {
            if (secondaryViewport != null) secondaryViewport.gameObject.SetActive(false);
            if (accelerationOwner != this) return;
            LovePlus.Models.LovePlusNativePhysicsController.SceneAcceleration = Vector3.zero;
            accelerationOwner = null;
        }
    }
}
