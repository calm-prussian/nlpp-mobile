using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using LovePlus.Content;
using LovePlus.Demo;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    public sealed class LovePlusPerformanceDebugPage : MonoBehaviour
    {
        private sealed class PackedMotionPhase
        {
            public LovePlusAnimationPackEntry Primary;
            public LovePlusAnimationPackEntry[] Auxiliaries =
                Array.Empty<LovePlusAnimationPackEntry>();
        }

        private const int ModelLayer = 9;
        private const int MaximumTraceRows = 250;
        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");
        private static readonly string[] CatalogCharacterFilters =
            { "HERO", "ALL", "SHARED", "MANAKA", "RINKO", "NENE", "NONCHAR" };
        private static readonly string[] CatalogFormatFilters = { "MOT", "ALL", "MANM" };
        private static readonly string[] FashionPartLabels =
        {
            "OUTFIT",
            "BODY",
            "UPPER",
            "LOWER",
            "WAIST",
            "HAIR",
            "HEAD",
            "NECK",
            "HAND",
            "FACE",
            "HANDS",
            "FULL",
            "OTHER"
        };
        private static readonly string[] QuickAccessoryRoles =
        {
            "head_accessory",
            "neck_accessory",
            "hand_accessory",
            "character_effect",
            "other_character_component"
        };

        private readonly Button[] characterButtons = new Button[3];
        private readonly Button[] actionLoopButtons = new Button[2];
        private readonly Button[] quickFashionButtons = new Button[6];
        private readonly Text[] quickFashionLabels = new Text[3];
        private readonly int[] quickFashionPositions = new int[3];
        private const int CatalogRowsPerPage = 9;
        private const int MotionRowsPerPage = 5;
        private const int FashionRowsPerPage = 5;
        private readonly float[] panelScrollPositions = { 1f, 1f, 1f, 1f, 1f, 1f };
        private readonly HashSet<uint>[] equippedItems =
        {
            new HashSet<uint>(), new HashSet<uint>(), new HashSet<uint>()
        };
        private readonly List<TraceEntry> trace = new List<TraceEntry>();
        private readonly List<LovePlusAnimationRuntimePlayer> catalogAuxiliaryPlayers =
            new List<LovePlusAnimationRuntimePlayer>();

        private Font font;
        private Action onBack;
        private LovePlusContentScanResult scan;
        private LovePlusPerformanceLibrary library;
        private LovePlusAnimationPackLibrary animationLibrary;
        private LovePlusModelDebugLibrary fullModelLibrary;
        private LovePlusLoadedPerformanceModel loaded;
        private LovePlusLoadedDebugModel catalogModel;
        private readonly Dictionary<FashionPart, LovePlusLoadedDebugModel>
            fashionComponents =
                new Dictionary<FashionPart, LovePlusLoadedDebugModel>();
        private readonly Dictionary<FashionPart, string> fashionComponentIds =
            new Dictionary<FashionPart, string>();
        private LovePlusAnimationRuntimePlayer catalogPlayer;
        private CancellationTokenSource loadCancellation;
        private CancellationTokenSource catalogLoadCancellation;
        private CancellationTokenSource fashionLoadCancellation;
        private int loadGeneration;
        private int catalogLoadGeneration;
        private int selectedCharacter;
        private PerformanceTab selectedTab = PerformanceTab.Motion;
        private LovePlusAnimationPackEntry selectedAnimation;
        private PackedMotionPhase[] packedMotionPhases = Array.Empty<PackedMotionPhase>();
        private int packedMotionPhaseIndex = -1;
        private int packedMotionGeneration;
        private bool packedMotionAdvancing;
        private bool packedMotionPhaseComplete;
        private bool packedMotionWrap;
        private bool packedMotionDefaultWrap;
        private uint packedMotionSelector;
        private int catalogPage;
        private int catalogCharacterFilter;
        private int catalogFormatFilter;
        private int catalogLayerFilter;
        private string catalogQuery = string.Empty;
        private int motionPage;
        private string motionQuery = string.Empty;
        private int fashionPage;
        private string fashionQuery = string.Empty;
        private FashionPart fashionPart;
        private bool queueMotion;
        private bool actionLoopEnabled;
        private bool quickFashionBusy;
        private int modelVariantAxis;
        private float yaw;
        private float pitch;
        private float modelScale = 1f;
        private float distanceScale = 1f;
        private float fov = 36f;
        private bool faceFrame;
        private string selectedVariantId;
        private uint requestSelector;
        private uint requestVariant;
        private float nextStatusRefresh;
        private bool catalogFrame;
        private Vector3 catalogFrameCenter;
        private float catalogFrameSpan = 1f;

        private GameObject sceneRoot;
        private Transform modelPivot;
        private Camera modelCamera;
        private RenderTexture renderTexture;
        private RawImage viewport;
        private RawImage fullscreenViewport;
        private Text viewportStatus;
        private Text viewportMetrics;
        private Text fullscreenTitle;
        private Text notice;
        private Button characterMenuButton;
        private Text characterMenuLabel;
        private Button actionMenuButton;
        private Text actionMenuLabel;
        private Button actionPreviousButton;
        private Button actionNextButton;
        private GameObject characterDropdownRoot;
        private GameObject panelModalRoot;
        private RectTransform panelSheet;
        private Text panelTitle;
        private GameObject fullscreenRoot;
        private RectTransform panelContent;
        private ScrollRect panelScroll;
        private InputField selectorInput;
        private InputField variantInput;
        private InputField catalogSearchInput;
        private InputField motionSearchInput;
        private InputField fashionSearchInput;

        public void Initialize(Font value, Action backAction)
        {
            font = value;
            onBack = backAction;
            BuildWorld();
            BuildInterface();
        }

        public void Show(LovePlusContentScanResult value)
        {
            scan = value;
            sceneRoot.SetActive(true);
            CloseFullscreen();
            if (!LovePlusPerformanceLibrary.TryCreate(value, out library, out var error))
            {
                viewportStatus.text = "PERFORMANCE CONTENT ERROR";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = error;
                notice.text = error;
                notice.color = ErrorColor;
                return;
            }
            if (!LovePlusAnimationPackLibrary.TryCreate(value, out animationLibrary, out error))
            {
                viewportStatus.text = "FULL ANIMATION CONTENT ERROR";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = error;
                notice.text = error;
                notice.color = ErrorColor;
                return;
            }
            if (!LovePlusModelDebugLibrary.TryCreate(value, out fullModelLibrary, out error))
            {
                viewportStatus.text = "FULL MODEL CONTENT ERROR";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = error;
                notice.text = error;
                notice.color = ErrorColor;
                return;
            }
            UpdateQuickControls();
            SelectCharacter(Mathf.Clamp(selectedCharacter, 0, library.Characters.Count - 1));
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (fullscreenRoot != null && fullscreenRoot.activeSelf)
                {
                    CloseFullscreen();
                    return;
                }
                if (panelModalRoot != null && panelModalRoot.activeSelf)
                {
                    ClosePanel();
                    return;
                }
                if (characterDropdownRoot != null && characterDropdownRoot.activeSelf)
                {
                    CloseCharacterDropdown();
                    return;
                }
                Back();
                return;
            }
            if (catalogPlayer != null)
            {
                catalogPlayer.Tick(Time.unscaledDeltaTime);
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.Tick(Time.unscaledDeltaTime);
                }
                if (packedMotionPhases.Length > 0 &&
                    !packedMotionAdvancing &&
                    !packedMotionPhaseComplete &&
                    !catalogPlayer.IsPlaying &&
                    catalogAuxiliaryPlayers.All(value => !value.IsPlaying))
                {
                    _ = AdvancePackedMotionAsync(packedMotionGeneration);
                }
            }
            if ((loaded == null && catalogPlayer == null) || Time.unscaledTime < nextStatusRefresh)
            {
                return;
            }
            nextStatusRefresh = Time.unscaledTime + 0.1f;
            UpdatePlaybackStatus();
        }

        private void OnDisable()
        {
            ClosePanel();
            CloseCharacterDropdown();
            CloseFullscreen();
            CancelLoad();
            CancelCatalogLoad();
            CancelFashionLoad();
            CancelPackedMotionPlayback(false);
            ClearFashionComponents();
            UnloadCatalogModel();
            UnloadModel();
            if (sceneRoot != null) sceneRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            ClosePanel();
            CloseCharacterDropdown();
            CancelLoad();
            CancelCatalogLoad();
            CancelFashionLoad();
            CancelPackedMotionPlayback(false);
            ClearFashionComponents();
            UnloadCatalogModel();
            UnloadModel();
            if (renderTexture != null)
            {
                renderTexture.Release();
                Destroy(renderTexture);
            }
            if (sceneRoot != null) Destroy(sceneRoot);
        }

        private async void SelectCharacter(int index)
        {
            if (library == null || index < 0 || index >= library.Characters.Count)
            {
                return;
            }
            CancelPackedMotionPlayback(false);
            CancelFashionLoad();
            ClearFashionComponents();
            selectedCharacter = index;
            selectedAnimation = null;
            catalogCharacterFilter = 0;
            catalogPage = 0;
            motionPage = 0;
            fashionPage = 0;
            fashionQuery = string.Empty;
            Array.Clear(quickFashionPositions, 0, quickFashionPositions.Length);
            for (var buttonIndex = 0; buttonIndex < characterButtons.Length; buttonIndex++)
            {
                SetButtonSelected(characterButtons[buttonIndex], buttonIndex == index);
            }
            var character = library.Characters[index];
            UpdateCharacterMenuLabel();
            CloseCharacterDropdown();
            var baseline = library.VariantsFor(character.id).First(value => value.selector < 0);
            await LoadVariantAsync(baseline.id, false);
        }

        private async System.Threading.Tasks.Task LoadVariantAsync(
            string variantId,
            bool attachAccessory)
        {
            CancelPackedMotionPlayback(false);
            var variant = library.FindVariant(variantId);
            if (variant == null)
            {
                AddTrace(TraceSeverity.Error, "fashionSetCloth", "Unknown visual variant " + variantId);
                return;
            }
            var character = library.FindCharacter(variant.character_id);
            var items = equippedItems[character.story_girl_axis];
            var missingItems = variant.required_item_selectors
                .Where(value => !items.Contains((uint)value))
                .ToArray();
            if (missingItems.Length > 0)
            {
                var detail = "REQUIRES ITEM " + string.Join(",", missingItems);
                AddTrace(TraceSeverity.Error, "fashionSetCloth", detail);
                notice.text = detail + "  Add it first, then apply the variant again.";
                notice.color = ErrorColor;
                RenderPanel();
                return;
            }

            CancelCatalogLoad();
            DisposeCatalogPlayer();
            UnloadCatalogModel();
            CancelFashionLoad();
            ClearFashionComponents();
            CancelLoad();
            UnloadModel();
            var cancellation = new CancellationTokenSource();
            loadCancellation = cancellation;
            var token = cancellation.Token;
            var generation = ++loadGeneration;
            var asset = library.CreateAsset(character.id, variant.id);
            viewportStatus.text = "LOADING " + character.display_name;
            viewportStatus.color = WarningColor;
            viewportMetrics.text = asset.ModelFile.RelativePath;
            notice.text = "glTFast decode + motion/face layer setup";
            notice.color = MutedColor;
            SetCharacterButtonsEnabled(false);
            try
            {
                var result = await LovePlusLoadedPerformanceModel.LoadAsync(
                    asset,
                    library.Presentation,
                    modelPivot,
                    ModelLayer,
                    attachAccessory,
                    token);
                if (generation != loadGeneration || token.IsCancellationRequested)
                {
                    result.Dispose();
                    return;
                }
                loaded = result;
                catalogFrame = false;
                selectedVariantId = variant.id;
                var variants = library.VariantsFor(character.id).ToArray();
                quickFashionPositions[(int)QuickFashionSlot.Outfit] =
                    Mathf.Max(0, Array.FindIndex(variants, value => value.id == variant.id));
                quickFashionPositions[(int)QuickFashionSlot.Hair] = 0;
                quickFashionPositions[(int)QuickFashionSlot.Accessory] = 0;
                modelVariantAxis = 0;
                loaded.Presentation.MotionModelVariantAxis = modelVariantAxis;
                ResetView(false);
                var firstSelector = character.opening_motion_selectors.FirstOrDefault();
                if (selectedTab != PerformanceTab.Catalog)
                {
                    RequestMotion((uint)firstSelector, false);
                }
                viewportStatus.text = character.display_name + "  READY";
                viewportStatus.color = GoodColor;
                notice.text = selectedTab == PerformanceTab.Catalog
                    ? $"FULL ANIM READY  {animationLibrary.Entries.Count} entries"
                    : $"{result.AnimationClips.Length} clips imported  {variant.display_name}  /  drag rotate · pinch zoom";
                notice.color = GoodColor;
                AddTrace(
                    TraceSeverity.Success,
                    "modelLoad",
                    $"{variant.id} clips={result.AnimationClips.Length}" +
                    (result.AccessoryAttached ? " accessory@" + result.AccessoryHost : string.Empty));
                RenderPanel();
                UpdateQuickControls();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception)
            {
                viewportStatus.text = "MODEL LOAD FAILED";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = exception.Message;
                notice.text = exception.Message;
                notice.color = ErrorColor;
                AddTrace(TraceSeverity.Error, "modelLoad", exception.Message);
                Debug.LogException(exception);
                RenderPanel();
            }
            finally
            {
                if (generation == loadGeneration) SetCharacterButtonsEnabled(true);
                if (ReferenceEquals(loadCancellation, cancellation))
                {
                    loadCancellation = null;
                    cancellation.Dispose();
                }
            }
        }

        private void RequestMotion(uint selector, bool queued)
        {
            requestSelector = selector;
            if (selectorInput != null) selectorInput.text = selector.ToString(CultureInfo.InvariantCulture);
            if (loaded == null)
            {
                AddTrace(TraceSeverity.Error, queued ? "nextMotion" : "motion", "MODEL NOT READY");
                return;
            }
            if (!TryGetMotionTarget(selector, out var target, out var reason))
            {
                AddTrace(TraceSeverity.Error, queued ? "nextMotion" : "motion", reason);
                notice.text = reason;
                notice.color = ErrorColor;
                return;
            }
            var missing = MissingClips(target).ToArray();
            if (missing.Length == 0)
            {
                CancelPackedMotionPlayback(true);
                loaded.Presentation.SetDebugLoopMotion(actionLoopEnabled);
                loaded.Presentation.RequestMotion(selector, queued);
                var success = $"selector={selector} source=GLB pkg={target.package_id:D5} phases={target.portable_distinct_phase_sequence.Length}";
                AddTrace(queued ? TraceSeverity.Queued : TraceSeverity.Success,
                    queued ? "nextMotion" : "motion", success);
                notice.text = queued ? "MOTION QUEUED  " + success : "MOTION APPLIED  " + success;
                notice.color = queued ? WarningColor : GoodColor;
                UpdateQuickControls();
                return;
            }
            if (!TryBuildPackedMotionPhases(target, out var phases, out var packReason))
            {
                var detail = $"selector={selector} {packReason}";
                AddTrace(TraceSeverity.Error, queued ? "nextMotion" : "motion", detail);
                notice.text = detail;
                notice.color = ErrorColor;
                return;
            }
            _ = PlayPackedMotionAsync(selector, target, phases, queued);
        }

        private void RequestFace(uint selector, bool queued)
        {
            requestSelector = selector;
            if (selectorInput != null) selectorInput.text = selector.ToString(CultureInfo.InvariantCulture);
            if (catalogPlayer != null)
            {
                CancelPackedMotionPlayback(true);
            }
            if (loaded == null || !library.Presentation.TryGetFace(selector, out var preset))
            {
                var reason = loaded == null ? "MODEL NOT READY" : $"selector={selector} OUT OF RANGE (0..63)";
                AddTrace(TraceSeverity.Error, queued ? "nextFace" : "setFace", reason);
                notice.text = reason;
                notice.color = ErrorColor;
                return;
            }
            var missingBefore = loaded.Presentation.MissingFaceClipCount;
            loaded.Presentation.RequestFace(selector, queued);
            var failed = loaded.Presentation.MissingFaceClipCount > missingBefore;
            var detail = $"selector={selector} brow={preset.brow_index} eye={preset.eye_pose_pair_index} mouth={preset.mouth_group}";
            AddTrace(failed ? TraceSeverity.Error : queued ? TraceSeverity.Queued : TraceSeverity.Success,
                queued ? "nextFace" : "setFace", detail);
            notice.text = (failed ? "FACE CLIP MISSING  " : "FACE APPLIED  ") + detail;
            notice.color = failed ? ErrorColor : GoodColor;
        }

        private bool TryGetMotionTarget(uint selector, out LovePlusMotionTargetData target, out string reason)
        {
            target = null;
            reason = null;
            var character = CurrentCharacter;
            if (character == null || !library.Presentation.TryGetMotionTarget(
                    selector, character.character_axis, modelVariantAxis, out target))
            {
                reason = $"selector={selector} OUT OF RANGE";
                return false;
            }
            if (target.phase_groups.Length == 0 || target.portable_distinct_phase_sequence.Length == 0)
            {
                reason = $"selector={selector} SPECIAL TABLE UNSUPPORTED  pkg={target.package_id:D5}";
                return false;
            }
            return true;
        }

        private IEnumerable<string> MissingClips(LovePlusMotionTargetData target)
        {
            if (loaded == null) yield break;
            foreach (var phaseIndex in target.portable_distinct_phase_sequence)
            {
                var phase = target.phase_groups[phaseIndex - 1];
                if (!loaded.HasClip(phase.primary)) yield return phase.primary;
                foreach (var auxiliary in phase.auxiliaries)
                {
                    if (!loaded.HasClip(auxiliary)) yield return auxiliary;
                }
            }
        }

        private bool TryBuildPackedMotionPhases(
            LovePlusMotionTargetData target,
            out PackedMotionPhase[] phases,
            out string reason)
        {
            phases = Array.Empty<PackedMotionPhase>();
            reason = null;
            if (animationLibrary == null)
            {
                reason = "FULL ANIMATION PACK UNAVAILABLE";
                return false;
            }
            if (target == null || target.phase_groups == null ||
                target.portable_distinct_phase_sequence == null ||
                target.portable_distinct_phase_sequence.Length == 0)
            {
                reason = "SPECIAL TABLE UNSUPPORTED";
                return false;
            }
            var result = new List<PackedMotionPhase>();
            foreach (var phaseIndex in target.portable_distinct_phase_sequence)
            {
                if (phaseIndex <= 0 || phaseIndex > target.phase_groups.Length)
                {
                    reason = $"INVALID PHASE {phaseIndex}";
                    return false;
                }
                var phase = target.phase_groups[phaseIndex - 1];
                var primary = animationLibrary.FindMotion(target.package_id, phase.primary);
                if (!IsPlayable(primary))
                {
                    reason = $"PACK ENTRY UNAVAILABLE  {phase.primary}";
                    return false;
                }
                var auxiliaries = new List<LovePlusAnimationPackEntry>();
                foreach (var clip in phase.auxiliaries ?? Array.Empty<string>())
                {
                    var auxiliary = animationLibrary.FindMotion(target.package_id, clip);
                    if (!IsPlayable(auxiliary))
                    {
                        reason = $"PACK ENTRY UNAVAILABLE  {clip}";
                        return false;
                    }
                    auxiliaries.Add(auxiliary);
                }
                result.Add(new PackedMotionPhase
                {
                    Primary = primary,
                    Auxiliaries = auxiliaries.ToArray()
                });
            }
            phases = result.ToArray();
            return phases.Length > 0;
        }

        private static bool IsPlayable(LovePlusAnimationPackEntry entry) =>
            entry != null && entry.status == "valid";

        private async System.Threading.Tasks.Task PlayPackedMotionAsync(
            uint selector,
            LovePlusMotionTargetData target,
            PackedMotionPhase[] phases,
            bool queued)
        {
            CancelPackedMotionPlayback(true);
            packedMotionSelector = selector;
            packedMotionPhases = phases;
            packedMotionPhaseIndex = 0;
            packedMotionDefaultWrap =
                target.portable_terminal_behavior == "wrap_to_phase_1";
            packedMotionWrap = packedMotionDefaultWrap || actionLoopEnabled;
            packedMotionPhaseComplete = false;
            UpdateQuickControls();
            var generation = packedMotionGeneration;
            var detail =
                $"selector={selector} source=LPAP pkg={target.package_id:D5} phases={phases.Length}" +
                (queued ? " queue=fallback-immediate" : string.Empty);
            AddTrace(
                queued ? TraceSeverity.Queued : TraceSeverity.Success,
                queued ? "nextMotionPack" : "motionPack",
                detail);
            await PlayPackedMotionPhaseAsync(generation);
        }

        private async System.Threading.Tasks.Task PlayPackedMotionPhaseAsync(int generation)
        {
            if (generation != packedMotionGeneration ||
                packedMotionPhaseIndex < 0 ||
                packedMotionPhaseIndex >= packedMotionPhases.Length)
            {
                return;
            }
            packedMotionAdvancing = true;
            packedMotionPhaseComplete = false;
            var phase = packedMotionPhases[packedMotionPhaseIndex];
            try
            {
                await PlayCatalogEntryAsync(
                    phase.Primary,
                    true,
                    phase.Auxiliaries,
                    false);
                if (generation != packedMotionGeneration ||
                    catalogPlayer == null ||
                    catalogPlayer.Entry.id != phase.Primary.id)
                {
                    return;
                }
                var phaseNumber = packedMotionPhaseIndex + 1;
                viewportStatus.text = $"#{packedMotionSelector}  PHASE {phaseNumber}/{packedMotionPhases.Length}";
                viewportStatus.color = GoodColor;
                notice.text =
                    $"MOTION APPLIED  selector={packedMotionSelector} source=LPAP " +
                    $"phase={phaseNumber}/{packedMotionPhases.Length} clip={phase.Primary.name}" +
                    (phase.Auxiliaries.Length > 0
                        ? $" auxiliaries={phase.Auxiliaries.Length}"
                        : string.Empty);
                notice.color = GoodColor;
                var auxiliaryMapped = catalogAuxiliaryPlayers.Sum(value => value.MappedTrackCount);
                var auxiliaryUnmapped = catalogAuxiliaryPlayers.Sum(value => value.UnmappedTrackCount);
                AddTrace(
                    TraceSeverity.Success,
                    "motionPackPhase",
                    $"selector={packedMotionSelector} phase={phaseNumber}/{packedMotionPhases.Length} " +
                    $"primary={phase.Primary.name} auxiliaries={phase.Auxiliaries.Length} " +
                    $"auxMapped={auxiliaryMapped} auxUnmapped={auxiliaryUnmapped}");
                UpdatePlaybackStatus();
                RenderPanel();
            }
            finally
            {
                if (generation == packedMotionGeneration)
                {
                    packedMotionAdvancing = false;
                }
            }
        }

        private async System.Threading.Tasks.Task AdvancePackedMotionAsync(int generation)
        {
            if (generation != packedMotionGeneration || packedMotionPhases.Length == 0)
            {
                return;
            }
            var next = packedMotionPhaseIndex + 1;
            if (next >= packedMotionPhases.Length)
            {
                if (packedMotionWrap)
                {
                    next = 0;
                }
                else
                {
                    packedMotionPhaseComplete = true;
                    notice.text =
                        $"MOTION COMPLETE  selector={packedMotionSelector} source=LPAP " +
                        $"phases={packedMotionPhases.Length}";
                    notice.color = GoodColor;
                    AddTrace(
                        TraceSeverity.Success,
                        "motionPackComplete",
                        $"selector={packedMotionSelector} phases={packedMotionPhases.Length}");
                    RenderPanel();
                    return;
                }
            }
            packedMotionPhaseIndex = next;
            await PlayPackedMotionPhaseAsync(generation);
        }

        private void CancelPackedMotionPlayback(bool restorePresentation)
        {
            packedMotionGeneration++;
            packedMotionPhases = Array.Empty<PackedMotionPhase>();
            packedMotionPhaseIndex = -1;
            packedMotionAdvancing = false;
            packedMotionPhaseComplete = false;
            packedMotionWrap = false;
            packedMotionDefaultWrap = false;
            DisposeCatalogPlayer();
            selectedAnimation = null;
            UpdateQuickControls();
            if (restorePresentation && loaded != null)
            {
                loaded.Presentation.enabled = true;
            }
        }

        private void BuildWorld()
        {
            sceneRoot = new GameObject("M7 Performance Debug World");
            sceneRoot.SetActive(false);
            modelPivot = new GameObject("Performance Model Pivot").transform;
            modelPivot.SetParent(sceneRoot.transform, false);
            SetLayerRecursively(modelPivot.gameObject, ModelLayer);

            var cameraObject = new GameObject("Performance Debug Camera", typeof(Camera));
            cameraObject.transform.SetParent(sceneRoot.transform, false);
            modelCamera = cameraObject.GetComponent<Camera>();
            modelCamera.clearFlags = CameraClearFlags.SolidColor;
            modelCamera.backgroundColor = Hex("DCE5E1");
            modelCamera.cullingMask = 1 << ModelLayer;
            modelCamera.nearClipPlane = 0.02f;
            modelCamera.farClipPlane = 30f;
            modelCamera.fieldOfView = fov;
            modelCamera.allowHDR = false;
            modelCamera.allowMSAA = true;
            renderTexture = new RenderTexture(720, 1440, 24, RenderTextureFormat.ARGB32)
            {
                name = "M7 Performance View",
                antiAliasing = 2,
                useMipMap = false
            };
            renderTexture.Create();
            modelCamera.targetTexture = renderTexture;
        }

        private void BuildInterface()
        {
            var root = (RectTransform)transform;
            var backdrop = CreateRect("Backdrop", root);
            Stretch(backdrop);
            AddImage(backdrop.gameObject, CanvasColor);
            backdrop.SetAsFirstSibling();

            CreateHeader(
                root,
                "ANIMATION LAB",
                "3 HEROINES  /  COMPLETE MOTION LIBRARY",
                "BACK",
                Back);

            var viewportRect = CreateRect("Viewport", root);
            Anchor(viewportRect, 0f, 0f, 1f, 1f, 0f, 0f, 0f, -64f);
            var viewportBackground = AddImage(viewportRect.gameObject, Hex("DCE5E1"));
            viewportBackground.raycastTarget = true;
            var renderRect = CreateRect("Render Texture", viewportRect);
            Stretch(renderRect);
            viewport = renderRect.gameObject.AddComponent<RawImage>();
            viewport.texture = renderTexture;
            viewport.color = Color.white;
            viewport.raycastTarget = true;
            var orbit = renderRect.gameObject.AddComponent<LovePlusModelOrbitInput>();
            orbit.Dragged += OnOrbitDragged;
            orbit.Scrolled += OnOrbitScrolled;
            orbit.Pinched += OnOrbitPinched;

            var statusBand = CreateRect("Status Band", viewportRect);
            Anchor(statusBand, 0f, 1f, 1f, 1f, 0f, -72f, 0f, 0f);
            AddImage(statusBand.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.82f));
            viewportStatus = CreateText("Status", statusBand, "PERFORMANCE CONTENT", 10, WarningColor, FontStyle.Bold);
            Anchor(viewportStatus.rectTransform, 0f, 0f, 0.54f, 1f, 12f, 29f, -8f, -5f);
            viewportStatus.alignment = TextAnchor.MiddleLeft;
            viewportMetrics = CreateText("Metrics", statusBand, string.Empty, 7, Color.white);
            Anchor(viewportMetrics.rectTransform, 0f, 0f, 0.54f, 1f, 12f, 7f, -8f, -30f);
            viewportMetrics.alignment = TextAnchor.MiddleLeft;

            characterMenuButton = CreateButton(
                "Character Menu",
                statusBand,
                "CHARACTER ▼",
                0.53f,
                0.18f,
                0.70f,
                0.82f,
                0f,
                0f,
                -2f,
                0f,
                false,
                ToggleCharacterDropdown);
            characterMenuLabel = characterMenuButton.GetComponentInChildren<Text>();
            actionPreviousButton = CreateButton(
                "Previous Action",
                statusBand,
                "<",
                0.71f,
                0.18f,
                0.77f,
                0.82f,
                0f,
                0f,
                -2f,
                0f,
                false,
                () => StepMotion(-1));
            actionMenuButton = CreateButton(
                "Action Motion Menu",
                statusBand,
                "ACTION",
                0.78f,
                0.18f,
                0.92f,
                0.82f,
                2f,
                0f,
                -2f,
                0f,
                true,
                OpenActionMotionPanel);
            actionMenuLabel = actionMenuButton.GetComponentInChildren<Text>();
            actionNextButton = CreateButton(
                "Next Action",
                statusBand,
                ">",
                0.93f,
                0.18f,
                1f,
                0.82f,
                2f,
                0f,
                -12f,
                0f,
                false,
                () => StepMotion(1));

            var quickRow = CreateRect("Floating Controls", viewportRect);
            Anchor(quickRow, 0f, 0f, 1f, 0f, 18f, 18f, -18f, 64f);
            AddImage(quickRow.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.68f));
            CreateButton("Fullscreen", quickRow, "FULLSCREEN", 0f, 0.16f, 0.20f, 0.84f, 8f, 0f, -2f, 0f, true, OpenFullscreen);
            CreateButton("Full", quickRow, "BODY", 0.21f, 0.16f, 0.32f, 0.84f, 2f, 0f, -2f, 0f, false, () => SetFrame(false));
            CreateButton("Face", quickRow, "FACE", 0.33f, 0.16f, 0.44f, 0.84f, 2f, 0f, -2f, 0f, false, () => SetFrame(true));
            CreateButton("Play Pause", quickRow, "PLAY", 0.45f, 0.16f, 0.56f, 0.84f, 2f, 0f, -2f, 0f, false, TogglePause);
            actionLoopButtons[0] = CreateButton("Action Loop", quickRow, "LOOP", 0.57f, 0.16f, 0.68f, 0.84f, 2f, 0f, -2f, 0f, false, ToggleActionLoop);
            var resetButton = CreateButton("Reset", quickRow, "RESET", 0.69f, 0.16f, 0.80f, 0.84f, 2f, 0f, -2f, 0f, false, () => ResetView(true));
            resetButton.GetComponentInChildren<Text>().fontSize = 7;
            CreateButton("Parts", quickRow, "PARTS", 0.81f, 0.16f, 1f, 0.84f, 2f, 0f, -8f, 0f, false, OpenFashionPanel);

            var noticeBand = CreateRect("Notice Band", viewportRect);
            Anchor(noticeBand, 0f, 0f, 1f, 0f, 18f, 70f, -18f, 116f);
            AddImage(noticeBand.gameObject, new Color(0.96f, 0.98f, 0.95f, 0.74f));
            notice = CreateText("Notice", noticeBand, "Select a verified performance model", 8, MutedColor);
            Stretch(notice.rectTransform, 9f, 2f, -9f, -2f);
            notice.alignment = TextAnchor.MiddleLeft;
            notice.horizontalOverflow = HorizontalWrapMode.Wrap;

            BuildQuickFashionSwitcher(viewportRect);
            BuildCharacterDropdown(root);

            var modal = CreateRect("Panel Modal", root);
            Stretch(modal);
            var modalImage = AddImage(modal.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.10f));
            modalImage.raycastTarget = true;
            panelModalRoot = modal.gameObject;

            var sheet = CreateRect("Panel Sheet", modal);
            panelSheet = sheet;
            Anchor(sheet, 0f, 0f, 1f, 0.46f, 18f, 18f, -18f, 0f);
            AddImage(sheet.gameObject, Hex("F4F7F2")).raycastTarget = true;

            var panelHeader = CreateRect("Panel Header", sheet);
            Anchor(panelHeader, 0f, 1f, 1f, 1f, 0f, -48f, 0f, 0f);
            AddImage(panelHeader.gameObject, HeaderColor);
            panelTitle = CreateText("Panel Title", panelHeader, string.Empty, 11, Color.white, FontStyle.Bold);
            Anchor(panelTitle.rectTransform, 0f, 0f, 0.72f, 1f, 12f, 0f, 0f, 0f);
            panelTitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Panel Close", panelHeader, "CLOSE", 0.74f, 0.18f, 1f, 0.82f, 0f, 0f, -10f, 0f, false, ClosePanel);

            var panel = CreateRect("Panel", sheet);
            Anchor(panel, 0f, 0f, 1f, 1f, 0f, 0f, 0f, -50f);
            var panelImage = AddImage(panel.gameObject, Color.clear);
            panelImage.raycastTarget = true;
            panel.gameObject.AddComponent<RectMask2D>();
            panelScroll = panel.gameObject.AddComponent<ScrollRect>();
            panelScroll.viewport = panel;
            panelScroll.horizontal = false;
            panelScroll.vertical = true;
            panelScroll.movementType = ScrollRect.MovementType.Clamped;
            panelScroll.scrollSensitivity = 30f;
            panelContent = CreateRect("Rows", panel);
            panelContent.anchorMin = new Vector2(0f, 1f);
            panelContent.anchorMax = new Vector2(1f, 1f);
            panelContent.pivot = new Vector2(0.5f, 1f);
            panelContent.anchoredPosition = Vector2.zero;
            panelContent.sizeDelta = Vector2.zero;
            panelScroll.content = panelContent;

            panelModalRoot.SetActive(false);
            UpdatePanelTitle();
            UpdateQuickControls();

            BuildFullscreen(root);
        }

        private void BuildQuickFashionSwitcher(RectTransform viewportRect)
        {
            var switcher = CreateRect("Quick Fashion Switcher", viewportRect);
            Anchor(switcher, 0f, 0f, 1f, 0f, 18f, 122f, -18f, 164f);
            AddImage(switcher.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.78f));
            var labels = new[] { "OUTFIT", "HAIR", "ACC" };
            for (var index = 0; index < labels.Length; index++)
            {
                var captured = (QuickFashionSlot)index;
                var start = index / 3f;
                var end = (index + 1) / 3f;
                var width = end - start;
                quickFashionButtons[index * 2] = CreateButton(
                    labels[index] + " Previous",
                    switcher,
                    "<",
                    start,
                    0.14f,
                    start + width * 0.25f,
                    0.86f,
                    index == 0 ? 6f : 2f,
                    0f,
                    -2f,
                    0f,
                    false,
                    () => StepQuickFashion(captured, -1));
                quickFashionLabels[index] = CreateText(
                    labels[index] + " State",
                    switcher,
                    labels[index],
                    7,
                    Hex("9ED6BD"),
                    FontStyle.Bold);
                Anchor(
                    quickFashionLabels[index].rectTransform,
                    start + width * 0.26f,
                    0f,
                    start + width * 0.74f,
                    1f,
                    0f,
                    0f,
                    0f,
                    0f);
                quickFashionLabels[index].alignment = TextAnchor.MiddleCenter;
                quickFashionLabels[index].horizontalOverflow = HorizontalWrapMode.Wrap;
                quickFashionButtons[index * 2 + 1] = CreateButton(
                    labels[index] + " Next",
                    switcher,
                    ">",
                    start + width * 0.75f,
                    0.14f,
                    end,
                    0.86f,
                    2f,
                    0f,
                    index == labels.Length - 1 ? -6f : -2f,
                    0f,
                    false,
                    () => StepQuickFashion(captured, 1));
            }
        }

        private void BuildCharacterDropdown(RectTransform root)
        {
            var dropdown = CreateRect("Character Dropdown", root);
            Anchor(dropdown, 0.55f, 1f, 1f, 1f, 0f, -294f, -18f, -138f);
            AddImage(dropdown.gameObject, new Color(0.96f, 0.98f, 0.95f, 0.98f)).raycastTarget = true;
            characterDropdownRoot = dropdown.gameObject;
            characterButtons[0] = CreateButton(
                "Manaka",
                dropdown,
                "MANAKA",
                0f,
                0.67f,
                1f,
                1f,
                8f,
                2f,
                -8f,
                -6f,
                true,
                () => SelectCharacter(0));
            characterButtons[1] = CreateButton(
                "Rinko",
                dropdown,
                "RINKO",
                0f,
                0.34f,
                1f,
                0.67f,
                8f,
                2f,
                -8f,
                -2f,
                false,
                () => SelectCharacter(1));
            characterButtons[2] = CreateButton(
                "Nene",
                dropdown,
                "NENE",
                0f,
                0f,
                1f,
                0.34f,
                8f,
                6f,
                -8f,
                -2f,
                false,
                () => SelectCharacter(2));
            characterDropdownRoot.SetActive(false);
        }

        private void ToggleCharacterDropdown()
        {
            if (characterDropdownRoot == null || fullscreenRoot != null && fullscreenRoot.activeSelf)
            {
                return;
            }
            ClosePanel();
            var active = !characterDropdownRoot.activeSelf;
            characterDropdownRoot.SetActive(active);
            if (active)
            {
                characterDropdownRoot.transform.SetAsLastSibling();
            }
        }

        private void CloseCharacterDropdown()
        {
            if (characterDropdownRoot == null)
            {
                return;
            }
            characterDropdownRoot.SetActive(false);
        }

        private void UpdateCharacterMenuLabel()
        {
            if (characterMenuLabel == null)
            {
                return;
            }
            var character = CurrentCharacter;
            characterMenuLabel.text =
                (character == null ? "CHARACTER" : character.display_name.ToUpperInvariant()) +
                " ▼";
        }

        private uint ActiveMotionSelector =>
            packedMotionPhases.Length > 0
                ? packedMotionSelector
                : loaded?.Presentation.CurrentMotionSelector ?? 0u;

        private void UpdateQuickControls()
        {
            if (actionMenuLabel != null)
            {
                actionMenuLabel.text = loaded == null
                    ? "ACTION"
                    : $"ACTION\n#{ActiveMotionSelector}";
                actionMenuLabel.fontSize = 7;
            }
            UpdateLoopButtons();
            UpdateQuickFashionLabels();
        }

        private void UpdateLoopButtons()
        {
            foreach (var button in actionLoopButtons)
            {
                if (button == null)
                {
                    continue;
                }
                SetButtonSelected(button, actionLoopEnabled);
                var label = button.GetComponentInChildren<Text>();
                if (label != null)
                {
                    label.text = actionLoopEnabled ? "LOOP ON" : "LOOP";
                    label.fontSize = 7;
                }
            }
        }

        private void UpdateQuickFashionLabels()
        {
            if (quickFashionLabels[0] != null)
            {
                var variants = CurrentCharacter == null
                    ? Array.Empty<LovePlusPerformanceVisualVariantEntry>()
                    : library.VariantsFor(CurrentCharacter.id).ToArray();
                var count = variants.Length;
                var position = count == 0
                    ? 0
                    : Wrap(quickFashionPositions[(int)QuickFashionSlot.Outfit], count);
                quickFashionLabels[0].text =
                    count == 0 ? "OUTFIT" : $"OUTFIT\n{position + 1}/{count}";
            }
            UpdateQuickFashionLabel(QuickFashionSlot.Hair, "HAIR");
            UpdateQuickFashionLabel(QuickFashionSlot.Accessory, "ACC");
        }

        private void UpdateQuickFashionLabel(QuickFashionSlot slot, string label)
        {
            var text = quickFashionLabels[(int)slot];
            if (text == null)
            {
                return;
            }
            var count = QuickFashionAssets(slot).Length;
            var position = Mathf.Clamp(
                quickFashionPositions[(int)slot],
                0,
                count);
            text.text = count == 0 ? label : $"{label}\n{position}/{count}";
        }

        private void StepMotion(int delta)
        {
            if (loaded == null || library == null)
            {
                notice.text = "Wait for the current character to finish loading.";
                notice.color = WarningColor;
                return;
            }
            var count = library.Presentation.motion_selector_count;
            if (count <= 0)
            {
                return;
            }
            var current = (int)ActiveMotionSelector;
            var direction = delta < 0 ? -1 : 1;
            for (var offset = 1; offset <= count; offset++)
            {
                var candidate = (uint)Wrap(current + direction * offset, count);
                if (!CanPlayMotion(candidate))
                {
                    continue;
                }
                RequestMotion(candidate, false);
                UpdateQuickControls();
                return;
            }
            notice.text = "No playable action was found for this character.";
            notice.color = ErrorColor;
        }

        private bool CanPlayMotion(uint selector)
        {
            if (!TryGetMotionTarget(selector, out var target, out _))
            {
                return false;
            }
            return !MissingClips(target).Any() ||
                TryBuildPackedMotionPhases(target, out _, out _);
        }

        private void ToggleActionLoop()
        {
            actionLoopEnabled = !actionLoopEnabled;
            if (loaded != null)
            {
                loaded.Presentation.SetDebugLoopMotion(actionLoopEnabled);
            }
            if (packedMotionPhases.Length > 0)
            {
                packedMotionWrap = packedMotionDefaultWrap || actionLoopEnabled;
                if (actionLoopEnabled &&
                    packedMotionPhaseComplete &&
                    !packedMotionAdvancing)
                {
                    packedMotionPhaseComplete = false;
                    packedMotionPhaseIndex = 0;
                    _ = PlayPackedMotionPhaseAsync(packedMotionGeneration);
                }
            }
            else if (catalogPlayer != null)
            {
                catalogPlayer.Loop = actionLoopEnabled;
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.Loop = actionLoopEnabled;
                }
            }
            notice.text = actionLoopEnabled ? "ACTION LOOP ON" : "ACTION LOOP OFF";
            notice.color = actionLoopEnabled ? GoodColor : MutedColor;
            AddTrace(
                TraceSeverity.Success,
                "actionLoop",
                actionLoopEnabled ? "ENABLED" : "DISABLED");
            UpdateLoopButtons();
        }

        private void StepQuickFashion(QuickFashionSlot slot, int delta)
        {
            _ = StepQuickFashionAsync(slot, delta);
        }

        private async System.Threading.Tasks.Task StepQuickFashionAsync(
            QuickFashionSlot slot,
            int delta)
        {
            if (loaded == null || CurrentCharacter == null)
            {
                notice.text = "Wait for the current character to finish loading.";
                notice.color = WarningColor;
                return;
            }
            if (quickFashionBusy)
            {
                return;
            }
            quickFashionBusy = true;
            SetQuickFashionButtonsEnabled(false);
            try
            {
                await StepQuickFashionCoreAsync(slot, delta);
            }
            finally
            {
                quickFashionBusy = false;
                SetQuickFashionButtonsEnabled(true);
            }
        }

        private async System.Threading.Tasks.Task StepQuickFashionCoreAsync(
            QuickFashionSlot slot,
            int delta)
        {
            var direction = delta < 0 ? -1 : 1;
            if (slot == QuickFashionSlot.Outfit)
            {
                var variants = library.VariantsFor(CurrentCharacter.id).ToArray();
                if (variants.Length == 0)
                {
                    return;
                }
                var current = Wrap(
                    quickFashionPositions[(int)slot],
                    variants.Length);
                var next = Wrap(current + direction, variants.Length);
                quickFashionPositions[(int)slot] = next;
                var variant = variants[next];
                foreach (var item in variant.required_item_selectors)
                {
                    equippedItems[CurrentCharacter.story_girl_axis].Add((uint)item);
                }
                var motion = ActiveMotionSelector;
                UpdateQuickControls();
                await LoadVariantAsync(variant.id, true);
                if (loaded != null)
                {
                    RequestMotion(motion, false);
                }
                UpdateQuickControls();
                return;
            }

            var assets = QuickFashionAssets(slot);
            if (assets.Length == 0)
            {
                notice.text =
                    $"No {slot.ToString().ToUpperInvariant()} components are available.";
                notice.color = WarningColor;
                return;
            }
            var positionCount = assets.Length + 1;
            var nextPosition = Wrap(
                quickFashionPositions[(int)slot] + direction,
                positionCount);
            quickFashionPositions[(int)slot] = nextPosition;
            UpdateQuickControls();
            if (slot == QuickFashionSlot.Accessory)
            {
                ClearQuickAccessoryComponents();
            }
            if (nextPosition == 0)
            {
                if (slot == QuickFashionSlot.Hair)
                {
                    ClearFashionComponent(FashionPart.Hair);
                }
                notice.text =
                    $"{slot.ToString().ToUpperInvariant()} RESTORED TO ORIGINAL";
                notice.color = GoodColor;
                UpdateQuickControls();
                return;
            }
            var part = slot == QuickFashionSlot.Hair
                ? FashionPart.Hair
                : FashionPart.Other;
            await LoadFashionComponentAsync(part, assets[nextPosition - 1]);
            UpdateQuickControls();
        }

        private void SetQuickFashionButtonsEnabled(bool enabled)
        {
            foreach (var button in quickFashionButtons)
            {
                if (button != null)
                {
                    button.interactable = enabled;
                }
            }
        }

        private LovePlusModelDebugAsset[] QuickFashionAssets(QuickFashionSlot slot)
        {
            if (fullModelLibrary == null || CurrentCharacter == null)
            {
                return Array.Empty<LovePlusModelDebugAsset>();
            }
            var roles = slot == QuickFashionSlot.Hair
                ? new[] { "hair" }
                : QuickAccessoryRoles;
            return fullModelLibrary.Assets
                .Where(value =>
                    value.IsAvailable &&
                    value.Entry.character == CurrentCharacter.id &&
                    roles.Contains(value.Entry.component_role))
                .OrderBy(value => value.Entry.display_name, StringComparer.Ordinal)
                .ToArray();
        }

        private void ClearQuickAccessoryComponents()
        {
            foreach (var part in new[]
                     {
                         FashionPart.Head,
                         FashionPart.Neck,
                         FashionPart.Hand,
                         FashionPart.Other
                     })
            {
                if (fashionComponents.TryGetValue(part, out var component))
                {
                    component.Dispose();
                    fashionComponents.Remove(part);
                }
                fashionComponentIds.Remove(part);
            }
        }

        private static int Wrap(int value, int count) =>
            count <= 0 ? 0 : (value % count + count) % count;

        private void OpenActionMotionPanel()
        {
            OpenPanel(PerformanceTab.Motion);
        }

        private void OpenFashionPanel()
        {
            OpenPanel(PerformanceTab.Fashion);
        }

        private void OpenPanel(PerformanceTab tab)
        {
            if (fullscreenRoot != null && fullscreenRoot.activeSelf)
            {
                CloseFullscreen();
            }
            CloseCharacterDropdown();
            SetTab(tab);
            ConfigurePanelSheet();
            if (panelModalRoot == null)
            {
                return;
            }
            panelModalRoot.SetActive(true);
            panelModalRoot.transform.SetAsLastSibling();
            RestorePanelScrollPosition(panelScrollPositions[(int)selectedTab]);
        }

        private void ClosePanel()
        {
            if (panelModalRoot == null)
            {
                return;
            }
            RememberPanelScrollPosition();
            panelModalRoot.SetActive(false);
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
        }

        private void ConfigurePanelSheet()
        {
            if (panelSheet == null)
            {
                return;
            }
            Anchor(panelSheet, 0f, 0f, 1f, 0.46f, 18f, 18f, -18f, 0f);
        }

        private void UpdatePanelTitle()
        {
            if (panelTitle != null)
            {
                panelTitle.text = PanelTitle(selectedTab);
            }
        }

        private static string PanelTitle(PerformanceTab tab)
        {
            switch (tab)
            {
                case PerformanceTab.Catalog: return "RAW LPAP CATALOG";
                case PerformanceTab.Motion: return "SELECT ACTION / MOTION";
                case PerformanceTab.Face: return "FACE PRESETS";
                case PerformanceTab.Fashion: return "CLOTHES / HAIR / PARTS";
                case PerformanceTab.Request: return "RAW REQUEST";
                case PerformanceTab.Trace: return "TRACE";
                default: return "ANIMATION TOOLS";
            }
        }

        private void BuildFullscreen(RectTransform root)
        {
            var overlay = CreateRect("Fullscreen Animation Preview", root);
            Stretch(overlay);
            AddImage(overlay.gameObject, HeaderColor).raycastTarget = true;
            fullscreenRoot = overlay.gameObject;

            var renderRect = CreateRect("Fullscreen Render Texture", overlay);
            Anchor(renderRect, 0f, 0f, 1f, 1f, 0f, 62f, 0f, -58f);
            fullscreenViewport = renderRect.gameObject.AddComponent<RawImage>();
            fullscreenViewport.texture = renderTexture;
            fullscreenViewport.color = Color.white;
            fullscreenViewport.raycastTarget = true;
            var orbit = renderRect.gameObject.AddComponent<LovePlusModelOrbitInput>();
            orbit.Dragged += OnOrbitDragged;
            orbit.Scrolled += OnOrbitScrolled;
            orbit.Pinched += OnOrbitPinched;

            var top = CreateRect("Fullscreen Header", overlay);
            Anchor(top, 0f, 1f, 1f, 1f, 0f, -58f, 0f, 0f);
            AddImage(top.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.95f));
            fullscreenTitle = CreateText(
                "Title",
                top,
                "ANIMATION PREVIEW",
                10,
                Color.white,
                FontStyle.Bold);
            Anchor(fullscreenTitle.rectTransform, 0f, 0f, 0.8f, 1f, 14f, 0f, 0f, 0f);
            fullscreenTitle.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Close",
                top,
                "CLOSE",
                0.81f,
                0.18f,
                1f,
                0.82f,
                0f,
                0f,
                -10f,
                0f,
                true,
                CloseFullscreen);

            var bottom = CreateRect("Fullscreen Controls", overlay);
            Anchor(bottom, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 62f);
            AddImage(bottom.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.95f));
            CreateButton("Full", bottom, "FULL", 0f, 0.18f, 0.15f, 0.82f, 10f, 0f, -2f, 0f, true, () => SetFrame(false));
            CreateButton("Face", bottom, "FACE", 0.16f, 0.18f, 0.31f, 0.82f, 2f, 0f, -2f, 0f, false, () => SetFrame(true));
            CreateButton("Play Pause", bottom, "PLAY", 0.32f, 0.18f, 0.48f, 0.82f, 2f, 0f, -2f, 0f, false, TogglePause);
            actionLoopButtons[1] = CreateButton("Action Loop", bottom, "LOOP", 0.49f, 0.18f, 0.65f, 0.82f, 2f, 0f, -2f, 0f, actionLoopEnabled, ToggleActionLoop);
            CreateButton("Reset", bottom, "RESET", 0.66f, 0.18f, 0.82f, 0.82f, 2f, 0f, -2f, 0f, false, () => ResetView(true));
            CreateButton("Rotate", bottom, ">", 0.83f, 0.18f, 1f, 0.82f, 2f, 0f, -10f, 0f, false, () => Rotate(20f));
            fullscreenRoot.SetActive(false);
            UpdateLoopButtons();
        }

        private void OpenFullscreen()
        {
            if (loaded == null && catalogModel == null)
            {
                notice.text = "Wait for a character or compatible model to load.";
                notice.color = WarningColor;
                return;
            }
            ClosePanel();
            CloseCharacterDropdown();
            ReplaceRenderTexture(720, 1440, "M7 Performance Fullscreen View");
            fullscreenTitle.text =
                (CurrentCharacter?.display_name ?? "MODEL") +
                "  /  " +
                (selectedAnimation?.name ?? loaded?.Presentation.CurrentBodyClipName ?? "READY");
            fullscreenRoot.SetActive(true);
            fullscreenRoot.transform.SetAsLastSibling();
            ApplyCamera();
        }

        private void CloseFullscreen()
        {
            if (fullscreenRoot == null || !fullscreenRoot.activeSelf)
            {
                return;
            }
            fullscreenRoot.SetActive(false);
            ReplaceRenderTexture(720, 1440, "M7 Performance View");
            ApplyCamera();
        }

        private void ReplaceRenderTexture(int width, int height, string textureName)
        {
            var previous = renderTexture;
            renderTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = textureName,
                antiAliasing = 2,
                useMipMap = false
            };
            renderTexture.Create();
            modelCamera.targetTexture = renderTexture;
            if (viewport != null) viewport.texture = renderTexture;
            if (fullscreenViewport != null) fullscreenViewport.texture = renderTexture;
            if (previous == null)
            {
                return;
            }
            previous.Release();
            Destroy(previous);
        }

        private void SetTab(PerformanceTab tab)
        {
            var leavingCatalog = selectedTab == PerformanceTab.Catalog && tab != PerformanceTab.Catalog;
            RememberPanelScrollPosition();
            selectedTab = tab;
            if (leavingCatalog)
            {
                ExitCatalogPlayback();
            }
            UpdatePanelTitle();
            RenderPanel();
        }

        private void RememberPanelScrollPosition()
        {
            if (panelScroll == null ||
                panelModalRoot == null ||
                !panelModalRoot.activeSelf)
            {
                return;
            }
            panelScrollPositions[(int)selectedTab] =
                Mathf.Clamp01(panelScroll.verticalNormalizedPosition);
        }

        private void RestorePanelScrollPosition(float value)
        {
            if (panelScroll == null)
            {
                return;
            }
            Canvas.ForceUpdateCanvases();
            panelScroll.StopMovement();
            panelScroll.verticalNormalizedPosition = Mathf.Clamp01(value);
        }

        private void RenderPanel(bool resetScroll = false)
        {
            RememberPanelScrollPosition();
            var scrollPosition = resetScroll
                ? 1f
                : panelScrollPositions[(int)selectedTab];
            ClearChildren(panelContent);
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            selectorInput = null;
            variantInput = null;
            catalogSearchInput = null;
            motionSearchInput = null;
            fashionSearchInput = null;
            if (library == null)
            {
                AddInfoRow("NO CONTENT", "M7 performance package is unavailable", ErrorColor, 54f);
                RestorePanelScrollPosition(scrollPosition);
                return;
            }
            switch (selectedTab)
            {
                case PerformanceTab.Catalog:
                    RenderCatalog();
                    break;
                case PerformanceTab.Motion:
                    RenderMotion();
                    break;
                case PerformanceTab.Face:
                    RenderFaces();
                    break;
                case PerformanceTab.Fashion:
                    RenderFashion();
                    break;
                case PerformanceTab.Request:
                    RenderRequest();
                    break;
                case PerformanceTab.Trace:
                    RenderTrace();
                    break;
            }
            panelScrollPositions[(int)selectedTab] = scrollPosition;
            RestorePanelScrollPosition(scrollPosition);
        }

        private void RenderCatalog()
        {
            if (animationLibrary == null)
            {
                AddInfoRow("NO FULL CATALOG", "Complete LPAP content is unavailable", ErrorColor, 54f);
                return;
            }
            AddInfoRow(
                CatalogCharacterFilters[catalogCharacterFilter] == "HERO"
                    ? $"{CurrentCharacter?.display_name ?? "HERO"} + SHARED RAW MOT"
                    : "2,227 RAW SYSTEM ANIMATIONS",
                "Advanced inspection only. Raw MOT/MANM entries are resource fragments or layer clips; use MOTION for playable composed character actions.",
                WarningColor,
                68f);
            if (catalogPlayer != null)
            {
                AddChoiceRow(
                    "TRANSPORT",
                    $"{catalogPlayer.CurrentFrame:0.0}/{catalogPlayer.DurationFrames}f  {catalogPlayer.Speed:0.0}x",
                    catalogPlayer.IsPlaying ? "PAUSE" : "PLAY",
                    !catalogPlayer.IsPlaying,
                    catalogPlayer.Loop ? "LOOP ON" : "LOOP OFF",
                    catalogPlayer.Loop,
                    TogglePause,
                    ToggleLoop);
                AddActionRow(
                    "TIMELINE",
                    $"{catalogPlayer.NormalizedTime:P0}  {catalogPlayer.Diagnostic}",
                    "-10%",
                    () => Seek(-0.1f),
                    "+10%",
                    () => Seek(0.1f));
            }
            AddCatalogSearchRow();
            AddActionRow(
                "FILTER",
                $"character={CatalogCharacterFilters[catalogCharacterFilter]}  format={CatalogFormatFilters[catalogFormatFilter]}",
                "CHAR",
                CycleCatalogCharacter,
                "FORMAT",
                CycleCatalogFormat);
            var layers = CatalogLayers();
            catalogLayerFilter = Mathf.Clamp(catalogLayerFilter, 0, layers.Length - 1);
            AddActionRow(
                "LAYER",
                layers[catalogLayerFilter],
                "NEXT",
                CycleCatalogLayer,
                "RESET",
                ResetCatalogFilters);

            var rows = FilteredAnimations(layers).ToArray();
            var pageCount = Mathf.Max(1, Mathf.CeilToInt(rows.Length / (float)CatalogRowsPerPage));
            catalogPage = Mathf.Clamp(catalogPage, 0, pageCount - 1);
            AddActionRow(
                "PAGE",
                $"{catalogPage + 1}/{pageCount}  matches={rows.Length}  total={animationLibrary.Entries.Count}",
                "<",
                () => ChangeCatalogPage(-1, pageCount),
                ">",
                () => ChangeCatalogPage(1, pageCount));
            if (rows.Length == 0)
            {
                AddInfoRow("NO MATCH", "Change the search text or filters", WarningColor, 50f);
                return;
            }
            var first = catalogPage * CatalogRowsPerPage;
            foreach (var entry in rows.Skip(first).Take(CatalogRowsPerPage))
            {
                var captured = entry;
                var preview = animationLibrary.PreviewFor(entry.id);
                var available = entry.status == "valid";
                var color = !available
                    ? ErrorColor
                    : preview?.preview_kind == "timeline_only" ||
                      preview?.preview_kind == "character"
                        ? WarningColor
                        : GoodColor;
                var active = selectedAnimation?.id == entry.id;
                var detail =
                    $"{entry.format} / {entry.layer} / {entry.character}  frames={entry.duration_frames} tracks={entry.track_count}  {entry.package}";
                var action = !available
                    ? "N/A"
                    : active
                        ? "ACTIVE"
                        : preview?.preview_kind == "character"
                            ? "RAW"
                            : "PLAY";
                AddStatusActionRow(
                    entry.name,
                    detail,
                    action,
                    color,
                    () =>
                    {
                        if (available && preview?.preview_kind != "character")
                        {
                            ClosePanel();
                        }
                        _ = PlayCatalogEntryAsync(captured);
                    });
            }
        }

        private void AddCatalogSearchRow()
        {
            var row = AddPanelRow("SEARCH", string.IsNullOrWhiteSpace(catalogQuery)
                ? "name, package, path or id"
                : catalogQuery, 50f);
            var inputRect = CreateRect("Catalog Search Input", row);
            Anchor(inputRect, 0.43f, 0.14f, 0.80f, 0.86f, 0f, 0f, -2f, 0f);
            catalogSearchInput = CreateInput(inputRect, "search");
            catalogSearchInput.text = catalogQuery;
            catalogSearchInput.onEndEdit.AddListener(ApplyCatalogSearch);
            CreateButton(
                "Search",
                row,
                "GO",
                0.82f,
                0.14f,
                1f,
                0.86f,
                0f,
                0f,
                0f,
                0f,
                false,
                () => ApplyCatalogSearch(catalogSearchInput?.text));
        }

        private IEnumerable<LovePlusAnimationPackEntry> FilteredAnimations(string[] layers)
        {
            var character = CatalogCharacterFilters[catalogCharacterFilter];
            var format = CatalogFormatFilters[catalogFormatFilter];
            var layer = layers[catalogLayerFilter];
            var query = (catalogQuery ?? string.Empty).Trim();
            return animationLibrary.Entries.Where(entry =>
                (character == "HERO"
                    ? entry.character == "shared" ||
                      string.Equals(
                          entry.character,
                          CurrentCharacter?.id,
                          StringComparison.OrdinalIgnoreCase)
                    : character == "ALL" ||
                 (character == "NONCHAR" ? entry.character == "non_character" :
                     string.Equals(
                         entry.character,
                         character,
                         StringComparison.OrdinalIgnoreCase))) &&
                (format == "ALL" || entry.format == format) &&
                (layer == "ALL" || entry.layer == layer) &&
                (query.Length == 0 ||
                 Contains(entry.name, query) ||
                 Contains(entry.id, query) ||
                 Contains(entry.package, query) ||
                 Contains(entry.source_relative_path, query)));
        }

        private string[] CatalogLayers() =>
            new[] { "ALL" }.Concat(
                animationLibrary.Entries
                    .Select(value => value.layer)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal))
                .ToArray();

        private void ApplyCatalogSearch(string value)
        {
            catalogQuery = (value ?? string.Empty).Trim();
            catalogPage = 0;
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            RenderPanel();
        }

        private void CycleCatalogCharacter()
        {
            catalogCharacterFilter = (catalogCharacterFilter + 1) % CatalogCharacterFilters.Length;
            catalogPage = 0;
            RenderPanel();
        }

        private void CycleCatalogFormat()
        {
            catalogFormatFilter = (catalogFormatFilter + 1) % CatalogFormatFilters.Length;
            catalogPage = 0;
            RenderPanel();
        }

        private void CycleCatalogLayer()
        {
            var layers = CatalogLayers();
            catalogLayerFilter = (catalogLayerFilter + 1) % layers.Length;
            catalogPage = 0;
            RenderPanel();
        }

        private void ResetCatalogFilters()
        {
            catalogQuery = string.Empty;
            catalogCharacterFilter = 0;
            catalogFormatFilter = 0;
            catalogLayerFilter = 0;
            catalogPage = 0;
            RenderPanel();
        }

        private void ChangeCatalogPage(int delta, int pageCount)
        {
            catalogPage = (catalogPage + delta + pageCount) % pageCount;
            RenderPanel();
        }

        private async System.Threading.Tasks.Task PlayCatalogEntryAsync(
            LovePlusAnimationPackEntry entry,
            bool preservePackedMotion = false,
            IReadOnlyList<LovePlusAnimationPackEntry> auxiliaryEntries = null,
            bool loop = true)
        {
            if (entry == null || animationLibrary == null) return;
            if (!preservePackedMotion)
            {
                CancelPackedMotionPlayback(true);
            }
            var preview = animationLibrary.PreviewFor(entry.id);
            if (entry.status != "valid" || preview == null || preview.preview_kind == "unavailable")
            {
                selectedAnimation = entry;
                notice.text = "EMPTY PLACEHOLDER  " + entry.source_relative_path;
                notice.color = ErrorColor;
                AddTrace(TraceSeverity.Error, "animationPlay", entry.id + " EMPTY PLACEHOLDER");
                RenderPanel();
                return;
            }

            selectedAnimation = entry;
            notice.text = "LOADING  " + entry.source_relative_path;
            notice.color = WarningColor;
            viewportStatus.text = "LOADING " + entry.name;
            viewportStatus.color = WarningColor;
            RenderPanel();
            LovePlusAnimationRuntimePlayer pendingPlayer = null;
            var pendingAuxiliaryPlayers = new List<LovePlusAnimationRuntimePlayer>();
            try
            {
                DisposeCatalogPlayer();
                var bytes = animationLibrary.ReadEntryBytes(entry);
                pendingPlayer = LovePlusAnimationRuntimePlayer.Create(entry, bytes);
                if (preview.preview_kind == "character")
                {
                    await EnsureCatalogCharacterAsync(entry);
                    if (loaded == null)
                    {
                        throw new InvalidDataException("Compatible character model failed to load.");
                    }
                    loaded.Presentation.enabled = false;
                    foreach (var animation in loaded.Container.GetComponentsInChildren<Animation>(true))
                    {
                        animation.Stop();
                    }
                    loaded.RestoreReferencePose();
                    var character = CurrentCharacter.id;
                    var bundle = animationLibrary.CharacterBundle(character);
                    var skeletonFile = animationLibrary.CharacterSkeletonFile(character);
                    if (bundle == null || skeletonFile == null ||
                        skeletonFile.Status != LovePlusContentFileStatus.Available)
                    {
                        throw new InvalidDataException("Character animation skeleton is unavailable.");
                    }
                    var skeleton = LovePlusBoneSkeleton.Read(skeletonFile.FullPath);
                    BindCharacterPlayer(pendingPlayer, bundle, skeleton);
                    foreach (var auxiliaryEntry in
                             auxiliaryEntries ?? Array.Empty<LovePlusAnimationPackEntry>())
                    {
                        if (!IsPlayable(auxiliaryEntry) || auxiliaryEntry.format != "MOT")
                        {
                            throw new InvalidDataException(
                                "Auxiliary animation is unavailable: " + auxiliaryEntry?.id);
                        }
                        var auxiliaryPlayer = LovePlusAnimationRuntimePlayer.Create(
                            auxiliaryEntry,
                            animationLibrary.ReadEntryBytes(auxiliaryEntry));
                        loaded.RestoreReferencePose();
                        BindCharacterPlayer(auxiliaryPlayer, bundle, skeleton);
                        pendingAuxiliaryPlayers.Add(auxiliaryPlayer);
                    }
                    loaded.RestoreReferencePose();
                    pendingPlayer.SeekNormalized(0f);
                    foreach (var auxiliaryPlayer in pendingAuxiliaryPlayers)
                    {
                        auxiliaryPlayer.SeekNormalized(0f);
                    }
                    catalogFrame = false;
                }
                else if (preview.preview_kind == "model")
                {
                    await LoadCatalogModelAsync(preview);
                    var profile = animationLibrary.FindProfile(preview.profile_signature);
                    if (catalogModel == null || profile == null)
                    {
                        throw new InvalidDataException("Compatible animation preview model is unavailable.");
                    }
                    pendingPlayer.Bind(catalogModel.Container, profile.slot_bone_ids);
                }
                else
                {
                    CancelCatalogLoad();
                    UnloadCatalogModel();
                    catalogFrame = false;
                    if (entry.character == "manaka" || entry.character == "rinko" || entry.character == "nene")
                    {
                        await EnsureCatalogCharacterAsync(entry);
                    }
                }
                catalogPlayer = pendingPlayer;
                pendingPlayer = null;
                catalogPlayer.Loop = loop;
                foreach (var auxiliaryPlayer in pendingAuxiliaryPlayers)
                {
                    auxiliaryPlayer.Loop = loop;
                    catalogAuxiliaryPlayers.Add(auxiliaryPlayer);
                }
                pendingAuxiliaryPlayers.Clear();
                viewportStatus.text = entry.name + "  PLAYING";
                viewportStatus.color = preview.preview_kind == "timeline_only" ? WarningColor : GoodColor;
                if (!preservePackedMotion && preview.preview_kind == "character")
                {
                    notice.text =
                        "RAW MOT PREVIEW  This clip is not a composed action selector; " +
                        "use MOTION for normal character action playback.";
                    notice.color = WarningColor;
                }
                else
                {
                    notice.text = preview.reason;
                    notice.color = preview.preview_kind == "timeline_only" ? WarningColor : GoodColor;
                }
                AddTrace(
                    preview.preview_kind == "timeline_only" ? TraceSeverity.Queued : TraceSeverity.Success,
                    "animationPlay",
                    $"{entry.id} preview={preview.preview_kind} mapped={catalogPlayer.MappedTrackCount} unmapped={catalogPlayer.UnmappedTrackCount}");
                UpdatePlaybackStatus();
                RenderPanel();
            }
            catch (OperationCanceledException)
            {
                pendingPlayer?.Dispose();
                foreach (var auxiliaryPlayer in pendingAuxiliaryPlayers)
                {
                    auxiliaryPlayer.Dispose();
                }
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is InvalidDataException ||
                exception is ArgumentException ||
                exception is InvalidOperationException)
            {
                pendingPlayer?.Dispose();
                foreach (var auxiliaryPlayer in pendingAuxiliaryPlayers)
                {
                    auxiliaryPlayer.Dispose();
                }
                DisposeCatalogPlayer();
                viewportStatus.text = "ANIMATION PLAY FAILED";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = exception.Message;
                notice.text = exception.Message;
                notice.color = ErrorColor;
                AddTrace(TraceSeverity.Error, "animationPlay", entry.id + "  " + exception.Message);
                Debug.LogException(exception);
                RenderPanel();
            }
        }

        private void BindCharacterPlayer(
            LovePlusAnimationRuntimePlayer player,
            LovePlusAnimationCharacterBundle bundle,
            LovePlusBoneSkeleton skeleton)
        {
            player.Bind(
                loaded.Container,
                skeleton.Bones.Select(value => value.Id).ToArray(),
                bundle.bone_id_aliases,
                skeleton);
        }

        private async System.Threading.Tasks.Task EnsureCatalogCharacterAsync(
            LovePlusAnimationPackEntry entry)
        {
            var desired = entry.character == "manaka" || entry.character == "rinko" || entry.character == "nene"
                ? entry.character
                : CurrentCharacter?.id ?? "manaka";
            var index = library.Characters
                .Select((value, position) => new { value, position })
                .First(value => value.value.id == desired)
                .position;
            var needsLoad = loaded == null || loaded.Asset.Character.id != desired || catalogModel != null;
            selectedCharacter = index;
            for (var buttonIndex = 0; buttonIndex < characterButtons.Length; buttonIndex++)
            {
                SetButtonSelected(characterButtons[buttonIndex], buttonIndex == index);
            }
            UpdateCharacterMenuLabel();
            if (!needsLoad) return;
            var character = library.Characters[index];
            var baseline = library.VariantsFor(character.id).First(value => value.selector < 0);
            await LoadVariantAsync(baseline.id, false);
        }

        private async System.Threading.Tasks.Task LoadCatalogModelAsync(
            LovePlusAnimationPreviewEntry preview)
        {
            var asset = fullModelLibrary?.Find(preview.preview_model_id);
            if (asset == null || !asset.IsAvailable)
            {
                throw new InvalidDataException("Preview model is unavailable: " + preview.preview_model_id);
            }
            CancelLoad();
            UnloadModel();
            CancelCatalogLoad();
            UnloadCatalogModel();
            var cancellation = new CancellationTokenSource();
            catalogLoadCancellation = cancellation;
            var generation = ++catalogLoadGeneration;
            try
            {
                var result = await LovePlusLoadedDebugModel.LoadAsync(
                    asset, modelPivot, ModelLayer, cancellation.Token);
                if (generation != catalogLoadGeneration || cancellation.IsCancellationRequested)
                {
                    result.Dispose();
                    throw new OperationCanceledException();
                }
                catalogModel = result;
                catalogModel.ApplyReferencePose(false);
                FrameCatalogModel();
            }
            finally
            {
                if (ReferenceEquals(catalogLoadCancellation, cancellation))
                {
                    catalogLoadCancellation = null;
                    cancellation.Dispose();
                }
            }
        }

        private void ExitCatalogPlayback()
        {
            CancelPackedMotionPlayback(true);
            if (catalogModel != null)
            {
                UnloadCatalogModel();
                SelectCharacter(selectedCharacter);
                return;
            }
            if (loaded != null)
            {
                loaded.Presentation.enabled = true;
                var selector = CurrentCharacter.opening_motion_selectors.FirstOrDefault();
                RequestMotion((uint)selector, false);
            }
        }

        private static bool Contains(string value, string query) =>
            !string.IsNullOrEmpty(value) &&
            value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        private void RenderMotion()
        {
            if (loaded == null)
            {
                AddInfoRow("NO MODEL", "Wait for the current character to finish loading", ErrorColor, 54f);
                return;
            }
            AddMotionSearchRow();
            var selectors = FilteredMotionSelectors().ToArray();
            var pageCount = Mathf.Max(
                1,
                Mathf.CeilToInt(selectors.Length / (float)MotionRowsPerPage));
            motionPage = Mathf.Clamp(motionPage, 0, pageCount - 1);
            AddActionRow(
                "PAGE",
                $"{motionPage + 1}/{pageCount}  matches={selectors.Length}  total={library.Presentation.motion_selector_count}",
                "<",
                () => ChangeMotionPage(-1, pageCount),
                ">",
                () => ChangeMotionPage(1, pageCount));
            if (selectors.Length == 0)
            {
                AddInfoRow(
                    "NO MOTION MATCH",
                    "Search by selector number, package or clip name.",
                    WarningColor,
                    50f);
                return;
            }
            var opening = CurrentCharacter.opening_motion_selectors.ToHashSet();
            foreach (var selector in selectors
                         .Skip(motionPage * MotionRowsPerPage)
                         .Take(MotionRowsPerPage))
            {
                AddMotionRow(selector, opening.Contains((int)selector));
            }
        }

        private void AddMotionSearchRow()
        {
            var row = AddPanelRow(
                "SEARCH ACTION",
                string.IsNullOrWhiteSpace(motionQuery)
                    ? "selector, package or clip"
                    : motionQuery,
                50f);
            var inputRect = CreateRect("Motion Search Input", row);
            Anchor(inputRect, 0.43f, 0.14f, 0.8f, 0.86f, 0f, 0f, -2f, 0f);
            motionSearchInput = CreateInput(inputRect, "action search");
            motionSearchInput.text = motionQuery;
            motionSearchInput.onEndEdit.AddListener(ApplyMotionSearch);
            CreateButton(
                "Search",
                row,
                "GO",
                0.82f,
                0.14f,
                1f,
                0.86f,
                0f,
                0f,
                0f,
                0f,
                false,
                () => ApplyMotionSearch(motionSearchInput?.text));
        }

        private IEnumerable<uint> FilteredMotionSelectors()
        {
            var query = (motionQuery ?? string.Empty).Trim();
            for (uint selector = 0;
                 selector < library.Presentation.motion_selector_count;
                 selector++)
            {
                if (query.Length == 0)
                {
                    yield return selector;
                    continue;
                }
                if (selector.ToString(CultureInfo.InvariantCulture).Contains(query))
                {
                    yield return selector;
                    continue;
                }
                if (!TryGetMotionTarget(selector, out var target, out var reason))
                {
                    if (Contains(reason, query))
                    {
                        yield return selector;
                    }
                    continue;
                }
                var searchable =
                    target.package_id.ToString("D5", CultureInfo.InvariantCulture) +
                    " " +
                    string.Join(
                        " ",
                        target.phase_groups.SelectMany(value =>
                            new[] { value.primary }.Concat(
                                value.auxiliaries ?? Array.Empty<string>())));
                if (Contains(searchable, query))
                {
                    yield return selector;
                }
            }
        }

        private void ApplyMotionSearch(string value)
        {
            motionQuery = (value ?? string.Empty).Trim();
            motionPage = 0;
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            RenderPanel(true);
        }

        private void ChangeMotionPage(int delta, int pageCount)
        {
            motionPage = (motionPage + delta + pageCount) % pageCount;
            RenderPanel(true);
        }

        private void AddMotionRow(uint selector, bool opening)
        {
            if (!TryGetMotionTarget(selector, out var target, out var reason))
            {
                AddStatusActionRow($"#{selector}", reason, "UNSUPPORTED", ErrorColor,
                    () => RequestMotion(selector, queueMotion));
                return;
            }
            var embedded = !MissingClips(target).Any();
            var packedPhases = Array.Empty<PackedMotionPhase>();
            string packedReason = null;
            var packed = !embedded &&
                TryBuildPackedMotionPhases(target, out packedPhases, out packedReason);
            var available = embedded || packed;
            var clip = target.phase_groups[target.portable_distinct_phase_sequence[0] - 1].primary;
            var detail = embedded
                ? $"GLB  pkg {target.package_id:D5}  {target.portable_distinct_phase_sequence.Length} phase  {clip}"
                : packed
                    ? $"LPAP READY  pkg {target.package_id:D5}  {packedPhases.Length} phase  {clip}"
                    : packedReason ?? "PACK ENTRY UNAVAILABLE";
            var active = packed && packedMotionPhases.Length > 0 && packedMotionSelector == selector;
            AddStatusActionRow($"#{selector}" + (opening ? " OPENING" : string.Empty), detail,
                active ? "ACTIVE" : !available ? "UNAVAILABLE" :
                    packed ? (queueMotion ? "QUEUE PACK" : "PLAY PACK") :
                    (queueMotion ? "QUEUE" : "PLAY"),
                !available ? ErrorColor : packed ? WarningColor : GoodColor,
                () =>
                {
                    RememberPanelScrollPosition();
                    RequestMotion(selector, queueMotion);
                    if (available) ClosePanel();
                });
        }

        private void RenderFaces()
        {
            if (loaded == null)
            {
                AddInfoRow("NO MODEL", "Wait for the current character to finish loading", ErrorColor, 54f);
                return;
            }
            var controller = loaded.Presentation;
            AddStepperRow("MOUTH OPEN", controller.MouthOpenType.ToString(CultureInfo.InvariantCulture),
                () => SetMouth(controller.MouthOpenType - 1),
                () => SetMouth(controller.MouthOpenType + 1));
            AddInfoRow("64 FACE PRESETS", "Brow, eye pair and six mouth clips are imported in each opening model.", GoodColor, 54f);
            foreach (var preset in library.Presentation.face_presets)
            {
                var detail = $"brow {preset.brow_index}  eye {preset.eye_pose_pair_index}  mouth {preset.mouth_group}" +
                    (preset.special_face_flag ? "  SPECIAL" : string.Empty);
                AddStatusActionRow($"FACE #{preset.selector}", detail,
                    preset.selector == controller.CurrentFaceSelector ? "ACTIVE" : "APPLY",
                    GoodColor,
                    () =>
                    {
                        RequestFace(preset.selector, false);
                        ClosePanel();
                    });
            }
        }

        private void RenderFashion()
        {
            var character = CurrentCharacter;
            if (character == null)
            {
                AddInfoRow("NO CHARACTER", "Select a character first", ErrorColor, 54f);
                return;
            }
            AddStepperRow(
                "PART",
                FashionPartLabels[(int)fashionPart],
                () => ChangeFashionPart(-1),
                () => ChangeFashionPart(1));
            if (fashionPart != FashionPart.Outfit)
            {
                RenderFashionComponents(character);
                return;
            }

            var items = equippedItems[character.story_girl_axis];
            foreach (var variant in library.VariantsFor(character.id))
            {
                var captured = variant;
                var missing = variant.required_item_selectors.Where(value => !items.Contains((uint)value)).ToArray();
                var active = selectedVariantId == variant.id;
                var color = missing.Length > 0 ? WarningColor : GoodColor;
                var detail = $"selector={variant.selector} variant={variant.variant} clips={variant.animation_count}";
                if (missing.Length > 0) detail += "  requires item " + string.Join(",", missing);
                if (!string.IsNullOrEmpty(variant.accessory_file_id)) detail += $"  accessory@bone_{variant.accessory_host_bone_slot}";
                AddStatusActionRow(variant.display_name, detail,
                    active ? "ACTIVE" : missing.Length > 0 ? "ADD ITEM" : "LOAD",
                    color,
                    () =>
                    {
                        if (missing.Length > 0)
                        {
                            foreach (var item in missing) AddItem((uint)item);
                            RenderPanel();
                        }
                        else
                        {
                            ClosePanel();
                            _ = LoadVariantAsync(captured.id, true);
                        }
                    });
            }
        }

        private void ChangeFashionPart(int delta)
        {
            fashionPart = (FashionPart)(
                ((int)fashionPart + delta + FashionPartLabels.Length) %
                FashionPartLabels.Length);
            fashionPage = 0;
            RenderPanel(true);
        }

        private void RenderFashionComponents(
            LovePlusPerformanceCharacterEntry character)
        {
            if (fullModelLibrary == null)
            {
                AddInfoRow("NO MODEL CATALOG", "Complete model catalog is unavailable", ErrorColor, 54f);
                return;
            }
            var roles = FashionRoles(fashionPart);
            var query = (fashionQuery ?? string.Empty).Trim();
            var components = fullModelLibrary.Assets
                .Where(value =>
                    value.IsAvailable &&
                    value.Entry.character == character.id &&
                    roles.Contains(value.Entry.component_role) &&
                    (query.Length == 0 ||
                     Contains(value.Entry.id, query) ||
                     Contains(value.Entry.display_name, query) ||
                     Contains(value.Entry.package, query) ||
                     Contains(value.Entry.source_path, query)))
                .OrderBy(value => value.Entry.display_name, StringComparer.Ordinal)
                .ToArray();
            AddFashionSearchRow();
            AddStatusActionRow(
                "ORIGINAL / NONE",
                FashionHiddenRoles(fashionPart).Length == 0
                    ? "Remove the attached overlay component."
                    : "Restore the original role on the loaded heroine model.",
                fashionComponentIds.ContainsKey(fashionPart) ? "RESTORE" : "ACTIVE",
                GoodColor,
                () =>
                {
                    ClearFashionComponent(fashionPart);
                    ClosePanel();
                });

            var pageCount = Mathf.Max(
                1,
                Mathf.CeilToInt(components.Length / (float)FashionRowsPerPage));
            fashionPage = Mathf.Clamp(fashionPage, 0, pageCount - 1);
            AddActionRow(
                "PAGE",
                $"{fashionPage + 1}/{pageCount}  {components.Length} components",
                "<",
                () => ChangeFashionPage(-1, pageCount),
                ">",
                () => ChangeFashionPage(1, pageCount));
            foreach (var asset in components
                         .Skip(fashionPage * FashionRowsPerPage)
                         .Take(FashionRowsPerPage))
            {
                var captured = asset;
                var active =
                    fashionComponentIds.TryGetValue(fashionPart, out var id) &&
                    id == asset.Entry.id;
                AddStatusActionRow(
                    asset.Entry.display_name,
                    $"{asset.Entry.package}  {asset.Entry.geometry_type}  {asset.Entry.store_length} bytes",
                    active ? "ACTIVE" : "APPLY",
                    GoodColor,
                    () =>
                    {
                        ClosePanel();
                        _ = LoadFashionComponentAsync(fashionPart, captured);
                    });
            }
        }

        private void AddFashionSearchRow()
        {
            var row = AddPanelRow(
                "SEARCH PART",
                string.IsNullOrWhiteSpace(fashionQuery)
                    ? "name, package, path or id"
                    : fashionQuery,
                50f);
            var inputRect = CreateRect("Fashion Search Input", row);
            Anchor(inputRect, 0.43f, 0.14f, 0.8f, 0.86f, 0f, 0f, -2f, 0f);
            fashionSearchInput = CreateInput(inputRect, "part search");
            fashionSearchInput.text = fashionQuery;
            fashionSearchInput.onEndEdit.AddListener(ApplyFashionSearch);
            CreateButton(
                "Search",
                row,
                "GO",
                0.82f,
                0.14f,
                1f,
                0.86f,
                0f,
                0f,
                0f,
                0f,
                false,
                () => ApplyFashionSearch(fashionSearchInput?.text));
        }

        private void ApplyFashionSearch(string value)
        {
            fashionQuery = (value ?? string.Empty).Trim();
            fashionPage = 0;
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            RenderPanel(true);
        }

        private void ChangeFashionPage(int delta, int pageCount)
        {
            fashionPage = (fashionPage + delta + pageCount) % pageCount;
            RenderPanel(true);
        }

        private async System.Threading.Tasks.Task LoadFashionComponentAsync(
            FashionPart part,
            LovePlusModelDebugAsset asset)
        {
            if (loaded == null || asset == null || !asset.IsAvailable)
            {
                notice.text = "A loaded heroine and compatible component are required.";
                notice.color = ErrorColor;
                return;
            }
            CancelFashionLoad();
            ClearFashionComponent(part);
            var cancellation = new CancellationTokenSource();
            fashionLoadCancellation = cancellation;
            var token = cancellation.Token;
            notice.text = "LOADING PART  " + asset.Entry.display_name;
            notice.color = WarningColor;
            try
            {
                var component = await LovePlusLoadedDebugModel.LoadAsync(
                    asset,
                    modelPivot,
                    ModelLayer,
                    token);
                if (token.IsCancellationRequested || loaded == null)
                {
                    component.Dispose();
                    return;
                }
                loaded.BindSkinnedComponent(component.Container);
                component.ApplyReferencePose(false);
                fashionComponents[part] = component;
                fashionComponentIds[part] = asset.Entry.id;
                foreach (var role in FashionHiddenRoles(part))
                {
                    loaded.SetRoleVisible(role, false);
                }
                SyncQuickFashionPosition(part, asset);
                notice.text =
                    $"PART APPLIED  {FashionPartLabels[(int)part]} / {asset.Entry.display_name}";
                notice.color = GoodColor;
                AddTrace(
                    TraceSeverity.Success,
                    "fashionSet" + FashionPartLabels[(int)part],
                    asset.Entry.id);
                RenderPanel();
                UpdateQuickControls();
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is InvalidDataException ||
                exception is ArgumentException ||
                exception is InvalidOperationException)
            {
                notice.text = "PART LOAD FAILED  " + exception.Message;
                notice.color = ErrorColor;
                AddTrace(
                    TraceSeverity.Error,
                    "fashionSet" + FashionPartLabels[(int)part],
                    exception.Message);
                Debug.LogException(exception);
                RenderPanel();
            }
            finally
            {
                if (ReferenceEquals(fashionLoadCancellation, cancellation))
                {
                    fashionLoadCancellation = null;
                    cancellation.Dispose();
                }
            }
        }

        private void ClearFashionComponent(FashionPart part)
        {
            if (fashionComponents.TryGetValue(part, out var component))
            {
                component.Dispose();
                fashionComponents.Remove(part);
            }
            fashionComponentIds.Remove(part);
            if (part == FashionPart.Hair)
            {
                quickFashionPositions[(int)QuickFashionSlot.Hair] = 0;
            }
            else if (part == FashionPart.Head ||
                     part == FashionPart.Neck ||
                     part == FashionPart.Hand ||
                     part == FashionPart.Other)
            {
                quickFashionPositions[(int)QuickFashionSlot.Accessory] = 0;
            }
            if (loaded != null)
            {
                foreach (var role in FashionHiddenRoles(part))
                {
                    loaded.SetRoleVisible(role, true);
                }
            }
            if (selectedTab == PerformanceTab.Fashion)
            {
                RenderPanel();
            }
            UpdateQuickControls();
        }

        private void ClearFashionComponents()
        {
            foreach (var component in fashionComponents.Values)
            {
                component.Dispose();
            }
            fashionComponents.Clear();
            fashionComponentIds.Clear();
            quickFashionPositions[(int)QuickFashionSlot.Hair] = 0;
            quickFashionPositions[(int)QuickFashionSlot.Accessory] = 0;
            if (loaded != null)
            {
                foreach (var role in Enum.GetValues(typeof(FashionPart)).Cast<FashionPart>()
                             .SelectMany(FashionHiddenRoles)
                             .Distinct(StringComparer.Ordinal))
                {
                    loaded.SetRoleVisible(role, true);
                }
            }
            UpdateQuickControls();
        }

        private void SyncQuickFashionPosition(
            FashionPart part,
            LovePlusModelDebugAsset asset)
        {
            if (asset == null)
            {
                return;
            }
            if (part == FashionPart.Hair)
            {
                var assets = QuickFashionAssets(QuickFashionSlot.Hair);
                var index = Array.FindIndex(
                    assets,
                    value => value.Entry.id == asset.Entry.id);
                quickFashionPositions[(int)QuickFashionSlot.Hair] =
                    index < 0 ? 0 : index + 1;
                return;
            }
            if (part == FashionPart.Head ||
                part == FashionPart.Neck ||
                part == FashionPart.Hand ||
                part == FashionPart.Other)
            {
                var assets = QuickFashionAssets(QuickFashionSlot.Accessory);
                var index = Array.FindIndex(
                    assets,
                    value => value.Entry.id == asset.Entry.id);
                quickFashionPositions[(int)QuickFashionSlot.Accessory] =
                    index < 0 ? 0 : index + 1;
            }
        }

        private void CancelFashionLoad()
        {
            if (fashionLoadCancellation == null)
            {
                return;
            }
            fashionLoadCancellation.Cancel();
            fashionLoadCancellation.Dispose();
            fashionLoadCancellation = null;
        }

        private static string[] FashionRoles(FashionPart part)
        {
            switch (part)
            {
                case FashionPart.Body: return new[] { "clothing_body" };
                case FashionPart.Upper: return new[] { "clothing_upper" };
                case FashionPart.Lower: return new[] { "clothing_lower" };
                case FashionPart.Waist: return new[] { "clothing_waist" };
                case FashionPart.Hair: return new[] { "hair" };
                case FashionPart.Head: return new[] { "head_accessory" };
                case FashionPart.Neck: return new[] { "neck_accessory" };
                case FashionPart.Hand: return new[] { "hand_accessory" };
                case FashionPart.Face: return new[] { "face" };
                case FashionPart.Hands: return new[] { "base_hands" };
                case FashionPart.Full: return new[] { "full_character", "assembled_character" };
                case FashionPart.Other:
                    return new[]
                    {
                        "assembled_body",
                        "assembled_hair",
                        "assembled_head",
                        "assembled_lower_body",
                        "assembly_reference",
                        "character_effect",
                        "other_character_component"
                    };
                default: return Array.Empty<string>();
            }
        }

        private static string[] FashionHiddenRoles(FashionPart part)
        {
            switch (part)
            {
                case FashionPart.Body:
                case FashionPart.Upper:
                    return new[] { "body" };
                case FashionPart.Lower:
                    return new[]
                    {
                        "lower_00",
                        "lower_01",
                        "lower_02",
                        "lower_03",
                        "lower_04",
                        "lower_05",
                        "lower_06"
                    };
                case FashionPart.Hair:
                    return new[] { "hair" };
                case FashionPart.Face:
                    return new[] { "face" };
                case FashionPart.Hands:
                    return new[] { "hands" };
                case FashionPart.Full:
                    return new[]
                    {
                        "body",
                        "lower_00",
                        "lower_01",
                        "lower_02",
                        "lower_03",
                        "lower_04",
                        "lower_05",
                        "lower_06",
                        "hair",
                        "face",
                        "hands"
                    };
                default:
                    return Array.Empty<string>();
            }
        }

        private void RenderRequest()
        {
            AddInfoRow("SBN2-SHAPED REQUEST", "Enter a selector and variant, then dispatch the recovered runtime call.", InkColor, 54f);
            var inputRow = AddPanelRow("ARGUMENTS", $"storyGirl={CurrentCharacter?.story_girl_axis ?? -1} modelAxis={modelVariantAxis}", 52f);
            var selectorRect = CreateRect("Selector Input", inputRow);
            Anchor(selectorRect, 0.48f, 0.14f, 0.72f, 0.86f, 0f, 0f, -2f, 0f);
            selectorInput = CreateInput(selectorRect, "selector");
            selectorInput.contentType = InputField.ContentType.IntegerNumber;
            selectorInput.text = requestSelector.ToString(CultureInfo.InvariantCulture);
            selectorInput.onEndEdit.AddListener(value => TrySetRequestValue(value, true));
            var variantRect = CreateRect("Variant Input", inputRow);
            Anchor(variantRect, 0.74f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f);
            variantInput = CreateInput(variantRect, "variant");
            variantInput.contentType = InputField.ContentType.IntegerNumber;
            variantInput.text = requestVariant.ToString(CultureInfo.InvariantCulture);
            variantInput.onEndEdit.AddListener(value => TrySetRequestValue(value, false));

            AddActionRow("MOTION", $"motion({requestSelector}) / nextMotion({requestSelector})",
                "PLAY", () => ExecuteInput(() => RequestMotion(requestSelector, false)),
                "QUEUE", () => ExecuteInput(() => RequestMotion(requestSelector, true)));
            AddActionRow("FACE", $"setFace({requestSelector}) / nextFace({requestSelector})",
                "SET", () => ExecuteInput(() => RequestFace(requestSelector, false)),
                "NEXT", () => ExecuteInput(() => RequestFace(requestSelector, true)));
            AddActionRow("CLOTH", $"fashionSetCloth({requestSelector},{requestVariant},{CurrentCharacter?.character_axis ?? 0})",
                "RESOLVE", () => ExecuteInput(() => RequestCloth(requestSelector, requestVariant)),
                "AXIS +", () => SetModelVariantAxis(modelVariantAxis + 1));
            AddActionRow("ITEM", $"fashionAddItem/RemoveItem({requestSelector},{CurrentCharacter?.story_girl_axis ?? 0})",
                "ADD", () => ExecuteInput(() => AddItem(requestSelector)),
                "REMOVE", () => ExecuteInput(() => RemoveItem(requestSelector)));
            AddActionRow("EQUIPMENT STATE", "State-only in M7; no unbuilt visual is implied.",
                "COAT", () => AddStateTrace("fashionSetCoatEquip", 1),
                "OUTER", () => AddStateTrace("fashionSetOuterEquip", 1));
            AddActionRow("HAIR STATE", "Recovered call shape, visual generation deferred.",
                "HAIR 0", () => AddStateTrace("fashionSetHairType", 0),
                "HAIR 1", () => AddStateTrace("fashionSetHairType", 1));
        }

        private void RenderTrace()
        {
            AddActionRow("TRACE", $"{trace.Count} events, newest first", "CLEAR", ClearTrace, "EXPORT", ExportTrace);
            if (trace.Count == 0)
            {
                AddInfoRow("NO EVENTS", "Motion, face and fashion requests appear here.", MutedColor, 54f);
                return;
            }
            foreach (var entry in trace.AsEnumerable().Reverse())
            {
                AddInfoRow($"{entry.Time}  {entry.Command}", entry.Detail, TraceColor(entry.Severity), 52f);
            }
        }

        private void RequestCloth(uint selector, uint variant)
        {
            requestSelector = selector;
            requestVariant = variant;
            var character = CurrentCharacter;
            if (character == null || !library.Fashion.TryResolveCloth(
                    character.character_axis, selector, variant, out var resolution))
            {
                var detail = $"selector={selector} variant={variant} LOOKUP FAILED";
                AddTrace(TraceSeverity.Error, "fashionSetCloth", detail);
                notice.text = detail;
                notice.color = ErrorColor;
                return;
            }
            var prebuilt = library.VariantsFor(character.id)
                .FirstOrDefault(value => value.selector == selector && value.variant == variant);
            var info = $"selector={selector} variant={variant} resource={resolution.Resource.resource_id:X8}";
            if (prebuilt == null)
            {
                AddTrace(TraceSeverity.Error, "fashionSetCloth", info + " RESOLVED NOT BUILT");
                notice.text = "CLOTH RESOLVED, VISUAL NOT BUILT  " + info;
                notice.color = ErrorColor;
                return;
            }
            AddTrace(TraceSeverity.Success, "fashionSetCloth", info + " PREBUILT");
            _ = LoadVariantAsync(prebuilt.id, true);
        }

        private void AddItem(uint selector)
        {
            var character = CurrentCharacter;
            if (character == null) return;
            equippedItems[character.story_girl_axis].Add(selector);
            var detail = $"selector={selector} girl={character.story_girl_axis} items={equippedItems[character.story_girl_axis].Count}";
            AddTrace(TraceSeverity.Success, "fashionAddItem", detail);
            notice.text = "ITEM ADDED  " + detail;
            notice.color = GoodColor;
        }

        private void RemoveItem(uint selector)
        {
            var character = CurrentCharacter;
            if (character == null) return;
            var removed = equippedItems[character.story_girl_axis].Remove(selector);
            var detail = $"selector={selector} girl={character.story_girl_axis} " + (removed ? "REMOVED" : "NOT EQUIPPED");
            AddTrace(removed ? TraceSeverity.Success : TraceSeverity.Error, "fashionRemoveItem", detail);
            notice.text = detail;
            notice.color = removed ? GoodColor : ErrorColor;
        }

        private void AddStateTrace(string command, uint value)
        {
            var detail = $"value={value} girl={CurrentCharacter?.story_girl_axis ?? 0} STATE ONLY / VISUAL NOT BUILT";
            AddTrace(TraceSeverity.Queued, command, detail);
            notice.text = detail;
            notice.color = WarningColor;
        }

        private void TrySetRequestValue(string value, bool selector)
        {
            if (uint.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
            {
                if (selector) requestSelector = parsed;
                else requestVariant = parsed;
            }
        }

        private void ExecuteInput(Action action)
        {
            TrySetRequestValue(selectorInput?.text, true);
            TrySetRequestValue(variantInput?.text, false);
            action();
        }

        private void SetModelVariantAxis(int value)
        {
            modelVariantAxis = (value % 3 + 3) % 3;
            if (loaded != null) loaded.Presentation.MotionModelVariantAxis = modelVariantAxis;
            AddTrace(TraceSeverity.Success, "modelVariantAxis", "axis=" + modelVariantAxis);
            RenderPanel();
        }

        private void SetPlaybackSpeed(float value)
        {
            if (catalogPlayer != null)
            {
                var speed = Mathf.Clamp(value, 0f, 3f);
                catalogPlayer.Speed = speed;
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.Speed = speed;
                }
                RenderPanel();
                return;
            }
            if (loaded == null) return;
            loaded.Presentation.SetPlaybackSpeed(value);
            RenderPanel();
        }

        private void TogglePause()
        {
            if (catalogPlayer != null)
            {
                if (!catalogPlayer.IsPlaying && packedMotionPhaseComplete)
                {
                    catalogPlayer.SeekNormalized(0f);
                    foreach (var auxiliary in catalogAuxiliaryPlayers)
                    {
                        auxiliary.SeekNormalized(0f);
                    }
                    packedMotionPhaseComplete = false;
                }
                var playing = !catalogPlayer.IsPlaying;
                catalogPlayer.SetPlaying(playing);
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.SetPlaying(playing);
                }
                AddTrace(TraceSeverity.Success, "animationTransport", catalogPlayer.IsPlaying ? "PLAYING" : "PAUSED");
                if (selectedTab == PerformanceTab.Catalog || selectedTab == PerformanceTab.Motion)
                {
                    RenderPanel();
                }
                return;
            }
            if (loaded == null) return;
            loaded.Presentation.SetPlaybackPaused(!loaded.Presentation.PlaybackPaused);
            AddTrace(TraceSeverity.Success, "transport", loaded.Presentation.PlaybackPaused ? "PAUSED" : "PLAYING");
            if (selectedTab == PerformanceTab.Motion) RenderPanel();
        }

        private void ToggleLoop()
        {
            ToggleActionLoop();
            RenderPanel();
        }

        private void Seek(float delta)
        {
            if (catalogPlayer != null)
            {
                var catalogValue = Mathf.Clamp01(catalogPlayer.NormalizedTime + delta);
                catalogPlayer.SeekNormalized(catalogValue);
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.SeekNormalized(catalogValue);
                }
                AddTrace(TraceSeverity.Success, "animationSeek", catalogValue.ToString("P0", CultureInfo.InvariantCulture));
                RenderPanel();
                return;
            }
            if (loaded == null) return;
            var value = Mathf.Clamp01(loaded.Presentation.CurrentBodyNormalizedTime + delta);
            loaded.Presentation.SeekBodyNormalized(value);
            AddTrace(TraceSeverity.Success, "seek", value.ToString("P0", CultureInfo.InvariantCulture));
            RenderPanel();
        }

        private void SetMouth(int value)
        {
            if (catalogPlayer != null)
            {
                CancelPackedMotionPlayback(true);
            }
            if (loaded == null) return;
            var wrapped = (value % 6 + 6) % 6;
            loaded.Presentation.SetMouthOpenType(wrapped);
            AddTrace(TraceSeverity.Success, "mouthOpen", "type=" + wrapped);
            RenderPanel();
        }

        private void UpdatePlaybackStatus()
        {
            if (catalogPlayer != null)
            {
                viewportMetrics.text =
                    $"{catalogPlayer.Entry.format}  {catalogPlayer.CurrentFrame:0.0}/{catalogPlayer.DurationFrames}f  " +
                    $"{catalogPlayer.Speed:0.0}x{(catalogPlayer.IsPlaying ? string.Empty : " PAUSED")}  " +
                    catalogPlayer.Diagnostic;
                if (fullscreenRoot != null && fullscreenRoot.activeSelf)
                {
                    fullscreenTitle.text =
                        $"{CurrentCharacter?.display_name ?? "MODEL"}  /  " +
                        $"{catalogPlayer.Entry.name}  {catalogPlayer.CurrentFrame:0}/{catalogPlayer.DurationFrames}f";
                }
                return;
            }
            if (loaded == null) return;
            var controller = loaded.Presentation;
            var queue = controller.HasQueuedMotion ? $"  queued #{controller.QueuedMotionSelector}" : string.Empty;
            viewportMetrics.text =
                $"#{controller.CurrentMotionSelector} phase {controller.CurrentMotionPhaseGroup}  " +
                $"{controller.CurrentBodyPlaybackTime:0.00}/{controller.CurrentBodyDuration:0.00}s  " +
                $"{controller.PlaybackSpeed:0.0}x{(controller.PlaybackPaused ? " PAUSED" : string.Empty)}{queue}";
            if (fullscreenRoot != null && fullscreenRoot.activeSelf)
            {
                fullscreenTitle.text =
                    $"{CurrentCharacter?.display_name ?? "HERO"}  /  " +
                    $"#{controller.CurrentMotionSelector} {controller.CurrentBodyClipName}";
            }
        }

        private LovePlusPerformanceCharacterEntry CurrentCharacter =>
            library == null || selectedCharacter < 0 || selectedCharacter >= library.Characters.Count
                ? null
                : library.Characters[selectedCharacter];

        private void AddTrace(TraceSeverity severity, string command, string detail)
        {
            trace.Add(new TraceEntry
            {
                Time = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
                Command = command,
                Detail = detail,
                Severity = severity
            });
            if (trace.Count > MaximumTraceRows) trace.RemoveAt(0);
            Debug.Log($"LOVEPLUS_PERFORMANCE_TRACE: severity={severity}, command={command}, {detail}");
            if (selectedTab == PerformanceTab.Trace) RenderPanel();
        }

        private void ClearTrace()
        {
            trace.Clear();
            RenderPanel();
        }

        private void ExportTrace()
        {
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "performance-trace-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                var document = new
                {
                    schema = "loveplus-performance-debug-report-v1",
                    capturedAtUtc = DateTime.UtcNow.ToString("O"),
                    contentVersion = scan?.ContentVersion,
                    character = CurrentCharacter?.id,
                    variant = selectedVariantId,
                    modelSource = loaded == null ? null : new
                    {
                        path = loaded.Asset.ModelFile.RelativePath,
                        bytes = loaded.Asset.ModelFile.ExpectedSize,
                        sha256 = loaded.Asset.ModelFile.ExpectedSha256
                    },
                    playback = loaded == null ? null : new
                    {
                        selector = loaded.Presentation.CurrentMotionSelector,
                        phase = loaded.Presentation.CurrentMotionPhaseGroup,
                        clip = loaded.Presentation.CurrentBodyClipName,
                        time = loaded.Presentation.CurrentBodyPlaybackTime,
                        duration = loaded.Presentation.CurrentBodyDuration,
                        speed = loaded.Presentation.PlaybackSpeed,
                        paused = loaded.Presentation.PlaybackPaused,
                        loop = loaded.Presentation.DebugLoopMotion,
                        queued = loaded.Presentation.HasQueuedMotion,
                        queuedSelector = loaded.Presentation.QueuedMotionSelector,
                        face = loaded.Presentation.CurrentFaceSelector,
                        mouth = loaded.Presentation.MouthOpenType
                    },
                    items = CurrentCharacter == null
                        ? Array.Empty<uint>()
                        : equippedItems[CurrentCharacter.story_girl_axis].OrderBy(value => value).ToArray(),
                    events = trace.Select(value => new
                    {
                        time = value.Time,
                        severity = value.Severity.ToString().ToLowerInvariant(),
                        command = value.Command,
                        detail = value.Detail
                    })
                };
                File.WriteAllText(path, JsonConvert.SerializeObject(document, Formatting.Indented) + "\n");
                notice.text = "EXPORTED  " + path;
                notice.color = GoodColor;
                Debug.Log("LOVEPLUS_PERFORMANCE_TRACE_EXPORTED: " + path);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                notice.text = "EXPORT FAILED  " + exception.Message;
                notice.color = ErrorColor;
            }
        }

        private void SetFrame(bool face)
        {
            faceFrame = face;
            distanceScale = 1f;
            ApplyCamera();
        }

        private void Rotate(float amount)
        {
            yaw = Mathf.Repeat(yaw + amount + 180f, 360f) - 180f;
            UpdateModelTransform();
        }

        private void ResetView(bool report)
        {
            yaw = 0f;
            pitch = 0f;
            modelScale = 1f;
            distanceScale = 1f;
            fov = 36f;
            faceFrame = false;
            if (report)
            {
                actionLoopEnabled = false;
            }
            UpdateModelTransform();
            ApplyCamera();
            if (loaded != null)
            {
                loaded.Presentation.SetPlaybackSpeed(1f);
                loaded.Presentation.SetPlaybackPaused(false);
                loaded.Presentation.SetDebugLoopMotion(actionLoopEnabled);
            }
            if (catalogPlayer != null)
            {
                var packed = packedMotionPhases.Length > 0;
                catalogPlayer.Speed = 1f;
                catalogPlayer.Loop = !packed;
                catalogPlayer.SetPlaying(true);
                catalogPlayer.SeekNormalized(0f);
                foreach (var auxiliary in catalogAuxiliaryPlayers)
                {
                    auxiliary.Speed = 1f;
                    auxiliary.Loop = !packed;
                    auxiliary.SetPlaying(true);
                    auxiliary.SeekNormalized(0f);
                }
                if (packed)
                {
                    packedMotionPhaseComplete = false;
                    packedMotionWrap =
                        packedMotionDefaultWrap || actionLoopEnabled;
                }
            }
            UpdateQuickControls();
            if (report)
            {
                notice.text = "View and transport reset";
                notice.color = GoodColor;
                if (selectedTab == PerformanceTab.Motion || selectedTab == PerformanceTab.Catalog) RenderPanel();
            }
        }

        private void OnOrbitDragged(Vector2 delta)
        {
            if (loaded == null && catalogModel == null) return;
            yaw = Mathf.Repeat(yaw - delta.x * 0.45f + 180f, 360f) - 180f;
            pitch = Mathf.Clamp(pitch + delta.y * 0.18f, -20f, 20f);
            UpdateModelTransform();
        }

        private void OnOrbitScrolled(float value)
        {
            if (loaded == null && catalogModel == null) return;
            distanceScale = Mathf.Clamp(distanceScale - value * 0.08f, 0.45f, 2.5f);
            ApplyCamera();
        }

        private void OnOrbitPinched(float delta)
        {
            if (loaded == null && catalogModel == null) return;
            distanceScale = Mathf.Clamp(
                distanceScale - delta * 0.0035f,
                0.35f,
                2.5f);
            ApplyCamera();
        }

        private void UpdateModelTransform()
        {
            modelPivot.localScale = Vector3.one * modelScale;
            modelPivot.localRotation = Quaternion.Euler(pitch, 180f + yaw, 0f);
        }

        private void ApplyCamera()
        {
            if (modelCamera == null) return;
            modelCamera.fieldOfView = fov;
            var center = catalogFrame
                ? modelPivot.TransformPoint(catalogFrameCenter)
                : Vector3.up * (faceFrame ? 1.34f : 0.78f) * modelScale;
            var span = catalogFrame
                ? catalogFrameSpan * modelScale
                : (faceFrame ? 0.46f : 1.72f) * modelScale;
            var distance = span * 0.5f / Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
            distance *= 1.12f * distanceScale;
            modelCamera.transform.position = center + Vector3.back * distance;
            modelCamera.transform.rotation = Quaternion.LookRotation(center - modelCamera.transform.position, Vector3.up);
        }

        private void Back()
        {
            ClosePanel();
            CloseCharacterDropdown();
            CloseFullscreen();
            CancelLoad();
            CancelCatalogLoad();
            CancelFashionLoad();
            CancelPackedMotionPlayback(false);
            ClearFashionComponents();
            UnloadCatalogModel();
            UnloadModel();
            sceneRoot.SetActive(false);
            onBack?.Invoke();
        }

        private void CancelLoad()
        {
            loadGeneration++;
            if (loadCancellation == null) return;
            loadCancellation.Cancel();
            loadCancellation.Dispose();
            loadCancellation = null;
        }

        private void UnloadModel()
        {
            CancelFashionLoad();
            ClearFashionComponents();
            if (loaded == null) return;
            loaded.Dispose();
            loaded = null;
        }

        private void CancelCatalogLoad()
        {
            catalogLoadGeneration++;
            if (catalogLoadCancellation == null) return;
            catalogLoadCancellation.Cancel();
            catalogLoadCancellation.Dispose();
            catalogLoadCancellation = null;
        }

        private void DisposeCatalogPlayer()
        {
            foreach (var auxiliary in catalogAuxiliaryPlayers)
            {
                auxiliary.Dispose();
            }
            catalogAuxiliaryPlayers.Clear();
            if (catalogPlayer != null)
            {
                catalogPlayer.Dispose();
                catalogPlayer = null;
            }
        }

        private void UnloadCatalogModel()
        {
            if (catalogModel == null) return;
            catalogModel.Dispose();
            catalogModel = null;
            catalogFrame = false;
        }

        private void FrameCatalogModel()
        {
            if (catalogModel == null) return;
            UpdateModelTransform();
            var renderers = catalogModel.Container.GetComponentsInChildren<Renderer>(true)
                .Where(value => value.enabled && value.gameObject.activeInHierarchy)
                .ToArray();
            if (renderers.Length == 0)
            {
                catalogFrame = false;
                ApplyCamera();
                return;
            }
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            catalogFrameCenter = modelPivot.InverseTransformPoint(bounds.center);
            catalogFrameSpan = Mathf.Max(0.1f, Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)));
            catalogFrame = true;
            distanceScale = 1f;
            ApplyCamera();
        }

        private void SetCharacterButtonsEnabled(bool enabled)
        {
            foreach (var button in characterButtons)
            {
                if (button != null) button.interactable = enabled;
            }
            if (characterMenuButton != null) characterMenuButton.interactable = enabled;
            if (actionMenuButton != null) actionMenuButton.interactable = enabled;
            if (actionPreviousButton != null) actionPreviousButton.interactable = enabled;
            if (actionNextButton != null) actionNextButton.interactable = enabled;
            foreach (var button in quickFashionButtons)
            {
                if (button != null) button.interactable = enabled;
            }
            foreach (var button in actionLoopButtons)
            {
                if (button != null) button.interactable = enabled;
            }
        }

        private void AddChoiceRow(
            string label, string detail,
            string firstLabel, bool firstSelected,
            string secondLabel, bool secondSelected,
            UnityEngine.Events.UnityAction first,
            UnityEngine.Events.UnityAction second)
        {
            var row = AddPanelRow(label, detail, 48f);
            CreateButton("First", row, firstLabel, 0.58f, 0.14f, 0.78f, 0.86f, 0f, 0f, -2f, 0f, firstSelected, first);
            CreateButton("Second", row, secondLabel, 0.80f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, secondSelected, second);
        }

        private void AddStepperRow(string label, string detail, UnityEngine.Events.UnityAction minus, UnityEngine.Events.UnityAction plus)
        {
            var row = AddPanelRow(label, detail, 44f);
            CreateButton("Minus", row, "-", 0.66f, 0.12f, 0.82f, 0.88f, 0f, 0f, -2f, 0f, false, minus);
            CreateButton("Plus", row, "+", 0.84f, 0.12f, 1f, 0.88f, 2f, 0f, 0f, 0f, false, plus);
        }

        private void AddActionRow(
            string label, string detail,
            string firstLabel, UnityEngine.Events.UnityAction first,
            string secondLabel, UnityEngine.Events.UnityAction second)
        {
            var row = AddPanelRow(label, detail, 48f);
            CreateButton("First", row, firstLabel, 0.55f, 0.14f, 0.76f, 0.86f, 0f, 0f, -2f, 0f, false, first);
            CreateButton("Second", row, secondLabel, 0.78f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, true, second);
        }

        private void AddStatusActionRow(
            string titleValue,
            string detail,
            string actionLabel,
            Color accent,
            UnityEngine.Events.UnityAction action)
        {
            var row = AddPanelRow(titleValue, detail, 50f, accent);
            CreateButton("Action", row, actionLabel, 0.73f, 0.14f, 1f, 0.86f, 0f, 0f, 0f, 0f,
                accent == GoodColor, action);
        }

        private RectTransform AddPanelRow(string titleValue, string detail, float height, Color? titleColor = null)
        {
            var y = panelContent.sizeDelta.y;
            var row = CreateRect("Row " + titleValue, panelContent);
            PlaceTop(row, y, height, 0f, 0f);
            AddImage(row.gameObject, Mathf.RoundToInt(y / height) % 2 == 0 ? Color.white : Hex("E8ECE8"));
            var title = CreateText("Title", row, titleValue, 9, titleColor ?? InkColor, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0.48f, 0.71f, 1f, 9f, 0f, -4f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            var description = CreateText("Detail", row, detail, 7, MutedColor);
            Anchor(description.rectTransform, 0f, 0f, 0.72f, 0.52f, 9f, 2f, -4f, 0f);
            description.alignment = TextAnchor.MiddleLeft;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + height + 2f);
            return row;
        }

        private void AddInfoRow(string titleValue, string detail, Color accent, float height)
        {
            var y = panelContent.sizeDelta.y;
            var row = CreateRect("Info " + titleValue, panelContent);
            PlaceTop(row, y, height, 0f, 0f);
            AddImage(row.gameObject, Color.white);
            var stripe = CreateRect("Stripe", row);
            Anchor(stripe, 0f, 0f, 0f, 1f, 0f, 0f, 4f, 0f);
            AddImage(stripe.gameObject, accent);
            var title = CreateText("Title", row, titleValue, 9, accent, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 1f, 1f, 1f, 11f, -23f, -8f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            var description = CreateText("Detail", row, detail, 7, InkColor);
            Anchor(description.rectTransform, 0f, 0f, 1f, 1f, 11f, 4f, -8f, -25f);
            description.alignment = TextAnchor.UpperLeft;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + height + 2f);
        }

        private InputField CreateInput(RectTransform parent, string placeholderValue)
        {
            var image = AddImage(parent.gameObject, Color.white);
            image.raycastTarget = true;
            var input = parent.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            var value = CreateText("Text", parent, string.Empty, 9, InkColor);
            Stretch(value.rectTransform, 7f, 3f, -5f, -3f);
            value.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", parent, placeholderValue, 8, MutedColor);
            Stretch(placeholder.rectTransform, 7f, 3f, -5f, -3f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            return input;
        }

        private void CreateHeader(RectTransform parent, string titleValue, string subtitleValue, string actionLabel, UnityEngine.Events.UnityAction action)
        {
            var header = CreateRect("Header", parent);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -64f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText("Title", header, titleValue, 17, Color.white, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 4f, 0f, -18f);
            title.alignment = TextAnchor.MiddleLeft;
            var subtitle = CreateText("Milestone", header, subtitleValue, 8, Hex("9ED6BD"), FontStyle.Bold);
            Anchor(subtitle.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 34f, 0f, -5f);
            subtitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Header Action", header, actionLabel, 0.72f, 0.18f, 1f, 0.82f, 0f, 0f, -12f, 0f, false, action);
        }

        private Button CreateButton(
            string name, Transform parent, string label,
            float minX, float minY, float maxX, float maxY,
            float left, float bottom, float right, float top,
            bool selected, UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, left, bottom, right, top);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            SetButtonSelected(button, selected);
            var size = label.Length > 8 ? 7 : label.Length > 6 ? 8 : 10;
            var text = CreateText("Label", rect, label, size, selected ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            return button;
        }

        private static void SetButtonSelected(Button button, bool selected)
        {
            if (button == null) return;
            var colors = button.colors;
            colors.normalColor = selected ? HeaderColor : Hex("E0E5E1");
            colors.highlightedColor = selected ? Hex("343C38") : Hex("CED5D0");
            colors.pressedColor = selected ? Hex("111411") : Hex("BAC3BD");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("C7CBC8");
            button.colors = colors;
            var label = button.GetComponentInChildren<Text>();
            if (label != null) label.color = selected ? Color.white : InkColor;
        }

        private Text CreateText(string name, Transform parent, string value, int size, Color color, FontStyle style = FontStyle.Normal)
        {
            var rect = CreateRect(name, parent);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = font;
            text.text = value;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.raycastTarget = false;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }

        private static RectTransform TopRect(string name, Transform parent, float y, float height)
        {
            var rect = CreateRect(name, parent);
            PlaceTop(rect, y, height, 18f, 18f);
            return rect;
        }

        private static void PlaceTop(RectTransform rect, float y, float height, float left, float right)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2((left - right) * 0.5f, -y);
            rect.sizeDelta = new Vector2(-left - right, height);
        }

        private static Image AddImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var target = new GameObject(name, typeof(RectTransform));
            var rect = target.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        private static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void Anchor(
            RectTransform rect,
            float minX, float minY, float maxX, float maxY,
            float left, float bottom, float right, float top)
        {
            rect.anchorMin = new Vector2(minX, minY);
            rect.anchorMax = new Vector2(maxX, maxY);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(right, top);
        }

        private static void ClearChildren(Transform parent)
        {
            for (var index = parent.childCount - 1; index >= 0; index--) Destroy(parent.GetChild(index).gameObject);
        }

        private static void SetLayerRecursively(GameObject target, int layer)
        {
            target.layer = layer;
            foreach (Transform child in target.transform) SetLayerRecursively(child.gameObject, layer);
        }

        private static Color TraceColor(TraceSeverity severity)
        {
            switch (severity)
            {
                case TraceSeverity.Success: return GoodColor;
                case TraceSeverity.Queued: return WarningColor;
                default: return ErrorColor;
            }
        }

        private static Color Hex(string value) =>
            ColorUtility.TryParseHtmlString("#" + value, out var color) ? color : Color.magenta;

        private enum PerformanceTab
        {
            Catalog,
            Motion,
            Face,
            Fashion,
            Request,
            Trace
        }

        private enum FashionPart
        {
            Outfit,
            Body,
            Upper,
            Lower,
            Waist,
            Hair,
            Head,
            Neck,
            Hand,
            Face,
            Hands,
            Full,
            Other
        }

        private enum QuickFashionSlot
        {
            Outfit,
            Hair,
            Accessory
        }

        private enum TraceSeverity
        {
            Success,
            Queued,
            Error
        }

        private sealed class TraceEntry
        {
            public string Time;
            public string Command;
            public string Detail;
            public TraceSeverity Severity;
        }
    }
}
