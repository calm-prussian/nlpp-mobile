using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusUiAnimationDebugPage : MonoBehaviour
    {
        private const int RowsPerPage = 7;

        private static readonly Color CanvasColor = Hex("F4F5F2");
        private static readonly Color HeaderColor = Hex("202522");
        private static readonly Color InkColor = Hex("1A1E1C");
        private static readonly Color MutedColor = Hex("626A66");
        private static readonly Color LineColor = Hex("D3D8D4");
        private static readonly Color GoodColor = Hex("137A52");
        private static readonly Color WarningColor = Hex("AA6A00");
        private static readonly Color ErrorColor = Hex("B72D37");

        private readonly Dictionary<string, PaneVisual> panes =
            new Dictionary<string, PaneVisual>(StringComparer.Ordinal);
        private readonly List<Texture2D> loadedTextures = new List<Texture2D>();
        private readonly Dictionary<string, Texture2D> textures =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> missingTextures =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<LovePlusUiAnimationSampleEntry> filteredSamples =
            new List<LovePlusUiAnimationSampleEntry>();

        private Font font;
        private Action close;
        private LovePlusUiAnimationLibrary library;
        private LovePlusUiAnimationAsset asset;
        private LovePlusUiAnimationClock clock;
        private RectTransform catalogRoot;
        private RectTransform viewerRoot;
        private RectTransform catalogList;
        private InputField searchInput;
        private Text catalogStatus;
        private Text catalogPageText;
        private Button catalogPreviousButton;
        private Button catalogNextButton;
        private readonly Button[] filterButtons = new Button[3];
        private CatalogFilter catalogFilter;
        private int catalogPage;
        private int sampleIndex;
        private RectTransform stage;
        private Text sampleText;
        private Text frameText;
        private Text tagText;
        private Text diagnosticText;
        private Text noticeText;
        private Text playLabel;
        private Text loopLabel;
        private Slider timeline;
        private bool changingTimeline;

        public void Initialize(Font uiFont, Action closeAction)
        {
            font = uiFont != null ? uiFont : throw new ArgumentNullException(nameof(uiFont));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            BuildCatalogView();
            BuildViewerView();
            ShowCatalog();
        }

        public void Show(LovePlusContentScanResult scan)
        {
            if (!LovePlusUiAnimationLibrary.TryCreate(scan, out library, out var error))
            {
                catalogStatus.text = "UI ANIMATION DATA UNAVAILABLE  " + error;
                catalogStatus.color = ErrorColor;
                return;
            }
            catalogFilter = CatalogFilter.All;
            catalogPage = 0;
            searchInput.SetTextWithoutNotify(string.Empty);
            ApplyCatalogFilter();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (viewerRoot.gameObject.activeSelf)
                {
                    ShowCatalog();
                }
                else
                {
                    close();
                }
                return;
            }
            if (clock == null || !viewerRoot.gameObject.activeSelf)
            {
                return;
            }
            var previous = clock.Frame;
            clock.Advance(Time.unscaledDeltaTime);
            if (Math.Abs(previous - clock.Frame) > 0.001f)
            {
                ApplyFrame();
            }
        }

        private void OnDestroy() => ClearStage();

        private void BuildCatalogView()
        {
            catalogRoot = CreateRect("UI Animation Catalog", transform);
            Stretch(catalogRoot);
            AddImage(catalogRoot.gameObject, CanvasColor);
            CreateHeader(catalogRoot, "UI ANIMATION CATALOG", "ALL UNPACKED BCLAN",
                "CONTENT", () => close());

            var searchRect = CreateRect("Search", catalogRoot);
            Anchor(searchRect, 0f, 1f, 1f, 1f, 18f, -110f, -18f, -70f);
            searchInput = CreateInput(searchRect, "Search filename, package, tag, or source path");
            searchInput.onValueChanged.AddListener(_ =>
            {
                catalogPage = 0;
                ApplyCatalogFilter();
            });

            var filters = CreateRect("Filters", catalogRoot);
            Anchor(filters, 0f, 1f, 1f, 1f, 18f, -151f, -18f, -116f);
            filterButtons[0] = CreateButton("All", filters, "ALL", 0f, 0.32f, true,
                () => SetCatalogFilter(CatalogFilter.All));
            filterButtons[1] = CreateButton("Ready", filters, "READY", 0.34f, 0.66f, false,
                () => SetCatalogFilter(CatalogFilter.Ready));
            filterButtons[2] = CreateButton("Partial", filters, "PARTIAL", 0.68f, 1f, false,
                () => SetCatalogFilter(CatalogFilter.Partial));

            catalogStatus = CreateText("Catalog Status", catalogRoot,
                "UI ANIMATION DATA NOT LOADED", 9, WarningColor, FontStyle.Bold);
            Anchor(catalogStatus.rectTransform, 0f, 1f, 1f, 1f, 18f, -179f, -18f, -155f);
            catalogStatus.alignment = TextAnchor.MiddleLeft;

            var viewport = CreateRect("Catalog Viewport", catalogRoot);
            Anchor(viewport, 0f, 0f, 1f, 1f, 18f, 62f, -18f, -184f);
            AddImage(viewport.gameObject, Color.white);
            viewport.gameObject.AddComponent<RectMask2D>();
            catalogList = CreateRect("Catalog Rows", viewport);
            Stretch(catalogList);

            var pages = CreateRect("Pages", catalogRoot);
            Anchor(pages, 0f, 0f, 1f, 0f, 18f, 10f, -18f, 52f);
            catalogPreviousButton = CreateButton("Previous Page", pages, "PREV", 0f, 0.25f,
                false, () => ChangeCatalogPage(-1));
            catalogPageText = CreateText("Page", pages, "PAGE 0 / 0", 9, MutedColor,
                FontStyle.Bold);
            Anchor(catalogPageText.rectTransform, 0.27f, 0f, 0.73f, 1f, 0f, 0f, 0f, 0f);
            catalogPageText.alignment = TextAnchor.MiddleCenter;
            catalogNextButton = CreateButton("Next Page", pages, "NEXT", 0.75f, 1f,
                false, () => ChangeCatalogPage(1));
        }

        private void BuildViewerView()
        {
            viewerRoot = CreateRect("UI Animation Viewer", transform);
            Stretch(viewerRoot);
            AddImage(viewerRoot.gameObject, CanvasColor);
            CreateHeader(viewerRoot, "UI ANIMATION PLAYER", "LAYOUT + BCLAN + TEXTURE",
                "CATALOG", ShowCatalog);

            var sampleBar = CreateRect("Selection", viewerRoot);
            Anchor(sampleBar, 0f, 1f, 1f, 1f, 18f, -108f, -18f, -70f);
            CreateButton("Previous", sampleBar, "<", 0f, 0.13f, false, () => ChangeSample(-1));
            sampleText = CreateText("Sample", sampleBar, "NO SELECTION", 10, InkColor,
                FontStyle.Bold);
            Anchor(sampleText.rectTransform, 0.15f, 0f, 0.85f, 1f, 0f, 0f, 0f, 0f);
            sampleText.alignment = TextAnchor.MiddleCenter;
            sampleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            sampleText.verticalOverflow = VerticalWrapMode.Truncate;
            CreateButton("Next", sampleBar, ">", 0.87f, 1f, false, () => ChangeSample(1));

            var viewport = CreateRect("Viewport", viewerRoot);
            Anchor(viewport, 0f, 1f, 1f, 1f, 18f, -356f, -18f, -116f);
            AddImage(viewport.gameObject, Hex("171B19"));
            viewport.gameObject.AddComponent<RectMask2D>();
            stage = CreateRect("TCLYT Stage", viewport);
            stage.anchorMin = stage.anchorMax = new Vector2(0.5f, 0.5f);
            stage.pivot = new Vector2(0.5f, 0.5f);
            stage.anchoredPosition = Vector2.zero;

            frameText = CreateText("Frame", viewerRoot, "FRAME --", 9, InkColor, FontStyle.Bold);
            Anchor(frameText.rectTransform, 0f, 1f, 1f, 1f, 18f, -380f, -18f, -358f);
            frameText.alignment = TextAnchor.MiddleLeft;

            var sliderRoot = CreateRect("Timeline", viewerRoot);
            Anchor(sliderRoot, 0f, 1f, 1f, 1f, 18f, -408f, -18f, -382f);
            timeline = CreateSlider(sliderRoot);
            timeline.onValueChanged.AddListener(value =>
            {
                if (clock == null || changingTimeline)
                {
                    return;
                }
                clock.Seek(value);
                ApplyFrame();
            });

            var transport = CreateRect("Transport", viewerRoot);
            Anchor(transport, 0f, 1f, 1f, 1f, 18f, -452f, -18f, -414f);
            CreateButton("Previous Frame", transport, "|<", 0f, 0.18f, false, () => Step(-1));
            var playButton = CreateButton("Play", transport, "PLAY", 0.2f, 0.48f, true,
                TogglePlay);
            playLabel = playButton.GetComponentInChildren<Text>();
            CreateButton("Next Frame", transport, ">|", 0.5f, 0.68f, false, () => Step(1));
            var loopButton = CreateButton("Loop", transport, "LOOP", 0.7f, 1f, false,
                ToggleLoop);
            loopLabel = loopButton.GetComponentInChildren<Text>();

            tagText = CreateText("Tags", viewerRoot, "TAGS --", 9, GoodColor, FontStyle.Bold);
            Anchor(tagText.rectTransform, 0f, 1f, 1f, 1f, 18f, -480f, -18f, -456f);
            tagText.alignment = TextAnchor.MiddleLeft;
            tagText.horizontalOverflow = HorizontalWrapMode.Wrap;

            diagnosticText = CreateText("Diagnostics", viewerRoot, string.Empty, 8, MutedColor);
            Anchor(diagnosticText.rectTransform, 0f, 0f, 1f, 1f, 18f, 54f, -18f, -482f);
            diagnosticText.alignment = TextAnchor.UpperLeft;
            diagnosticText.horizontalOverflow = HorizontalWrapMode.Wrap;
            diagnosticText.verticalOverflow = VerticalWrapMode.Truncate;

            noticeText = CreateText("Notice", viewerRoot, "NO ANIMATION LOADED", 8,
                WarningColor, FontStyle.Bold);
            Anchor(noticeText.rectTransform, 0f, 0f, 1f, 0f, 18f, 8f, -18f, 50f);
            noticeText.alignment = TextAnchor.MiddleLeft;
            noticeText.horizontalOverflow = HorizontalWrapMode.Wrap;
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
            var subtitle = CreateText("Subtitle", header, subtitleValue, 8, Hex("9ED6BD"),
                FontStyle.Bold);
            Anchor(subtitle.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 34f, 0f, -5f);
            subtitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Header Action", header, actionLabel, 0.72f, 1f, false, action);
        }

        private void ShowCatalog()
        {
            viewerRoot.gameObject.SetActive(false);
            catalogRoot.gameObject.SetActive(true);
        }

        private void SetCatalogFilter(CatalogFilter value)
        {
            catalogFilter = value;
            catalogPage = 0;
            for (var index = 0; index < filterButtons.Length; index++)
            {
                SetButtonSelected(filterButtons[index], index == (int)value);
            }
            ApplyCatalogFilter();
        }

        private void ApplyCatalogFilter()
        {
            filteredSamples.Clear();
            if (library == null)
            {
                RebuildCatalogRows();
                return;
            }
            var terms = (searchInput.text ?? string.Empty)
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var sample in library.Samples)
            {
                var partial = sample.unsupported_tags.Length > 0 ||
                    sample.unsupported_curves.Length > 0;
                if (catalogFilter == CatalogFilter.Ready && partial ||
                    catalogFilter == CatalogFilter.Partial && !partial)
                {
                    continue;
                }
                var searchable = string.Join(" ", new[]
                {
                    sample.display_name, sample.category, sample.source, sample.layout_source,
                    string.Join(" ", sample.tags), string.Join(" ", sample.curves)
                });
                if (terms.All(term => searchable.IndexOf(
                    term, StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    filteredSamples.Add(sample);
                }
            }
            var maximumPage = Math.Max(0, PageCount - 1);
            catalogPage = Math.Min(catalogPage, maximumPage);
            RebuildCatalogRows();
        }

        private int PageCount => Math.Max(1,
            (filteredSamples.Count + RowsPerPage - 1) / RowsPerPage);

        private void RebuildCatalogRows()
        {
            for (var index = catalogList.childCount - 1; index >= 0; index--)
            {
                Destroy(catalogList.GetChild(index).gameObject);
            }
            if (library == null)
            {
                catalogPageText.text = "PAGE 0 / 0";
                SetButtonInteractable(catalogPreviousButton, false);
                SetButtonInteractable(catalogNextButton, false);
                return;
            }
            var start = catalogPage * RowsPerPage;
            var shown = Math.Min(RowsPerPage, Math.Max(0, filteredSamples.Count - start));
            for (var rowIndex = 0; rowIndex < shown; rowIndex++)
            {
                var sample = filteredSamples[start + rowIndex];
                CreateCatalogRow(sample, rowIndex);
            }
            var partialCount = library.Samples.Count(value =>
                value.unsupported_tags.Length > 0 || value.unsupported_curves.Length > 0);
            catalogStatus.text = $"{filteredSamples.Count} / {library.Samples.Count} ANIMATIONS" +
                $"    {partialCount} PARTIAL    {library.Catalog.layout_count} LAYOUTS";
            catalogStatus.color = filteredSamples.Count == 0 ? WarningColor : InkColor;
            catalogPageText.text = $"PAGE {catalogPage + 1} / {PageCount}";
            SetButtonInteractable(catalogPreviousButton, catalogPage > 0);
            SetButtonInteractable(catalogNextButton, catalogPage + 1 < PageCount);
        }

        private void CreateCatalogRow(LovePlusUiAnimationSampleEntry sample, int rowIndex)
        {
            var rowHeight = 1f / RowsPerPage;
            var maxY = 1f - rowIndex * rowHeight;
            var minY = maxY - rowHeight;
            var rect = CreateRect("Animation " + sample.display_name, catalogList);
            Anchor(rect, 0f, minY, 1f, maxY, 0f, 2f, 0f, -2f);
            var image = AddImage(rect.gameObject, rowIndex % 2 == 0 ? Color.white : Hex("F0F2EF"));
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => SelectSample(sample));

            var title = CreateText("Name", rect, sample.display_name, 9, InkColor, FontStyle.Bold);
            Anchor(title.rectTransform, 0f, 0.46f, 0.78f, 1f, 10f, 0f, 0f, -2f);
            title.alignment = TextAnchor.MiddleLeft;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            title.verticalOverflow = VerticalWrapMode.Truncate;
            var source = CreateText("Source", rect, sample.category + "  " + sample.source, 7,
                MutedColor);
            Anchor(source.rectTransform, 0f, 0f, 0.82f, 0.46f, 10f, 2f, 0f, 0f);
            source.alignment = TextAnchor.MiddleLeft;
            source.horizontalOverflow = HorizontalWrapMode.Wrap;
            source.verticalOverflow = VerticalWrapMode.Truncate;
            var partial = sample.unsupported_tags.Length > 0 ||
                sample.unsupported_curves.Length > 0;
            var status = CreateText("Status", rect, partial ? "PARTIAL" : "READY", 8,
                partial ? ErrorColor : GoodColor, FontStyle.Bold);
            Anchor(status.rectTransform, 0.8f, 0f, 1f, 1f, 0f, 0f, -9f, 0f);
            status.alignment = TextAnchor.MiddleRight;
        }

        private void ChangeCatalogPage(int delta)
        {
            catalogPage = Mathf.Clamp(catalogPage + delta, 0, PageCount - 1);
            RebuildCatalogRows();
        }

        private void ChangeSample(int delta)
        {
            if (library == null || library.Samples.Count == 0)
            {
                return;
            }
            sampleIndex = (sampleIndex + delta + library.Samples.Count) % library.Samples.Count;
            SelectSample(library.Samples[sampleIndex]);
        }

        private void SelectSample(LovePlusUiAnimationSampleEntry sample)
        {
            if (!library.TryLoad(sample.id, out asset, out var error))
            {
                catalogStatus.text = "LOAD FAILED  " + error;
                catalogStatus.color = ErrorColor;
                return;
            }
            sampleIndex = Array.IndexOf(library.Catalog.samples, sample);
            clock = new LovePlusUiAnimationClock(asset.Sample.frame_count, asset.Sample.loop);
            clock.Play();
            BuildStage();
            timeline.minValue = 0f;
            timeline.maxValue = Math.Max(0f, clock.FrameCount - 1f);
            sampleText.text = $"{sampleIndex + 1} / {library.Samples.Count}  {asset.Sample.display_name}";
            var unsupported = asset.Sample.unsupported_tags
                .Concat(asset.Sample.unsupported_curves).ToArray();
            tagText.text = "TAGS  " + string.Join("  ", asset.Sample.tags) +
                (unsupported.Length == 0 ? string.Empty : "    UNSUPPORTED  " +
                    string.Join("  ", unsupported));
            tagText.color = unsupported.Length == 0 ? GoodColor : ErrorColor;
            diagnosticText.text =
                $"{asset.Sample.category.ToUpperInvariant()}  " +
                $"{asset.Layout.canvas_width:0}x{asset.Layout.canvas_height:0}  " +
                $"{asset.Sample.pane_count} panes  {asset.Sample.entry_count} entries  " +
                $"{asset.Sample.channel_count} channels\n" +
                $"CURVES  {string.Join(" / ", asset.Sample.curves)}    " +
                $"LAYOUT MATCH  {asset.Sample.layout_match} {asset.Sample.layout_match_score:0.00}\n" +
                $"ANIMATION  {asset.Sample.source}\nLAYOUT  {asset.Sample.layout_source}";
            viewerRoot.gameObject.SetActive(true);
            catalogRoot.gameObject.SetActive(false);
            SetBaseNotice(unsupported);
            ApplyFrame();
        }

        private void BuildStage()
        {
            ClearStage();
            stage.sizeDelta = new Vector2(asset.Layout.canvas_width, asset.Layout.canvas_height);
            var scale = Math.Min(324f / asset.Layout.canvas_width, 232f / asset.Layout.canvas_height);
            stage.localScale = new Vector3(scale, scale, 1f);

            foreach (var pane in asset.Layout.panes)
            {
                var parent = !string.IsNullOrEmpty(pane.parent) &&
                    panes.TryGetValue(pane.parent, out var parentPane)
                    ? parentPane.Rect
                    : stage;
                var rect = CreateRect(pane.name, parent);
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(Math.Max(1f, pane.width), Math.Max(1f, pane.height));
                Graphic graphic = null;
                if (pane.type == "pic1" || pane.type == "wnd1")
                {
                    var raw = rect.gameObject.AddComponent<RawImage>();
                    raw.raycastTarget = false;
                    raw.color = new Color(1f, 1f, 1f, pane.alpha / 255f);
                    graphic = raw;
                    if (!string.IsNullOrEmpty(pane.default_texture))
                    {
                        raw.texture = LoadTexture(pane.default_texture);
                    }
                }
                panes[pane.name] = new PaneVisual(pane, rect, graphic);
            }
        }

        private Texture2D LoadTexture(string fileName)
        {
            if (textures.TryGetValue(fileName, out var texture))
            {
                return texture;
            }
            if (!asset.TryReadTexture(fileName, out var bytes))
            {
                missingTextures.Add(fileName);
                return null;
            }
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            texture.name = fileName;
            texture.wrapMode = TextureWrapMode.Clamp;
            if (!texture.LoadImage(bytes, false))
            {
                Destroy(texture);
                missingTextures.Add(fileName);
                return null;
            }
            textures[fileName] = texture;
            loadedTextures.Add(texture);
            return texture;
        }

        private void ApplyFrame()
        {
            if (asset == null || clock == null)
            {
                return;
            }
            foreach (var pane in panes.Values)
            {
                pane.Reset();
            }
            var errors = new List<string>();
            foreach (var entry in asset.Animation.sections.pai1.entries)
            {
                var targets = entry.target_name == "Material"
                    ? panes.Values.Where(value => string.Equals(
                        value.Data.material?.Trim(), entry.name?.Trim(), StringComparison.Ordinal))
                    : panes.TryGetValue(entry.name, out var pane)
                        ? new[] { pane }
                        : Array.Empty<PaneVisual>();
                foreach (var tag in entry.tags)
                {
                    if (!library.Catalog.supported_tags.Contains(tag.tag))
                    {
                        errors.Add(tag.tag + " " + entry.name);
                        continue;
                    }
                    foreach (var channel in tag.entries)
                    {
                        try
                        {
                            var value = LovePlusUiAnimationEvaluator.Evaluate(channel, clock.Frame);
                            foreach (var target in targets)
                            {
                                ApplyChannel(target, tag.tag, channel.target_name, value);
                            }
                        }
                        catch (Exception exception) when (
                            exception is NotSupportedException || exception is ArgumentException)
                        {
                            errors.Add(tag.tag + "/" + channel.target_name);
                        }
                    }
                }
            }
            changingTimeline = true;
            timeline.value = clock.Frame;
            changingTimeline = false;
            frameText.text = $"FRAME  {clock.Frame:0.0} / {clock.FrameCount - 1}    " +
                $"{(clock.Playing ? "PLAYING" : "PAUSED")}    " +
                $"{(clock.Loop ? "LOOP" : "ONCE")}";
            playLabel.text = clock.Playing ? "PAUSE" : "PLAY";
            loopLabel.text = clock.Loop ? "LOOP ON" : "LOOP OFF";
            if (errors.Count > 0)
            {
                noticeText.text = "UNSUPPORTED CHANNELS  " +
                    string.Join(", ", errors.Distinct().Take(8));
                noticeText.color = ErrorColor;
            }
            else
            {
                SetBaseNotice(Array.Empty<string>());
            }
        }

        private void SetBaseNotice(IReadOnlyCollection<string> unsupported)
        {
            if (unsupported.Count > 0)
            {
                noticeText.text = "PARTIAL PLAYBACK  unsupported: " + string.Join(", ", unsupported);
                noticeText.color = ErrorColor;
            }
            else if (missingTextures.Count > 0)
            {
                noticeText.text = $"PLAYING WITH {missingTextures.Count} UNRESOLVED TEXTURE(S)";
                noticeText.color = WarningColor;
            }
            else
            {
                noticeText.text = "READY  packed layout + BCLAN + PNG dependencies";
                noticeText.color = GoodColor;
            }
        }

        private void ApplyChannel(PaneVisual pane, string tag, string target, float value)
        {
            if (tag == "CLPA")
            {
                var position = pane.Rect.anchoredPosition3D;
                var scale = pane.Rect.localScale;
                var rotation = pane.Rect.localEulerAngles;
                switch (target)
                {
                    case "TranslateX": position.x = value; break;
                    case "TranslateY": position.y = value; break;
                    case "TranslateZ": position.z = value; break;
                    case "RotateZ": rotation.z = value; break;
                    case "ScaleX": scale.x = value; break;
                    case "ScaleY": scale.y = value; break;
                    case "Width": pane.Rect.SetSizeWithCurrentAnchors(
                        RectTransform.Axis.Horizontal, value); break;
                    case "Height": pane.Rect.SetSizeWithCurrentAnchors(
                        RectTransform.Axis.Vertical, value); break;
                    default: throw new NotSupportedException("Unsupported CLPA target: " + target);
                }
                pane.Rect.anchoredPosition3D = position;
                pane.Rect.localScale = scale;
                pane.Rect.localEulerAngles = rotation;
                return;
            }
            if (tag == "CLVI")
            {
                pane.Rect.gameObject.SetActive(value >= 0.5f);
                return;
            }
            if (tag == "CLVC")
            {
                if (pane.Graphic == null || target != "PaneAlpha")
                {
                    throw new NotSupportedException("Unsupported CLVC target: " + target);
                }
                var color = pane.Graphic.color;
                color.a = Mathf.Clamp01(value / 255f);
                pane.Graphic.color = color;
                return;
            }
            if (tag == "CLTP")
            {
                if (!(pane.Graphic is RawImage raw))
                {
                    return;
                }
                var index = Mathf.RoundToInt(value);
                var names = asset.Animation.sections.pai1.textures;
                if (index < 0 || index >= names.Length)
                {
                    throw new ArgumentException("Texture pattern index is out of range.");
                }
                raw.texture = LoadTexture(names[index]);
            }
        }

        private void TogglePlay()
        {
            if (clock == null) return;
            if (clock.Playing) clock.Pause(); else clock.Play();
            ApplyFrame();
        }

        private void ToggleLoop()
        {
            if (clock == null) return;
            clock.Loop = !clock.Loop;
            ApplyFrame();
        }

        private void Step(int delta)
        {
            if (clock == null) return;
            clock.Step(delta);
            ApplyFrame();
        }

        private void ClearStage()
        {
            panes.Clear();
            textures.Clear();
            missingTextures.Clear();
            foreach (var texture in loadedTextures)
            {
                if (texture != null) Destroy(texture);
            }
            loadedTextures.Clear();
            if (stage == null) return;
            for (var index = stage.childCount - 1; index >= 0; index--)
            {
                Destroy(stage.GetChild(index).gameObject);
            }
        }

        private InputField CreateInput(RectTransform parent, string placeholderValue)
        {
            var image = AddImage(parent.gameObject, Color.white);
            image.raycastTarget = true;
            var input = parent.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = InputField.ContentType.Standard;
            var value = CreateText("Text", parent, string.Empty, 9, InkColor);
            Stretch(value.rectTransform, 10f, 3f, -8f, -3f);
            value.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", parent, placeholderValue, 8, MutedColor);
            Stretch(placeholder.rectTransform, 10f, 3f, -8f, -3f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            return input;
        }

        private Slider CreateSlider(RectTransform parent)
        {
            AddImage(parent.gameObject, LineColor);
            var fillArea = CreateRect("Fill Area", parent);
            Anchor(fillArea, 0f, 0f, 1f, 1f, 5f, 5f, -5f, -5f);
            var fill = CreateRect("Fill", fillArea);
            Stretch(fill);
            AddImage(fill.gameObject, GoodColor);
            var handle = CreateRect("Handle", parent);
            handle.sizeDelta = new Vector2(18f, 26f);
            var handleImage = AddImage(handle.gameObject, Color.white);
            var slider = parent.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            return slider;
        }

        private Button CreateButton(
            string name,
            Transform parent,
            string label,
            float minX,
            float maxX,
            bool primary,
            UnityEngine.Events.UnityAction action)
        {
            var rect = CreateRect(name, parent);
            Anchor(rect, minX, 0f, maxX, 1f, 0f, 0f, 0f, 0f);
            var image = AddImage(rect.gameObject, primary ? GoodColor : Color.white);
            image.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(action);
            var text = CreateText("Label", rect, label, label.Length > 7 ? 8 : 10,
                primary ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private void SetButtonSelected(Button button, bool selected)
        {
            var image = button.GetComponent<Image>();
            var label = button.GetComponentInChildren<Text>();
            image.color = selected ? GoodColor : Color.white;
            label.color = selected ? Color.white : InkColor;
        }

        private static void SetButtonInteractable(Button button, bool value)
        {
            button.interactable = value;
            var group = button.GetComponent<CanvasGroup>() ?? button.gameObject.AddComponent<CanvasGroup>();
            group.alpha = value ? 1f : 0.4f;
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
            return text;
        }

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var value = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            value.SetParent(parent, false);
            return value;
        }

        private static Image AddImage(GameObject target, Color color)
        {
            var image = target.AddComponent<Image>();
            image.color = color;
            return image;
        }

        private static void Stretch(RectTransform rect) =>
            Anchor(rect, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 0f);

        private static void Stretch(
            RectTransform rect, float left, float bottom, float right, float top) =>
            Anchor(rect, 0f, 0f, 1f, 1f, left, bottom, right, top);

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

        private static Color Hex(string value)
        {
            ColorUtility.TryParseHtmlString("#" + value, out var color);
            return color;
        }

        private enum CatalogFilter
        {
            All = 0,
            Ready = 1,
            Partial = 2
        }

        private sealed class PaneVisual
        {
            public PaneVisual(LovePlusUiPaneData data, RectTransform rect, Graphic graphic)
            {
                Data = data;
                Rect = rect;
                Graphic = graphic;
            }

            public LovePlusUiPaneData Data { get; }
            public RectTransform Rect { get; }
            public Graphic Graphic { get; }

            public void Reset()
            {
                Rect.gameObject.SetActive(Data.visible);
                Rect.anchoredPosition3D = new Vector3(Data.x, Data.y, Data.z);
                Rect.localEulerAngles = new Vector3(0f, 0f, Data.rotation_z);
                Rect.localScale = new Vector3(Data.scale_x, Data.scale_y, 1f);
                Rect.sizeDelta = new Vector2(Math.Max(1f, Data.width), Math.Max(1f, Data.height));
                if (Graphic != null)
                {
                    var color = Graphic.color;
                    color.r = color.g = color.b = 1f;
                    color.a = Data.alpha / 255f;
                    Graphic.color = color;
                }
            }
        }
    }
}
