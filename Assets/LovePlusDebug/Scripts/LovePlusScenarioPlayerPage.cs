using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using LovePlus.StoryReview;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusScenarioPlayerPage : MonoBehaviour
    {
        private const int CatalogPageSize = 8;
        private const int StaticCoverageObjectLimit = 256;
        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color LineColor = Hex("D3D8D4");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");

        private Font font;
        private Action close;
        private Action showRouteReview;
        private LovePlusContentScanResult scan;
        private LovePlusScenarioPlayerCatalogDocument catalog;
        private LovePlusScenarioPlayerCatalogEntry selectedEntry;
        private LovePlusLoadedScenario loaded;
        private LovePlusScenarioPreflightReport preflight;
        private LovePlusScenarioStaticCoverageReport staticCoverage;
        private LovePlusScenarioPlayerSession session;
        private int objectIndex;
        private int entrySelector;

        private RectTransform catalogRoot;
        private RectTransform catalogList;
        private InputField searchInput;
        private Text catalogStatus;
        private Text catalogPageText;
        private Button catalogPreviousButton;
        private Button catalogNextButton;
        private Button routeReviewButton;
        private int catalogPage;

        private RectTransform detailRoot;
        private Text detailTitle;
        private Text detailSource;
        private Text objectValue;
        private Text entryValue;
        private Text preflightText;
        private Text coverageText;
        private Button playButton;
        private Button debugPlayButton;

        private RectTransform runRoot;
        private Text runTitle;
        private Text runStatus;
        private RectTransform presentationRoot;
        private Text speakerText;
        private Text dialogueText;
        private Text ticketText;
        private Text traceLabel;
        private Text traceText;
        private RectTransform choiceRoot;
        private Button pauseButton;
        private Text pauseButtonText;
        private Button continueButton;
        private Text exportNotice;

        private RectTransform instructionRoot;
        private Text instructionCountText;
        private Text instructionText;
        private ScrollRect instructionScroll;
        private string instructionFilter = "all";

        private RectTransform debugRoot;
        private Text debugLocationText;
        private Text debugSourceTitle;
        private Text debugSourceText;
        private Text debugStateText;
        private Text debugBreakpointText;
        private InputField nativeBreakpointInput;
        private Button debugContinueButton;
        private Button debugStepButton;
        private Button debugNextButton;
        private Button debugSkipButton;
        private Button tokenBreakpointButton;
        private Button errorBreakpointButton;

        public void Initialize(
            Font uiFont,
            Action closeAction,
            Action showRouteReviewAction)
        {
            font = uiFont ?? throw new ArgumentNullException(nameof(uiFont));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            showRouteReview = showRouteReviewAction ??
                throw new ArgumentNullException(nameof(showRouteReviewAction));
            BuildCatalogView();
            BuildDetailView();
            BuildRunView();
            BuildInstructionView();
            BuildDebugView();
            ShowOnly(catalogRoot);
        }

        public void Show(LovePlusContentScanResult contentScan)
        {
            scan = contentScan ?? throw new ArgumentNullException(nameof(contentScan));
            DisposeSession();
            routeReviewButton.interactable =
                scan.FindPackage(LovePlusStoryRouteAuditLibrary.PackageId)?.Status ==
                LovePlusContentPackageStatus.Available;
            catalogPage = 0;
            searchInput.text = string.Empty;
            try
            {
                catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                catalogStatus.text =
                    $"{catalog.entries.Length} SCENARIOS  {catalog.catalogVersion}";
                catalogStatus.color = GoodColor;
                RenderCatalog(string.Empty);
            }
            catch (Exception exception)
            {
                catalog = null;
                catalogStatus.text = "CATALOG ERROR  " + exception.Message;
                catalogStatus.color = ErrorColor;
                ClearChildren(catalogList);
            }
            ShowOnly(catalogRoot);
        }

        private void Update()
        {
            if (session == null)
            {
                return;
            }
            session.Tick(Time.unscaledDeltaTime * 1000d);
        }

        private void OnDisable()
        {
            DisposeSession();
        }

        private void OnDestroy()
        {
            DisposeSession();
        }

        private void BuildCatalogView()
        {
            catalogRoot = CreateRect("Catalog", transform);
            Stretch(catalogRoot);
            AddImage(catalogRoot.gameObject, CanvasColor);
            CreateHeader(
                catalogRoot, "SBIN2 PLAYER", "FILES + ROUTE REVIEW", "CONTENT", () => close());

            var modeBar = CreateRect("Scenario Modes", catalogRoot);
            Anchor(modeBar, 0f, 1f, 1f, 1f, 18f, -108f, -18f, -70f);
            CreateButton(
                "Files Mode", modeBar, "FILES", 0f, 0f, 0.49f, 1f,
                0f, 0f, -2f, 0f, true, () => { });
            routeReviewButton = CreateButton(
                "Route Review Mode", modeBar, "ROUTE REVIEW", 0.51f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, () => showRouteReview());

            var searchRect = CreateRect("Search", catalogRoot);
            Anchor(searchRect, 0f, 1f, 1f, 1f, 18f, -156f, -18f, -114f);
            var searchImage = AddImage(searchRect.gameObject, Color.white);
            searchImage.raycastTarget = true;
            searchInput = searchRect.gameObject.AddComponent<InputField>();
            searchInput.targetGraphic = searchImage;
            var searchText = CreateText("Text", searchRect, string.Empty, 13, InkColor);
            Anchor(searchText.rectTransform, 0f, 0f, 1f, 1f, 12f, 4f, -10f, -4f);
            searchText.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", searchRect, "Search bank, script, or title", 12, MutedColor);
            Stretch(placeholder.rectTransform, 12f, 4f, -10f, -4f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            searchInput.textComponent = searchText;
            searchInput.placeholder = placeholder;
            searchInput.onValueChanged.AddListener(OnSearchChanged);

            catalogStatus = CreateText("Catalog Status", catalogRoot, "LOADING CATALOG...", 10, WarningColor, FontStyle.Bold);
            Anchor(catalogStatus.rectTransform, 0f, 1f, 1f, 1f, 18f, -183f, -18f, -159f);
            catalogStatus.alignment = TextAnchor.MiddleLeft;

            catalogList = CreateRect("Scenario List", catalogRoot);
            Anchor(catalogList, 0f, 0f, 1f, 1f, 18f, 58f, -18f, -188f);

            catalogPreviousButton = CreateButton(
                "Previous Page", catalogRoot, "PREV", 0f, 0f, 0.28f, 0f,
                18f, 12f, -2f, 50f, false, PreviousCatalogPage);
            catalogPageText = CreateText(
                "Page", catalogRoot, "PAGE 1 / 1", 10, MutedColor, FontStyle.Bold);
            Anchor(catalogPageText.rectTransform, 0.3f, 0f, 0.7f, 0f, 0f, 12f, 0f, 50f);
            catalogPageText.alignment = TextAnchor.MiddleCenter;
            catalogNextButton = CreateButton(
                "Next Page", catalogRoot, "NEXT", 0.72f, 0f, 1f, 0f,
                2f, 12f, -18f, 50f, false, NextCatalogPage);
        }

        private void BuildDetailView()
        {
            detailRoot = CreateRect("Preflight", transform);
            Stretch(detailRoot);
            AddImage(detailRoot.gameObject, CanvasColor);
            CreateHeader(detailRoot, "SCENARIO PREFLIGHT", "M3  SELECT ENTRY", "CATALOG", ShowCatalog);

            detailTitle = CreateText("Title", detailRoot, string.Empty, 17, InkColor, FontStyle.Bold);
            Anchor(detailTitle.rectTransform, 0f, 1f, 1f, 1f, 18f, -104f, -18f, -68f);
            detailTitle.alignment = TextAnchor.MiddleLeft;
            detailSource = CreateText("Source", detailRoot, string.Empty, 10, MutedColor);
            Anchor(detailSource.rectTransform, 0f, 1f, 1f, 1f, 18f, -127f, -18f, -102f);
            detailSource.alignment = TextAnchor.MiddleLeft;

            BuildSelector(detailRoot, "OBJECT", -174f, SelectPreviousObject, SelectNextObject, out objectValue);
            BuildSelector(detailRoot, "ENTRY", -222f, SelectPreviousEntry, SelectNextEntry, out entryValue);

            preflightText = CreateText("Preflight Summary", detailRoot, string.Empty, 11, InkColor, FontStyle.Bold);
            Anchor(preflightText.rectTransform, 0f, 1f, 1f, 1f, 18f, -290f, -18f, -232f);
            preflightText.alignment = TextAnchor.UpperLeft;
            preflightText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var divider = CreateRect("Divider", detailRoot);
            Anchor(divider, 0f, 1f, 1f, 1f, 18f, -299f, -18f, -298f);
            AddImage(divider.gameObject, LineColor);

            coverageText = CreateText("Coverage", detailRoot, string.Empty, 10, MutedColor);
            Anchor(coverageText.rectTransform, 0f, 0f, 1f, 1f, 18f, 72f, -18f, -308f);
            coverageText.alignment = TextAnchor.UpperLeft;
            coverageText.horizontalOverflow = HorizontalWrapMode.Wrap;

            playButton = CreateButton(
                "Play", detailRoot, "PLAY", 0f, 0f, 0.49f, 0f,
                18f, 14f, -2f, 58f, false, StartScenario);
            debugPlayButton = CreateButton(
                "Debug", detailRoot, "DEBUG", 0.51f, 0f, 1f, 0f,
                2f, 14f, -18f, 58f, true, StartDebugScenario);
        }

        private void BuildRunView()
        {
            runRoot = CreateRect("Run", transform);
            Stretch(runRoot);
            AddImage(runRoot.gameObject, CanvasColor);
            CreateHeader(runRoot, "SCENARIO PLAYER", "M3  LIVE TRACE", "CATALOG", ShowCatalog);

            runTitle = CreateText("Scenario", runRoot, string.Empty, 13, InkColor, FontStyle.Bold);
            Anchor(runTitle.rectTransform, 0f, 1f, 0.68f, 1f, 18f, -96f, 0f, -66f);
            runTitle.alignment = TextAnchor.MiddleLeft;
            runStatus = CreateText("Status", runRoot, string.Empty, 10, WarningColor, FontStyle.Bold);
            Anchor(runStatus.rectTransform, 0.65f, 1f, 1f, 1f, 0f, -96f, -18f, -66f);
            runStatus.alignment = TextAnchor.MiddleRight;

            presentationRoot = CreateRect("Presentation", runRoot);
            Anchor(presentationRoot, 0f, 1f, 1f, 1f, 18f, -326f, -18f, -100f);
            AddImage(presentationRoot.gameObject, Color.white);
            speakerText = CreateText("Speaker", presentationRoot, string.Empty, 11, GoodColor, FontStyle.Bold);
            Anchor(speakerText.rectTransform, 0f, 1f, 1f, 1f, 12f, -34f, -12f, -8f);
            speakerText.alignment = TextAnchor.MiddleLeft;
            dialogueText = CreateText("Dialogue", presentationRoot, string.Empty, 16, InkColor);
            Anchor(dialogueText.rectTransform, 0f, 0f, 1f, 1f, 12f, 38f, -12f, -38f);
            dialogueText.alignment = TextAnchor.UpperLeft;
            dialogueText.horizontalOverflow = HorizontalWrapMode.Wrap;
            ticketText = CreateText("Ticket", presentationRoot, string.Empty, 9, MutedColor);
            Anchor(ticketText.rectTransform, 0f, 0f, 1f, 0f, 12f, 6f, -12f, 32f);
            ticketText.alignment = TextAnchor.MiddleLeft;
            choiceRoot = CreateRect("Choices", presentationRoot);
            Stretch(choiceRoot, 8f, 8f, -8f, -8f);
            choiceRoot.gameObject.SetActive(false);

            traceLabel = CreateText("Trace Label", runRoot, "RECENT INSTRUCTIONS", 9, MutedColor, FontStyle.Bold);
            Anchor(traceLabel.rectTransform, 0f, 1f, 0.4f, 1f, 18f, -350f, 0f, -329f);
            traceLabel.alignment = TextAnchor.MiddleLeft;
            CreateButton(
                "All Instructions", runRoot, "ALL INSTRUCTIONS",
                0.42f, 1f, 0.69f, 1f, 0f, -354f, -2f, -328f, false, ShowInstructions);
            CreateButton(
                "Debugger", runRoot, "DEBUGGER",
                0.71f, 1f, 1f, 1f, 2f, -354f, -18f, -328f, false, ShowDebugger);
            traceText = CreateText("Trace", runRoot, string.Empty, 8, InkColor);
            Anchor(traceText.rectTransform, 0f, 0f, 1f, 1f, 18f, 100f, -18f, -354f);
            traceText.alignment = TextAnchor.UpperLeft;
            traceText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var controls = CreateRect("Controls", runRoot);
            Anchor(controls, 0f, 0f, 1f, 0f, 18f, 48f, -18f, 94f);
            pauseButton = CreateButton("Pause", controls, "PAUSE", 0f, 0f, 0.32f, 1f, 0f, 0f, -2f, 0f, false, TogglePause);
            pauseButtonText = pauseButton.GetComponentInChildren<Text>();
            continueButton = CreateButton("Continue", controls, "CONTINUE", 0.34f, 0f, 0.66f, 1f, 0f, 0f, 0f, 0f, true, ContinueScenario);
            CreateButton("Restart", controls, "RESTART", 0.68f, 0f, 1f, 1f, 2f, 0f, 0f, 0f, false, RestartScenario);

            exportNotice = CreateText("Export Notice", runRoot, string.Empty, 9, MutedColor);
            Anchor(exportNotice.rectTransform, 0f, 0f, 0.66f, 0f, 18f, 5f, 0f, 43f);
            exportNotice.alignment = TextAnchor.MiddleLeft;
            exportNotice.horizontalOverflow = HorizontalWrapMode.Wrap;
            CreateButton("Export Trace", runRoot, "EXPORT", 0.68f, 0f, 1f, 0f, 2f, 6f, -18f, 42f, false, ExportTrace);
        }

        private void BuildInstructionView()
        {
            instructionRoot = CreateRect("All Instructions", transform);
            Stretch(instructionRoot);
            AddImage(instructionRoot.gameObject, CanvasColor);
            CreateHeader(
                instructionRoot,
                "EXECUTED INSTRUCTIONS",
                "M3  FILTERED TRACE",
                "PLAYER",
                ShowRunView);

            instructionCountText = CreateText(
                "Instruction Count",
                instructionRoot,
                "0 INSTRUCTIONS",
                10,
                MutedColor,
                FontStyle.Bold);
            Anchor(instructionCountText.rectTransform, 0f, 1f, 1f, 1f, 18f, -96f, -18f, -68f);
            instructionCountText.alignment = TextAnchor.MiddleLeft;

            var filters = CreateRect("Filters", instructionRoot);
            Anchor(filters, 0f, 1f, 1f, 1f, 18f, -132f, -18f, -98f);
            CreateButton("All", filters, "ALL", 0f, 0f, 0.24f, 1f, 0f, 0f, -2f, 0f,
                true, () => SetInstructionFilter("all"));
            CreateButton("Native", filters, "NATIVE", 0.26f, 0f, 0.49f, 1f, 2f, 0f, -2f, 0f,
                false, () => SetInstructionFilter("native"));
            CreateButton("Flow", filters, "FLOW", 0.51f, 0f, 0.74f, 1f, 2f, 0f, -2f, 0f,
                false, () => SetInstructionFilter("flow"));
            CreateButton("Errors", filters, "ERROR", 0.76f, 0f, 1f, 1f, 2f, 0f, 0f, 0f,
                false, () => SetInstructionFilter("error"));

            var viewport = CreateRect("Instruction Viewport", instructionRoot);
            Anchor(viewport, 0f, 0f, 1f, 1f, 18f, 54f, -18f, -138f);
            AddImage(viewport.gameObject, Color.white);
            viewport.gameObject.AddComponent<RectMask2D>();
            instructionScroll = viewport.gameObject.AddComponent<ScrollRect>();
            instructionScroll.viewport = viewport;
            instructionScroll.horizontal = false;
            instructionScroll.vertical = true;
            instructionScroll.movementType = ScrollRect.MovementType.Clamped;
            instructionScroll.scrollSensitivity = 36f;

            instructionText = CreateText(
                "Instruction Lines",
                viewport,
                string.Empty,
                9,
                InkColor);
            var content = instructionText.rectTransform;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = new Vector2(0f, -8f);
            content.sizeDelta = new Vector2(-16f, 0f);
            instructionText.alignment = TextAnchor.UpperLeft;
            instructionText.horizontalOverflow = HorizontalWrapMode.Wrap;
            instructionText.verticalOverflow = VerticalWrapMode.Overflow;
            var fitter = instructionText.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            instructionScroll.content = content;

            CreateButton(
                "Export Complete Trace", instructionRoot, "EXPORT TRACE",
                0f, 0f, 1f, 0f, 18f, 8f, -18f, 46f, false, ExportTrace);
        }

        private void BuildDebugView()
        {
            debugRoot = CreateRect("Debugger", transform);
            Stretch(debugRoot);
            AddImage(debugRoot.gameObject, CanvasColor);
            CreateHeader(debugRoot, "SBIN2 DEBUGGER", "M3  EXECUTION STATE", "PLAYER", ShowRunView);

            debugLocationText = CreateText(
                "Location", debugRoot, "NO ACTIVE DEBUG SESSION", 11, WarningColor, FontStyle.Bold);
            Anchor(debugLocationText.rectTransform, 0f, 1f, 1f, 1f, 18f, -112f, -18f, -68f);
            debugLocationText.alignment = TextAnchor.MiddleLeft;
            debugLocationText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var sourcePanel = CreateRect("Source", debugRoot);
            Anchor(sourcePanel, 0f, 1f, 1f, 1f, 18f, -270f, -18f, -116f);
            AddImage(sourcePanel.gameObject, Color.white);
            debugSourceTitle = CreateText(
                "Source Title", sourcePanel, "READABLE SOURCE", 9, MutedColor, FontStyle.Bold);
            Anchor(debugSourceTitle.rectTransform, 0f, 1f, 1f, 1f, 10f, -25f, -10f, -4f);
            debugSourceTitle.alignment = TextAnchor.MiddleLeft;
            debugSourceText = CreateText("Source Text", sourcePanel, string.Empty, 9, InkColor);
            Anchor(debugSourceText.rectTransform, 0f, 0f, 1f, 1f, 10f, 8f, -10f, -28f);
            debugSourceText.alignment = TextAnchor.UpperLeft;
            debugSourceText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var statePanel = CreateRect("State", debugRoot);
            Anchor(statePanel, 0f, 1f, 1f, 1f, 18f, -436f, -18f, -274f);
            AddImage(statePanel.gameObject, Color.white);
            debugStateText = CreateText("State Text", statePanel, string.Empty, 9, InkColor);
            Stretch(debugStateText.rectTransform, 10f, 8f, -10f, -8f);
            debugStateText.alignment = TextAnchor.UpperLeft;
            debugStateText.horizontalOverflow = HorizontalWrapMode.Wrap;

            debugBreakpointText = CreateText(
                "Breakpoint Summary", debugRoot, string.Empty, 9, MutedColor, FontStyle.Bold);
            Anchor(debugBreakpointText.rectTransform, 0f, 1f, 1f, 1f, 18f, -463f, -18f, -439f);
            debugBreakpointText.alignment = TextAnchor.MiddleLeft;

            var breakpointControls = CreateRect("Breakpoint Controls", debugRoot);
            Anchor(breakpointControls, 0f, 1f, 1f, 1f, 18f, -505f, -18f, -466f);
            nativeBreakpointInput = CreateInput(
                "Native ID", breakpointControls, "native ID", 0f, 0f, 0.25f, 1f);
            CreateButton("Toggle Native", breakpointControls, "ID BP", 0.27f, 0f, 0.46f, 1f,
                2f, 0f, -2f, 0f, false, ToggleNativeBreakpoint);
            CreateButton("Toggle Source", breakpointControls, "SOURCE BP", 0.48f, 0f, 0.72f, 1f,
                2f, 0f, -2f, 0f, false, ToggleCurrentSourceBreakpoint);
            tokenBreakpointButton = CreateButton(
                "Toggle Token", breakpointControls, "TOKEN OFF", 0.74f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, ToggleTokenBreakpoint);

            var controls = CreateRect("Debug Controls", debugRoot);
            Anchor(controls, 0f, 0f, 1f, 0f, 18f, 54f, -18f, 98f);
            debugContinueButton = CreateButton(
                "Debug Continue", controls, "CONTINUE", 0f, 0f, 0.24f, 1f,
                0f, 0f, -2f, 0f, true, DebugContinue);
            debugStepButton = CreateButton(
                "Debug Step", controls, "STEP", 0.26f, 0f, 0.49f, 1f,
                2f, 0f, -2f, 0f, false, DebugStep);
            debugNextButton = CreateButton(
                "Debug Next", controls, "NEXT CMD", 0.51f, 0f, 0.74f, 1f,
                2f, 0f, -2f, 0f, false, DebugNextCommand);
            debugSkipButton = CreateButton(
                "Debug Skip", controls, "SKIP LOCKED", 0.76f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, DebugSkipOnce);

            errorBreakpointButton = CreateButton(
                "Toggle Error", debugRoot, "ERROR BP ON", 0f, 0f, 1f, 0f,
                18f, 8f, -18f, 46f, false, ToggleErrorBreakpoint);
        }

        private void RenderCatalog(string query)
        {
            if (catalog == null)
            {
                return;
            }
            ClearChildren(catalogList);
            var entries = catalog.Search(query);
            var pageCount = Mathf.Max(1, Mathf.CeilToInt(entries.Count / (float)CatalogPageSize));
            catalogPage = Mathf.Clamp(catalogPage, 0, pageCount - 1);
            var visibleEntries = entries
                .Skip(catalogPage * CatalogPageSize)
                .Take(CatalogPageSize)
                .ToArray();
            const float height = 52f;
            for (var index = 0; index < visibleEntries.Length; index++)
            {
                var entry = visibleEntries[index];
                var row = CreateRect(entry.id, catalogList);
                row.anchorMin = new Vector2(0f, 1f);
                row.anchorMax = new Vector2(1f, 1f);
                row.pivot = new Vector2(0.5f, 1f);
                row.anchoredPosition = new Vector2(0f, -index * (height + 1f));
                row.sizeDelta = new Vector2(0f, height);
                var image = AddImage(row.gameObject, index % 2 == 0 ? Color.white : Hex("E8ECE8"));
                image.raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                button.onClick.AddListener(() => SelectScenario(entry));
                var title = CreateText("Title", row, entry.bank + "/" + entry.script, 13, InkColor, FontStyle.Bold);
                Anchor(title.rectTransform, 0f, 0f, 0.62f, 1f, 12f, 3f, 0f, -3f);
                title.alignment = TextAnchor.MiddleLeft;
                var detail = CreateText("Detail", row, entry.title, 10, MutedColor);
                Anchor(detail.rectTransform, 0.58f, 0f, 1f, 1f, 0f, 3f, -12f, -3f);
                detail.alignment = TextAnchor.MiddleRight;
            }
            catalogStatus.text = entries.Count == 0
                ? "NO MATCHING SCENARIOS"
                : $"{entries.Count} SBIN2  {catalog.catalogVersion}";
            catalogStatus.color = entries.Count == 0 ? WarningColor : GoodColor;
            catalogPageText.text = $"PAGE {catalogPage + 1} / {pageCount}";
            catalogPreviousButton.interactable = catalogPage > 0;
            catalogNextButton.interactable = catalogPage + 1 < pageCount;
        }

        private void OnSearchChanged(string query)
        {
            catalogPage = 0;
            RenderCatalog(query);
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

        private void SelectScenario(LovePlusScenarioPlayerCatalogEntry entry)
        {
            selectedEntry = entry;
            objectIndex = entry.defaultObjectIndex;
            entrySelector = entry.defaultEntrySelector;
            LoadSelection();
            ShowOnly(detailRoot);
        }

        public void OpenStoryRouteObject(
            LovePlusContentScanResult contentScan,
            int routeObjectIndex)
        {
            scan = contentScan ?? throw new ArgumentNullException(nameof(contentScan));
            DisposeSession();
            if (catalog == null)
            {
                catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            }
            selectedEntry = LovePlusStoryRouteAuditLibrary.CreateScenarioEntry(routeObjectIndex);
            objectIndex = routeObjectIndex;
            entrySelector = 0;
            LoadSelection();
            ShowOnly(detailRoot);
        }

        private void LoadSelection()
        {
            try
            {
                loaded = LovePlusScenarioPlayerLoader.Load(
                    scan, catalog, selectedEntry, objectIndex, entrySelector);
                using (var temporary = new LovePlusScenarioPlayerSession(loaded))
                {
                    preflight = LovePlusScenarioPreflight.Analyze(
                        loaded, temporary.CreateCommandRegistry());
                    staticCoverage = LovePlusScenarioStaticCoverage.Analyze(
                        loaded,
                        temporary.CreateCommandRegistry(),
                        StaticCoverageObjectLimit);
                }
                RenderPreflight();
            }
            catch (Exception exception)
            {
                loaded = null;
                preflight = null;
                staticCoverage = null;
                detailTitle.text = selectedEntry?.title ?? "LOAD ERROR";
                detailSource.text = exception.Message;
                detailSource.color = ErrorColor;
                objectValue.text = objectIndex.ToString();
                entryValue.text = entrySelector.ToString();
                preflightText.text = "PREFLIGHT FAILED";
                preflightText.color = ErrorColor;
                coverageText.text = exception.ToString();
                playButton.interactable = false;
                debugPlayButton.interactable = false;
            }
        }

        private void RenderPreflight()
        {
            detailTitle.text = selectedEntry.title;
            detailSource.text = selectedEntry.packageId + "/" + selectedEntry.fileId;
            detailSource.color = MutedColor;
            objectValue.text = $"{objectIndex}  /  {preflight.ObjectCount} objects";
            entryValue.text = $"{entrySelector}  /  {preflight.EntryCount} entries";
            preflightText.text =
                $"TEXT {preflight.TextCount}    CHOICES {preflight.ChoiceCount}/{preflight.ChoiceOptionCount}    VOICE {preflight.VoiceCount}\n" +
                $"NATIVE {preflight.NativeCallCount}    TOKEN64 {preflight.TokenCallCount}    " +
                $"PORTABLE {preflight.PortableCommandCount}    MISSING {preflight.UnimplementedCommandCount}";
            preflightText.color = preflight.UnimplementedCommandCount > 0
                ? ErrorColor
                : preflight.PortableCommandCount > 0
                    ? WarningColor
                    : GoodColor;
            var commandCoverage = preflight.Commands.Count == 0
                ? "No native commands in selected object."
                : string.Join("\n", preflight.Commands
                    .OrderBy(command => command.Status == NativeCommandImplementationStatus.Unimplemented ? 0 : 1)
                    .ThenBy(command => command.Status == NativeCommandImplementationStatus.Portable ? 0 : 1)
                    .ThenByDescending(command => command.Calls)
                    .Take(13)
                    .Select(FormatCoverageLine));
            coverageText.text =
                (staticCoverage.IsTruncated
                    ? $"CLOSURE first {staticCoverage.ReachableObjectCount}+ objects (analysis limit)"
                    : $"CLOSURE {staticCoverage.ReachableObjectCount} objects") +
                "\n" + commandCoverage;
            coverageText.color = MutedColor;
            playButton.interactable = true;
            debugPlayButton.interactable = true;
        }

        private void SelectPreviousObject() => MoveObject(-1);
        private void SelectNextObject() => MoveObject(1);

        private void MoveObject(int delta)
        {
            if (loaded == null)
            {
                return;
            }
            var objects = loaded.Document.objects.Where(value => value != null).ToArray();
            var current = Array.FindIndex(objects, value => value.index == objectIndex);
            var next = (current + delta + objects.Length) % objects.Length;
            objectIndex = objects[next].index;
            entrySelector = objects[next].entry_points.First().selector;
            LoadSelection();
        }

        private void SelectPreviousEntry() => MoveEntry(-1);
        private void SelectNextEntry() => MoveEntry(1);

        private void MoveEntry(int delta)
        {
            if (loaded == null)
            {
                return;
            }
            var entries = loaded.Document.RequireObject(objectIndex).entry_points
                .Where(value => value != null).ToArray();
            var current = Array.FindIndex(entries, value => value.selector == entrySelector);
            var next = (current + delta + entries.Length) % entries.Length;
            entrySelector = entries[next].selector;
            LoadSelection();
        }

        private void StartScenario()
        {
            StartScenario(false);
        }

        private void StartDebugScenario()
        {
            StartScenario(true);
        }

        private void StartScenario(bool debug)
        {
            DisposeSession();
            if (loaded == null)
            {
                return;
            }
            session = new LovePlusScenarioPlayerSession(loaded);
            session.StateChanged += OnSessionStateChanged;
            session.TraceAppended += _ => OnTraceChanged();
            session.Faulted += _ => RenderRunState();
            runTitle.text = selectedEntry.bank + "/" + selectedEntry.script +
                $"  O{objectIndex}:E{entrySelector}";
            exportNotice.text = string.Empty;
            ShowOnly(debug ? debugRoot : runRoot);
            try
            {
                if (debug)
                {
                    session.StartDebug(objectIndex, entrySelector);
                }
                else
                {
                    session.Start(objectIndex, entrySelector);
                }
                OnSessionStateChanged();
            }
            catch (Exception exception)
            {
                ShowHostError(exception);
            }
        }

        private void OnSessionStateChanged()
        {
            RenderRunState();
            RenderDebugState();
            if (session?.DebugMode != true || session.Runtime == null)
            {
                return;
            }
            if (session.Runtime.Status == ScenarioRuntimeStatus.DebugPaused)
            {
                ShowOnly(debugRoot);
            }
            else if (session.Runtime.Status == ScenarioRuntimeStatus.Suspended)
            {
                ShowOnly(runRoot);
            }
        }

        private void DebugContinue() => RunDebugAction(() => session.DebugContinue());

        private void DebugStep() => RunDebugAction(() => session.DebugStep());

        private void DebugNextCommand() => RunDebugAction(() => session.DebugNextCommand());

        private void DebugSkipOnce() =>
            RunDebugAction(() => session.SkipCurrentPresentationCommand());

        private void RunDebugAction(Func<ScenarioRuntimeStatus> action)
        {
            try
            {
                action?.Invoke();
                OnSessionStateChanged();
            }
            catch (Exception exception)
            {
                ShowHostError(exception);
            }
        }

        private void ToggleNativeBreakpoint()
        {
            if (session == null || !TryParseNumber(nativeBreakpointInput.text, out var value) ||
                value <= 0 || value > uint.MaxValue)
            {
                debugBreakpointText.text = "Enter a decimal or 0x hexadecimal native ID.";
                debugBreakpointText.color = ErrorColor;
                return;
            }
            if (session.NativeBreakpoints.Contains(value))
            {
                session.RemoveNativeBreakpoint(value);
            }
            else
            {
                session.AddNativeBreakpoint(value);
            }
            RenderDebugState();
        }

        private void ToggleCurrentSourceBreakpoint()
        {
            var offset = session?.CaptureDebugSnapshot()?.location?.sourceOffset ?? -1;
            if (offset < 0)
            {
                return;
            }
            if (session.SourceOffsetBreakpoints.Contains(offset))
            {
                session.RemoveSourceOffsetBreakpoint(offset);
            }
            else
            {
                session.AddSourceOffsetBreakpoint(offset);
            }
            RenderDebugState();
        }

        private void ToggleTokenBreakpoint()
        {
            if (session == null)
            {
                return;
            }
            session.SetBreakOnScriptCall(!session.BreakOnScriptCall);
            RenderDebugState();
        }

        private void ToggleErrorBreakpoint()
        {
            if (session == null)
            {
                return;
            }
            session.SetBreakOnError(!session.BreakOnError);
            RenderDebugState();
        }

        private void RenderDebugState()
        {
            if (session?.Runtime == null)
            {
                return;
            }
            var snapshot = session.CaptureDebugSnapshot();
            var location = snapshot.location;
            var identity = location == null
                ? "NO CURRENT OPERATION"
                : location.functionId == 0
                    ? location.operation
                    : $"#{location.functionId} {location.function}";
            debugLocationText.text =
                $"{snapshot.status.ToUpperInvariant()}  {snapshot.pause?.reason.ToString().ToUpperInvariant() ?? "OBSERVE"}\n" +
                (location == null
                    ? identity
                    : $"step={location.step} depth={location.tokenDepth}  object={location.objectIndex} " +
                      $"{location.block}@0x{location.sourceOffset:x}  {identity}");
            debugLocationText.color = snapshot.status == "debugpaused" ? WarningColor : MutedColor;

            if (session.TryResolveCurrentSource(out var source))
            {
                debugSourceTitle.text =
                    $"{source.identity}  LINE {source.lineNumber}  OFFSET 0x{source.sourceOffset:x}";
                debugSourceText.text = HighlightCurrentSource(source.context);
                debugSourceText.color = InkColor;
            }
            else
            {
                debugSourceTitle.text = "READABLE SOURCE MAPPING NOT AVAILABLE";
                debugSourceText.text = location == null
                    ? "No active instruction."
                    : $"IR: {location.operation}  offsets=[{string.Join(",", location.sourceOffsets)}]";
                debugSourceText.color = WarningColor;
            }

            var locals = snapshot.locals.Length == 0
                ? "none"
                : string.Join("  ", snapshot.locals.Select(FormatSlot));
            var nonzeroGlobals = snapshot.globals.Where(value => value.value != 0).Take(12).ToArray();
            var globals = nonzeroGlobals.Length == 0
                ? $"all {snapshot.globals.Length} zero"
                : string.Join("  ", nonzeroGlobals.Select(FormatSlot));
            var stack = snapshot.callStack.Length == 0
                ? "root"
                : string.Join(" <- ", snapshot.callStack.Select(frame =>
                    $"o{frame.objectIndex}:{frame.block}@0x{frame.dispatchSourceOffset:x}"));
            var dynamicNative = session.Trace
                .Where(value => value.kind == "instruction" && value.functionId > 0)
                .Select(value => value.functionId)
                .Distinct()
                .Count();
            var staticNative = staticCoverage?.Commands.Count ?? 0;
            debugStateText.text =
                $"ACC={snapshot.accumulator} (0x{snapshot.accumulator:x8})   COND={snapshot.condition}   " +
                $"STEPS={snapshot.executedSteps}\n" +
                "ARGS  " + string.Join("  ", snapshot.arguments.Select(FormatSlot)) + "\n" +
                "LOCALS  " + locals + "\n" +
                "GLOBALS*  " + globals + "\n" +
                "STACK  " + stack + "\n" +
                "TICKET  " + (snapshot.pendingTicket ?? "none") +
                (string.IsNullOrEmpty(snapshot.error) ? string.Empty : "\nERROR  " + snapshot.error) + "\n" +
                $"COVERAGE  dynamic {dynamicNative}/{staticNative} native IDs  " +
                $"closure={staticCoverage?.ReachableObjectCount ?? 0}" +
                (staticCoverage?.IsTruncated == true ? "+" : string.Empty) + " objects";

            debugBreakpointText.text =
                $"BREAKPOINTS  native [{string.Join(",", session.NativeBreakpoints.OrderBy(v => v))}]  " +
                $"source [{string.Join(",", session.SourceOffsetBreakpoints.OrderBy(v => v).Select(v => "0x" + v.ToString("x")))}]";
            debugBreakpointText.color = MutedColor;
            var canResume = session.CanDebugContinue;
            debugContinueButton.interactable = canResume;
            debugStepButton.interactable = canResume &&
                snapshot.pause?.reason != ScenarioDebugPauseReason.ErrorBreakpoint;
            debugNextButton.interactable = debugStepButton.interactable;
            debugSkipButton.interactable = session.CanSkipCurrentOperation;
            debugSkipButton.GetComponentInChildren<Text>().text =
                session.CanSkipCurrentOperation ? "SKIP ONCE" : "SKIP LOCKED";
            tokenBreakpointButton.GetComponentInChildren<Text>().text =
                session.BreakOnScriptCall ? "TOKEN ON" : "TOKEN OFF";
            errorBreakpointButton.GetComponentInChildren<Text>().text =
                session.BreakOnError ? "ERROR BP ON" : "ERROR BP OFF";
        }

        private static string FormatSlot(ScenarioDebugSlotValue value) =>
            value.domain.Substring(0, 1) + value.slot + "=" + value.value;

        private static string HighlightCurrentSource(string context) =>
            string.Join("\n", (context ?? string.Empty).Split('\n').Select(line =>
                line.StartsWith("> ", StringComparison.Ordinal)
                    ? "<color=#137A52><b>" + line + "</b></color>"
                    : line));

        private static bool TryParseNumber(string text, out long value)
        {
            text = text?.Trim();
            if (text?.StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true)
            {
                return long.TryParse(
                    text.Substring(2),
                    System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out value);
            }
            return long.TryParse(text, out value);
        }

        private void ContinueScenario()
        {
            try
            {
                session?.Continue();
                RenderRunState();
            }
            catch (Exception exception)
            {
                ShowHostError(exception);
            }
        }

        private void RestartScenario()
        {
            try
            {
                session?.Restart();
                exportNotice.text = "RESTARTED FROM CLEAN STATE";
                exportNotice.color = GoodColor;
                RenderRunState();
            }
            catch (Exception exception)
            {
                ShowHostError(exception);
            }
        }

        private void TogglePause()
        {
            if (session == null)
            {
                return;
            }
            session.SetPaused(!session.IsPaused);
            RenderRunState();
        }

        private void Choose(int index)
        {
            try
            {
                session?.Choose(index);
                RenderRunState();
            }
            catch (Exception exception)
            {
                ShowHostError(exception);
            }
        }

        private void RenderRunState()
        {
            if (session?.Runtime == null)
            {
                return;
            }
            var status = session.Runtime.Status;
            runStatus.text = session.IsPaused ? "PAUSED" : status.ToString().ToUpperInvariant();
            runStatus.color = status == ScenarioRuntimeStatus.Faulted
                ? ErrorColor
                : status == ScenarioRuntimeStatus.Completed
                    ? GoodColor
                    : WarningColor;
            pauseButton.interactable = status == ScenarioRuntimeStatus.Suspended && !session.CanChoose;
            pauseButtonText.text = session.IsPaused ? "RESUME" : "PAUSE";
            continueButton.interactable = session.CanContinue && !session.IsPaused;

            if (session.Fault != null)
            {
                RenderFault(session.Fault);
            }
            else if (session.CanChoose)
            {
                RenderChoices();
            }
            else
            {
                choiceRoot.gameObject.SetActive(false);
                speakerText.gameObject.SetActive(true);
                dialogueText.gameObject.SetActive(true);
                ticketText.gameObject.SetActive(true);
                presentationRoot.GetComponent<Image>().color = Color.white;
                speakerText.color = GoodColor;
                var dialogue = session.Presentation.CurrentDialogue;
                speakerText.text = string.IsNullOrWhiteSpace(dialogue?.Speaker)
                    ? "NARRATION"
                    : dialogue.Speaker;
                dialogueText.text = dialogue?.Text ??
                    (status == ScenarioRuntimeStatus.Completed
                        ? "Scenario completed."
                        : "Waiting for scenario presentation...");
                ticketText.text = session.Runtime.PendingTicket == null
                    ? $"steps={session.Runtime.ExecutedSteps}  depth={session.Runtime.TokenCallDepth}"
                    : session.Runtime.PendingTicket +
                        $"  steps={session.Runtime.ExecutedSteps}  depth={session.Runtime.TokenCallDepth}";
            }
            RenderTrace();
        }

        private void RenderChoices()
        {
            speakerText.gameObject.SetActive(false);
            dialogueText.gameObject.SetActive(false);
            ticketText.gameObject.SetActive(false);
            choiceRoot.gameObject.SetActive(true);
            presentationRoot.GetComponent<Image>().color = Color.white;
            ClearChildren(choiceRoot);
            var choices = session.Presentation.CurrentChoices;
            var height = (choiceRoot.rect.height - Mathf.Max(0, choices.Count - 1) * 4f) /
                Mathf.Max(1, choices.Count);
            for (var index = 0; index < choices.Count; index++)
            {
                var selected = index;
                CreateButton(
                    "Choice " + index,
                    choiceRoot,
                    choices[index].Text,
                    0f,
                    1f - ((index + 1) * height + index * 4f) / choiceRoot.rect.height,
                    1f,
                    1f - (index * height + index * 4f) / choiceRoot.rect.height,
                    0f, 0f, 0f, 0f,
                    index == 0,
                    () => Choose(selected));
            }
        }

        private void RenderFault(LovePlusScenarioPlayerFault fault)
        {
            choiceRoot.gameObject.SetActive(false);
            speakerText.gameObject.SetActive(true);
            dialogueText.gameObject.SetActive(true);
            ticketText.gameObject.SetActive(true);
            presentationRoot.GetComponent<Image>().color = Hex("FCEDEF");
            speakerText.text = fault.kind.ToUpperInvariant() +
                (fault.functionId == 0 ? string.Empty : $"  #{fault.functionId} {fault.function}");
            speakerText.color = ErrorColor;
            dialogueText.text = fault.message + "\nargs=[" +
                string.Join(",", fault.arguments ?? Array.Empty<uint>()) + "]";
            ticketText.text =
                $"step={fault.step} object={fault.objectIndex} block={fault.block} offset={fault.sourceOffset} depth={fault.tokenDepth}";
        }

        private void RenderTrace()
        {
            if (session == null)
            {
                traceText.text = string.Empty;
                traceLabel.text = "RECENT INSTRUCTIONS";
                return;
            }
            var instructions = session.Trace
                .Where(entry => entry.kind == "instruction")
                .ToArray();
            traceLabel.text = $"RECENT INSTRUCTIONS  {instructions.Length}";
            traceText.text = string.Join("\n", instructions.TakeLast(8).Select(FormatTraceLine));
        }

        private void OnTraceChanged()
        {
            RenderTrace();
            if (instructionRoot.gameObject.activeSelf)
            {
                RenderAllInstructions(false);
            }
        }

        private void ShowInstructions()
        {
            if (session == null)
            {
                return;
            }
            ShowOnly(instructionRoot);
            RenderAllInstructions(true);
        }

        private void ShowRunView()
        {
            ShowOnly(runRoot);
            RenderRunState();
        }

        private void ShowDebugger()
        {
            if (session == null)
            {
                return;
            }
            ShowOnly(debugRoot);
            RenderDebugState();
        }

        private void SetInstructionFilter(string value)
        {
            instructionFilter = value;
            RenderAllInstructions(false);
        }

        private void RenderAllInstructions(bool scrollToBottom)
        {
            var allInstructions = session?.Trace
                .Where(entry => entry.kind == "instruction")
                .ToArray() ?? Array.Empty<LovePlusScenarioPlayerTraceEntry>();
            var instructions = allInstructions.Where(MatchesInstructionFilter).ToArray();
            instructionCountText.text =
                $"{instructions.Length}/{allInstructions.Length}  {instructionFilter.ToUpperInvariant()}  " +
                $"LIMIT {LovePlusScenarioPlayerSession.MaximumTraceEntries}";
            instructionText.text = string.Join("\n", instructions.Select(FormatTraceLine));
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(instructionText.rectTransform);
            if (scrollToBottom)
            {
                instructionScroll.verticalNormalizedPosition = 0f;
            }
        }

        private bool MatchesInstructionFilter(LovePlusScenarioPlayerTraceEntry entry)
        {
            switch (instructionFilter)
            {
                case "native":
                    return entry.functionId > 0;
                case "flow":
                    return entry.function?.StartsWith("dispatch_", StringComparison.Ordinal) == true ||
                        entry.function?.StartsWith("terminator_", StringComparison.Ordinal) == true;
                case "error":
                    return entry.status == "unimplemented" || entry.status == "faulted";
                default:
                    return true;
            }
        }

        private static string FormatTraceLine(LovePlusScenarioPlayerTraceEntry entry)
        {
            var identity = entry.functionId == 0
                ? entry.function
                : $"#{entry.functionId} {entry.function}";
            var line =
                $"{entry.sequence:0000} step={entry.step} o{entry.objectIndex} " +
                $"{entry.block}@{entry.sourceOffset}  {identity}" +
                (entry.arguments.Length == 0
                    ? string.Empty
                    : " [" + string.Join(",", entry.arguments) + "]") +
                "  " + entry.status.ToUpperInvariant();
            if (entry.status == "unimplemented" || entry.status == "faulted")
            {
                return "<color=#B72D37>" + line + "</color>";
            }
            if (entry.status == "developmentfallback")
            {
                return "<color=#AA6A00>" + line + "</color>";
            }
            if (entry.status == "portable")
            {
                return "<color=#AA6A00>" + line + "</color>";
            }
            if (entry.status == "skipped_once")
            {
                return "<color=#AA6A00>" + line + "</color>";
            }
            return line;
        }

        private static string FormatCoverageLine(LovePlusScenarioCommandCoverage command)
        {
            var line =
                $"#{command.FunctionId}  {command.Name}  x{command.Calls}  " +
                command.Status.ToString().ToUpperInvariant();
            return command.Status == NativeCommandImplementationStatus.Unimplemented
                ? "<color=#B72D37>" + line + "</color>"
                : command.Status == NativeCommandImplementationStatus.Portable
                    ? "<color=#AA6A00>" + line + "</color>"
                : line;
        }

        private void ExportTrace()
        {
            if (session == null)
            {
                return;
            }
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
                Directory.CreateDirectory(directory);
                var stem = "scenario-" + selectedEntry.id.Replace('/', '-') + "-" +
                    DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
                var path = Path.Combine(directory, stem + ".json");
                File.WriteAllText(path, session.ExportTraceJson());
                var golden = session.ExportGoldenTraceJson();
                if (!string.IsNullOrEmpty(golden))
                {
                    File.WriteAllText(Path.Combine(directory, stem + "-golden.json"), golden);
                }
                exportNotice.text = "EXPORTED  " + Path.GetFileName(path);
                exportNotice.color = GoodColor;
                UnityEngine.Debug.Log("LOVEPLUS_SCENARIO_TRACE_EXPORTED: " + path);
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                exportNotice.text = "EXPORT FAILED  " + exception.Message;
                exportNotice.color = ErrorColor;
            }
        }

        private void ShowHostError(Exception exception)
        {
            runStatus.text = "HOST ERROR";
            runStatus.color = ErrorColor;
            presentationRoot.GetComponent<Image>().color = Hex("FCEDEF");
            speakerText.gameObject.SetActive(true);
            dialogueText.gameObject.SetActive(true);
            ticketText.gameObject.SetActive(true);
            choiceRoot.gameObject.SetActive(false);
            speakerText.text = exception.GetType().Name;
            speakerText.color = ErrorColor;
            dialogueText.text = exception.Message;
            ticketText.text = "The player can return to the catalog and load another scenario.";
            UnityEngine.Debug.LogException(exception);
        }

        private void ShowCatalog()
        {
            DisposeSession();
            ShowOnly(catalogRoot);
        }

        private void DisposeSession()
        {
            if (session == null)
            {
                return;
            }
            session.StateChanged -= OnSessionStateChanged;
            session.Dispose();
            session = null;
        }

        private void ShowOnly(RectTransform target)
        {
            catalogRoot.gameObject.SetActive(target == catalogRoot);
            detailRoot.gameObject.SetActive(target == detailRoot);
            runRoot.gameObject.SetActive(target == runRoot);
            instructionRoot.gameObject.SetActive(target == instructionRoot);
            debugRoot.gameObject.SetActive(target == debugRoot);
        }

        private InputField CreateInput(
            string name,
            Transform parent,
            string placeholderValue,
            float minX,
            float minY,
            float maxX,
            float maxY)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, minY, maxX, maxY, 0f, 0f, 0f, 0f);
            var image = AddImage(rect.gameObject, Color.white);
            image.raycastTarget = true;
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.Standard;
            var value = CreateText("Value", rect, string.Empty, 10, InkColor);
            Stretch(value.rectTransform, 7f, 3f, -5f, -3f);
            value.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", rect, placeholderValue, 9, MutedColor);
            Stretch(placeholder.rectTransform, 7f, 3f, -5f, -3f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            return input;
        }

        private void BuildSelector(
            Transform parent,
            string label,
            float bottom,
            UnityEngine.Events.UnityAction previous,
            UnityEngine.Events.UnityAction next,
            out Text value)
        {
            var row = CreateRect(label, parent);
            Anchor(row, 0f, 1f, 1f, 1f, 18f, bottom, -18f, bottom + 42f);
            var labelText = CreateText("Label", row, label, 10, MutedColor, FontStyle.Bold);
            Anchor(labelText.rectTransform, 0f, 0f, 0.25f, 1f, 0f, 0f, 0f, 0f);
            labelText.alignment = TextAnchor.MiddleLeft;
            CreateButton("Previous", row, "<", 0.25f, 0f, 0.39f, 1f, 0f, 0f, -2f, 0f, false, previous);
            var valueBackground = CreateRect("Value Background", row);
            Anchor(valueBackground, 0.4f, 0f, 0.84f, 1f, 0f, 0f, 0f, 0f);
            AddImage(valueBackground.gameObject, Color.white);
            value = CreateText("Value", valueBackground, string.Empty, 12, InkColor, FontStyle.Bold);
            Stretch(value.rectTransform);
            value.alignment = TextAnchor.MiddleCenter;
            CreateButton("Next", row, ">", 0.85f, 0f, 1f, 1f, 2f, 0f, 0f, 0f, false, next);
        }

        private void CreateHeader(
            Transform parent,
            string titleValue,
            string milestoneValue,
            string actionLabel,
            UnityEngine.Events.UnityAction action)
        {
            var header = CreateRect("Header", parent);
            Anchor(header, 0f, 1f, 1f, 1f, 0f, -64f, 0f, 0f);
            AddImage(header.gameObject, HeaderColor);
            var title = CreateText("Title", header, titleValue, 17, Color.white, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0f, 0.68f, 1f, 18f, 3f, 0f, -17f);
            title.alignment = TextAnchor.MiddleLeft;
            var milestone = CreateText("Milestone", header, milestoneValue, 9, Hex("9ED6BD"), FontStyle.Bold);
            Anchor(milestone.rectTransform, 0f, 0f, 0.68f, 1f, 18f, 34f, 0f, -5f);
            milestone.alignment = TextAnchor.MiddleLeft;
            CreateButton("Header Action", header, actionLabel, 0.7f, 0.18f, 1f, 0.82f,
                0f, 0f, -12f, 0f, false, action);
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
            var colors = button.colors;
            colors.normalColor = primary ? HeaderColor : Hex("E0E5E1");
            colors.highlightedColor = primary ? Hex("343C38") : Hex("CED5D0");
            colors.pressedColor = primary ? Hex("111411") : Hex("BAC3BD");
            colors.selectedColor = colors.highlightedColor;
            colors.disabledColor = Hex("C7CBC8");
            button.colors = colors;
            var text = CreateText("Label", rect, label, 10, primary ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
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

        private static Color Hex(string value)
        {
            Color color;
            return ColorUtility.TryParseHtmlString("#" + value, out color) ? color : Color.magenta;
        }
    }
}
