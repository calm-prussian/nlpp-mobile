using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace LovePlus.Demo
{
    /// <summary>
    /// Full-screen DVD film player for Shared Inventory Category 1 items 30..35.
    /// Plays hardware-decoded .mp4 clips transcoded from .moflex via UnityEngine.Video.VideoPlayer
    /// when installed under &lt;contentRoot&gt;/movies/, and transparently falls back to the retail 3DS
    /// 0x6ccf08 -&gt; 0x3611cc cinema soundtrack &amp; DVD jacket screening when no external .mp4 is present.
    /// </summary>
    public sealed class LovePlusMediaVideoPlayerUi : MonoBehaviour
    {
        [Serializable]
        public sealed class MovieIndexDocument
        {
            public string schema;
            public int count;
            public MovieIndexEntry[] entries;
        }

        [Serializable]
        public sealed class MovieIndexEntry
        {
            public string id;
            public int? item;
            public string file;
            public long bytes;
            public string sha256;
        }

        private Font font;
        private LovePlusLoverMediaPlayback mediaPlayback;
        private int itemId;
        private Action onClosed;

        private VideoPlayer videoPlayer;
        private AudioSource videoAudioSource;
        private RenderTexture videoRenderTexture;
        private Texture2D jacketTexture;

        private RawImage screenImage;
        private AspectRatioFitter screenAspect;
        private Text statusLabel;
        private Text timeLabel;
        private Text playPauseButtonLabel;
        private RectTransform progressFill;

        private bool usingExternalVideo;
        private bool isPaused;
        private float fallbackElapsed;
        private float fallbackDuration = LovePlusLoverMediaPlayback.OriginalFilmPreviewDurationSeconds;
        private bool closed;

        public bool IsUsingExternalVideo => usingExternalVideo;
        public bool IsPaused => isPaused;
        public int ItemId => itemId;
        public string ResolvedVideoPath { get; private set; }

        public static string ResolveMovieFilePath(int item, params string[] extraCandidateRoots)
        {
            if (!LovePlusLoverMediaPlayback.IsFilm(item))
                return null;

            var logicalId = LovePlusLoverMediaPlayback.FilmLogicalId(item);
            var filmIdx = LovePlusLoverMediaPlayback.FilmIndex(item);
            var roots = new List<string>();

            if (extraCandidateRoots != null)
            {
                foreach (var r in extraCandidateRoots)
                    AddCandidateRoot(roots, r);
            }

            AddCandidateRoot(roots, LovePlusResources.RomRoot);
            AddCandidateRoot(roots, LovePlusExternalContentRoot.DefaultPath);
            AddCandidateRoot(roots, Application.persistentDataPath);

            foreach (var root in roots)
            {
                var moviesDir = Path.Combine(root, "movies");
                if (!Directory.Exists(moviesDir))
                    continue;

                var indexPath = Path.Combine(moviesDir, "index.json");
                if (File.Exists(indexPath))
                {
                    try
                    {
                        var doc = JsonConvert.DeserializeObject<MovieIndexDocument>(File.ReadAllText(indexPath));
                        if (doc?.entries != null)
                        {
                            foreach (var entry in doc.entries)
                            {
                                if (entry == null || string.IsNullOrWhiteSpace(entry.file))
                                    continue;
                                var match = (entry.item.HasValue && entry.item.Value == item) ||
                                            string.Equals(entry.id, logicalId, StringComparison.OrdinalIgnoreCase);
                                if (!match)
                                    continue;
                                var fileName = Path.GetFileName(entry.file);
                                if (fileName != entry.file)
                                    continue;
                                var indexedPath = Path.Combine(moviesDir, fileName);
                                if (File.Exists(indexedPath))
                                    return Path.GetFullPath(indexedPath);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning("[LovePlusMediaVideoPlayerUi] Failed to parse movies/index.json: " + ex.Message);
                    }
                }

                foreach (var candidateName in new[]
                {
                    $"{logicalId}.mp4",
                    $"movie_{filmIdx:D2}.mp4",
                    $"film_{filmIdx:D2}.mp4",
                    $"rgba8_dvd_{filmIdx:D3}.mp4",
                })
                {
                    var direct = Path.Combine(moviesDir, candidateName);
                    if (File.Exists(direct))
                        return Path.GetFullPath(direct);
                }
            }

            return null;
        }

        private static void AddCandidateRoot(List<string> roots, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
                return;
            try
            {
                var full = Path.GetFullPath(candidate);
                if (!roots.Contains(full))
                    roots.Add(full);
                var romSub = Path.Combine(full, "rom");
                if (Directory.Exists(romSub) && !roots.Contains(romSub))
                    roots.Add(romSub);
            }
            catch
            {
                // Ignore malformed path overrides.
            }
        }

        public static LovePlusMediaVideoPlayerUi Show(
            Transform parent,
            Font uiFont,
            LovePlusLoverMediaPlayback playback,
            int item,
            string title,
            string description,
            string artworkKey,
            Action closedCallback = null,
            string explicitVideoPath = null)
        {
            if (parent == null) throw new ArgumentNullException(nameof(parent));
            if (playback == null) throw new ArgumentNullException(nameof(playback));
            LovePlusLoverMediaPlayback.FilmIndex(item);

            var host = new GameObject("Lover Media Video Player", typeof(RectTransform), typeof(Image), typeof(LovePlusMediaVideoPlayerUi));
            var rootRect = (RectTransform)host.transform;
            rootRect.SetParent(parent, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.SetAsLastSibling();

            var backdrop = host.GetComponent<Image>();
            backdrop.color = new Color32(12, 12, 18, 246);
            backdrop.raycastTarget = true;

            var ui = host.GetComponent<LovePlusMediaVideoPlayerUi>();
            ui.Initialize(uiFont, playback, item, title, description, artworkKey, closedCallback, explicitVideoPath);
            return ui;
        }

        private void Initialize(
            Font uiFont,
            LovePlusLoverMediaPlayback playback,
            int item,
            string title,
            string description,
            string artworkKey,
            Action closedCallback,
            string explicitVideoPath)
        {
            font = uiFont ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            mediaPlayback = playback;
            itemId = item;
            onClosed = closedCallback;

            BuildLayout(title, description);

            ResolvedVideoPath = !string.IsNullOrWhiteSpace(explicitVideoPath) && File.Exists(explicitVideoPath)
                ? Path.GetFullPath(explicitVideoPath)
                : ResolveMovieFilePath(item);

            if (!string.IsNullOrEmpty(ResolvedVideoPath))
            {
                StartExternalVideoPlayback(ResolvedVideoPath, artworkKey);
            }
            else
            {
                StartAuthenticSoundtrackScreening(artworkKey);
            }
        }

        private void BuildLayout(string title, string description)
        {
            var root = (RectTransform)transform;

            var header = CreateRect("Movie Header", root, new Vector2(0, -28), new Vector2(260, 44));
            header.anchorMin = new Vector2(0.5f, 1f);
            header.anchorMax = new Vector2(0.5f, 1f);
            AddLabel(header, "Movie Title", string.IsNullOrWhiteSpace(title) ? "DVD 放映室" : title,
                new Vector2(0, 8), new Vector2(252, 24), 15, new Color32(245, 242, 235, 255), TextAnchor.MiddleCenter);
            statusLabel = AddLabel(header, "Movie Mode Badge", "",
                new Vector2(0, -11), new Vector2(252, 16), 10, new Color32(182, 194, 214, 255), TextAnchor.MiddleCenter);

            var frame = CreateRect("Movie Screen Frame", root, new Vector2(0, 26), new Vector2(256, 176));
            var frameBg = frame.gameObject.AddComponent<Image>();
            frameBg.color = new Color32(4, 4, 8, 255);
            frameBg.raycastTarget = false;

            var screenContainer = CreateRect("Movie Screen Viewport", frame, Vector2.zero, new Vector2(248, 168));
            screenContainer.anchorMin = Vector2.zero;
            screenContainer.anchorMax = Vector2.one;
            screenContainer.offsetMin = new Vector2(4, 4);
            screenContainer.offsetMax = new Vector2(-4, -4);

            var screenObj = CreateRect("Movie Screen Surface", screenContainer, Vector2.zero, Vector2.zero);
            screenObj.anchorMin = Vector2.zero;
            screenObj.anchorMax = Vector2.one;
            screenObj.offsetMin = Vector2.zero;
            screenObj.offsetMax = Vector2.zero;
            screenImage = screenObj.gameObject.AddComponent<RawImage>();
            screenImage.color = Color.white;
            screenImage.raycastTarget = false;
            screenAspect = screenObj.gameObject.AddComponent<AspectRatioFitter>();
            screenAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            screenAspect.aspectRatio = 400f / 240f;

            if (!string.IsNullOrWhiteSpace(description))
            {
                AddLabel(root, "Movie Description", description,
                    new Vector2(0, -84), new Vector2(248, 42), 11, new Color32(216, 216, 224, 255), TextAnchor.MiddleCenter);
            }

            var progressTrack = CreateRect("Movie Progress Track", root, new Vector2(0, -118), new Vector2(236, 6));
            var trackImg = progressTrack.gameObject.AddComponent<Image>();
            trackImg.color = new Color32(58, 62, 76, 255);
            trackImg.raycastTarget = false;

            progressFill = CreateRect("Movie Progress Fill", progressTrack, Vector2.zero, Vector2.zero);
            progressFill.anchorMin = Vector2.zero;
            progressFill.anchorMax = new Vector2(0f, 1f);
            progressFill.offsetMin = Vector2.zero;
            progressFill.offsetMax = Vector2.zero;
            var fillImg = progressFill.gameObject.AddComponent<Image>();
            fillImg.color = new Color32(238, 128, 162, 255);
            fillImg.raycastTarget = false;

            timeLabel = AddLabel(root, "Movie Time Label", "00:00 / 00:30",
                new Vector2(0, -133), new Vector2(236, 16), 10, new Color32(190, 196, 208, 255), TextAnchor.MiddleCenter);

            var controls = CreateRect("Movie Transport Controls", root, new Vector2(0, -166), new Vector2(252, 34));
            var playBtn = CreateTransportButton(controls, "Movie Play Pause Button", "暂停", new Vector2(-80, 0), new Vector2(74, 28), TogglePlayPause);
            playPauseButtonLabel = playBtn.GetComponentInChildren<Text>();
            CreateTransportButton(controls, "Movie Replay Button", "重播", new Vector2(0, 0), new Vector2(74, 28), Replay);
            CreateTransportButton(controls, "Movie Close Button", "返回", new Vector2(80, 0), new Vector2(74, 28), Close);
        }

        private void StartExternalVideoPlayback(string path, string artworkKey)
        {
            try
            {
                mediaPlayback.PauseBackgroundMusicForExternalVideo(itemId);
                usingExternalVideo = true;
                isPaused = false;
                statusLabel.text = "影片播放（VideoPlayer）";

                videoRenderTexture = new RenderTexture(640, 384, 0, RenderTextureFormat.ARGB32)
                {
                    name = "LovePlusMovieRT_" + itemId
                };
                videoRenderTexture.Create();
                screenImage.texture = videoRenderTexture;

                videoAudioSource = gameObject.AddComponent<AudioSource>();
                videoAudioSource.playOnAwake = false;
                videoAudioSource.spatialBlend = 0f;

                videoPlayer = gameObject.AddComponent<VideoPlayer>();
                videoPlayer.playOnAwake = false;
                videoPlayer.source = VideoSource.Url;
                videoPlayer.url = new Uri(path).AbsoluteUri;
                videoPlayer.renderMode = VideoRenderMode.RenderTexture;
                videoPlayer.targetTexture = videoRenderTexture;
                videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                videoPlayer.SetTargetAudioSource(0, videoAudioSource);
                videoPlayer.isLooping = false;
                videoPlayer.skipOnDrop = true;

                videoPlayer.prepareCompleted += OnVideoPrepared;
                videoPlayer.loopPointReached += OnVideoLoopPointReached;
                videoPlayer.errorReceived += (_, message) =>
                {
                    Debug.LogWarning("[LovePlusMediaVideoPlayerUi] VideoPlayer decode error, falling back to authentic soundtrack screening: " + message);
                    FallbackFromFailedExternalVideo(artworkKey);
                };

                if (Application.isPlaying)
                    videoPlayer.Prepare();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[LovePlusMediaVideoPlayerUi] VideoPlayer setup failed, falling back: " + ex.Message);
                FallbackFromFailedExternalVideo(artworkKey);
            }
        }

        private void OnVideoPrepared(VideoPlayer source)
        {
            if (closed || source == null) return;
            var w = source.width > 0 ? (int)source.width : 400;
            var h = source.height > 0 ? (int)source.height : 240;
            if (screenAspect != null && h > 0)
                screenAspect.aspectRatio = (float)w / h;

            if (videoRenderTexture == null || videoRenderTexture.width != w || videoRenderTexture.height != h)
            {
                ReleaseRenderTexture();
                videoRenderTexture = new RenderTexture(Mathf.Clamp(w, 64, 1920), Mathf.Clamp(h, 64, 1920), 0, RenderTextureFormat.ARGB32)
                {
                    name = "LovePlusMovieRT_" + itemId
                };
                videoRenderTexture.Create();
                source.targetTexture = videoRenderTexture;
                if (screenImage != null)
                    screenImage.texture = videoRenderTexture;
            }

            if (!isPaused)
                source.Play();
        }

        private void OnVideoLoopPointReached(VideoPlayer source)
        {
            if (closed) return;
            isPaused = true;
            if (playPauseButtonLabel != null)
                playPauseButtonLabel.text = "播放";
            UpdateProgressUi(1f, (float)source.length, (float)source.length);
        }

        private void FallbackFromFailedExternalVideo(string artworkKey)
        {
            ReleaseExternalVideoComponents();
            mediaPlayback?.Stop();
            StartAuthenticSoundtrackScreening(artworkKey);
        }

        private void StartAuthenticSoundtrackScreening(string artworkKey)
        {
            usingExternalVideo = false;
            isPaused = false;
            fallbackElapsed = 0f;
            fallbackDuration = LovePlusLoverMediaPlayback.OriginalFilmPreviewDurationSeconds;
            statusLabel.text = "原版配乐海报鉴赏";

            mediaPlayback.PlayFilmAudio(itemId);
            TryLoadDvdJacket(artworkKey);
            UpdateProgressUi(0f, 0f, fallbackDuration);
        }

        private void TryLoadDvdJacket(string artworkKey)
        {
            if (string.IsNullOrWhiteSpace(artworkKey) || screenImage == null)
                return;
            try
            {
                var root = LovePlusResources.RomRoot ?? LovePlusExternalContentRoot.DefaultPath;
                var bytes = LovePlusInventoryPanelUi.ReadPicture(root, artworkKey);
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
                {
                    name = "LovePlusMovieJacket_" + itemId,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                if (!tex.LoadImage(bytes, markNonReadable: true))
                {
                    DestroyUnityObject(tex);
                    return;
                }
                jacketTexture = tex;
                screenImage.texture = jacketTexture;
                if (screenAspect != null && tex.height > 0)
                    screenAspect.aspectRatio = (float)tex.width / tex.height;
            }
            catch
            {
                // Jacket artwork is optional in headless unit environments without ROM packs.
                if (screenImage != null)
                    screenImage.color = new Color32(36, 38, 52, 255);
            }
        }

        private void Update()
        {
            if (closed) return;

            if (usingExternalVideo && videoPlayer != null)
            {
                var length = videoPlayer.length > 0.01 ? (float)videoPlayer.length : 0f;
                var current = (float)videoPlayer.time;
                var ratio = length > 0f ? Mathf.Clamp01(current / length) : 0f;
                UpdateProgressUi(ratio, current, length);
                return;
            }

            if (!isPaused)
            {
                fallbackElapsed += Time.unscaledDeltaTime;
                if (fallbackElapsed >= fallbackDuration)
                {
                    // Matches original 0x335288 30,000ms auto-stop preview window.
                    fallbackElapsed = fallbackDuration;
                    isPaused = true;
                    mediaPlayback?.Stop();
                    if (playPauseButtonLabel != null)
                        playPauseButtonLabel.text = "播放";
                }
                var ratio = fallbackDuration > 0f ? Mathf.Clamp01(fallbackElapsed / fallbackDuration) : 1f;
                UpdateProgressUi(ratio, fallbackElapsed, fallbackDuration);
            }
        }

        public void TogglePlayPause()
        {
            if (closed) return;
            if (usingExternalVideo && videoPlayer != null)
            {
                if (isPaused)
                {
                    isPaused = false;
                    if (Application.isPlaying)
                        videoPlayer.Play();
                    if (playPauseButtonLabel != null)
                        playPauseButtonLabel.text = "暂停";
                }
                else
                {
                    isPaused = true;
                    if (Application.isPlaying)
                        videoPlayer.Pause();
                    if (playPauseButtonLabel != null)
                        playPauseButtonLabel.text = "播放";
                }
                return;
            }

            if (isPaused)
            {
                if (fallbackElapsed >= fallbackDuration)
                    fallbackElapsed = 0f;
                isPaused = false;
                if (mediaPlayback != null && !mediaPlayback.PlayingItem.HasValue)
                    mediaPlayback.PlayFilmAudio(itemId);
                if (playPauseButtonLabel != null)
                    playPauseButtonLabel.text = "暂停";
            }
            else
            {
                isPaused = true;
                mediaPlayback?.Stop();
                if (playPauseButtonLabel != null)
                    playPauseButtonLabel.text = "播放";
            }
        }

        public void Replay()
        {
            if (closed) return;
            isPaused = false;
            if (playPauseButtonLabel != null)
                playPauseButtonLabel.text = "暂停";

            if (usingExternalVideo && videoPlayer != null)
            {
                videoPlayer.time = 0;
                if (Application.isPlaying)
                    videoPlayer.Play();
                UpdateProgressUi(0f, 0f, (float)videoPlayer.length);
                return;
            }

            fallbackElapsed = 0f;
            mediaPlayback?.Stop();
            mediaPlayback?.PlayFilmAudio(itemId);
            UpdateProgressUi(0f, 0f, fallbackDuration);
        }

        public void Close()
        {
            if (closed) return;
            closed = true;

            ReleaseExternalVideoComponents();
            if (jacketTexture != null)
            {
                DestroyUnityObject(jacketTexture);
                jacketTexture = null;
            }

            mediaPlayback?.Stop();
            mediaPlayback = null;

            var cb = onClosed;
            onClosed = null;

            if (gameObject != null)
            {
                gameObject.SetActive(false);
                DestroyUnityObject(gameObject);
            }

            cb?.Invoke();
        }

        private void OnDestroy()
        {
            if (!closed)
                Close();
        }

        private void ReleaseExternalVideoComponents()
        {
            if (videoPlayer != null)
            {
                try
                {
                    if (videoPlayer.isPlaying)
                        videoPlayer.Stop();
                }
                catch { }
                videoPlayer.targetTexture = null;
                DestroyUnityObject(videoPlayer);
                videoPlayer = null;
            }

            if (videoAudioSource != null)
            {
                try { videoAudioSource.Stop(); } catch { }
                DestroyUnityObject(videoAudioSource);
                videoAudioSource = null;
            }

            ReleaseRenderTexture();
        }

        private void ReleaseRenderTexture()
        {
            if (videoRenderTexture == null) return;
            if (screenImage != null && ReferenceEquals(screenImage.texture, videoRenderTexture))
                screenImage.texture = null;
            videoRenderTexture.Release();
            DestroyUnityObject(videoRenderTexture);
            videoRenderTexture = null;
        }

        private void UpdateProgressUi(float ratio, float currentSeconds, float totalSeconds)
        {
            if (progressFill != null)
                progressFill.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
            if (timeLabel != null)
                timeLabel.text = $"{FormatTime(currentSeconds)} / {FormatTime(totalSeconds)}";
        }

        private static string FormatTime(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds < 0f)
                seconds = 0f;
            var total = Mathf.FloorToInt(seconds);
            return $"{total / 60:D2}:{total % 60:D2}";
        }

        private static RectTransform CreateRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private Text AddLabel(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor anchor)
        {
            var text = CreateRect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = value;
            text.fontSize = fontSize;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            text.raycastTarget = false;
            return text;
        }

        private Button CreateTransportButton(Transform parent, string name, string label, Vector2 position, Vector2 size, Action onClick)
        {
            var rect = CreateRect(name, parent, position, size);
            var bg = rect.gameObject.AddComponent<Image>();
            bg.color = new Color32(46, 50, 66, 240);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            button.onClick.AddListener(() => onClick?.Invoke());
            AddLabel(rect, "Label", label, Vector2.zero, size, 12, new Color32(244, 244, 248, 255), TextAnchor.MiddleCenter);
            return button;
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
