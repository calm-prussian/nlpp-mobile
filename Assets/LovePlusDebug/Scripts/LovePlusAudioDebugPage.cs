using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Debugging
{
    [DisallowMultipleComponent]
    public sealed class LovePlusAudioDebugPage : MonoBehaviour
    {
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
        private LovePlusAudioContentLibrary library;
        private LovePlusAudioDebugPlayback playback;
        private RectTransform catalogRoot;
        private RectTransform detailRoot;
        private InputField searchInput;
        private Text catalogStatus;
        private RectTransform catalogList;
        private ScrollRect catalogScroll;
        private readonly Button[] filterButtons = new Button[5];
        private string activeFilter = "ALL";
        private LovePlusAudioCatalogItem currentItem;
        private Text detailTitle;
        private Text playbackStatus;
        private Slider progressSlider;
        private Text progressText;
        private Button pauseButton;
        private Toggle loopToggle;
        private Slider volumeSlider;
        private Text volumeText;
        private Text diagnosticText;
        private RectTransform diagnosticContent;
        private Text noticeText;

        public void Initialize(Font uiFont, Action closeAction)
        {
            font = uiFont != null ? uiFont : throw new ArgumentNullException(nameof(uiFont));
            close = closeAction ?? throw new ArgumentNullException(nameof(closeAction));
            playback = gameObject.AddComponent<LovePlusAudioDebugPlayback>();
            playback.StateChanged += RefreshPlaybackState;
            playback.LogAdded += HandleLog;
            BuildCatalogView();
            BuildDetailView();
            ShowCatalog();
        }

        public void Show(LovePlusContentScanResult scan)
        {
            playback.Stop("page_refresh");
            currentItem = null;
            if (!LovePlusAudioContentLibrary.TryCreate(scan, out library, out var error))
            {
                catalogStatus.text = "AUDIO DATA UNAVAILABLE  " + error;
                catalogStatus.color = ErrorColor;
                ClearChildren(catalogList);
                return;
            }
            playback.Initialize(library);
            activeFilter = "ALL";
            RefreshFilterButtons();
            searchInput.text = string.Empty;
            RenderCatalog(string.Empty);
            ShowCatalog();
        }

        private void Update()
        {
            if (detailRoot != null && detailRoot.gameObject.activeSelf)
            {
                RefreshProgress();
            }
            if (!Input.GetKeyDown(KeyCode.Escape))
            {
                return;
            }
            if (detailRoot != null && detailRoot.gameObject.activeSelf)
            {
                playback.Stop("android_back_to_catalog");
                ShowCatalog();
            }
            else
            {
                playback.Stop("android_back_to_content");
                close();
            }
        }

        private void BuildCatalogView()
        {
            catalogRoot = CreateRect("Audio Catalog", transform);
            Stretch(catalogRoot);
            AddImage(catalogRoot.gameObject, CanvasColor);
            CreateHeader(catalogRoot, "AUDIO CATALOG", "M5  1774 SELECTORS + SCENE VOICE",
                "CONTENT", ClosePage);

            var searchRect = CreateRect("Search", catalogRoot);
            Anchor(searchRect, 0f, 1f, 1f, 1f, 18f, -111f, -18f, -72f);
            searchInput = CreateInput(
                searchRect, "Search name, selector, bus, archive, status, or scene");
            searchInput.onValueChanged.AddListener(RenderCatalog);

            var filters = CreateRect("Filters", catalogRoot);
            Anchor(filters, 0f, 1f, 1f, 1f, 18f, -151f, -18f, -117f);
            var labels = new[] { "ALL", "BGM", "SE", "ENV", "VOICE" };
            for (var index = 0; index < labels.Length; index++)
            {
                var value = labels[index];
                var min = index / 5f;
                var max = (index + 1) / 5f;
                filterButtons[index] = CreateButton(
                    "Filter " + value, filters, value, min, 0f, max, 1f,
                    index == 0 ? 0f : 2f, 0f, 0f, 0f, index == 0,
                    () => SetFilter(value));
            }

            catalogStatus = CreateText(
                "Catalog Status", catalogRoot, "AUDIO DATA NOT LOADED", 10,
                WarningColor, FontStyle.Bold);
            Anchor(catalogStatus.rectTransform, 0f, 1f, 1f, 1f, 18f, -177f, -18f, -153f);
            catalogStatus.alignment = TextAnchor.MiddleLeft;

            var viewport = CreateRect("Catalog Viewport", catalogRoot);
            Anchor(viewport, 0f, 0f, 1f, 1f, 18f, 12f, -18f, -182f);
            var viewportImage = AddImage(viewport.gameObject, Color.white);
            viewportImage.raycastTarget = true;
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
        }

        private void BuildDetailView()
        {
            detailRoot = CreateRect("Audio Detail", transform);
            Stretch(detailRoot);
            AddImage(detailRoot.gameObject, CanvasColor);
            CreateHeader(detailRoot, "AUDIO PLAYER", "M5  RESOURCE + LIFECYCLE",
                "CATALOG", BackToCatalog);

            detailTitle = CreateText("Item", detailRoot, "NO SELECTION", 12, InkColor, FontStyle.Bold);
            Anchor(detailTitle.rectTransform, 0f, 1f, 1f, 1f, 18f, -100f, -18f, -66f);
            detailTitle.alignment = TextAnchor.MiddleLeft;
            detailTitle.horizontalOverflow = HorizontalWrapMode.Wrap;

            playbackStatus = CreateText("Playback Status", detailRoot, "IDLE", 10,
                MutedColor, FontStyle.Bold);
            Anchor(playbackStatus.rectTransform, 0f, 1f, 1f, 1f, 18f, -126f, -18f, -101f);
            playbackStatus.alignment = TextAnchor.MiddleLeft;

            var progressRow = CreateRect("Progress", detailRoot);
            Anchor(progressRow, 0f, 1f, 1f, 1f, 18f, -165f, -18f, -130f);
            progressSlider = CreateSlider(progressRow, 0f, 0.66f, 0f);
            progressSlider.interactable = false;
            progressSlider.handleRect.gameObject.SetActive(false);
            progressSlider.handleRect = null;
            progressSlider.targetGraphic = null;
            progressText = CreateText("Progress Text", progressRow, "0.00 / 0.00 s", 9,
                MutedColor, FontStyle.Bold);
            Anchor(progressText.rectTransform, 0.68f, 0f, 1f, 1f, 4f, 0f, 0f, 0f);
            progressText.alignment = TextAnchor.MiddleRight;

            var controls = CreateRect("Controls", detailRoot);
            Anchor(controls, 0f, 1f, 1f, 1f, 18f, -209f, -18f, -169f);
            CreateButton("Play", controls, "PLAY", 0f, 0f, 0.24f, 1f,
                0f, 0f, -2f, 0f, true, PlaySelected);
            pauseButton = CreateButton("Pause", controls, "PAUSE", 0.25f, 0f, 0.49f, 1f,
                2f, 0f, -2f, 0f, false, TogglePause);
            CreateButton("Stop", controls, "STOP", 0.5f, 0f, 0.74f, 1f,
                2f, 0f, -2f, 0f, false, () => playback.Stop("user"));
            CreateButton("Export", controls, "EXPORT", 0.75f, 0f, 1f, 1f,
                2f, 0f, 0f, 0f, false, ExportLog);

            var options = CreateRect("Options", detailRoot);
            Anchor(options, 0f, 1f, 1f, 1f, 18f, -253f, -18f, -214f);
            loopToggle = CreateToggle(options, "LOOP", 0f, 0.27f);
            loopToggle.isOn = true;
            loopToggle.onValueChanged.AddListener(playback.SetLoop);
            var volumeLabel = CreateText("Volume Label", options, "VOLUME", 9,
                MutedColor, FontStyle.Bold);
            Anchor(volumeLabel.rectTransform, 0.3f, 0f, 0.48f, 1f, 0f, 0f, 0f, 0f);
            volumeLabel.alignment = TextAnchor.MiddleLeft;
            volumeSlider = CreateSlider(options, 0.48f, 0.86f, 0f);
            volumeSlider.value = 1f;
            volumeSlider.onValueChanged.AddListener(playback.SetVolume);
            volumeText = CreateText("Volume Value", options, "100%", 9,
                InkColor, FontStyle.Bold);
            Anchor(volumeText.rectTransform, 0.87f, 0f, 1f, 1f, 0f, 0f, 0f, 0f);
            volumeText.alignment = TextAnchor.MiddleRight;

            var viewport = CreateRect("Diagnostics Viewport", detailRoot);
            Anchor(viewport, 0f, 0f, 1f, 1f, 18f, 54f, -18f, -260f);
            var viewportImage = AddImage(viewport.gameObject, Color.white);
            viewportImage.raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 34f;
            diagnosticContent = CreateRect("Diagnostic Content", viewport);
            diagnosticContent.anchorMin = new Vector2(0f, 1f);
            diagnosticContent.anchorMax = new Vector2(1f, 1f);
            diagnosticContent.pivot = new Vector2(0.5f, 1f);
            diagnosticContent.anchoredPosition = Vector2.zero;
            diagnosticContent.sizeDelta = new Vector2(-18f, 520f);
            scroll.content = diagnosticContent;
            diagnosticText = CreateText("Diagnostics", diagnosticContent, string.Empty, 9, InkColor);
            Stretch(diagnosticText.rectTransform, 4f, 0f, -4f, 0f);
            diagnosticText.alignment = TextAnchor.UpperLeft;
            diagnosticText.horizontalOverflow = HorizontalWrapMode.Wrap;
            diagnosticText.verticalOverflow = VerticalWrapMode.Overflow;

            noticeText = CreateText("Notice", detailRoot, "Select an item from the catalog", 9,
                MutedColor, FontStyle.Bold);
            Anchor(noticeText.rectTransform, 0f, 0f, 1f, 0f, 18f, 6f, -18f, 48f);
            noticeText.alignment = TextAnchor.MiddleLeft;
            noticeText.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

        private void RenderCatalog(string query)
        {
            if (library == null) return;
            query = (query ?? string.Empty).Trim().ToLowerInvariant();
            var matches = library.Items.Where(item => MatchesFilter(item) && MatchesQuery(item, query))
                .Take(80).ToArray();
            var total = library.Items.Count(item => MatchesFilter(item) && MatchesQuery(item, query));
            ClearChildren(catalogList);
            var y = 0f;
            foreach (var item in matches)
            {
                var row = CreateRect(item.Key, catalogList);
                row.anchorMin = new Vector2(0f, 1f);
                row.anchorMax = new Vector2(1f, 1f);
                row.pivot = new Vector2(0.5f, 1f);
                row.anchoredPosition = new Vector2(0f, -y);
                row.sizeDelta = new Vector2(0f, 61f);
                y += 62f;
                var image = AddImage(row.gameObject, Color.white);
                image.raycastTarget = true;
                var button = row.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                var captured = item;
                button.onClick.AddListener(() => OpenItem(captured));
                var accent = StatusColor(item.ResourceStatus);
                var stripe = CreateRect("Status", row);
                Anchor(stripe, 0f, 0f, 0f, 1f, 0f, 0f, 4f, 0f);
                AddImage(stripe.gameObject, accent);
                var title = CreateText("Name", row, item.Name, 11, InkColor, FontStyle.Bold);
                Anchor(title.rectTransform, 0f, 1f, 0.73f, 1f, 13f, -25f, 0f, -4f);
                title.alignment = TextAnchor.MiddleLeft;
                var badge = CreateText("Bus", row, item.Bus, 9, accent, FontStyle.Bold);
                Anchor(badge.rectTransform, 0.73f, 1f, 1f, 1f, 0f, -25f, -9f, -4f);
                badge.alignment = TextAnchor.MiddleRight;
                var selector = item.Entry == null
                    ? $"scene {item.Voice.script}  voice {item.Voice.voice_id}"
                    : $"{item.Entry.selector} / {item.Entry.selector_hex}  {item.PlaybackStatus}";
                var detail = CreateText("Detail", row, selector, 8, MutedColor);
                Anchor(detail.rectTransform, 0f, 0f, 1f, 1f, 13f, 3f, -9f, -27f);
                detail.alignment = TextAnchor.UpperLeft;
            }
            catalogList.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(1f, y));
            catalogScroll.verticalNormalizedPosition = 1f;
            catalogStatus.text =
                $"{total} MATCHES  SHOWING {matches.Length}  /  {library.Items.Count} TOTAL";
            catalogStatus.color = total > 0 ? GoodColor : WarningColor;
        }

        private bool MatchesFilter(LovePlusAudioCatalogItem item)
        {
            switch (activeFilter)
            {
                case "BGM": return item.Bus == "BGM";
                case "SE": return item.Bus == "SE";
                case "ENV": return item.Bus == "ENV";
                case "VOICE": return item.Bus.Contains("VOICE");
                default: return true;
            }
        }

        private bool MatchesQuery(LovePlusAudioCatalogItem item, string query)
        {
            if (string.IsNullOrEmpty(query)) return true;
            var entryText = item.Entry == null ? string.Empty :
                $"{item.Entry.selector} {item.Entry.selector_hex} {item.Entry.archive_code} " +
                $"{library.ArchiveName(item.Entry)} {item.Entry.sound_index_zero_based}";
            var voiceText = item.Voice == null ? string.Empty :
                $"{item.Voice.voice_id} {item.Voice.scene_id} {item.Voice.script} " +
                $"{item.Voice.speaker} {item.Voice.dialogue}";
            return ($"{item.Name} {item.Bus} {item.Family} {item.PlaybackStatus} " +
                $"{item.SourceKind} {item.ResourceStatus} {entryText} {voiceText}")
                .ToLowerInvariant().Contains(query);
        }

        private void SetFilter(string value)
        {
            activeFilter = value;
            RefreshFilterButtons();
            RenderCatalog(searchInput.text);
        }

        private void RefreshFilterButtons()
        {
            var labels = new[] { "ALL", "BGM", "SE", "ENV", "VOICE" };
            for (var index = 0; index < filterButtons.Length; index++)
            {
                SetButtonSelected(filterButtons[index], labels[index] == activeFilter);
            }
        }

        private void OpenItem(LovePlusAudioCatalogItem item)
        {
            playback.Stop("catalog_selection");
            currentItem = item;
            catalogRoot.gameObject.SetActive(false);
            detailRoot.gameObject.SetActive(true);
            detailTitle.text = $"{item.Name}  /  {item.Bus}  /  {item.ResourceStatus.ToString().ToUpperInvariant()}";
            noticeText.text = item.ResourceDetail;
            noticeText.color = StatusColor(item.ResourceStatus);
            RefreshPlaybackState();
        }

        private void PlaySelected()
        {
            if (currentItem == null) return;
            playback.Play(currentItem);
        }

        private void TogglePause()
        {
            if (playback.State == LovePlusAudioDebugPlaybackState.Paused) playback.Resume();
            else playback.Pause();
        }

        private void RefreshPlaybackState()
        {
            if (playback == null || playbackStatus == null) return;
            playbackStatus.text =
                $"{playback.Phase}  {playback.State.ToString().ToUpperInvariant()}  " +
                $"sources={playback.ActiveSourceCount}" +
                (playback.SelectedVariant >= 0 ? $"  variant={playback.SelectedVariant}" : string.Empty);
            playbackStatus.color = playback.State == LovePlusAudioDebugPlaybackState.Unavailable ||
                playback.State == LovePlusAudioDebugPlaybackState.DecodeFailure
                ? ErrorColor
                : playback.State == LovePlusAudioDebugPlaybackState.Playing
                    ? GoodColor
                    : playback.State == LovePlusAudioDebugPlaybackState.Loading
                        ? WarningColor
                        : MutedColor;
            if (pauseButton != null)
            {
                var label = pauseButton.GetComponentInChildren<Text>();
                if (label != null) label.text = playback.State == LovePlusAudioDebugPlaybackState.Paused
                    ? "RESUME" : "PAUSE";
            }
            if (loopToggle != null && loopToggle.isOn != playback.LoopEnabled)
            {
                loopToggle.SetIsOnWithoutNotify(playback.LoopEnabled);
            }
            if (volumeSlider != null && !Mathf.Approximately(volumeSlider.value, playback.Volume))
            {
                volumeSlider.SetValueWithoutNotify(playback.Volume);
            }
            if (volumeText != null) volumeText.text = Mathf.RoundToInt(playback.Volume * 100) + "%";
            RefreshProgress();
            RefreshDiagnostics();
        }

        private void RefreshProgress()
        {
            if (progressSlider == null) return;
            progressSlider.value = playback.ProgressNormalized;
            var inIntro = playback.IntroDuration > 0 &&
                          playback.PositionSeconds < playback.IntroDuration;
            var duration = inIntro
                ? playback.IntroDuration
                : playback.LoopDuration > 0
                    ? playback.LoopDuration
                    : playback.TotalDuration;
            var position = inIntro
                ? playback.PositionSeconds
                : playback.LoopDuration > 0
                    ? Math.Max(0, playback.PositionSeconds - playback.IntroDuration) %
                      playback.LoopDuration
                    : playback.PositionSeconds;
            progressText.text = $"{position:F2} / {duration:F2} s";
            volumeText.text = Mathf.RoundToInt(playback.Volume * 100) + "%";
        }

        private void RefreshDiagnostics()
        {
            if (currentItem == null || diagnosticText == null) return;
            var builder = new StringBuilder();
            builder.AppendLine("RESOURCE IDENTITY");
            builder.AppendLine($"kind: {currentItem.Kind}");
            builder.AppendLine($"bus/family: {currentItem.Bus} / {currentItem.Family}");
            builder.AppendLine($"status: {currentItem.ResourceStatus}  {currentItem.ResourceDetail}");
            if (currentItem.Entry != null)
            {
                var entry = currentItem.Entry;
                builder.AppendLine($"selector: {entry.selector} / {entry.selector_hex}");
                builder.AppendLine($"archive: {entry.archive_code} / {library.ArchiveName(entry)}");
                builder.AppendLine($"sound index: {entry.sound_index_zero_based}");
                builder.AppendLine($"source/playback: {entry.source_kind} / {entry.playback_status}");
                builder.AppendLine($"archive volume/gain: {entry.archive_volume} / {entry.ArchiveGain:F6}");
                builder.AppendLine($"tracks: {entry.track_count}  original channels: {entry.original_channels}");
                builder.AppendLine($"original rate/duration: {entry.sample_rate} Hz / {entry.original_duration_seconds:F3} s");
                if (entry.variants.Length > 0)
                {
                    builder.AppendLine("scheduler: PORTABLE DEBUG VARIANT PREVIEW");
                    builder.AppendLine("preview rotates four verified variants; stochastic event timing remains labelled by playback status");
                }
                builder.AppendLine();
                var layerGroups = entry.layers.Length > 0
                    ? new[] { new { Label = "fixed", Layers = entry.layers } }
                    : entry.variants.Select(variant => new
                    {
                        Label = $"variant {variant.variant_index} seed {variant.seed}",
                        Layers = variant.layers
                    }).ToArray();
                foreach (var group in layerGroups)
                {
                    builder.AppendLine(group.Label.ToUpperInvariant());
                    foreach (var layer in group.Layers)
                    {
                        builder.AppendLine($"  layer {layer.layer_index}  loop-source={layer.loop_source ?? "none"}");
                        foreach (var asset in layer.assets)
                        {
                            var inspection = library.Inspect(asset);
                            builder.AppendLine($"    {asset.role}  {asset.duration_seconds:F3}s  {FormatBytes(asset.bytes)}  {inspection.Status}");
                            builder.AppendLine($"    {LovePlusAudioContentLibrary.ContentPathFor(asset)}");
                            builder.AppendLine($"    sha256 {asset.sha256}");
                        }
                    }
                }
            }
            else
            {
                var voice = currentItem.Voice;
                var file = library.ResolveVoiceFile(voice);
                builder.AppendLine($"voice id: {voice.voice_id}");
                builder.AppendLine($"scene/script: {voice.scene_id} / {voice.script}");
                builder.AppendLine($"speaker: {voice.speaker}");
                builder.AppendLine($"dialogue: {voice.dialogue}");
                builder.AppendLine($"duration/bytes: {voice.duration_seconds:F3}s / {FormatBytes(voice.bytes)}");
                builder.AppendLine($"path: {LovePlusAudioContentLibrary.ContentPathFor(voice)}");
                builder.AppendLine($"sha256: {voice.sha256}");
                builder.AppendLine($"scan: {file?.Status.ToString() ?? "missing catalog row"}");
            }
            builder.AppendLine();
            builder.AppendLine("LIFECYCLE LOG (LATEST 8)");
            foreach (var log in playback.Logs.TakeLast(8))
            {
                builder.AppendLine($"{log.timestamp_utc}  {log.event_name}  {log.item_name}  {log.detail}");
            }
            diagnosticText.text = builder.ToString();
            var height = Mathf.Max(420f, diagnosticText.preferredHeight + 18f);
            diagnosticContent.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        }

        private void HandleLog(LovePlusAudioDebugLogEntry entry)
        {
            if (noticeText != null)
            {
                noticeText.text = $"{entry.event_name.ToUpperInvariant()}  {entry.item_name}  {entry.detail}";
                noticeText.color = entry.event_name == "unavailable" || entry.event_name == "decode_failure"
                    ? ErrorColor : entry.event_name == "started" ? GoodColor : MutedColor;
            }
            RefreshDiagnostics();
        }

        private void ExportLog()
        {
            try
            {
                var directory = Path.Combine(Application.persistentDataPath, "LovePlusDebugLogs");
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory,
                    "audio-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff") + ".json");
                var payload = new
                {
                    schema = "loveplus-audio-debug-report-v1",
                    exportedAtUtc = DateTime.UtcNow.ToString("O"),
                    contentVersion = "m5-audio-debugger-2026.07.21",
                    selected = currentItem == null ? null : new
                    {
                        key = currentItem.Key,
                        name = currentItem.Name,
                        bus = currentItem.Bus,
                        family = currentItem.Family,
                        playbackStatus = currentItem.PlaybackStatus,
                        resourceStatus = currentItem.ResourceStatus.ToString(),
                        selector = currentItem.Entry?.selector,
                        voiceId = currentItem.Voice?.voice_id
                    },
                    playback = new
                    {
                        state = playback.State.ToString(),
                        phase = playback.Phase,
                        loop = playback.LoopEnabled,
                        volume = playback.Volume,
                        positionSeconds = playback.PositionSeconds,
                        selectedVariant = playback.SelectedVariant,
                        activeSources = playback.ActiveSourceCount
                    },
                    logs = playback.Logs
                };
                File.WriteAllText(path, JsonConvert.SerializeObject(payload, Formatting.Indented) + "\n");
                noticeText.text = "EXPORTED  " + path;
                noticeText.color = GoodColor;
                Debug.Log("LOVEPLUS_AUDIO_DEBUG_EXPORTED: " + path);
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                noticeText.text = "EXPORT FAILED  " + exception.Message;
                noticeText.color = ErrorColor;
            }
        }

        private void BackToCatalog()
        {
            playback.Stop("back_to_catalog");
            ShowCatalog();
        }

        private void ClosePage()
        {
            playback.Stop("back_to_content");
            close();
        }

        private void ShowCatalog()
        {
            detailRoot?.gameObject.SetActive(false);
            catalogRoot.gameObject.SetActive(true);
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
            var subtitle = CreateText("Milestone", header, subtitleValue, 8,
                Hex("9ED6BD"), FontStyle.Bold);
            Anchor(subtitle.rectTransform, 0f, 0f, 0.72f, 1f, 18f, 34f, 0f, -5f);
            subtitle.alignment = TextAnchor.MiddleLeft;
            CreateButton("Header Action", header, actionLabel, 0.72f, 0.18f, 1f, 0.82f,
                0f, 0f, -12f, 0f, false, action);
        }

        private InputField CreateInput(RectTransform parent, string placeholderValue)
        {
            var image = AddImage(parent.gameObject, Color.white);
            image.raycastTarget = true;
            var input = parent.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            var value = CreateText("Text", parent, string.Empty, 10, InkColor);
            Stretch(value.rectTransform, 9f, 3f, -7f, -3f);
            value.alignment = TextAnchor.MiddleLeft;
            var placeholder = CreateText("Placeholder", parent, placeholderValue, 9, MutedColor);
            Stretch(placeholder.rectTransform, 9f, 3f, -7f, -3f);
            placeholder.alignment = TextAnchor.MiddleLeft;
            input.textComponent = value;
            input.placeholder = placeholder;
            return input;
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
            var text = CreateText("Label", rect, label, label.Length > 7 ? 8 : 10,
                primary ? Color.white : InkColor, FontStyle.Bold);
            Stretch(text.rectTransform);
            text.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        private Toggle CreateToggle(
            Transform parent, string label, float minX, float maxX)
        {
            var root = CreateRect(label + " Toggle", parent);
            Anchor(root, minX, 0f, maxX, 1f, 0f, 0f, 0f, 0f);
            var toggle = root.gameObject.AddComponent<Toggle>();
            var box = CreateRect("Box", root);
            Anchor(box, 0f, 0.5f, 0f, 0.5f, 0f, -9f, 18f, 9f);
            var background = AddImage(box.gameObject, Color.white);
            background.raycastTarget = true;
            var check = CreateRect("Check", box);
            Stretch(check, 4f, 4f, -4f, -4f);
            var checkImage = AddImage(check.gameObject, GoodColor);
            toggle.targetGraphic = background;
            toggle.graphic = checkImage;
            var text = CreateText("Label", root, label, 9, InkColor, FontStyle.Bold);
            Anchor(text.rectTransform, 0f, 0f, 1f, 1f, 24f, 0f, 0f, 0f);
            text.alignment = TextAnchor.MiddleLeft;
            return toggle;
        }

        private Slider CreateSlider(Transform parent, float minX, float maxX, float padding)
        {
            var root = CreateRect("Slider", parent);
            Anchor(root, minX, 0f, maxX, 1f, padding, 0f, -padding, 0f);
            var background = CreateRect("Background", root);
            Anchor(background, 0f, 0.5f, 1f, 0.5f, 0f, -2f, 0f, 2f);
            AddImage(background.gameObject, LineColor);
            var fillArea = CreateRect("Fill Area", root);
            Stretch(fillArea, 0f, 8f, 0f, -8f);
            var fill = CreateRect("Fill", fillArea);
            Stretch(fill);
            AddImage(fill.gameObject, GoodColor);
            var handleArea = CreateRect("Handle Area", root);
            Stretch(handleArea, 0f, 5f, 0f, -5f);
            var handle = CreateRect("Handle", handleArea);
            handle.anchorMin = new Vector2(0f, 0.5f);
            handle.anchorMax = new Vector2(0f, 0.5f);
            handle.pivot = new Vector2(0.5f, 0.5f);
            handle.anchoredPosition = Vector2.zero;
            handle.sizeDelta = new Vector2(9f, 9f);
            AddImage(handle.gameObject, HeaderColor);
            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0f;
            return slider;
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

        private static Color StatusColor(LovePlusAudioResourceStatus status)
        {
            switch (status)
            {
                case LovePlusAudioResourceStatus.Available: return GoodColor;
                case LovePlusAudioResourceStatus.Unavailable: return WarningColor;
                default: return ErrorColor;
            }
        }

        private static string FormatBytes(long size) =>
            size >= 1024L * 1024L
                ? (size / (1024d * 1024d)).ToString("0.0", CultureInfo.InvariantCulture) + " MB"
                : size >= 1024L
                    ? (size / 1024d).ToString("0.0", CultureInfo.InvariantCulture) + " KB"
                    : size + " B";

        private static Color Hex(string value)
        {
            return ColorUtility.TryParseHtmlString("#" + value, out var color)
                ? color
                : Color.magenta;
        }
    }
}
