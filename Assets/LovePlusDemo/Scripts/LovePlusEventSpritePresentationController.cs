using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Displays original event sprite PNGs selected by native command 69.</summary>
    public sealed class LovePlusEventSpritePresentationController : MonoBehaviour,
        IScenarioNativeEventSpriteSink,
        IScenarioTicketCompletionSource
    {
        private const string EmbeddedRoot = "LovePlusDemo/EventSprites";
        private readonly Dictionary<string, Sprite> spriteCache =
            new Dictionary<string, Sprite>(StringComparer.Ordinal);
        private readonly Dictionary<long, uint> waitGenerations =
            new Dictionary<long, uint>();
        private LovePlusEventSpriteDocument database;
        private RectTransform root;
        private Image image;
        private AspectRatioFitter imageAspect;
        private Coroutine loadCoroutine;
        private string currentSpriteKey;
        private (Sprite Sprite, Texture2D Texture) releasedSprite;
        private uint generation;
        private bool loading;
        private bool displayEnabled = true;
        private bool useHighDefinitionAssets;
        private object nativeProcess;
        private NativePhase nativePhase = NativePhase.Idle;
        private int nativePhaseFrame;
        private bool releasingNativeSprite;

        private enum NativePhase
        {
            Idle = 2,
            Loading = 3,
            Binding = 4,
            Ready = 5,
            Releasing = 6
        }

        public uint EventSpriteMaskIndex { get; private set; }
        public int EventSpriteVariant { get; private set; }
        public LovePlusEventSpriteResolution Current { get; private set; }
        public bool IsLoading => loading || nativePhase is NativePhase.Loading or NativePhase.Binding;
        public bool IsReleasePending => releasedSprite.Sprite != null || releasedSprite.Texture != null;
        public bool IsVisible => root != null && root.gameObject.activeInHierarchy;
        public bool UseHighDefinitionAssets => useHighDefinitionAssets;
        public bool IsUsingHighDefinitionAsset { get; private set; }

        public event Action<LovePlusEventSpriteResolution, string> EventSpriteApplied;
        public event Action<uint, uint, uint, int> EventSpriteRequested;
        public event Action<uint, uint, string> EventSpriteUnavailable;
        public event Action EventSpriteCleared;
        public event Action EventSpriteChanging;

        public void Initialize(RectTransform parent, LovePlusEventSpriteDocument eventSpriteDatabase)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }
            database = eventSpriteDatabase ?? throw new ArgumentNullException(nameof(eventSpriteDatabase));
            EventSpriteMaskIndex = checked((uint)Mathf.Max(0, database.default_mask_index));
            EventSpriteVariant = database.default_variant;

            var container = new GameObject("Recovered LovePlus Event Sprite", typeof(RectTransform));
            root = (RectTransform)container.transform;
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            root.SetAsFirstSibling();

            var backdrop = container.AddComponent<Image>();
            backdrop.raycastTarget = false;
            backdrop.color = Color.black;

            var imageObject = new GameObject(
                "Event Sprite Image",
                typeof(RectTransform));
            var imageRect = (RectTransform)imageObject.transform;
            imageRect.SetParent(root, false);
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;

            image = imageObject.AddComponent<Image>();
            image.raycastTarget = false;
            image.preserveAspect = true;
            image.color = Color.white;
            imageAspect = imageObject.AddComponent<AspectRatioFitter>();
            imageAspect.aspectMode = AspectRatioFitter.AspectMode.None;
            container.SetActive(false);
        }

        public void ConfigureLookup(uint maskIndex, int variant)
        {
            EventSpriteMaskIndex = maskIndex;
            EventSpriteVariant = variant;
        }

        public void SetUseHighDefinitionAssets(bool enabled)
        {
            if (useHighDefinitionAssets == enabled)
            {
                return;
            }
            useHighDefinitionAssets = enabled;
            if (Current != null && nativePhase != NativePhase.Releasing)
            {
                // Keep the original command generation and its wait tickets.
                // In particular, do not hide dialogue or record another CG.
                LoadResolvedSprite(Current, keepCurrentVisible: true);
            }
        }

        public void StartEventSprite(uint selector, uint girl, bool displayEnabled)
        {
            if (database == null || root == null || image == null)
            {
                throw new InvalidOperationException(
                    "LovePlus event sprite controller is not initialized.");
            }
            RetireNativeProcess();
            EventSpriteRequested?.Invoke(selector, girl, EventSpriteMaskIndex, EventSpriteVariant);
            EventSpriteChanging?.Invoke();
            BeginGeneration();
            this.displayEnabled = displayEnabled;
            if (!database.TryResolve(
                    selector, girl, EventSpriteMaskIndex, EventSpriteVariant, out var resolution))
            {
                Current = null;
                IsUsingHighDefinitionAsset = false;
                root.gameObject.SetActive(false);
                var reason =
                    $"no table row for selector=0x{selector:x4}, girl={girl}, " +
                    $"maskIndex={EventSpriteMaskIndex}, variant={EventSpriteVariant}";
                EventSpriteUnavailable?.Invoke(selector, girl, reason);
                Debug.LogWarning("LOVEPLUS_EVENT_SPRITE_UNAVAILABLE: " + reason, this);
                return;
            }

            Current = resolution;
            root.gameObject.SetActive(false);
            LoadResolvedSprite(resolution, keepCurrentVisible: false);
        }

        public void StartEventSprite(uint selector, uint girl, uint season, int variant, bool display)
        {
            var previousSeason = EventSpriteMaskIndex;
            var previousVariant = EventSpriteVariant;
            try
            {
                ConfigureLookup(season, variant);
                StartEventSprite(selector, girl, display);
            }
            finally { ConfigureLookup(previousSeason, previousVariant); }
        }

        public void StartNativeEventSprite(object process, uint selector, uint girl, uint maskIndex, int variant, bool display)
        {
            SelectNativeProcess(process);
            // 1d24d0 refuses an unresolved row and cannot replace phase 3/4.
            if (nativePhase is NativePhase.Loading or NativePhase.Binding) return;
            if (!database.TryResolve(selector, girl, maskIndex, variant, out var resolution)) return;

            EventSpriteChanging?.Invoke();
            if (Current?.ResourceId == resolution.ResourceId && image.sprite != null)
            {
                // The native same-resource branch skips assignment of the
                // requested display byte and reuses the bound resource.
                Current = resolution;
                SetNativePhase(NativePhase.Binding);
                return;
            }

            BeginGeneration();
            displayEnabled = display;
            Current = resolution;
            root.gameObject.SetActive(false);
            ReleaseSprite(currentSpriteKey);
            image.sprite = null;
            IsUsingHighDefinitionAsset = false;
            releasingNativeSprite = false;
            SetNativePhase(NativePhase.Loading);
            LoadResolvedSprite(resolution, keepCurrentVisible: false);
        }

        public void EndNativeEventSprite(object process)
        {
            SelectNativeProcess(process);
            // 1d2350 only requests phase 6 once the sprite reaches phase 5.
            if (nativePhase == NativePhase.Ready)
            {
                EventSpriteChanging?.Invoke();
                SetNativePhase(NativePhase.Releasing);
            }
        }

        public void ObserveNativeEventSprite(uint selector, uint girl, uint maskIndex, int variant) =>
            EventSpriteRequested?.Invoke(selector, girl, maskIndex, variant);

        public bool IsNativeEventSpriteBusy(object process, uint command)
        {
            if (!ReferenceEquals(process, nativeProcess)) return false;
            // 7250c8 polls phases 3/4. 7250b4 reports ready only at phase 2.
            return command == 69 ? nativePhase is NativePhase.Loading or NativePhase.Binding :
                nativePhase != NativePhase.Idle;
        }

        private void SelectNativeProcess(object process)
        {
            if (ReferenceEquals(nativeProcess, process)) return;
            if (nativeProcess != null) ClearEventSprite(hideDialogue: false);
            RetireNativeProcess();
            nativeProcess = process;
        }

        private void RetireNativeProcess()
        {
            nativeProcess = null;
            releasingNativeSprite = false;
            SetNativePhase(NativePhase.Idle);
        }

        private void SetNativePhase(NativePhase phase)
        {
            nativePhase = phase;
            nativePhaseFrame = Time.frameCount;
        }

        private void Update()
        {
            if (Time.frameCount == nativePhaseFrame) return;
            if (nativePhase == NativePhase.Binding)
            {
                SetNativePhase(NativePhase.Ready);
                root.gameObject.SetActive(displayEnabled);
            }
            else if (nativePhase == NativePhase.Releasing)
            {
                if (!releasingNativeSprite)
                {
                    ClearEventSprite(hideDialogue: false);
                    releasingNativeSprite = true;
                }
                if (!IsReleasePending)
                {
                    releasingNativeSprite = false;
                    SetNativePhase(NativePhase.Idle);
                }
            }
        }

        private void LoadResolvedSprite(
            LovePlusEventSpriteResolution resolution,
            bool keepCurrentVisible)
        {
            var highDefinitionPath =
                "LovePlusDemo/HighDefinition/EventSprites/" +
                Path.GetFileNameWithoutExtension(resolution.Asset);
            var highDefinitionSprite = useHighDefinitionAssets
                ? LovePlus.Content.LovePlusResources.Load<Sprite>(highDefinitionPath)
                : null;
            if (highDefinitionSprite != null)
            {
                StopLoading();
                ApplySprite(
                    resolution,
                    highDefinitionSprite,
                    null,
                    highDefinitionPath,
                    highDefinition: true);
                return;
            }
            // An original-file load already in progress is still the same
            // presentation request, even after repeated quality changes.
            if (loading)
            {
                return;
            }
            var location = ResolveContentLocation(resolution);
            if (spriteCache.TryGetValue(location.RequestUri, out var cached))
            {
                ApplySprite(
                    resolution,
                    cached,
                    location.RequestUri,
                    location.DisplayPath);
                return;
            }

            loading = true;
            loadCoroutine = StartCoroutine(
                LoadSprite(resolution, location, generation, keepCurrentVisible));
        }

        public void EndEventSprite()
        {
            RetireNativeProcess();
            ClearEventSprite();
        }

        public void ResetForScenarioBoundary()
        {
            var wasActive = Current != null || IsLoading;
            RetireNativeProcess();
            if (wasActive) ClearEventSprite();
        }

        private void ClearEventSprite(bool hideDialogue = true)
        {
            if (hideDialogue) EventSpriteChanging?.Invoke();
            BeginGeneration();
            Current = null;
            IsUsingHighDefinitionAsset = false;
            var released = ReleaseSprite(currentSpriteKey);
            if (released.Sprite != null || released.Texture != null)
                releasedSprite = released;
            if (image != null) image.sprite = null;
            if (root != null)
            {
                root.gameObject.SetActive(false);
            }
            EventSpriteCleared?.Invoke();
        }

        public ScenarioAsyncTicket CreateWaitTicket()
        {
            if (!loading)
            {
                return null;
            }
            var ticket = new ScenarioAsyncTicket(
                ScenarioTicketKind.AllPresentation,
                generation,
                "eventSprite");
            waitGenerations.Add(ticket.Id, generation);
            return ticket;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket == null ||
                ticket.Kind != ScenarioTicketKind.AllPresentation ||
                !waitGenerations.TryGetValue(ticket.Id, out var ticketGeneration))
            {
                return false;
            }
            if (ticketGeneration == generation && loading)
            {
                return false;
            }
            waitGenerations.Remove(ticket.Id);
            return true;
        }

        private IEnumerator LoadSprite(
            LovePlusEventSpriteResolution resolution,
            ContentLocation location,
            uint activeGeneration,
            bool keepCurrentVisible)
        {
            byte[] spriteBytes;
            if (UnityScenarioAudioSink.TryGetLocalFilePath(location.RequestUri, out var localPath))
            {
                var readTask = System.Threading.Tasks.Task.Run(() => File.ReadAllBytes(localPath));
                while (!readTask.IsCompleted)
                {
                    yield return null;
                }
                if (activeGeneration != generation)
                {
                    yield break;
                }
                loadCoroutine = null;
                loading = false;
                if (readTask.IsFaulted)
                {
                    ReportUnavailable(
                        resolution,
                        $"content file is missing or unreadable: {location.DisplayPath}; " +
                        readTask.Exception?.GetBaseException().Message,
                        keepCurrentVisible);
                    yield break;
                }
                spriteBytes = readTask.Result;
            }
            else
            {
                using (var request = UnityWebRequest.Get(location.RequestUri))
                {
                    yield return request.SendWebRequest();
                    if (activeGeneration != generation)
                    {
                        yield break;
                    }
                    loadCoroutine = null;
                    loading = false;
                    if (request.result != UnityWebRequest.Result.Success)
                    {
                        ReportUnavailable(
                            resolution,
                            $"content file is missing or unreadable: {location.DisplayPath}; " +
                            request.error,
                            keepCurrentVisible);
                        yield break;
                    }
                    spriteBytes = request.downloadHandler.data;
                }
            }

            if (!TryCreateSprite(
                    spriteBytes,
                    resolution.Asset,
                    database.storage_width,
                    database.storage_height,
                    database.content_width,
                    database.content_height,
                    out var sprite,
                    out var error))
            {
                ReportUnavailable(resolution, error, keepCurrentVisible);
                yield break;
            }
            spriteCache.Add(location.RequestUri, sprite);
            ApplySprite(
                resolution,
                sprite,
                location.RequestUri,
                location.DisplayPath);
        }

        private void ApplySprite(
            LovePlusEventSpriteResolution resolution,
            Sprite sprite,
            string spriteKey,
            string path,
            bool highDefinition = false)
        {
            if (!string.Equals(currentSpriteKey, spriteKey, StringComparison.Ordinal))
            {
                ReleaseSprite(currentSpriteKey);
            }
            Current = resolution;
            IsUsingHighDefinitionAsset = highDefinition;
            currentSpriteKey = spriteKey;
            image.sprite = sprite;
            ConfigureImageLayout(sprite);
            if (nativePhase == NativePhase.Loading)
                SetNativePhase(NativePhase.Binding);
            if (nativePhase != NativePhase.Binding)
                root.gameObject.SetActive(displayEnabled);
            EventSpriteApplied?.Invoke(resolution, path);
            Debug.Log(
                $"LOVEPLUS_EVENT_SPRITE_APPLIED: selector=0x{resolution.RequestedSelector:x4}, " +
                $"girl={resolution.Girl}, row={resolution.TableRow}, " +
                $"resource=0x{resolution.ResourceId:x8}, display={displayEnabled}, " +
                $"asset={resolution.Asset}, path={path}",
                this);
        }

        private void ConfigureImageLayout(Sprite sprite)
        {
            var imageRect = image.rectTransform;
            // Configure while disabled: Editor's None mode otherwise replaces
            // the supplied image ratio with the current viewport ratio.
            imageAspect.enabled = false;
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = Vector2.zero;
            imageRect.offsetMax = Vector2.zero;
            image.preserveAspect = false;
            imageAspect.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            imageAspect.aspectRatio = sprite.rect.width / sprite.rect.height;
            imageAspect.enabled = true;
        }

        private void ReportUnavailable(
            LovePlusEventSpriteResolution resolution,
            string reason,
            bool keepCurrentVisible = false)
        {
            if (!keepCurrentVisible)
            {
                root.gameObject.SetActive(false);
                // A missing port resource has no native payload to bind.
                if (nativePhase == NativePhase.Loading)
                {
                    Current = null;
                    SetNativePhase(NativePhase.Idle);
                }
            }
            EventSpriteUnavailable?.Invoke(
                resolution.RequestedSelector, resolution.Girl, reason);
            Debug.LogWarning(
                $"LOVEPLUS_EVENT_SPRITE_UNAVAILABLE: " +
                $"selector=0x{resolution.RequestedSelector:x4}, " +
                $"girl={resolution.Girl}, asset={resolution.Asset}, reason={reason}",
                this);
        }

        private ContentLocation ResolveContentLocation(
            LovePlusEventSpriteResolution resolution)
        {
            var relative = resolution.ContentPath.Replace('/', Path.DirectorySeparatorChar);
            var external = Path.Combine(LovePlusExternalContentRoot.DefaultPath, relative);
            if (File.Exists(external))
            {
                return ContentLocation.ForFile(external);
            }

            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var source = Path.Combine(
                projectRoot,
                "resource",
                "textures",
                "converted",
                "partition0",
                "romfs",
                "Image",
                $"Package_{resolution.Row.physical_package:00000}",
                resolution.Asset);
            if (File.Exists(source))
            {
                return ContentLocation.ForFile(source);
            }

            var packageRelative =
                $"Package_{resolution.Row.physical_package:00000}/{resolution.Asset}";
            var embedded = LovePlus.Content.LovePlusResources.StreamingPath(EmbeddedRoot + "/" + packageRelative);
            return new ContentLocation(ToRequestUri(embedded), embedded);
        }

        private static bool TryCreateSprite(
            byte[] png,
            string assetName,
            int storageWidth,
            int storageHeight,
            int contentWidth,
            int contentHeight,
            out Sprite sprite,
            out string error)
        {
            sprite = null;
            try
            {
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = Path.GetFileNameWithoutExtension(assetName),
                    hideFlags = HideFlags.HideAndDontSave
                };
                if (png == null || png.Length == 0 ||
                    !texture.LoadImage(png, markNonReadable: true))
                {
                    UnityEngine.Object.Destroy(texture);
                    error = "Unity could not decode the event sprite PNG.";
                    return false;
                }
                Rect spriteRect;
                if (texture.width == storageWidth && texture.height == storageHeight &&
                    contentWidth > 0 && contentHeight > 0 &&
                    contentWidth <= texture.width && contentHeight <= texture.height)
                {
                    // Legacy 512x512 PICA200 padded texture: crop the valid top-left content region.
                    spriteRect = new Rect(
                        0f,
                        texture.height - contentHeight,
                        contentWidth,
                        contentHeight);
                }
                else if (texture.width > 0 && texture.height > 0)
                {
                    // Clean pre-cropped CG PNG (e.g. 384x512 or custom clean dimensions): use full frame.
                    spriteRect = new Rect(0f, 0f, texture.width, texture.height);
                }
                else
                {
                    var actualWidth = texture.width;
                    var actualHeight = texture.height;
                    UnityEngine.Object.Destroy(texture);
                    error =
                        $"Event sprite PNG has invalid dimensions {actualWidth}x{actualHeight}.";
                    return false;
                }
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                sprite = Sprite.Create(
                    texture,
                    spriteRect,
                    new Vector2(0.5f, 0.5f),
                    100f,
                    0u,
                    SpriteMeshType.FullRect);
                sprite.name = Path.GetFileNameWithoutExtension(assetName);
                sprite.hideFlags = HideFlags.HideAndDontSave;
                error = null;
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is ArgumentException)
            {
                error = exception.Message;
                return false;
            }
        }

        private (Sprite Sprite, Texture2D Texture) ReleaseSprite(string spriteKey)
        {
            if (string.IsNullOrEmpty(spriteKey) ||
                !spriteCache.TryGetValue(spriteKey, out var sprite))
            {
                return default;
            }
            spriteCache.Remove(spriteKey);
            if (image != null && image.sprite == sprite)
            {
                image.sprite = null;
            }
            var texture = sprite != null ? sprite.texture : null;
            if (sprite != null)
            {
                Destroy(sprite);
            }
            if (texture != null)
            {
                Destroy(texture);
            }
            if (string.Equals(
                    currentSpriteKey,
                    spriteKey,
                    StringComparison.Ordinal))
            {
                currentSpriteKey = null;
            }
            return (sprite, texture);
        }

        private void BeginGeneration()
        {
            generation++;
            StopLoading();
        }

        private void StopLoading()
        {
            loading = false;
            if (loadCoroutine != null)
            {
                StopCoroutine(loadCoroutine);
                loadCoroutine = null;
            }
        }

        private static string ToRequestUri(string path)
        {
            if (path.Contains("://") ||
                path.StartsWith("jar:", StringComparison.Ordinal))
            {
                return path;
            }
            return new Uri(path).AbsoluteUri;
        }

        private void OnDestroy()
        {
            BeginGeneration();
            foreach (var sprite in spriteCache.Values)
            {
                if (sprite == null)
                {
                    continue;
                }
                var texture = sprite.texture;
                Destroy(sprite);
                if (texture != null)
                {
                    Destroy(texture);
                }
            }
            spriteCache.Clear();
        }

        private readonly struct ContentLocation
        {
            public ContentLocation(string requestUri, string displayPath)
            {
                RequestUri = requestUri;
                DisplayPath = displayPath;
            }

            public string RequestUri { get; }
            public string DisplayPath { get; }

            public static ContentLocation ForFile(string path) =>
                new ContentLocation(ToRequestUri(path), path);
        }
    }
}
