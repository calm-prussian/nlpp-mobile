using System;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Single-screen output adapter for the original Home ItemSpriteProcess.
    /// It never owns inventory or saved history, and never consumes pointer input.</summary>
    public sealed class LovePlusItemSpritePresenter : MonoBehaviour
    {
        private LovePlusItemSpriteProcess process;
        private RectTransform panel;
        private CanvasGroup group;
        private LovePlusHighDefinitionUiRawImage icon;
        private Text label;
        private Texture2D picture;
        private CancellationTokenSource loading;
        private ScenarioRuntime runtime;
        private Action<ScenarioRuntime, Exception> failed;
        private bool retired, surfaceVisible = true;
        private static readonly Vector2 ArtworkBounds = new Vector2(100, 88);
        public LovePlusItemSpriteProcess Process => process;
        public bool IsRetired => retired;
        public int LoadedPictures { get; private set; }
        public int PresentedItems { get; private set; }
        public bool HasVisibleArtwork => !retired && surfaceVisible && process.Visible && picture != null && panel.gameObject.activeInHierarchy;
        public bool IsPresenting => !retired && surfaceVisible && process != null && process.Visible;
        public string PresentedName => label == null ? null : label.text;
        public string ArtworkKey { get; private set; }
        public static long NowNanoseconds => checked((long)(Time.realtimeSinceStartupAsDouble * 1000000000d));

        public void Initialize(Transform parent, Font font)
        {
            if (process != null || font == null || parent == null) throw new InvalidOperationException("Item sprite needs one actual UI surface/font.");
            panel = new GameObject("Item Sprite", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            panel.SetParent(parent, false); panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
            panel.sizeDelta = new Vector2(152, 138);
            group = panel.GetComponent<CanvasGroup>(); group.interactable = false; group.blocksRaycasts = false;
            var backing = panel.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            backing.ConfigureBorder(11, 1.25f, Color.white, .45f);
            backing.color = new Color32(226, 231, 233, 222);
            backing.raycastTarget = false;
            var art = new GameObject("Item Artwork", typeof(RectTransform)).GetComponent<RectTransform>();
            art.SetParent(panel, false); art.sizeDelta = ArtworkBounds; art.anchoredPosition = new Vector2(0, 16);
            icon = art.gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>(); icon.raycastTarget = false;
            var plate = new GameObject("Caption Plate", typeof(RectTransform)).GetComponent<RectTransform>();
            plate.SetParent(panel, false);
            plate.sizeDelta = new Vector2(140, 26);
            plate.anchoredPosition = new Vector2(0, -50);
            var caption = plate.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            caption.Configure(7);
            caption.color = new Color32(255, 255, 255, 238);
            caption.raycastTarget = false;
            var title = new GameObject("Item Name", typeof(RectTransform)).GetComponent<RectTransform>();
            title.SetParent(plate, false); title.sizeDelta = new Vector2(132, 24);
            label = title.gameObject.AddComponent<Text>(); LovePlusFonts.Bind(label, font); label.fontSize = 12;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 8; label.resizeTextMaxSize = 12;
            label.alignment = TextAnchor.MiddleCenter; label.color = new Color32(52, 52, 52, 255); label.raycastTarget = false;
            process = new LovePlusItemSpriteProcess();
            process.ResourceRequested += BeginPicture;
            process.ResourceReleased += (_, __) => ReleasePicture();
            process.PreparePresentation += request => { label.text = request.Name; PresentedItems++; };
            process.DestroyItemPresentation += () => { if (panel != null) panel.gameObject.SetActive(false); };
            //The native Home waits for the base UI before starting its script.
            //These readiness signals refer to the actual created Unity objects.
            process.Initialize(1, NowNanoseconds);
            process.SetBaseResourcesReady(label.font != null && backing != null);
            process.SetGeometryReady(panel != null && art != null);
            process.Tick(NowNanoseconds);
            panel.gameObject.SetActive(false);
        }

        public void BindRuntime(ScenarioRuntime owner, Action<ScenarioRuntime, Exception> onFailure)
        { if (retired || process == null) throw new ObjectDisposedException(nameof(LovePlusItemSpritePresenter)); runtime = owner; failed = onFailure; surfaceVisible = true; }
        public void SetSurfaceVisible(bool visible) { surfaceVisible = visible; if (!visible && panel != null) panel.gameObject.SetActive(false); }

        private async void BeginPicture(LovePlusItemSpriteProcess.Request request, long generation)
        {
            var owner = runtime;
            var source = new CancellationTokenSource(); loading = source;
            try
            {
                var entry = LovePlusInventoryPresentationCatalog.Resolve(request.Category, request.Item);
                if (entry.IconSelector != request.Icon || string.IsNullOrEmpty(entry.Artwork))
                    throw new InvalidOperationException("Original item sprite metadata is unavailable.");
                var root = LovePlusResources.RomRoot ?? LovePlusExternalContentRoot.DefaultPath;
                var bytes = await Task.Run(() => LovePlusInventoryPanelUi.ReadPicture(root, entry.Artwork), source.Token);
                source.Token.ThrowIfCancellationRequested();
                if (retired || !ReferenceEquals(loading, source) || process.ResourceGeneration != generation) return;
                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(bytes, true)) { Destroy(texture); throw new InvalidOperationException("Invalid item sprite image: " + entry.Artwork); }
                texture.name = "LovePlusDemo/UI/InventoryArtwork/" + entry.Artwork;
                texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
                picture = texture; ArtworkKey = entry.Artwork;
                LovePlusHighDefinitionUi.RegisterExternalSource(texture, texture.name);
                var scale = Mathf.Min(ArtworkBounds.x / texture.width, ArtworkBounds.y / texture.height);
                icon.rectTransform.sizeDelta = new Vector2(texture.width * scale, texture.height * scale);
                icon.texture = texture; LoadedPictures++;
                process.CompleteItemResource(generation, true);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (retired || !ReferenceEquals(loading, source) || process.ResourceGeneration != generation) return;
                if (ReferenceEquals(runtime, owner) && owner != null && owner.Status != ScenarioRuntimeStatus.Completed && owner.Status != ScenarioRuntimeStatus.Faulted)
                    failed?.Invoke(owner, error);
                else Debug.LogWarning("LOVEPLUS_ITEM_SPRITE_RETIRED_OUTPUT_FAILED: " + error);
                Retire();
            }
        }

        private void Update()
        {
            if (retired || process == null) return;
            try
            {
                process.Tick(NowNanoseconds);
                var visible = surfaceVisible && process.Visible && picture != null;
                panel.gameObject.SetActive(visible);
                if (!visible) return;
                //Original top-screen coordinates are adapted to the existing
                //portrait canvas; all motion/alpha remain the native model's.
                panel.anchoredPosition = new Vector2(0, 120f - process.Position);
                group.alpha = process.Alpha;
            }
            catch (Exception error)
            {
                if (runtime != null && runtime.Status != ScenarioRuntimeStatus.Completed && runtime.Status != ScenarioRuntimeStatus.Faulted)
                    failed?.Invoke(runtime, error);
                else Debug.LogWarning("LOVEPLUS_ITEM_SPRITE_OUTPUT_FAILED: " + error);
                Retire();
            }
        }

        private void ReleasePicture()
        {
            var source = loading; loading = null;
            source?.Cancel(); source?.Dispose();
            if (icon != null) icon.texture = null;
            if (picture == null) return;
            LovePlusHighDefinitionUi.UnregisterExternalSource(picture); Destroy(picture); picture = null;
            ArtworkKey = null;
        }
        public void Retire()
        {
            if (retired) return;
            retired = true; runtime = null; failed = null;
            process?.Dispose(); ReleasePicture();
            if (panel != null) { panel.gameObject.SetActive(false); Destroy(panel.gameObject); panel = null; }
        }
        private void OnDestroy() => Retire();
    }
}
