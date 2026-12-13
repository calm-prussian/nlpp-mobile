using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    public sealed class LovePlusModelDebugPage : MonoBehaviour
    {
        private const int ModelLayer = 8;
        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color LineColor = Hex("D3D8D4");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");

        private Font font;
        private Action onBack;
        private LovePlusContentScanResult scan;
        private LovePlusModelDebugLibrary library;
        private LovePlusLoadedDebugModel loaded;
        private CancellationTokenSource loadCancellation;
        private int loadGeneration;
        private GameObject sceneRoot;
        private Transform modelPivot;
        private Camera modelCamera;
        private Light keyLight;
        private RenderTexture renderTexture;
        private RawImage viewport;
        private RawImage fullscreenViewport;
        private Text viewportStatus;
        private Text viewportMetrics;
        private Text fullscreenTitle;
        private Text notice;
        private RectTransform panelContent;
        private RectTransform panelRoot;
        private ScrollRect panelScroll;
        private RectTransform parameterContent;
        private ScrollRect parameterScroll;
        private GameObject fullscreenRoot;
        private RectTransform fullscreenRenderRect;
        private GameObject parameterDialog;
        private RectTransform modelNavigationRoot;
        private RectTransform viewportRoot;
        private RectTransform quickRowRoot;
        private RectTransform tabsRoot;
        private const int CatalogPageSize = 12;
        private const float FullscreenParameterHeight = 314f;
        private static readonly string[] CharacterFilters =
            { "ALL", "MANAKA", "RINKO", "NENE", "OTHER" };
        private static readonly string[] DomainFilters =
            { "ALL", "CHARACTER", "ACCESSORY", "PROP", "ENVIRONMENT", "SD/EFFECT" };
        private readonly Button[] modelNavigationButtons = new Button[3];
        private readonly Button[] tabButtons = new Button[6];
        private bool modelNavigationAvailable = true;
        private int selectedModel;
        private int characterFilter;
        private int domainFilter;
        private int catalogPage;
        private string catalogSearch = string.Empty;
        private ModelTab selectedTab = ModelTab.Catalog;
        private float yaw;
        private float pitch;
        private float modelScale = 1f;
        private float distanceScale = 1f;
        private float fov = 36f;
        private float lightIntensity = 1.35f;
        private bool faceFrame;
        private bool skeletonVisible;
        private bool boundsVisible;
        private Renderer selectedRenderer;
        private string selectedMaterial;
        private bool capturing;
        private bool openFullscreenAfterLoad;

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
            if (!LovePlusModelDebugLibrary.TryCreate(value, out library, out var error))
            {
                viewportStatus.text = "MODEL CONTENT ERROR";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = error;
                notice.text = error;
                notice.color = ErrorColor;
                return;
            }
            CloseParameterDialog();
            CloseFullscreen();
            viewportStatus.text = "MODEL CATALOG READY";
            viewportStatus.color = GoodColor;
            viewportMetrics.text =
                $"{library.Assets.Count - 3} models  /  heroines are available in ANIM";
            notice.text = "Search, page, then tap any model row to open fullscreen preview.";
            notice.color = MutedColor;
            SetTab(ModelTab.Catalog);
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (parameterDialog != null && parameterDialog.activeSelf)
                {
                    CloseParameterDialog();
                    return;
                }
                if (fullscreenRoot != null && fullscreenRoot.activeSelf)
                {
                    CloseFullscreen();
                    return;
                }
                Back();
            }
        }

        private void OnDisable()
        {
            openFullscreenAfterLoad = false;
            CloseParameterDialog();
            CloseFullscreen();
            CancelLoad();
            UnloadModel();
            if (sceneRoot != null) sceneRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            CancelLoad();
            UnloadModel();
            if (renderTexture != null)
            {
                renderTexture.Release();
                Destroy(renderTexture);
            }
            if (sceneRoot != null) Destroy(sceneRoot);
        }

        private async void SelectModel(int index)
        {
            if (library == null || index < 0 || index >= library.Assets.Count)
            {
                return;
            }
            selectedModel = index;
            UpdateModelNavigation();
            CancelLoad();
            UnloadModel();
            var asset = library.Assets[index];
            if (!asset.IsAvailable)
            {
                viewportStatus.text = "MODEL UNAVAILABLE";
                viewportStatus.color = ErrorColor;
                viewportMetrics.text = asset.Entry.id;
                notice.text = string.IsNullOrWhiteSpace(asset.Entry.preview_error)
                    ? "This catalog entry has no previewable geometry."
                    : asset.Entry.preview_error;
                notice.color = ErrorColor;
                RenderPanel();
                return;
            }
            var cancellation = new CancellationTokenSource();
            loadCancellation = cancellation;
            var cancellationToken = cancellation.Token;
            var generation = ++loadGeneration;
            viewportStatus.text = "LOADING " + asset.Entry.display_name;
            viewportStatus.color = WarningColor;
            viewportMetrics.text =
                $"{asset.Entry.package} / {asset.Entry.source_path} / {asset.Entry.store_length} bytes";
            notice.text = "glTFast decode + runtime contract check";
            notice.color = MutedColor;
            SetModelNavigationEnabled(false);
            try
            {
                var result = await LovePlusLoadedDebugModel.LoadAsync(
                    asset,
                    modelPivot,
                    ModelLayer,
                    cancellationToken);
                if (generation != loadGeneration || cancellationToken.IsCancellationRequested)
                {
                    result.Dispose();
                    return;
                }
                loaded = result;
                selectedRenderer = loaded.Renderers.FirstOrDefault();
                selectedMaterial = loaded.BaselineDiagnostics.material_rows.FirstOrDefault()?.name;
                yaw = 0f;
                pitch = 0f;
                modelScale = 1f;
                distanceScale = 1f;
                fov = 36f;
                faceFrame = false;
                skeletonVisible = false;
                boundsVisible = false;
                UpdateModelTransform();
                ApplyCamera();
                var diagnostics = loaded.BaselineDiagnostics;
                var contractOk = asset.Entry.expected == null ||
                    diagnostics.Matches(asset.Entry.expected);
                viewportStatus.text = contractOk ? asset.Entry.display_name + "  READY" : asset.Entry.display_name + "  CONTRACT ERROR";
                viewportStatus.color = contractOk ? GoodColor : ErrorColor;
                viewportMetrics.text =
                    $"{diagnostics.meshes} mesh  {diagnostics.materials} mat  " +
                    $"{diagnostics.textures} tex  {diagnostics.bones} bone";
                notice.text = contractOk
                    ? $"{diagnostics.vertices} vertices / {diagnostics.triangles} triangles / " +
                      $"{asset.Entry.domain} / {asset.Entry.component_role}"
                    : string.Join(" | ", diagnostics.issues);
                notice.color = contractOk ? GoodColor : ErrorColor;
                RenderPanel();
                if (openFullscreenAfterLoad)
                {
                    openFullscreenAfterLoad = false;
                    OpenFullscreen();
                }
                Debug.Log(
                    $"LOVEPLUS_MODEL_LOADED: id={asset.Entry.id}, " +
                    $"mesh={diagnostics.meshes}, material={diagnostics.materials}, " +
                    $"texture={diagnostics.textures}, bone={diagnostics.bones}, " +
                    $"vertices={diagnostics.vertices}, triangles={diagnostics.triangles}, " +
                    $"contract={contractOk}, eyePose={asset.Entry.eye_pose}");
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
                openFullscreenAfterLoad = false;
                Debug.LogException(exception);
            }
            finally
            {
                if (generation == loadGeneration) SetModelNavigationEnabled(true);
                if (ReferenceEquals(loadCancellation, cancellation))
                {
                    loadCancellation = null;
                    cancellation.Dispose();
                }
            }
        }

        private void BuildWorld()
        {
            sceneRoot = new GameObject("M6 Model Debug World");
            sceneRoot.SetActive(false);
            modelPivot = new GameObject("Model Pivot").transform;
            modelPivot.SetParent(sceneRoot.transform, false);
            SetLayerRecursively(modelPivot.gameObject, ModelLayer);

            var cameraObject = new GameObject("Model Debug Camera", typeof(Camera));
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
            renderTexture = new RenderTexture(720, 460, 24, RenderTextureFormat.ARGB32)
            {
                name = "M6 Model View",
                antiAliasing = 2,
                useMipMap = false
            };
            renderTexture.Create();
            modelCamera.targetTexture = renderTexture;

            var lightObject = new GameObject("Model Key Light", typeof(Light));
            lightObject.transform.SetParent(sceneRoot.transform, false);
            lightObject.transform.rotation = Quaternion.Euler(32f, -28f, 0f);
            keyLight = lightObject.GetComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.color = new Color(1f, 0.97f, 0.92f);
            keyLight.intensity = lightIntensity;
            keyLight.shadows = LightShadows.Soft;
            keyLight.cullingMask = 1 << ModelLayer;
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
                "MODEL LAB",
                "ALL MODELS  /  3 HEROINES IN ANIM",
                "BACK",
                Back);

            var modelRow = TopRect("Model Navigation", root, 70f, 36f);
            modelNavigationRoot = modelRow;
            modelNavigationButtons[0] = CreateButton(
                "Previous Model", modelRow, "<", 0f, 0f, 0.14f, 1f,
                0f, 0f, -2f, 0f, false, () => MoveModel(-1));
            modelNavigationButtons[1] = CreateButton(
                "Current Model", modelRow, "MODEL CATALOG", 0.15f, 0f, 0.85f, 1f,
                2f, 0f, -2f, 0f, true, () => SetTab(ModelTab.Catalog));
            modelNavigationButtons[2] = CreateButton(
                "Next Model", modelRow, ">", 0.86f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, () => MoveModel(1));

            var viewportRect = TopRect("Viewport", root, 112f, 252f);
            viewportRoot = viewportRect;
            var viewportBackground = AddImage(viewportRect.gameObject, Hex("DCE5E1"));
            viewportBackground.raycastTarget = true;
            var renderRect = CreateRect("Render Texture", viewportRect);
            Stretch(renderRect, 0f, 0f, 0f, -45f);
            viewport = renderRect.gameObject.AddComponent<RawImage>();
            viewport.texture = renderTexture;
            viewport.color = Color.white;
            viewport.raycastTarget = true;
            var orbit = renderRect.gameObject.AddComponent<LovePlusModelOrbitInput>();
            orbit.Dragged += OnOrbitDragged;
            orbit.Scrolled += OnOrbitScrolled;
            orbit.Pinched += OnOrbitPinched;

            var statusBand = CreateRect("Status Band", viewportRect);
            Anchor(statusBand, 0f, 1f, 1f, 1f, 0f, -45f, 0f, 0f);
            AddImage(statusBand.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.74f));
            viewportStatus = CreateText("Status", statusBand, "MODEL CONTENT", 11, WarningColor, FontStyle.Bold);
            Anchor(viewportStatus.rectTransform, 0f, 0f, 1f, 1f, 10f, 20f, -10f, -3f);
            viewportStatus.alignment = TextAnchor.MiddleLeft;
            viewportMetrics = CreateText("Metrics", statusBand, string.Empty, 8, Color.white);
            Anchor(viewportMetrics.rectTransform, 0f, 0f, 1f, 1f, 10f, 3f, -10f, -22f);
            viewportMetrics.alignment = TextAnchor.MiddleLeft;

            var quickRow = TopRect("Quick View", root, 370f, 36f);
            quickRowRoot = quickRow;
            CreateButton("Fullscreen", quickRow, "FULLSCREEN", 0f, 0f, 0.25f, 1f, 0f, 0f, -2f, 0f, true, OpenFullscreen);
            CreateButton("Parameters", quickRow, "PARAMS", 0.26f, 0f, 0.47f, 1f, 2f, 0f, -2f, 0f, false, OpenParameterDialog);
            CreateButton("Rotate Left", quickRow, "<", 0.48f, 0f, 0.61f, 1f, 2f, 0f, -2f, 0f, false, () => Rotate(-15f));
            CreateButton("Reset", quickRow, "RESET", 0.62f, 0f, 0.82f, 1f, 2f, 0f, -2f, 0f, false, ResetView);
            CreateButton("Rotate Right", quickRow, ">", 0.83f, 0f, 1f, 1f, 2f, 0f, 0f, 0f, false, () => Rotate(15f));

            var tabs = TopRect("Tabs", root, 412f, 34f);
            tabsRoot = tabs;
            var labels = new[] { "CAT", "VIEW", "PART", "MESH", "MAT", "DIAG" };
            for (var index = 0; index < labels.Length; index++)
            {
                var captured = index;
                tabButtons[index] = CreateButton(
                    "Tab " + labels[index], tabs, labels[index], index / 6f, 0f, (index + 1) / 6f, 1f,
                    index == 0 ? 0f : 2f, 0f, index == labels.Length - 1 ? 0f : -2f, 0f,
                    index == (int)ModelTab.View, () => SetTab((ModelTab)captured));
            }

            var panel = CreateRect("Panel", root);
            panelRoot = panel;
            Anchor(panel, 0f, 0f, 1f, 1f, 18f, 50f, -18f, -452f);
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

            var footer = CreateRect("Footer", root);
            Anchor(footer, 0f, 0f, 1f, 0f, 18f, 0f, -18f, 45f);
            notice = CreateText("Notice", footer, "Browse the complete unpacked model catalog", 9, MutedColor);
            Stretch(notice.rectTransform);
            notice.alignment = TextAnchor.MiddleLeft;
            notice.horizontalOverflow = HorizontalWrapMode.Wrap;

            BuildFullscreen(root);
            BuildParameterDialog(root);
            ApplyPageLayout();
        }

        private void BuildFullscreen(RectTransform root)
        {
            var overlay = CreateRect("Fullscreen Model Preview", root);
            Stretch(overlay);
            AddImage(overlay.gameObject, HeaderColor).raycastTarget = true;
            fullscreenRoot = overlay.gameObject;

            var renderRect = CreateRect("Fullscreen Render Texture", overlay);
            fullscreenRenderRect = renderRect;
            Anchor(renderRect, 0f, 0f, 1f, 1f, 0f, 58f, 0f, -58f);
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
            AddImage(top.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.94f));
            fullscreenTitle = CreateText(
                "Title",
                top,
                "MODEL PREVIEW",
                11,
                Color.white,
                FontStyle.Bold);
            Anchor(fullscreenTitle.rectTransform, 0f, 0f, 0.68f, 1f, 16f, 0f, 0f, 0f);
            fullscreenTitle.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Parameters",
                top,
                "PARAMS",
                0.69f,
                0.18f,
                0.84f,
                0.82f,
                0f,
                0f,
                -2f,
                0f,
                false,
                ToggleParameterDialog);
            CreateButton(
                "Close",
                top,
                "CLOSE",
                0.85f,
                0.18f,
                1f,
                0.82f,
                2f,
                0f,
                -10f,
                0f,
                true,
                CloseFullscreen);

            var bottom = CreateRect("Fullscreen Controls", overlay);
            Anchor(bottom, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 58f);
            AddImage(bottom.gameObject, new Color(0.05f, 0.06f, 0.05f, 0.94f));
            CreateButton("Full", bottom, "FULL", 0f, 0.18f, 0.2f, 0.82f, 10f, 0f, -2f, 0f, true, () => SetFrame(false));
            CreateButton("Face", bottom, "FACE", 0.21f, 0.18f, 0.4f, 0.82f, 2f, 0f, -2f, 0f, false, () => SetFrame(true));
            CreateButton("Rotate Left", bottom, "<", 0.41f, 0.18f, 0.58f, 0.82f, 2f, 0f, -2f, 0f, false, () => Rotate(-15f));
            CreateButton("Reset", bottom, "RESET", 0.59f, 0.18f, 0.79f, 0.82f, 2f, 0f, -2f, 0f, false, ResetView);
            CreateButton("Rotate Right", bottom, ">", 0.8f, 0.18f, 1f, 0.82f, 2f, 0f, -10f, 0f, false, () => Rotate(15f));
        }

        private void BuildParameterDialog(RectTransform root)
        {
            var panel = CreateRect("Model Parameters Panel", fullscreenRoot.transform);
            Anchor(panel, 0f, 0f, 1f, 0f, 0f, 58f, 0f, FullscreenParameterHeight);
            AddImage(panel.gameObject, CanvasColor).raycastTarget = true;
            parameterDialog = panel.gameObject;

            var header = CreateRect("Header", panel);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -52f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText(
                "Title",
                header,
                "PREVIEW PARAMETERS",
                12,
                Color.white,
                FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 0.72f, 1f, 14f, 0f, 0f, 0f);
            title.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "Hide",
                header,
                "HIDE",
                0.74f,
                0.18f,
                1f,
                0.82f,
                0f,
                0f,
                -10f,
                0f,
                true,
                CloseParameterDialog);

            var scrollRoot = CreateRect("Parameter Scroll", panel);
            Anchor(scrollRoot, 0f, 0f, 1f, 1f, 12f, 10f, -12f, -62f);
            AddImage(scrollRoot.gameObject, Color.clear).raycastTarget = true;
            scrollRoot.gameObject.AddComponent<RectMask2D>();
            parameterScroll = scrollRoot.gameObject.AddComponent<ScrollRect>();
            parameterScroll.viewport = scrollRoot;
            parameterScroll.horizontal = false;
            parameterScroll.vertical = true;
            parameterScroll.movementType = ScrollRect.MovementType.Clamped;
            parameterScroll.scrollSensitivity = 24f;

            parameterContent = CreateRect("Parameters", scrollRoot);
            parameterContent.anchorMin = new Vector2(0f, 1f);
            parameterContent.anchorMax = new Vector2(1f, 1f);
            parameterContent.pivot = new Vector2(0.5f, 1f);
            parameterContent.anchoredPosition = Vector2.zero;
            parameterContent.sizeDelta = Vector2.zero;
            parameterScroll.content = parameterContent;
            parameterDialog.SetActive(false);
            fullscreenRoot.SetActive(false);
        }

        private void OpenFullscreen()
        {
            if (loaded == null)
            {
                notice.text = "Select a previewable model first.";
                notice.color = WarningColor;
                return;
            }
            ReplaceRenderTexture(720, 1080, "M6 Model Fullscreen View");
            fullscreenTitle.text = loaded.Asset.Entry.display_name + "  /  DRAG TO ROTATE";
            if (parameterDialog != null) parameterDialog.SetActive(false);
            fullscreenRoot.SetActive(true);
            fullscreenRoot.transform.SetAsLastSibling();
            UpdateFullscreenLayout();
        }

        private void CloseFullscreen()
        {
            if (fullscreenRoot == null || !fullscreenRoot.activeSelf)
            {
                return;
            }
            if (parameterDialog != null) parameterDialog.SetActive(false);
            fullscreenRoot.SetActive(false);
            ReplaceRenderTexture(720, 460, "M6 Model View");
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

        private void OpenParameterDialog()
        {
            if (loaded == null)
            {
                notice.text = "Select a previewable model before adjusting parameters.";
                notice.color = WarningColor;
                return;
            }
            if (fullscreenRoot != null && !fullscreenRoot.activeSelf)
            {
                OpenFullscreen();
            }
            RenderParameterDialog();
            parameterDialog.SetActive(true);
            parameterDialog.transform.SetAsLastSibling();
            if (parameterScroll != null) parameterScroll.verticalNormalizedPosition = 1f;
            UpdateFullscreenLayout();
        }

        private void ToggleParameterDialog()
        {
            if (parameterDialog != null && parameterDialog.activeSelf)
            {
                CloseParameterDialog();
                return;
            }
            OpenParameterDialog();
        }

        private void CloseParameterDialog()
        {
            if (parameterDialog != null)
            {
                parameterDialog.SetActive(false);
            }
            UpdateFullscreenLayout();
        }

        private void UpdateFullscreenLayout()
        {
            if (fullscreenRenderRect == null)
            {
                return;
            }
            var parametersVisible = parameterDialog != null && parameterDialog.activeSelf;
            Anchor(
                fullscreenRenderRect,
                0f,
                0f,
                1f,
                1f,
                0f,
                parametersVisible ? FullscreenParameterHeight : 58f,
                0f,
                -58f);
            if (fullscreenRoot != null && fullscreenRoot.activeSelf)
            {
                var desiredHeight = parametersVisible ? 760 : 1080;
                if (renderTexture == null ||
                    renderTexture.width != 720 ||
                    renderTexture.height != desiredHeight)
                {
                    ReplaceRenderTexture(
                        720,
                        desiredHeight,
                        parametersVisible
                            ? "M6 Model Fullscreen Parameters View"
                            : "M6 Model Fullscreen View");
                }
                ApplyCamera();
            }
        }

        private void RenderParameterDialog()
        {
            if (parameterContent == null || loaded == null)
            {
                return;
            }
            ClearChildren(parameterContent);
            parameterContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            AddParameterChoice(
                "SHADER",
                loaded.MaterialMode == LovePlusModelMaterialMode.GltfLit ? "GLTF LIT" : "ORIGINAL UNLIT",
                "LIT",
                () => ParameterAction(() => SetMaterialMode(LovePlusModelMaterialMode.GltfLit)),
                "UNLIT",
                () => ParameterAction(() => SetMaterialMode(LovePlusModelMaterialMode.OriginalUnlit)));
            AddParameterChoice(
                "FRAME",
                faceFrame ? "FACE" : "FULL MODEL",
                "FULL",
                () => ParameterAction(() => SetFrame(false)),
                "FACE",
                () => ParameterAction(() => SetFrame(true)));
            if (loaded.Asset.HasReferencePose)
            {
                AddParameterChoice(
                    "POSE",
                    loaded.UsesBodyReferencePose ? "BODY + EYE" : "BIND + EYE",
                    "BIND",
                    () => ParameterAction(() => SetReferencePose(false)),
                    "BODY",
                    () => ParameterAction(() => SetReferencePose(true)));
            }
            AddParameterStepper(
                "SCALE",
                modelScale.ToString("0.00", CultureInfo.InvariantCulture),
                () => ParameterAction(() => AdjustScale(-0.1f)),
                () => ParameterAction(() => AdjustScale(0.1f)));
            AddParameterStepper(
                "DISTANCE",
                distanceScale.ToString("0.00", CultureInfo.InvariantCulture),
                () => ParameterAction(() => AdjustDistance(-0.1f)),
                () => ParameterAction(() => AdjustDistance(0.1f)));
            AddParameterStepper(
                "FIELD OF VIEW",
                fov.ToString("0", CultureInfo.InvariantCulture) + " DEG",
                () => ParameterAction(() => AdjustFov(-2f)),
                () => ParameterAction(() => AdjustFov(2f)));
            AddParameterStepper(
                "LIGHT",
                lightIntensity.ToString("0.00", CultureInfo.InvariantCulture),
                () => ParameterAction(() => AdjustLight(-0.15f)),
                () => ParameterAction(() => AdjustLight(0.15f)));
            AddParameterChoice(
                "GUIDES",
                $"BONES={skeletonVisible}  BOUNDS={boundsVisible}",
                "BONES",
                () => ParameterAction(ToggleSkeleton),
                "BOUNDS",
                () => ParameterAction(ToggleBounds));
        }

        private void ParameterAction(Action action)
        {
            action?.Invoke();
            RenderParameterDialog();
            UpdateFullscreenLayout();
        }

        private void AddParameterChoice(
            string label,
            string detail,
            string firstLabel,
            UnityEngine.Events.UnityAction first,
            string secondLabel,
            UnityEngine.Events.UnityAction second)
        {
            var row = AddParameterRow(label, detail, 46f);
            CreateButton("First", row, firstLabel, 0.58f, 0.14f, 0.78f, 0.86f, 0f, 0f, -2f, 0f, false, first);
            CreateButton("Second", row, secondLabel, 0.8f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, false, second);
        }

        private void AddParameterStepper(
            string label,
            string detail,
            UnityEngine.Events.UnityAction minus,
            UnityEngine.Events.UnityAction plus)
        {
            var row = AddParameterRow(label, detail, 46f);
            CreateButton("Minus", row, "-", 0.66f, 0.14f, 0.82f, 0.86f, 0f, 0f, -2f, 0f, false, minus);
            CreateButton("Plus", row, "+", 0.84f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, false, plus);
        }

        private RectTransform AddParameterRow(string label, string detail, float height)
        {
            var y = parameterContent.sizeDelta.y;
            var row = CreateRect("Parameter " + label, parameterContent);
            PlaceTop(row, y, height, 0f, 0f);
            AddImage(
                row.gameObject,
                Mathf.RoundToInt(y / height) % 2 == 0 ? Color.white : Hex("E8ECE8"));
            var title = CreateText("Title", row, label, 9, InkColor, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0.48f, 0.56f, 1f, 9f, 0f, -4f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            var description = CreateText("Detail", row, detail, 7, MutedColor);
            Anchor(description.rectTransform, 0f, 0f, 0.62f, 0.52f, 9f, 2f, -4f, 0f);
            description.alignment = TextAnchor.MiddleLeft;
            parameterContent.SetSizeWithCurrentAnchors(
                RectTransform.Axis.Vertical,
                y + height + 2f);
            return row;
        }

        private void SetTab(ModelTab tab)
        {
            selectedTab = tab;
            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }
            for (var index = 0; index < tabButtons.Length; index++)
            {
                SetButtonSelected(tabButtons[index], index == (int)tab);
            }
            ApplyModelNavigationState();
            ApplyPageLayout();
            RenderPanel();
        }

        private void ApplyPageLayout()
        {
            var catalog = selectedTab == ModelTab.Catalog;
            if (modelNavigationRoot != null) modelNavigationRoot.gameObject.SetActive(!catalog);
            if (viewportRoot != null) viewportRoot.gameObject.SetActive(!catalog);
            if (quickRowRoot != null) quickRowRoot.gameObject.SetActive(!catalog);
            if (tabsRoot != null) tabsRoot.gameObject.SetActive(!catalog);
            if (panelRoot == null)
            {
                return;
            }
            Anchor(
                panelRoot,
                0f,
                0f,
                1f,
                1f,
                18f,
                50f,
                -18f,
                catalog ? -72f : -452f);
        }

        private void RenderPanel()
        {
            ClearChildren(panelContent);
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 0f);
            panelScroll.verticalNormalizedPosition = 1f;
            if (selectedTab == ModelTab.Catalog)
            {
                RenderCatalog();
                return;
            }
            if (loaded == null)
            {
                AddInfoRow("NO MODEL", "Open CAT to select a previewable model", ErrorColor, 52f);
                return;
            }
            switch (selectedTab)
            {
                case ModelTab.View:
                    RenderViewControls();
                    break;
                case ModelTab.Parts:
                    RenderPartControls();
                    break;
                case ModelTab.Meshes:
                    RenderMeshControls();
                    break;
                case ModelTab.Materials:
                    RenderMaterialControls();
                    break;
                case ModelTab.Diagnostics:
                    RenderDiagnostics();
                    break;
            }
        }

        private void RenderCatalog()
        {
            AddStepperRow(
                "CHARACTER",
                CharacterFilters[characterFilter],
                () => CycleCharacterFilter(-1),
                () => CycleCharacterFilter(1));
            AddStepperRow(
                "DOMAIN",
                DomainFilters[domainFilter],
                () => CycleDomainFilter(-1),
                () => CycleDomainFilter(1));
            AddSearchRow();

            var filtered = FilteredModelIndices();
            var pageCount = Mathf.Max(1, Mathf.CeilToInt(filtered.Count / (float)CatalogPageSize));
            catalogPage = Mathf.Clamp(catalogPage, 0, pageCount - 1);
            AddStepperRow(
                "PAGE",
                $"{catalogPage + 1}/{pageCount}  {filtered.Count} MATCH",
                () => ChangeCatalogPage(-1),
                () => ChangeCatalogPage(1));
            if (filtered.Count == 0)
            {
                AddInfoRow("NO MATCH", "Change filters or clear the search query", WarningColor, 54f);
                return;
            }

            foreach (var index in filtered
                         .Skip(catalogPage * CatalogPageSize)
                         .Take(CatalogPageSize))
            {
                var captured = index;
                var asset = library.Assets[index];
                var entry = asset.Entry;
                var detail =
                    $"{entry.package}  {entry.domain} / {entry.component_role}  " +
                    $"{(entry.status == "previewable" ? entry.geometry_type : entry.status)}";
                var row = AddPanelRow(
                    $"{index + 1}. {entry.display_name}", detail, 52f);
                AddCatalogRowButton(row, entry.status == "previewable", () => SelectFromCatalog(captured));
                var button = CreateButton(
                    "Open Model", row,
                    entry.status == "previewable" ? "OPEN" : "N/A",
                    0.76f, 0.15f, 1f, 0.85f,
                    0f, 0f, 0f, 0f,
                    index == selectedModel,
                    () => SelectFromCatalog(captured));
                button.interactable = entry.status == "previewable";
            }
        }

        private List<int> FilteredModelIndices()
        {
            var result = new List<int>();
            var query = (catalogSearch ?? string.Empty).Trim();
            for (var index = 0; index < library.Assets.Count; index++)
            {
                var entry = library.Assets[index].Entry;
                if (IsHeroineBaseline(entry) ||
                    !MatchesCharacter(entry) ||
                    !MatchesDomain(entry))
                {
                    continue;
                }
                if (query.Length > 0)
                {
                    var searchable = string.Join(" ", new[]
                    {
                        entry.id,
                        entry.display_name,
                        entry.package,
                        entry.domain,
                        entry.component_role,
                        entry.character
                    });
                    if (searchable.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        continue;
                    }
                }
                result.Add(index);
            }
            return result;
        }

        private bool MatchesCharacter(LovePlusModelDebugEntry entry)
        {
            switch (CharacterFilters[characterFilter])
            {
                case "MANAKA": return entry.character == "manaka";
                case "RINKO": return entry.character == "rinko";
                case "NENE": return entry.character == "nene";
                case "OTHER": return string.IsNullOrEmpty(entry.character);
                default: return true;
            }
        }

        private static bool IsHeroineBaseline(LovePlusModelDebugEntry entry) =>
            entry != null &&
            entry.kind == "assembled" &&
            (entry.id == "manaka" || entry.id == "rinko" || entry.id == "nene");

        private bool MatchesDomain(LovePlusModelDebugEntry entry)
        {
            switch (DomainFilters[domainFilter])
            {
                case "CHARACTER": return entry.domain == "character";
                case "ACCESSORY": return entry.domain == "character_accessory";
                case "PROP": return entry.domain == "prop";
                case "ENVIRONMENT": return entry.domain == "environment";
                case "SD/EFFECT":
                    return entry.domain == "sd_character" ||
                           entry.domain == "effect" ||
                           entry.domain == "debug" ||
                           entry.domain == "reference";
                default: return true;
            }
        }

        private void CycleCharacterFilter(int delta)
        {
            characterFilter = Wrap(characterFilter + delta, CharacterFilters.Length);
            catalogPage = 0;
            RenderPanel();
        }

        private void CycleDomainFilter(int delta)
        {
            domainFilter = Wrap(domainFilter + delta, DomainFilters.Length);
            catalogPage = 0;
            RenderPanel();
        }

        private void ChangeCatalogPage(int delta)
        {
            var filtered = FilteredModelIndices();
            var pageCount = Mathf.Max(1, Mathf.CeilToInt(filtered.Count / (float)CatalogPageSize));
            catalogPage = Wrap(catalogPage + delta, pageCount);
            RenderPanel();
        }

        private void SelectFromCatalog(int index)
        {
            if (index < 0 || index >= library.Assets.Count)
            {
                return;
            }
            openFullscreenAfterLoad = library.Assets[index].IsAvailable;
            if (library.Assets[index].IsAvailable)
            {
                notice.text = "Loading fullscreen preview...";
                notice.color = WarningColor;
            }
            SelectModel(index);
        }

        private void MoveModel(int delta)
        {
            if (selectedTab == ModelTab.Catalog ||
                library == null || library.Assets.Count == 0)
            {
                return;
            }
            var candidate = selectedModel;
            for (var scanned = 0; scanned < library.Assets.Count; scanned++)
            {
                candidate = Wrap(candidate + delta, library.Assets.Count);
                if (library.Assets[candidate].IsAvailable &&
                    !IsHeroineBaseline(library.Assets[candidate].Entry))
                {
                    SelectModel(candidate);
                    return;
                }
            }
        }

        private void UpdateModelNavigation()
        {
            if (library == null || modelNavigationButtons[1] == null)
            {
                return;
            }
            var entry = library.Assets[selectedModel].Entry;
            var label = modelNavigationButtons[1].GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = $"{selectedModel + 1}/{library.Assets.Count}  {entry.display_name}";
                label.fontSize = 7;
            }
        }

        private static int Wrap(int value, int count) =>
            count <= 0 ? 0 : (value % count + count) % count;

        private void RenderViewControls()
        {
            AddChoiceRow(
                "SHADER",
                loaded.MaterialMode == LovePlusModelMaterialMode.GltfLit ? "GLTF LIT" : "ORIGINAL UNLIT",
                "LIT", loaded.MaterialMode == LovePlusModelMaterialMode.GltfLit,
                "UNLIT", loaded.MaterialMode == LovePlusModelMaterialMode.OriginalUnlit,
                () => SetMaterialMode(LovePlusModelMaterialMode.GltfLit),
                () => SetMaterialMode(LovePlusModelMaterialMode.OriginalUnlit));
            if (loaded.Asset.HasReferencePose)
            {
                AddChoiceRow(
                    "POSE",
                    loaded.UsesBodyReferencePose ? "BODY + EYE" : "BIND + EYE",
                    "BIND", !loaded.UsesBodyReferencePose,
                    "BODY", loaded.UsesBodyReferencePose,
                    () => SetReferencePose(false),
                    () => SetReferencePose(true));
            }
            else
            {
                AddInfoRow(
                    "STATIC / BIND POSE",
                    "This unpacked component has no embedded animation clips.",
                    GoodColor,
                    48f);
            }
            AddStepperRow("SCALE", modelScale.ToString("0.00", CultureInfo.InvariantCulture), () => AdjustScale(-0.1f), () => AdjustScale(0.1f));
            AddStepperRow("DIST", distanceScale.ToString("0.00", CultureInfo.InvariantCulture), () => AdjustDistance(-0.1f), () => AdjustDistance(0.1f));
            AddStepperRow("FOV", fov.ToString("0") + " DEG", () => AdjustFov(-2f), () => AdjustFov(2f));
            AddStepperRow("LIGHT", lightIntensity.ToString("0.00", CultureInfo.InvariantCulture), () => AdjustLight(-0.15f), () => AdjustLight(0.15f));
            AddChoiceRow(
                "LINES",
                $"SKELETON={skeletonVisible}  BOUNDS={boundsVisible}",
                "BONES", skeletonVisible,
                "BOUNDS", boundsVisible,
                ToggleSkeleton,
                ToggleBounds);
            AddActionRow("OUTPUT", "4 ANGLES + JSON", "SHOW ALL", loaded.ShowAll, "CAPTURE 4", CaptureFourAngles);
        }

        private void RenderPartControls()
        {
            var diagnostics = loaded.BaselineDiagnostics;
            foreach (var roleName in loaded.BaselineDiagnostics.roles
                         .Select(value => value.role))
            {
                var role = diagnostics.roles.FirstOrDefault(value => value.role == roleName);
                var visible = loaded.IsRoleVisible(roleName);
                AddToggleRow(
                    roleName.ToUpperInvariant(),
                    role == null ? "missing" : $"{role.renderers} mesh  {role.vertices} vertices  {role.triangles} triangles",
                    visible,
                    () =>
                    {
                        loaded.SetRoleVisible(roleName, !loaded.IsRoleVisible(roleName));
                        RenderPanel();
                    });
            }
        }

        private void RenderMeshControls()
        {
            foreach (var renderer in loaded.Renderers)
            {
                var captured = renderer;
                var visible = loaded.IsRendererVisible(renderer);
                var mesh = LovePlusModelDiagnosticsBuilder.MeshFor(renderer);
                var role = LovePlusModelDiagnosticsBuilder.RoleFor(renderer.transform);
                AddToggleRow(
                    role.ToUpperInvariant() + " / " + mesh.name,
                    loaded.RendererKey(renderer),
                    visible,
                    () =>
                    {
                        selectedRenderer = captured;
                        loaded.SetRendererVisible(captured, !loaded.IsRendererVisible(captured));
                        notice.text = loaded.MeshDiagnostic(captured).Replace('\n', ' ');
                        notice.color = InkColor;
                        RenderPanel();
                    });
            }
        }

        private void RenderMaterialControls()
        {
            foreach (var row in loaded.BaselineDiagnostics.material_rows)
            {
                var name = row.name;
                var visible = loaded.IsMaterialVisible(name);
                AddToggleRow(
                    name,
                    $"{row.shader}  queue={row.render_queue}  textures={row.textures.Length}",
                    visible,
                    () =>
                    {
                        selectedMaterial = name;
                        loaded.SetMaterialVisible(name, !loaded.IsMaterialVisible(name));
                        notice.text = loaded.MaterialDiagnostic(name).Replace('\n', ' ');
                        notice.color = InkColor;
                        RenderPanel();
                    });
            }
        }

        private void RenderDiagnostics()
        {
            var value = loaded.BaselineDiagnostics;
            var contractOk = loaded.Asset.Entry.expected == null ||
                value.Matches(loaded.Asset.Entry.expected);
            AddInfoRow(
                loaded.Asset.Entry.expected == null
                    ? "GEOMETRY READY"
                    : contractOk ? "CONTRACT OK" : "CONTRACT ERROR",
                $"renderers={value.renderers} mesh={value.meshes} material={value.materials} texture={value.textures} bone={value.bones}\n" +
                $"vertices={value.vertices} triangles={value.triangles} issues={value.issues.Length}",
                contractOk ? GoodColor : ErrorColor,
                72f);
            AddInfoRow(
                "GEOMETRY",
                $"missing normals={value.missing_normals}  missing tangents={value.missing_tangents}  " +
                $"missing material slots={value.missing_material_slots}\n" +
                $"bounds center={Format(value.world_bounds_center)} size={Format(value.world_bounds_size)}",
                value.missing_normals == 0 && value.missing_material_slots == 0 ? GoodColor : WarningColor,
                72f);
            AddInfoRow(
                "REFERENCE",
                loaded.Asset.HasReferencePose
                    ? $"body={loaded.Asset.Entry.body_pose} @ {loaded.Asset.Entry.body_pose_time:0.00}s\n" +
                      $"eye={loaded.Asset.Entry.eye_pose}"
                    : $"{loaded.Asset.Entry.package} / {loaded.Asset.Entry.source_path}\n" +
                      $"{loaded.Asset.Entry.domain} / {loaded.Asset.Entry.component_role}",
                GoodColor,
                64f);
            if (selectedRenderer != null)
            {
                AddInfoRow("SELECTED MESH", loaded.MeshDiagnostic(selectedRenderer), InkColor, 112f);
            }
            if (!string.IsNullOrEmpty(selectedMaterial))
            {
                AddInfoRow("SELECTED MATERIAL", loaded.MaterialDiagnostic(selectedMaterial), InkColor, 132f);
            }
            AddActionRow("REPORT", "CURRENT MODEL STATE", "EXPORT", ExportJson, "CAPTURE 4", CaptureFourAngles);
        }

        private void SetMaterialMode(LovePlusModelMaterialMode mode)
        {
            loaded.SetMaterialMode(mode);
            notice.text = mode == LovePlusModelMaterialMode.GltfLit
                ? "LIT: glTF alpha/depth + adjustable directional light"
                : "UNLIT: original texture channels + recovered eye/face layers";
            notice.color = GoodColor;
            RenderPanel();
        }

        private void SetReferencePose(bool body)
        {
            if (!loaded.Asset.HasReferencePose)
            {
                return;
            }
            loaded.ApplyReferencePose(body);
            notice.text = body ? "BODY MID sampled, then neutral eye pose applied" : "BIND restored, then neutral eye pose applied";
            notice.color = GoodColor;
            RenderPanel();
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

        private void ResetView()
        {
            yaw = 0f;
            pitch = 0f;
            modelScale = 1f;
            distanceScale = 1f;
            fov = 36f;
            faceFrame = false;
            lightIntensity = 1.35f;
            UpdateModelTransform();
            ApplyCamera();
            keyLight.intensity = lightIntensity;
            notice.text = "View reset";
            notice.color = GoodColor;
            RenderPanel();
        }

        private void AdjustScale(float amount)
        {
            modelScale = Mathf.Clamp(modelScale + amount, 0.5f, 2f);
            UpdateModelTransform();
            RenderPanel();
        }

        private void AdjustDistance(float amount)
        {
            distanceScale = Mathf.Clamp(distanceScale + amount, 0.45f, 2.5f);
            ApplyCamera();
            RenderPanel();
        }

        private void AdjustFov(float amount)
        {
            fov = Mathf.Clamp(fov + amount, 20f, 70f);
            ApplyCamera();
            RenderPanel();
        }

        private void AdjustLight(float amount)
        {
            lightIntensity = Mathf.Clamp(lightIntensity + amount, 0f, 3f);
            keyLight.intensity = lightIntensity;
            RenderPanel();
        }

        private void ToggleSkeleton()
        {
            skeletonVisible = !skeletonVisible;
            loaded.SetSkeletonVisible(skeletonVisible);
            RenderPanel();
        }

        private void ToggleBounds()
        {
            boundsVisible = !boundsVisible;
            loaded.SetBoundsVisible(boundsVisible);
            RenderPanel();
        }

        private void OnOrbitDragged(Vector2 delta)
        {
            if (loaded == null || capturing) return;
            yaw = Mathf.Repeat(yaw - delta.x * 0.45f + 180f, 360f) - 180f;
            pitch = Mathf.Clamp(pitch + delta.y * 0.18f, -20f, 20f);
            UpdateModelTransform();
        }

        private void OnOrbitScrolled(float value)
        {
            if (loaded == null || capturing) return;
            distanceScale = Mathf.Clamp(distanceScale - value * 0.08f, 0.45f, 2.5f);
            ApplyCamera();
            if (selectedTab == ModelTab.View) RenderPanel();
        }

        private void OnOrbitPinched(float delta)
        {
            if (loaded == null || capturing) return;
            distanceScale = Mathf.Clamp(
                distanceScale - delta * 0.0035f,
                0.35f,
                2.5f);
            ApplyCamera();
            if (selectedTab == ModelTab.View) RenderPanel();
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
            var bounds = CurrentBounds();
            var center = bounds.center;
            var size = bounds.size;
            if (faceFrame && loaded?.Asset.Entry.kind == "assembled")
            {
                center += Vector3.up * size.y * 0.32f;
                size *= 0.38f;
            }
            var aspect = renderTexture != null
                ? renderTexture.width / (float)renderTexture.height
                : 1.5f;
            var verticalSpan = Mathf.Max(0.05f, size.y);
            var horizontalSpan = Mathf.Max(0.05f, size.x / Mathf.Max(0.1f, aspect));
            var span = Mathf.Max(verticalSpan, horizontalSpan);
            var distance = span * 0.5f / Mathf.Tan(fov * Mathf.Deg2Rad * 0.5f);
            distance *= 1.12f * distanceScale;
            modelCamera.transform.position = center + Vector3.back * distance;
            modelCamera.transform.rotation = Quaternion.LookRotation(center - modelCamera.transform.position, Vector3.up);
            modelCamera.nearClipPlane = Mathf.Max(0.001f, distance - span * 2f);
            modelCamera.farClipPlane = Mathf.Max(30f, distance + span * 4f);
        }

        private Bounds CurrentBounds()
        {
            if (loaded == null || loaded.Renderers.Count == 0)
            {
                return new Bounds(Vector3.zero, Vector3.one);
            }
            var bounds = loaded.Renderers[0].bounds;
            for (var index = 1; index < loaded.Renderers.Count; index++)
            {
                bounds.Encapsulate(loaded.Renderers[index].bounds);
            }
            return bounds;
        }

        private void CaptureFourAngles()
        {
            if (loaded == null || capturing) return;
            StartCoroutine(CaptureFourAnglesRoutine());
        }

        private IEnumerator CaptureFourAnglesRoutine()
        {
            capturing = true;
            var savedYaw = yaw;
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
            Directory.CreateDirectory(directory);
            var captures = new List<string>();
            var labels = new[] { "front", "right", "back", "left" };
            var angles = new[] { 0f, 90f, 180f, -90f };
            notice.text = "CAPTURING 4 ANGLES...";
            notice.color = WarningColor;
            for (var index = 0; index < angles.Length; index++)
            {
                yaw = angles[index];
                UpdateModelTransform();
                yield return new WaitForEndOfFrame();
                var path = Path.Combine(directory, $"model-{stamp}-{loaded.Asset.Entry.id}-{labels[index]}.png");
                CaptureRenderTexture(path);
                captures.Add(path);
            }
            yaw = savedYaw;
            UpdateModelTransform();
            var jsonPath = WriteJson(stamp, captures.ToArray());
            notice.text = "CAPTURED  " + jsonPath;
            notice.color = GoodColor;
            capturing = false;
            Debug.Log("LOVEPLUS_MODEL_CAPTURED: " + jsonPath);
        }

        private void CaptureRenderTexture(string path)
        {
            modelCamera.Render();
            var previous = RenderTexture.active;
            RenderTexture.active = renderTexture;
            var texture = new Texture2D(renderTexture.width, renderTexture.height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0f, 0f, renderTexture.width, renderTexture.height), 0, 0, false);
            texture.Apply(false, false);
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Destroy(texture);
            RenderTexture.active = previous;
        }

        private void ExportJson()
        {
            if (loaded == null) return;
            try
            {
                var stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
                var path = WriteJson(stamp, Array.Empty<string>());
                notice.text = "EXPORTED  " + path;
                notice.color = GoodColor;
                Debug.Log("LOVEPLUS_MODEL_EXPORTED: " + path);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                notice.text = "EXPORT FAILED  " + exception.Message;
                notice.color = ErrorColor;
            }
        }

        private string WriteJson(string stamp, string[] captures)
        {
            var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"model-{stamp}-{loaded.Asset.Entry.id}.json");
            var document = new
            {
                schema = "loveplus-model-debug-report-v1",
                capturedAtUtc = DateTime.UtcNow.ToString("O"),
                contentVersion = scan?.ContentVersion,
                model = loaded.Asset.Entry,
                source = new
                {
                    path = loaded.Asset.Entry.source_path,
                    package = loaded.Asset.Entry.package,
                    storePath = loaded.Asset.StoreFile.RelativePath,
                    storeOffset = loaded.Asset.Entry.store_offset,
                    bytes = loaded.Asset.Entry.store_length,
                    storeSha256 = loaded.Asset.StoreFile.ExpectedSha256
                },
                view = new
                {
                    yaw,
                    pitch,
                    modelScale,
                    distanceScale,
                    fov,
                    lightIntensity,
                    frame = faceFrame ? "face" : "full",
                    pose = loaded.UsesBodyReferencePose ? "body_mid_eye_00" : "bind_eye_00",
                    materialMode = loaded.MaterialMode.ToString(),
                    skeletonVisible,
                    boundsVisible
                },
                hidden = new
                {
                    roles = loaded.HiddenRoles.OrderBy(value => value).ToArray(),
                    renderers = loaded.HiddenRenderers.OrderBy(value => value).ToArray(),
                    materials = loaded.HiddenMaterials.OrderBy(value => value).ToArray()
                },
                selected = new
                {
                    mesh = selectedRenderer != null ? loaded.RendererKey(selectedRenderer) : null,
                    material = selectedMaterial
                },
                captures,
                diagnostics = loaded.BaselineDiagnostics
            };
            File.WriteAllText(path, JsonConvert.SerializeObject(document, Formatting.Indented) + "\n");
            return path;
        }

        private void AddChoiceRow(
            string label,
            string detail,
            string firstLabel,
            bool firstSelected,
            string secondLabel,
            bool secondSelected,
            UnityEngine.Events.UnityAction first,
            UnityEngine.Events.UnityAction second)
        {
            var row = AddPanelRow(label, detail, 48f);
            CreateButton("First", row, firstLabel, 0.61f, 0.14f, 0.79f, 0.86f, 0f, 0f, -2f, 0f, firstSelected, first);
            CreateButton("Second", row, secondLabel, 0.81f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, secondSelected, second);
        }

        private void AddStepperRow(string label, string detail, UnityEngine.Events.UnityAction minus, UnityEngine.Events.UnityAction plus)
        {
            var row = AddPanelRow(label, detail, 44f);
            CreateButton("Minus", row, "-", 0.66f, 0.12f, 0.82f, 0.88f, 0f, 0f, -2f, 0f, false, minus);
            CreateButton("Plus", row, "+", 0.84f, 0.12f, 1f, 0.88f, 2f, 0f, 0f, 0f, false, plus);
        }

        private void AddSearchRow()
        {
            var row = AddPanelRow(
                "SEARCH",
                string.IsNullOrWhiteSpace(catalogSearch) ? "MODEL / PACKAGE / ROLE" : catalogSearch,
                48f);
            var fieldRect = CreateRect("Search Input", row);
            Anchor(fieldRect, 0.42f, 0.13f, 0.82f, 0.87f, 0f, 0f, -2f, 0f);
            var background = AddImage(fieldRect.gameObject, Color.white);
            background.raycastTarget = true;
            var input = fieldRect.gameObject.AddComponent<InputField>();
            input.targetGraphic = background;
            input.lineType = InputField.LineType.SingleLine;
            input.text = catalogSearch ?? string.Empty;
            var value = CreateText("Value", fieldRect, input.text, 8, InkColor);
            Anchor(value.rectTransform, 0f, 0f, 1f, 1f, 7f, 2f, -7f, -2f);
            value.alignment = TextAnchor.MiddleLeft;
            value.horizontalOverflow = HorizontalWrapMode.Wrap;
            input.textComponent = value;
            var placeholder = CreateText("Placeholder", fieldRect, "name / package / role", 7, MutedColor);
            Anchor(placeholder.rectTransform, 0f, 0f, 1f, 1f, 7f, 2f, -7f, -2f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.placeholder = placeholder;
            input.onEndEdit.AddListener(text =>
            {
                catalogSearch = text ?? string.Empty;
                catalogPage = 0;
                if (EventSystem.current != null)
                {
                    EventSystem.current.SetSelectedGameObject(null);
                }
                RenderPanel();
            });
            CreateButton(
                "Clear Search", row, "X", 0.84f, 0.13f, 1f, 0.87f,
                2f, 0f, 0f, 0f, false, () =>
                {
                    catalogSearch = string.Empty;
                    catalogPage = 0;
                    RenderPanel();
                });
        }

        private void AddActionRow(
            string label,
            string detail,
            string firstLabel,
            UnityEngine.Events.UnityAction first,
            string secondLabel,
            UnityEngine.Events.UnityAction second)
        {
            var row = AddPanelRow(label, detail, 48f);
            CreateButton("First", row, firstLabel, 0.55f, 0.14f, 0.76f, 0.86f, 0f, 0f, -2f, 0f, false, first);
            CreateButton("Second", row, secondLabel, 0.78f, 0.14f, 1f, 0.86f, 2f, 0f, 0f, 0f, true, second);
        }

        private void AddToggleRow(string titleValue, string detail, bool visible, UnityEngine.Events.UnityAction action)
        {
            var row = AddPanelRow(titleValue, detail, 50f);
            CreateButton("Toggle", row, visible ? "VISIBLE" : "HIDDEN", 0.76f, 0.15f, 1f, 0.85f, 0f, 0f, 0f, 0f, visible, action);
        }

        private void AddCatalogRowButton(
            RectTransform row,
            bool available,
            UnityEngine.Events.UnityAction action)
        {
            var background = row.GetComponent<Image>();
            if (background == null)
            {
                return;
            }
            background.raycastTarget = true;
            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.interactable = available;
            button.onClick.AddListener(action);
            var colors = button.colors;
            colors.normalColor = background.color;
            colors.highlightedColor = Hex("DCE5E1");
            colors.pressedColor = Hex("C7D0CA");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("EEF1EE");
            button.colors = colors;
        }

        private RectTransform AddPanelRow(string titleValue, string detail, float height)
        {
            var y = panelContent.sizeDelta.y;
            var row = CreateRect("Row " + titleValue, panelContent);
            PlaceTop(row, y, height, 0f, 0f);
            AddImage(row.gameObject, Mathf.RoundToInt(y / height) % 2 == 0 ? Color.white : Hex("E8ECE8"));
            var title = CreateText("Title", row, titleValue, 9, InkColor, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0.48f, 0.75f, 1f, 9f, 0f, -4f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            var description = CreateText("Detail", row, detail, 7, MutedColor);
            Anchor(description.rectTransform, 0f, 0f, 0.75f, 0.52f, 9f, 2f, -4f, 0f);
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
            var title = CreateText("Title", row, titleValue, 10, accent, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 1f, 1f, 1f, 11f, -24f, -8f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            var description = CreateText("Detail", row, detail, 8, InkColor);
            Anchor(description.rectTransform, 0f, 0f, 1f, 1f, 11f, 5f, -8f, -26f);
            description.alignment = TextAnchor.UpperLeft;
            description.horizontalOverflow = HorizontalWrapMode.Wrap;
            description.verticalOverflow = VerticalWrapMode.Truncate;
            panelContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, y + height + 2f);
        }

        private void Back()
        {
            openFullscreenAfterLoad = false;
            CancelLoad();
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
            if (loaded == null) return;
            loaded.Dispose();
            loaded = null;
            selectedRenderer = null;
            selectedMaterial = null;
        }

        private void SetModelNavigationEnabled(bool enabled)
        {
            modelNavigationAvailable = enabled;
            ApplyModelNavigationState();
        }

        private void ApplyModelNavigationState()
        {
            for (var index = 0; index < modelNavigationButtons.Length; index++)
            {
                var button = modelNavigationButtons[index];
                if (button == null)
                {
                    continue;
                }
                button.interactable = modelNavigationAvailable &&
                    selectedTab != ModelTab.Catalog;
            }
        }

        private void CreateHeader(
            RectTransform parent,
            string titleValue,
            string subtitleValue,
            string actionLabel,
            UnityEngine.Events.UnityAction action)
        {
            var header = CreateRect("Header", parent);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -64f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText("Title", header, titleValue, 17, Color.white, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 4f, 0f, -18f);
            title.alignment = TextAnchor.MiddleLeft;
            var subtitle = CreateText("Milestone", header, subtitleValue, 9, Hex("9ED6BD"), FontStyle.Bold);
            Anchor(subtitle.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 34f, 0f, -5f);
            subtitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Header Action", header, actionLabel, 0.72f, 0.18f, 1f, 0.82f, 0f, 0f, -12f, 0f, false, action);
        }

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            float minX,
            float minY,
            float maxX,
            float maxY,
            float left,
            float bottom,
            float right,
            float top,
            bool selected,
            UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, left, bottom, right, top);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            SetButtonSelected(button, selected);
            var text = CreateText("Label", rect, label, label.Length > 7 ? 8 : 10, selected ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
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
            float minX,
            float minY,
            float maxX,
            float maxY,
            float left,
            float bottom,
            float right,
            float top)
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

        private static string Format(float[] values) => string.Join(",", values.Select(value => value.ToString("0.###", CultureInfo.InvariantCulture)));

        private static Color Hex(string value) =>
            ColorUtility.TryParseHtmlString("#" + value, out var color) ? color : Color.magenta;

        private enum ModelTab
        {
            Catalog,
            View,
            Parts,
            Meshes,
            Materials,
            Diagnostics
        }
    }

    public sealed class LovePlusModelOrbitInput : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IDragHandler,
        IScrollHandler
    {
        private readonly Dictionary<int, Vector2> pointers =
            new Dictionary<int, Vector2>();
        private float pinchDistance;

        public event Action<Vector2> Dragged;
        public event Action<float> Scrolled;
        public event Action<float> Pinched;

        public void OnPointerDown(PointerEventData eventData)
        {
            pointers[eventData.pointerId] = eventData.position;
            RefreshPinchDistance();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            pointers.Remove(eventData.pointerId);
            RefreshPinchDistance();
        }

        public void OnDrag(PointerEventData eventData)
        {
            pointers[eventData.pointerId] = eventData.position;
            if (pointers.Count >= 2)
            {
                var distance = CurrentPinchDistance();
                if (pinchDistance > 0f)
                {
                    Pinched?.Invoke(distance - pinchDistance);
                }
                pinchDistance = distance;
                return;
            }
            Dragged?.Invoke(eventData.delta);
        }

        public void OnScroll(PointerEventData eventData) => Scrolled?.Invoke(eventData.scrollDelta.y);

        private void RefreshPinchDistance()
        {
            pinchDistance = pointers.Count >= 2
                ? CurrentPinchDistance()
                : 0f;
        }

        private float CurrentPinchDistance()
        {
            var values = pointers.Values.GetEnumerator();
            if (!values.MoveNext())
            {
                return 0f;
            }
            var first = values.Current;
            if (!values.MoveNext())
            {
                return 0f;
            }
            return Vector2.Distance(first, values.Current);
        }
    }
}
