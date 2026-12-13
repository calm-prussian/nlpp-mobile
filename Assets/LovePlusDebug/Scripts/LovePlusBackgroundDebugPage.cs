using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusBackgroundDebugPage : MonoBehaviour
    {
        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color LineColor = Hex("D3D8D4");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");
        private static readonly uint[] TimeMasks = { 0x10u, 0x20u, 0x40u };
        private static readonly string[] TimeLabels = { "DAY", "EVENING", "NIGHT" };
        private const int CatalogPageSize = 12;

        private Font font;
        private Action close;
        private LovePlusContentScanResult scan;
        private LovePlusBackgroundContentLibrary library;
        private readonly List<CatalogItem> runtimeCatalogItems = new List<CatalogItem>();
        private readonly List<CatalogItem> allCatalogItems = new List<CatalogItem>();
        private RectTransform catalogRoot;
        private RectTransform viewerRoot;
        private InputField searchInput;
        private Text catalogStatus;
        private Text catalogPageText;
        private RectTransform catalogList;
        private ScrollRect catalogScroll;
        private readonly Button[] catalogModeButtons = new Button[2];
        private Button catalogPreviousButton;
        private Button catalogNextButton;
        private CatalogMode catalogMode;
        private int catalogPage;
        private InputField selectorInput;
        private InputField optionInput;
        private readonly InputField[] stateInputs = new InputField[3];
        private readonly Button[] seasonButtons = new Button[4];
        private readonly Button[] timeButtons = new Button[3];
        private readonly Button[] roomButtons = new Button[4];
        private readonly Button[] previewButtons = new Button[3];
        private readonly Button[] fitButtons = new Button[2];
        private Text viewerTitle;
        private Text viewerSubtitle;
        private Text imageStatus;
        private Text diagnosticText;
        private Text actionNotice;
        private RectTransform imageViewport;
        private RectTransform imageFrame;
        private RectTransform rawImageRect;
        private RawImage rawImage;
        private Texture2D texture;
        private LovePlusBackgroundInspection currentInspection;
        private LovePlusBackgroundAllInspection currentAllInspection;
        private RectTransform nativeControlsViewport;
        private RectTransform allFilePanel;
        private Text allFileDiagnosticText;
        private int currentAllIndex = -1;
        private uint requestedSelector = 55u;
        private uint optionMask;
        private int season;
        private int timeSlot;
        private int roomStyle;
        private readonly int[] stateBytes = { 0, 0, 0 };
        private PreviewMode previewMode = PreviewMode.Final;
        private bool cover = true;

        public void Initialize(Font uiFont, Action closeAction)
        {
            font = uiFont != null ? uiFont : throw new ArgumentNullException(nameof(uiFont));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            BuildCatalogView();
            BuildViewerView();
            ShowCatalog();
        }

        public void Show(LovePlusContentScanResult contentScan)
        {
            scan = contentScan;
            runtimeCatalogItems.Clear();
            allCatalogItems.Clear();
            if (!LovePlusBackgroundContentLibrary.TryCreate(scan, out library, out var error))
            {
                catalogStatus.text = "BACKGROUND DATA UNAVAILABLE  " + error;
                catalogStatus.color = ErrorColor;
                ClearChildren(catalogList);
                return;
            }
            BuildCatalogItems();
            catalogMode = CatalogMode.Runtime;
            catalogPage = 0;
            searchInput.text = string.Empty;
            RefreshCatalogModeButtons();
            RenderCatalog(string.Empty);
            ShowCatalog();
        }

        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape))
            {
                return;
            }
            if (viewerRoot.gameObject.activeSelf)
            {
                ShowCatalog();
            }
            else
            {
                close();
            }
        }

        private void OnDestroy()
        {
            ClearTexture();
        }

        private void OnRectTransformDimensionsChange()
        {
            UpdateImageLayout();
        }

        private void BuildCatalogView()
        {
            catalogRoot = CreateRect("Background Catalog", transform);
            Stretch(catalogRoot);
            AddImage(catalogRoot.gameObject, CanvasColor);
            CreateHeader(
                catalogRoot, "BACKGROUND CATALOG", "RUNTIME + ALL FILES",
                "CONTENT", () => close());

            var modeBar = CreateRect("Catalog Mode", catalogRoot);
            Anchor(modeBar, 0f, 1f, 1f, 1f, 18f, -108f, -18f, -70f);
            catalogModeButtons[0] = CreateButton(
                "Runtime Mode", modeBar, "RUNTIME", 0f, 0f, 0.49f, 1f,
                0f, 0f, -2f, 0f, true, () => SetCatalogMode(CatalogMode.Runtime));
            catalogModeButtons[1] = CreateButton(
                "All Files Mode", modeBar, "ALL FILES", 0.51f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, () => SetCatalogMode(CatalogMode.AllFiles));

            var searchRect = CreateRect("Search", catalogRoot);
            Anchor(searchRect, 0f, 1f, 1f, 1f, 18f, -156f, -18f, -114f);
            searchInput = CreateInput(
                searchRect, "Search row, logical selector, generated ID, or filename", false);
            searchInput.onValueChanged.AddListener(OnCatalogSearchChanged);

            catalogStatus = CreateText(
                "Catalog Status", catalogRoot, "BACKGROUND DATA NOT LOADED", 10,
                WarningColor, FontStyle.Bold);
            Anchor(catalogStatus.rectTransform, 0f, 1f, 1f, 1f, 18f, -183f, -18f, -159f);
            catalogStatus.alignment = TextAnchor.MiddleLeft;

            var viewport = CreateRect("Catalog Viewport", catalogRoot);
            Anchor(viewport, 0f, 0f, 1f, 1f, 18f, 60f, -18f, -188f);
            AddImage(viewport.gameObject, Color.white);
            viewport.gameObject.AddComponent<RectMask2D>();
            catalogScroll = viewport.gameObject.AddComponent<ScrollRect>();
            catalogScroll.viewport = viewport;
            catalogScroll.horizontal = false;
            catalogScroll.vertical = true;
            catalogScroll.movementType = ScrollRect.MovementType.Clamped;
            catalogScroll.scrollSensitivity = 34f;

            catalogList = CreateRect("Catalog Rows", viewport);
            catalogList.anchorMin = new Vector2(0f, 1f);
            catalogList.anchorMax = new Vector2(1f, 1f);
            catalogList.pivot = new Vector2(0.5f, 1f);
            catalogList.anchoredPosition = Vector2.zero;
            catalogList.sizeDelta = Vector2.zero;
            catalogScroll.content = catalogList;

            var pageBar = CreateRect("Catalog Pages", catalogRoot);
            Anchor(pageBar, 0f, 0f, 1f, 0f, 18f, 10f, -18f, 52f);
            catalogPreviousButton = CreateButton(
                "Previous Page", pageBar, "PREV", 0f, 0f, 0.25f, 1f,
                0f, 0f, -2f, 0f, false, PreviousCatalogPage);
            catalogPageText = CreateText("Page", pageBar, "PAGE 1 / 1", 10, MutedColor, FontStyle.Bold);
            Anchor(catalogPageText.rectTransform, 0.26f, 0f, 0.74f, 1f, 0f, 0f, 0f, 0f);
            catalogPageText.alignment = TextAnchor.MiddleCenter;
            catalogNextButton = CreateButton(
                "Next Page", pageBar, "NEXT", 0.75f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, NextCatalogPage);
        }

        private void BuildViewerView()
        {
            viewerRoot = CreateRect("Background Viewer", transform);
            Stretch(viewerRoot);
            AddImage(viewerRoot.gameObject, CanvasColor);
            viewerSubtitle = CreateHeader(
                viewerRoot, "BACKGROUND VIEWER", "M4  NATIVE CONTEXT", "CATALOG", ShowCatalog);

            viewerTitle = CreateText("Selection", viewerRoot, "NO SELECTION", 11, InkColor, FontStyle.Bold);
            Anchor(viewerTitle.rectTransform, 0f, 1f, 1f, 1f, 18f, -96f, -18f, -66f);
            viewerTitle.alignment = TextAnchor.MiddleLeft;

            imageViewport = CreateRect("Image Viewport", viewerRoot);
            Anchor(imageViewport, 0f, 1f, 1f, 1f, 18f, -320f, -18f, -100f);
            AddImage(imageViewport.gameObject, Hex("171B19"));
            imageViewport.gameObject.AddComponent<RectMask2D>();

            imageFrame = CreateRect("Image Frame", imageViewport);
            imageFrame.anchorMin = imageFrame.anchorMax = new Vector2(0.5f, 0.5f);
            imageFrame.pivot = new Vector2(0.5f, 0.5f);
            imageFrame.anchoredPosition = Vector2.zero;
            rawImageRect = CreateRect("JPEG", imageFrame);
            rawImageRect.anchorMin = rawImageRect.anchorMax = new Vector2(0.5f, 0.5f);
            rawImageRect.pivot = new Vector2(0.5f, 0.5f);
            rawImageRect.anchoredPosition = Vector2.zero;
            rawImage = rawImageRect.gameObject.AddComponent<RawImage>();
            rawImage.color = Color.white;
            rawImage.raycastTarget = false;

            imageStatus = CreateText(
                "Image Status", imageViewport, "SELECT A BACKGROUND", 11,
                Color.white, FontStyle.Bold);
            Anchor(imageStatus.rectTransform, 0f, 0f, 1f, 0f, 10f, 8f, -10f, 34f);
            imageStatus.alignment = TextAnchor.MiddleCenter;
            imageStatus.horizontalOverflow = HorizontalWrapMode.Wrap;

            var modeBar = CreateRect("Preview Modes", viewerRoot);
            Anchor(modeBar, 0f, 1f, 0.64f, 1f, 18f, -364f, -2f, -326f);
            previewButtons[0] = CreateButton(
                "Original", modeBar, "ORIGINAL", 0f, 0f, 0.32f, 1f,
                0f, 0f, -1f, 0f, false, () => SetPreviewMode(PreviewMode.Original));
            previewButtons[1] = CreateButton(
                "Rotated", modeBar, "ROTATED", 0.34f, 0f, 0.66f, 1f,
                1f, 0f, -1f, 0f, false, () => SetPreviewMode(PreviewMode.Rotated));
            previewButtons[2] = CreateButton(
                "Final", modeBar, "FINAL", 0.68f, 0f, 1f, 1f,
                1f, 0f, 0f, 0f, true, () => SetPreviewMode(PreviewMode.Final));

            var fitBar = CreateRect("Fit Modes", viewerRoot);
            Anchor(fitBar, 0.66f, 1f, 1f, 1f, 2f, -364f, -18f, -326f);
            fitButtons[0] = CreateButton(
                "Contain", fitBar, "CONTAIN", 0f, 0f, 0.49f, 1f,
                0f, 0f, -1f, 0f, false, () => SetFit(false));
            fitButtons[1] = CreateButton(
                "Cover", fitBar, "COVER", 0.51f, 0f, 1f, 1f,
                1f, 0f, 0f, 0f, true, () => SetFit(true));

            nativeControlsViewport = CreateRect("Controls Viewport", viewerRoot);
            Anchor(nativeControlsViewport, 0f, 0f, 1f, 1f, 18f, 48f, -18f, -372f);
            var viewportImage = AddImage(nativeControlsViewport.gameObject, CanvasColor);
            viewportImage.raycastTarget = true;
            nativeControlsViewport.gameObject.AddComponent<RectMask2D>();
            var scroll = nativeControlsViewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = nativeControlsViewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            var content = CreateRect("Controls", nativeControlsViewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, 462f);
            scroll.content = content;
            BuildControls(content);

            allFilePanel = CreateRect("All File Details", viewerRoot);
            Anchor(allFilePanel, 0f, 0f, 1f, 1f, 18f, 48f, -18f, -372f);
            AddImage(allFilePanel.gameObject, Color.white);
            allFileDiagnosticText = CreateText(
                "All File Diagnostics", allFilePanel, "NO FILE SELECTED", 10, InkColor);
            Anchor(allFileDiagnosticText.rectTransform, 0f, 0.18f, 1f, 1f, 14f, 12f, -14f, -14f);
            allFileDiagnosticText.alignment = TextAnchor.UpperLeft;
            allFileDiagnosticText.horizontalOverflow = HorizontalWrapMode.Wrap;
            allFileDiagnosticText.verticalOverflow = VerticalWrapMode.Truncate;
            var allFileNavigation = CreateRect("All File Navigation", allFilePanel);
            Anchor(allFileNavigation, 0f, 0f, 1f, 0.18f, 14f, 12f, -14f, -12f);
            CreateButton(
                "Previous File", allFileNavigation, "PREV FILE", 0f, 0f, 0.49f, 1f,
                0f, 0f, -2f, 0f, false, () => MoveAllFile(-1));
            CreateButton(
                "Next File", allFileNavigation, "NEXT FILE", 0.51f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, true, () => MoveAllFile(1));
            allFilePanel.gameObject.SetActive(false);

            actionNotice = CreateText("Action Notice", viewerRoot, string.Empty, 9, MutedColor);
            Anchor(actionNotice.rectTransform, 0f, 0f, 1f, 0f, 18f, 4f, -18f, 44f);
            actionNotice.alignment = TextAnchor.MiddleLeft;
            actionNotice.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void BuildControls(RectTransform content)
        {
            var selectorRow = TopRect("Requested Selector", content, 4f, 40f);
            CreateLabel(selectorRow, "REQUEST", 0f, 0.19f);
            CreateButton("Previous", selectorRow, "<", 0.2f, 0f, 0.31f, 1f,
                0f, 0f, -1f, 0f, false, () => ChangeSelector(-1));
            var selectorField = CreateRect("Selector Field", selectorRow);
            Anchor(selectorField, 0.32f, 0f, 0.63f, 1f, 1f, 0f, -1f, 0f);
            selectorInput = CreateInput(selectorField, "55", true);
            CreateButton("Apply", selectorRow, "APPLY", 0.64f, 0f, 0.84f, 1f,
                1f, 0f, -1f, 0f, true, ResolveFromInputs);
            CreateButton("Next", selectorRow, ">", 0.85f, 0f, 1f, 1f,
                1f, 0f, 0f, 0f, false, () => ChangeSelector(1));

            var seasonRow = TopRect("Season", content, 50f, 36f);
            CreateLabel(seasonRow, "SEASON", 0f, 0.19f);
            var seasonLabels = new[] { "SPR", "SUM", "AUT", "WIN" };
            for (var index = 0; index < seasonButtons.Length; index++)
            {
                var captured = index;
                var min = 0.2f + index * 0.2f;
                seasonButtons[index] = CreateButton(
                    "Season " + index, seasonRow, seasonLabels[index], min, 0f, min + 0.19f, 1f,
                    0f, 0f, 0f, 0f, index == 0, () => SetSeason(captured));
            }

            var timeRow = TopRect("Time Slot", content, 92f, 36f);
            CreateLabel(timeRow, "TIME", 0f, 0.19f);
            for (var index = 0; index < timeButtons.Length; index++)
            {
                var captured = index;
                var min = 0.2f + index * (0.8f / 3f);
                timeButtons[index] = CreateButton(
                    "Time " + index, timeRow, TimeLabels[index], min, 0f,
                    min + 0.8f / 3f - 0.01f, 1f,
                    0f, 0f, 0f, 0f, index == 0, () => SetTime(captured));
            }

            var roomRow = TopRect("Room Style", content, 134f, 36f);
            CreateLabel(roomRow, "ROOM", 0f, 0.19f);
            var roomLabels = new[] { "UNSET", "0", "1", "2" };
            for (var index = 0; index < roomButtons.Length; index++)
            {
                var captured = index - 1;
                var min = 0.2f + index * 0.2f;
                roomButtons[index] = CreateButton(
                    "Room " + roomLabels[index], roomRow, roomLabels[index], min, 0f, min + 0.19f, 1f,
                    0f, 0f, 0f, 0f, captured == 0, () => SetRoomStyle(captured));
            }

            var optionsRow = TopRect("Option Mask", content, 176f, 36f);
            CreateLabel(optionsRow, "OPTION MASK", 0f, 0.32f);
            var optionField = CreateRect("Option Field", optionsRow);
            Anchor(optionField, 0.34f, 0f, 1f, 1f, 0f, 0f, 0f, 0f);
            optionInput = CreateInput(optionField, "0x0", false);
            optionInput.onEndEdit.AddListener(_ => ResolveFromInputs());

            var statesRow = TopRect("State Bytes", content, 218f, 40f);
            CreateLabel(statesRow, "STATE BYTES", 0f, 0.27f);
            for (var index = 0; index < stateInputs.Length; index++)
            {
                var field = CreateRect("State " + index, statesRow);
                var min = 0.29f + index * 0.24f;
                Anchor(field, min, 0f, min + 0.22f, 1f, 0f, 0f, 0f, 0f);
                stateInputs[index] = CreateInput(field, "0", true);
                stateInputs[index].onEndEdit.AddListener(_ => ResolveFromInputs());
            }

            diagnosticText = CreateText(
                "Diagnostics", content, "NO RESOLUTION", 9, InkColor);
            PlaceTop(diagnosticText.rectTransform, 268f, 128f, 0f, 0f);
            diagnosticText.alignment = TextAnchor.UpperLeft;
            diagnosticText.horizontalOverflow = HorizontalWrapMode.Wrap;
            diagnosticText.verticalOverflow = VerticalWrapMode.Truncate;

            var actions = TopRect("Export Actions", content, 404f, 42f);
            CreateButton("Export", actions, "EXPORT JSON", 0f, 0f, 0.49f, 1f,
                0f, 0f, -2f, 0f, false, () => ExportDiagnostic(false));
            CreateButton("Capture", actions, "CAPTURE + JSON", 0.51f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, true, () => ExportDiagnostic(true));
        }

        private void BuildCatalogItems()
        {
            var specialSelectors = new HashSet<uint>(
                new uint[] { 37, 38, 41, 42, 44, 45, 116, 142, 168, 169, 219,
                    221, 222, 223, 483, 484, 485, 486, 487, 488, 489, 490,
                    467, 468, 469, 470, 471, 472, 473, 474, 475, 476, 477, 478,
                    479, 480, 481, 482, 8000, 8001, 8002, 8003, 8004, 8005, 9000 });
            var resources = library.Document.resource_rows.ToDictionary(row => row.background_id);
            foreach (var row in library.Document.selection_rows)
            {
                if (specialSelectors.Contains((uint)row.selection_row))
                {
                    continue;
                }
                resources.TryGetValue(row.background_id, out var resource);
                runtimeCatalogItems.Add(new CatalogItem(
                    (uint)row.selection_row,
                    $"ROW {row.selection_row:D4}  LOGICAL {row.logical_selector}",
                    $"BG {row.background_id}  MASK 0x{row.context_mask:X}  {resource?.asset ?? resource?.status}",
                    $"row {row.selection_row} selector {row.selection_row} logical {row.logical_selector} " +
                    $"generated {row.background_id} background {row.background_id} {resource?.asset} {resource?.status}"));
            }
            foreach (var selector in specialSelectors.OrderBy(value => value))
            {
                runtimeCatalogItems.Add(new CatalogItem(
                    selector,
                    $"SCRIPT SPECIAL {selector}",
                    "Resolved by native state/context formula before BGParam rows",
                    $"script special selector {selector} dynamic room state"));
            }
            foreach (var resource in library.Document.resource_rows)
            {
                runtimeCatalogItems.Add(new CatalogItem(
                    resource.background_id,
                    $"GENERATED ID {resource.background_id}",
                    $"IMAGE {resource.image_resource_id}  {resource.asset ?? resource.status}",
                    $"generated id {resource.background_id} background {resource.background_id} " +
                    $"image {resource.image_resource_id} {resource.asset} {resource.status}"));
            }
            if (library.AllAssetDocument == null)
            {
                return;
            }
            foreach (var asset in library.AllAssetDocument.assets)
            {
                allCatalogItems.Add(new CatalogItem(
                    asset,
                    asset.filename,
                    asset.runtime_mapped
                        ? $"RUNTIME MAPPED  {asset.resource_id_hex}  {asset.id}"
                        : $"EXTRA CANDIDATE  {asset.id}",
                    $"{asset.filename} {asset.id} {asset.source} " +
                    $"{(asset.runtime_mapped ? "runtime mapped" : "extra candidate unmapped")}"));
            }
        }

        private void RenderCatalog(string query)
        {
            ClearChildren(catalogList);
            if (library == null)
            {
                return;
            }
            var terms = (query ?? string.Empty).Trim().ToLowerInvariant()
                .Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var source = catalogMode == CatalogMode.AllFiles
                ? allCatalogItems
                : runtimeCatalogItems;
            var matching = source.Where(item =>
                terms.All(term => item.SearchText.IndexOf(term, StringComparison.Ordinal) >= 0)).ToList();
            var pageCount = Mathf.Max(1, Mathf.CeilToInt(matching.Count / (float)CatalogPageSize));
            catalogPage = Mathf.Clamp(catalogPage, 0, pageCount - 1);
            var shown = matching
                .Skip(catalogPage * CatalogPageSize)
                .Take(CatalogPageSize)
                .ToList();
            var y = 0f;
            foreach (var item in shown)
            {
                var captured = item;
                var row = CreateRect(item.Title, catalogList);
                row.anchorMin = new Vector2(0f, 1f);
                row.anchorMax = new Vector2(1f, 1f);
                row.pivot = new Vector2(0.5f, 1f);
                row.anchoredPosition = new Vector2(0f, -y);
                row.sizeDelta = new Vector2(0f, 52f);
                var image = AddImage(row.gameObject, y % 106f < 1f ? Hex("E8ECE8") : Color.white);
                image.raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => SelectCatalogItem(captured));
                var title = CreateText("Title", row, item.Title, 11, InkColor, FontStyle.Bold);
                Anchor(title.rectTransform, 0f, 1f, 1f, 1f, 12f, -25f, -10f, -3f);
                title.alignment = TextAnchor.MiddleLeft;
                var detail = CreateText("Detail", row, item.Detail, 8, MutedColor);
                Anchor(detail.rectTransform, 0f, 0f, 1f, 1f, 12f, 3f, -10f, -27f);
                detail.alignment = TextAnchor.UpperLeft;
                y += 53f;
            }
            catalogList.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(y, 1f));
            catalogScroll.verticalNormalizedPosition = 1f;
            var summary = catalogMode == CatalogMode.AllFiles && library.AllAssetDocument != null
                ? $"{library.AllAssetDocument.asset_count} FILES / " +
                  $"{library.AllAssetDocument.runtime_mapped_count} RUNTIME / " +
                  $"{library.AllAssetDocument.extra_candidate_count} EXTRA"
                : $"{library.Document.selection_row_count} ROWS / " +
                  $"{library.AssetDocument.asset_count} JPEG";
            catalogStatus.text = matching.Count == 0
                ? "NO MATCHING BACKGROUNDS"
                : $"{matching.Count} MATCH{(matching.Count == 1 ? string.Empty : "ES")}  {summary}";
            catalogStatus.color = matching.Count == 0 ? WarningColor : GoodColor;
            catalogPageText.text = $"PAGE {catalogPage + 1} / {pageCount}";
            catalogPreviousButton.interactable = catalogPage > 0;
            catalogNextButton.interactable = catalogPage + 1 < pageCount;
        }

        private void SelectCatalogItem(CatalogItem item)
        {
            if (item.AllAsset != null)
            {
                currentAllIndex = Array.IndexOf(library.AllAssetDocument.assets, item.AllAsset);
                ShowViewer(true);
                ShowAllFile();
                return;
            }
            requestedSelector = item.RequestedSelector;
            selectorInput.text = requestedSelector.ToString(CultureInfo.InvariantCulture);
            ShowViewer(false);
            ResolveCurrent();
        }

        private void OnCatalogSearchChanged(string query)
        {
            catalogPage = 0;
            RenderCatalog(query);
        }

        private void SetCatalogMode(CatalogMode mode)
        {
            if (mode == CatalogMode.AllFiles && library?.AllAssetDocument == null)
            {
                return;
            }
            catalogMode = mode;
            catalogPage = 0;
            RefreshCatalogModeButtons();
            RenderCatalog(searchInput.text);
        }

        private void RefreshCatalogModeButtons()
        {
            SetButtonSelected(catalogModeButtons[0], catalogMode == CatalogMode.Runtime);
            SetButtonSelected(catalogModeButtons[1], catalogMode == CatalogMode.AllFiles);
            catalogModeButtons[1].interactable = library?.AllAssetDocument != null;
        }

        private void PreviousCatalogPage()
        {
            catalogPage--;
            RenderCatalog(searchInput.text);
        }

        private void NextCatalogPage()
        {
            catalogPage++;
            RenderCatalog(searchInput.text);
        }

        private void ResolveFromInputs()
        {
            if (!TryParseUInt(selectorInput.text, out requestedSelector) ||
                !TryParseUInt(optionInput.text, out optionMask))
            {
                ShowInputError("Selector and option mask must be decimal or 0x-prefixed integers.");
                return;
            }
            for (var index = 0; index < stateInputs.Length; index++)
            {
                if (!int.TryParse(stateInputs[index].text, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out stateBytes[index]) ||
                    stateBytes[index] < -1 || stateBytes[index] > 255)
                {
                    ShowInputError("State bytes must be -1 (unset) or 0..255.");
                    return;
                }
            }
            ResolveCurrent();
        }

        private void ResolveCurrent()
        {
            ClearTexture();
            currentInspection = null;
            currentAllInspection = null;
            currentAllIndex = -1;
            if (library == null)
            {
                ShowInputError("Background data is not loaded.");
                return;
            }
            LovePlusBackgroundRuntimeState runtimeState;
            try
            {
                runtimeState = new LovePlusBackgroundRuntimeState(
                    roomStyle, stateBytes[0], stateBytes[1], stateBytes[2]);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                ShowInputError(exception.Message);
                return;
            }
            var contextMask = (1u << season) | TimeMasks[timeSlot];
            currentInspection = library.Inspect(
                requestedSelector, optionMask, contextMask, runtimeState);
            var resolution = currentInspection.Resolution;
            var resource = resolution?.Resource;
            viewerTitle.text = resolution == null
                ? $"SELECTOR {requestedSelector}  UNRESOLVED"
                : $"SELECTOR {requestedSelector}  /  BG {resource.background_id}";
            diagnosticText.text = BuildDiagnosticText(contextMask);
            actionNotice.text = string.Empty;

            if (currentInspection.Status == LovePlusBackgroundAssetStatus.Available)
            {
                try
                {
                    var bytes = File.ReadAllBytes(currentInspection.FullPath);
                    texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (!texture.LoadImage(bytes, false))
                    {
                        ClearTexture();
                        SetImageStatus("CORRUPT  JPEG DECODE FAILED", ErrorColor);
                        return;
                    }
                    texture.name = resource.asset;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    rawImage.texture = texture;
                    rawImage.enabled = true;
                    SetImageStatus(
                        $"AVAILABLE  {texture.width}x{texture.height}  {FormatBytes(bytes.Length)}",
                        GoodColor);
                    UpdateImageLayout();
                }
                catch (Exception exception) when (
                    exception is IOException || exception is UnauthorizedAccessException)
                {
                    ClearTexture();
                    SetImageStatus("MISSING  " + exception.Message, ErrorColor);
                }
                return;
            }

            switch (currentInspection.Status)
            {
                case LovePlusBackgroundAssetStatus.DynamicSpecial:
                    SetImageStatus("DYNAMIC SPECIAL  NOT IMPLEMENTED", WarningColor);
                    break;
                case LovePlusBackgroundAssetStatus.NoStaticImage:
                    SetImageStatus("NO STATIC IMAGE  NATIVE EMPTY ROW", WarningColor);
                    break;
                case LovePlusBackgroundAssetStatus.Missing:
                    SetImageStatus("MISSING  EXTERNAL JPEG NOT FOUND", ErrorColor);
                    break;
                case LovePlusBackgroundAssetStatus.Corrupt:
                    SetImageStatus("CORRUPT  SIZE OR SHA-256 MISMATCH", ErrorColor);
                    break;
                default:
                    SetImageStatus("UNRESOLVED  CHECK RUNTIME STATE", ErrorColor);
                    break;
            }
        }

        private void ShowAllFile()
        {
            ClearTexture();
            currentInspection = null;
            currentAllInspection = null;
            var assets = library?.AllAssetDocument?.assets;
            if (assets == null || assets.Length == 0 ||
                currentAllIndex < 0 || currentAllIndex >= assets.Length)
            {
                viewerTitle.text = "ALL FILES  NO SELECTION";
                allFileDiagnosticText.text = "Complete background gallery is not loaded.";
                SetImageStatus("NO FILE SELECTED", WarningColor);
                return;
            }

            var asset = assets[currentAllIndex];
            currentAllInspection = library.InspectAll(asset);
            viewerTitle.text = $"FILE {currentAllIndex + 1} / {assets.Length}  {asset.filename}";
            allFileDiagnosticText.text =
                $"CLASS {(asset.runtime_mapped ? "RUNTIME MAPPED" : "EXTRA CANDIDATE")}\n" +
                $"ID {asset.id}\n" +
                $"RESOURCE {(asset.runtime_mapped ? asset.resource_id_hex : "unmapped")}\n" +
                $"PACKAGE {asset.content_package_id}\n" +
                $"PATH {asset.content_path}\n" +
                $"BYTES {asset.bytes}\n" +
                $"SHA256 {asset.sha256}\n" +
                $"STATUS {StatusName(currentAllInspection.Status)}  {currentAllInspection.Detail}";
            actionNotice.text = string.Empty;

            if (currentAllInspection.Status == LovePlusBackgroundAssetStatus.Available)
            {
                try
                {
                    var bytes = File.ReadAllBytes(currentAllInspection.FullPath);
                    texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
                    if (!texture.LoadImage(bytes, false))
                    {
                        ClearTexture();
                        SetImageStatus("CORRUPT  JPEG DECODE FAILED", ErrorColor);
                        return;
                    }
                    texture.name = asset.filename;
                    texture.wrapMode = TextureWrapMode.Clamp;
                    texture.filterMode = FilterMode.Bilinear;
                    rawImage.texture = texture;
                    rawImage.enabled = true;
                    SetImageStatus(
                        $"AVAILABLE  {texture.width}x{texture.height}  {FormatBytes(bytes.Length)}",
                        GoodColor);
                    UpdateImageLayout();
                }
                catch (Exception exception) when (
                    exception is IOException || exception is UnauthorizedAccessException)
                {
                    ClearTexture();
                    SetImageStatus("MISSING  " + exception.Message, ErrorColor);
                }
                return;
            }

            SetImageStatus(
                currentAllInspection.Status == LovePlusBackgroundAssetStatus.Missing
                    ? "MISSING  EXTERNAL JPEG NOT FOUND"
                    : "CORRUPT  SIZE OR SHA-256 MISMATCH",
                ErrorColor);
        }

        private void MoveAllFile(int delta)
        {
            var assets = library?.AllAssetDocument?.assets;
            if (assets == null || assets.Length == 0)
            {
                return;
            }
            currentAllIndex = (currentAllIndex + delta + assets.Length) % assets.Length;
            ShowAllFile();
        }

        private string BuildDiagnosticText(uint runtimeContextMask)
        {
            var resolution = currentInspection?.Resolution;
            var resource = resolution?.Resource;
            if (resolution == null)
            {
                return $"REQUEST selector={requestedSelector} option=0x{optionMask:X}\n" +
                    $"CONTEXT runtime=0x{runtimeContextMask:X} room={roomStyle} " +
                    $"state=[{string.Join(",", stateBytes)}]\n" +
                    $"STATUS unresolved  {currentInspection?.Detail}";
            }
            var content = currentInspection.ContentFile;
            var path = content?.RelativePath ?? resource.asset ?? resource.status;
            return $"REQUEST selector={requestedSelector} option=0x{optionMask:X}\n" +
                $"CONTEXT runtime=0x{runtimeContextMask:X} resolved=0x{resolution.ContextMask:X} " +
                $"priority={resolution.ContextPriority}\n" +
                $"MATCH row={resolution.SelectionRow} logical={resolution.LogicalSelector} " +
                $"room={roomStyle} state=[{string.Join(",", stateBytes)}]\n" +
                $"RESOURCE bg={resource.background_id} image={resource.image_resource_id} " +
                $"native={resource.status}\n" +
                $"PATH {path}\nSTATUS {StatusName(currentInspection.Status)}  {currentInspection.Detail}";
        }

        private void ChangeSelector(int delta)
        {
            if (delta < 0 && requestedSelector == 0)
            {
                return;
            }
            requestedSelector = delta < 0 ? requestedSelector - 1u : requestedSelector + 1u;
            selectorInput.text = requestedSelector.ToString(CultureInfo.InvariantCulture);
            ResolveFromInputs();
        }

        private void SetSeason(int value)
        {
            season = value;
            RefreshSegments();
            ResolveFromInputs();
        }

        private void SetTime(int value)
        {
            timeSlot = value;
            RefreshSegments();
            ResolveFromInputs();
        }

        private void SetRoomStyle(int value)
        {
            roomStyle = value;
            RefreshSegments();
            ResolveFromInputs();
        }

        private void SetPreviewMode(PreviewMode value)
        {
            previewMode = value;
            RefreshSegments();
            UpdateImageLayout();
        }

        private void SetFit(bool useCover)
        {
            cover = useCover;
            RefreshSegments();
            UpdateImageLayout();
        }

        private void RefreshSegments()
        {
            for (var index = 0; index < seasonButtons.Length; index++)
            {
                SetButtonSelected(seasonButtons[index], index == season);
            }
            for (var index = 0; index < timeButtons.Length; index++)
            {
                SetButtonSelected(timeButtons[index], index == timeSlot);
            }
            for (var index = 0; index < roomButtons.Length; index++)
            {
                SetButtonSelected(roomButtons[index], index - 1 == roomStyle);
            }
            for (var index = 0; index < previewButtons.Length; index++)
            {
                SetButtonSelected(previewButtons[index], index == (int)previewMode);
            }
            SetButtonSelected(fitButtons[0], !cover);
            SetButtonSelected(fitButtons[1], cover);
        }

        private void UpdateImageLayout()
        {
            if (texture == null || imageViewport == null || imageViewport.rect.width <= 0f ||
                imageViewport.rect.height <= 0f)
            {
                return;
            }
            var rotated = previewMode != PreviewMode.Original;
            var displayAspect = rotated
                ? texture.height / (float)texture.width
                : texture.width / (float)texture.height;
            var viewportWidth = imageViewport.rect.width;
            var viewportHeight = imageViewport.rect.height;
            var viewportAspect = viewportWidth / viewportHeight;
            var useCover = previewMode == PreviewMode.Final && cover;
            float width;
            float height;
            if ((useCover && displayAspect < viewportAspect) ||
                (!useCover && displayAspect > viewportAspect))
            {
                width = viewportWidth;
                height = width / displayAspect;
            }
            else
            {
                height = viewportHeight;
                width = height * displayAspect;
            }
            imageFrame.sizeDelta = new Vector2(width, height);
            if (rotated)
            {
                rawImageRect.sizeDelta = new Vector2(height, width);
                rawImageRect.localEulerAngles = new Vector3(
                    0f, 0f, library.Document.image_rotation_degrees_clockwise);
            }
            else
            {
                rawImageRect.sizeDelta = new Vector2(width, height);
                rawImageRect.localEulerAngles = Vector3.zero;
            }
        }

        private void ExportDiagnostic(bool captureScreenshot)
        {
            if (currentInspection == null)
            {
                actionNotice.text = "Resolve a background before exporting";
                actionNotice.color = WarningColor;
                return;
            }
            try
            {
                var timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
                var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
                Directory.CreateDirectory(directory);
                var jsonPath = Path.Combine(directory, "background-" + timestamp + ".json");
                var screenshotPath = Path.Combine(directory, "background-" + timestamp + ".png");
                var resolution = currentInspection.Resolution;
                var resource = resolution?.Resource;
                var document = new
                {
                    schema = "loveplus-background-debug-report-v1",
                    capturedAtUtc = DateTime.UtcNow.ToString("O"),
                    contentVersion = scan?.ContentVersion,
                    requestedSelector,
                    optionMask = "0x" + optionMask.ToString("X"),
                    season,
                    timeSlot,
                    runtimeContextMask = "0x" + ((1u << season) | TimeMasks[timeSlot]).ToString("X"),
                    roomStyle,
                    stateBytes,
                    previewMode = previewMode.ToString().ToLowerInvariant(),
                    fit = cover ? "cover" : "contain",
                    status = StatusName(currentInspection.Status),
                    detail = currentInspection.Detail,
                    resolution = resolution == null ? null : new
                    {
                        contextMask = "0x" + resolution.ContextMask.ToString("X"),
                        contextPriority = resolution.ContextPriority,
                        selectionRow = resolution.SelectionRow,
                        logicalSelector = resolution.LogicalSelector
                    },
                    resource = resource == null ? null : new
                    {
                        resource.background_id,
                        resource.image_resource_id,
                        resource.asset,
                        resource.status,
                        path = currentInspection.ContentFile?.RelativePath,
                        expectedSha256 = currentInspection.ContentFile?.ExpectedSha256,
                        actualSha256 = currentInspection.ContentFile?.ActualSha256
                    },
                    screenshot = captureScreenshot ? screenshotPath : null
                };
                File.WriteAllText(
                    jsonPath, JsonConvert.SerializeObject(document, Formatting.Indented) + "\n");
                if (captureScreenshot)
                {
                    StartCoroutine(CaptureScreenshot(screenshotPath));
                }
                actionNotice.text = captureScreenshot
                    ? "CAPTURING  " + Path.GetFileName(screenshotPath)
                    : "EXPORTED  " + Path.GetFileName(jsonPath);
                actionNotice.color = GoodColor;
                UnityEngine.Debug.Log("LOVEPLUS_BACKGROUND_DIAGNOSTIC_EXPORTED: " + jsonPath);
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                actionNotice.text = "EXPORT FAILED  " + exception.Message;
                actionNotice.color = ErrorColor;
            }
        }

        private IEnumerator CaptureScreenshot(string path)
        {
            yield return new WaitForEndOfFrame();
            Texture2D screenshot = null;
            try
            {
                screenshot = new Texture2D(
                    Screen.width, Screen.height, TextureFormat.RGB24, false);
                screenshot.ReadPixels(
                    new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                screenshot.Apply(false, false);
                File.WriteAllBytes(path, screenshot.EncodeToPNG());
                actionNotice.text = "CAPTURED  " + Path.GetFileName(path);
                actionNotice.color = GoodColor;
                UnityEngine.Debug.Log("LOVEPLUS_BACKGROUND_SCREENSHOT_EXPORTED: " + path);
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is UnityException)
            {
                actionNotice.text = "CAPTURE FAILED  " + exception.Message;
                actionNotice.color = ErrorColor;
                UnityEngine.Debug.LogException(exception, this);
            }
            finally
            {
                if (screenshot != null)
                {
                    Destroy(screenshot);
                }
            }
        }

        private void ShowViewer(bool allFile)
        {
            catalogRoot.gameObject.SetActive(false);
            viewerRoot.gameObject.SetActive(true);
            viewerSubtitle.text = allFile ? "ALL FILES  RAW CANDIDATE" : "M4  NATIVE CONTEXT";
            nativeControlsViewport.gameObject.SetActive(!allFile);
            allFilePanel.gameObject.SetActive(allFile);
            selectorInput.text = requestedSelector.ToString(CultureInfo.InvariantCulture);
            optionInput.text = "0x" + optionMask.ToString("X");
            for (var index = 0; index < stateInputs.Length; index++)
            {
                stateInputs[index].text = stateBytes[index].ToString(CultureInfo.InvariantCulture);
            }
            RefreshSegments();
        }

        private void ShowCatalog()
        {
            viewerRoot?.gameObject.SetActive(false);
            catalogRoot.gameObject.SetActive(true);
        }

        private void ShowInputError(string message)
        {
            ClearTexture();
            currentInspection = null;
            viewerTitle.text = "INVALID BACKGROUND PARAMETERS";
            diagnosticText.text = message;
            SetImageStatus("INVALID INPUT", ErrorColor);
        }

        private void SetImageStatus(string value, Color color)
        {
            imageStatus.text = value;
            imageStatus.color = color;
        }

        private void ClearTexture()
        {
            if (rawImage != null)
            {
                rawImage.texture = null;
                rawImage.enabled = false;
            }
            if (texture != null)
            {
                Destroy(texture);
                texture = null;
            }
        }

        private Text CreateHeader(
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
            CreateButton("Header Action", header, actionLabel, 0.72f, 0.18f, 1f, 0.82f,
                0f, 0f, -12f, 0f, false, action);
            return subtitle;
        }

        private InputField CreateInput(RectTransform parent, string placeholderValue, bool integer)
        {
            var image = AddImage(parent.gameObject, Color.white);
            image.raycastTarget = true;
            var input = parent.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = integer ? InputField.ContentType.IntegerNumber : InputField.ContentType.Standard;
            var value = CreateText("Text", parent, string.Empty, 11, InkColor);
            Stretch(value.rectTransform, 9f, 3f, -7f, -3f);
            value.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", parent, placeholderValue, 10, MutedColor);
            Stretch(placeholder.rectTransform, 9f, 3f, -7f, -3f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            return input;
        }

        private void CreateLabel(RectTransform parent, string value, float minX, float maxX)
        {
            var label = CreateText("Label", parent, value, 9, MutedColor, FontStyle.Bold);
            Anchor(label.rectTransform, minX, 0f, maxX, 1f, 0f, 0f, 0f, 0f);
            label.alignment = TextAnchor.MiddleLeft;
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
            bool primary,
            UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, left, bottom, right, top);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            SetButtonSelected(button, primary);
            var text = CreateText("Label", rect, label, label.Length > 6 ? 8 : 10,
                primary ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private static void SetButtonSelected(Button button, bool selected)
        {
            if (button == null)
            {
                return;
            }
            var colors = button.colors;
            colors.normalColor = selected ? HeaderColor : Hex("E0E5E1");
            colors.highlightedColor = selected ? Hex("343C38") : Hex("CED5D0");
            colors.pressedColor = selected ? Hex("111411") : Hex("BAC3BD");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("C7CBC8");
            button.colors = colors;
            var label = button.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.color = selected ? Color.white : InkColor;
            }
        }

        private Text CreateText(
            string name,
            Transform parent,
            string value,
            int size,
            Color color,
            FontStyle style = FontStyle.Normal)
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
            PlaceTop(rect, y, height, 0f, 0f);
            return rect;
        }

        private static void PlaceTop(
            RectTransform rect, float y, float height, float left, float right)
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

        private static void Stretch(
            RectTransform rect,
            float left = 0f,
            float bottom = 0f,
            float right = 0f,
            float top = 0f)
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
            for (var index = parent.childCount - 1; index >= 0; index--)
            {
                Destroy(parent.GetChild(index).gameObject);
            }
        }

        private static bool TryParseUInt(string value, out uint parsed)
        {
            value = (value ?? string.Empty).Trim();
            return value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? uint.TryParse(value.Substring(2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out parsed)
                : uint.TryParse(value, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out parsed);
        }

        private static string StatusName(LovePlusBackgroundAssetStatus status) =>
            string.Concat(status.ToString().Select((character, index) =>
                index > 0 && char.IsUpper(character) ? "_" + char.ToLowerInvariant(character) :
                char.ToLowerInvariant(character).ToString()));

        private static string FormatBytes(long size) =>
            size >= 1024L * 1024L
                ? (size / (1024d * 1024d)).ToString("0.0") + " MB"
                : size >= 1024L
                    ? (size / 1024d).ToString("0.0") + " KB"
                    : size + " B";

        private static Color Hex(string value)
        {
            return ColorUtility.TryParseHtmlString("#" + value, out var color)
                ? color
                : Color.magenta;
        }

        private enum PreviewMode
        {
            Original,
            Rotated,
            Final
        }

        private enum CatalogMode
        {
            Runtime,
            AllFiles
        }

        private sealed class CatalogItem
        {
            public CatalogItem(uint requestedSelector, string title, string detail, string searchText)
            {
                RequestedSelector = requestedSelector;
                Title = title;
                Detail = detail;
                SearchText = searchText.ToLowerInvariant();
            }

            public CatalogItem(
                LovePlusBackgroundAllAssetData allAsset,
                string title,
                string detail,
                string searchText)
            {
                AllAsset = allAsset ?? throw new ArgumentNullException(nameof(allAsset));
                Title = title;
                Detail = detail;
                SearchText = searchText.ToLowerInvariant();
            }

            public uint RequestedSelector { get; }
            public LovePlusBackgroundAllAssetData AllAsset { get; }
            public string Title { get; }
            public string Detail { get; }
            public string SearchText { get; }
        }
    }
}
