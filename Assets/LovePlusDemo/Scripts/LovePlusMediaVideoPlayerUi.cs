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
    /// Original 3DS Lyt_ItemPop01 DVD preview popup for Shared Inventory Category 1 items 30..35.
    /// Renders the ItemPopupPlus card (216x168), framed Pic_Preview (168x126) + PopupOutline (176x136)
    /// over the visible inventory list with a centered "■ 停止" button underneath.
    /// Plays hardware-decoded .mp4 clips from &lt;contentRoot&gt;/movies/ when supplied, otherwise reproduces
    /// retail 3DS 0x26cd40 -&gt; 0x3611cc (BGM_077..083) + 0x4c7a34 case 8 (rgba8_evg_201..206).
    /// </summary>
    public sealed class LovePlusMediaVideoPlayerUi : MonoBehaviour
    {
        private const string EventBackgroundTextureRoot = "LovePlusDemo/EventBackgroundSprites/";
        private static readonly Rect NativeEventBgUvRect = new Rect(0f, 106f / 256f, 240f / 256f, 150f / 256f);
        private static readonly Vector2 PopupCardPosition = new Vector2(0f, 18f);
        private static readonly Vector2 PopupCardSize = new Vector2(216f, 168f);
        private static readonly Vector2 PreviewSize = new Vector2(168f, 126f);
        private static readonly Vector2 PreviewOutlineSize = new Vector2(176f, 136f);
        private static readonly Vector2 StopButtonPosition = new Vector2(0f, -104f);
        private static readonly Vector2 StopButtonSize = new Vector2(96f, 28f);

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
        private Texture2D ownedFallbackTexture;

        private RawImage screenImage;
        private AspectRatioFitter screenAspect;

        private bool usingExternalVideo;
        private bool isPaused;
        private bool closed;

        public bool IsUsingExternalVideo => usingExternalVideo;
        public bool IsPaused => isPaused;
        public int ItemId => itemId;
        public string ResolvedVideoPath { get; private set; }
        public string PreviewAssetName { get; private set; }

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

            var host = new GameObject("Lover Media Video Player", typeof(RectTransform), typeof(LovePlusMediaVideoPlayerUi));
            var rootRect = (RectTransform)host.transform;
            rootRect.SetParent(parent, false);
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;
            rootRect.SetAsLastSibling();

            var ui = host.GetComponent<LovePlusMediaVideoPlayerUi>();
            ui.Initialize(uiFont, playback, item, artworkKey, closedCallback, explicitVideoPath);
            return ui;
        }

        private void Initialize(
            Font uiFont,
            LovePlusLoverMediaPlayback playback,
            int item,
            string artworkKey,
            Action closedCallback,
            string explicitVideoPath)
        {
            font = uiFont ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            mediaPlayback = playback;
            itemId = item;
            onClosed = closedCallback;
            PreviewAssetName = LovePlusLoverMediaPlayback.FilmPreviewAsset(item);

            BuildPopupLayout();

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

        private void BuildPopupLayout()
        {
            var root = (RectTransform)transform;

            // Full-screen transparent input blocker: keeps the underlying inventory list visible
            // (matching 3DS Lyt_ItemPop01) while preventing clicks on tabs or Back during playback.
            var blockerRect = CreateRect("Movie Input Blocker", root, Vector2.zero, Vector2.zero);
            blockerRect.anchorMin = Vector2.zero;
            blockerRect.anchorMax = Vector2.one;
            blockerRect.offsetMin = Vector2.zero;
            blockerRect.offsetMax = Vector2.zero;
            var hostCanvas = GetComponentInParent<Canvas>();
            if (hostCanvas != null && hostCanvas.rootCanvas != null)
            {
                Canvas.ForceUpdateCanvases();
                var fullScreen = (RectTransform)hostCanvas.rootCanvas.transform;
                if (fullScreen.rect.width > 0f && fullScreen.rect.height > 0f)
                {
                    var min = root.InverseTransformPoint(fullScreen.TransformPoint(fullScreen.rect.min));
                    var max = root.InverseTransformPoint(fullScreen.TransformPoint(fullScreen.rect.max));
                    blockerRect.offsetMin = (Vector2)min - root.rect.min;
                    blockerRect.offsetMax = (Vector2)max - root.rect.max;
                }
            }
            var blockerImage = blockerRect.gameObject.AddComponent<Image>();
            blockerImage.color = Color.clear;
            blockerImage.raycastTarget = true;

            // Original Lyt_ItemPop01 white card (Pic_Popup_01a: 216x168) via shared LovePlusWindowFrame.
            var card = LovePlusWindowFrame.Create(
                root, "Movie Popup Frame", LovePlusWindowStyle.ItemPopupPlus, PopupCardPosition, PopupCardSize);

            // Inner viewport (Pic_Preview: 168x126) with a clean dark backing for letterboxed external video.
            var screenContainer = CreateRect("Movie Screen Viewport", card.transform, Vector2.zero, PreviewSize);
            var screenBg = screenContainer.gameObject.AddComponent<Image>();
            screenBg.color = new Color32(12, 12, 16, 255);
            screenBg.raycastTarget = false;
            screenContainer.gameObject.AddComponent<RectMask2D>();

            var screenObj = CreateRect("Movie Screen Surface", screenContainer, Vector2.zero, Vector2.zero);
            screenObj.anchorMin = Vector2.zero;
            screenObj.anchorMax = Vector2.one;
            screenObj.offsetMin = Vector2.zero;
            screenObj.offsetMax = Vector2.zero;
            screenImage = screenObj.gameObject.AddComponent<RawImage>();
            screenImage.color = Color.white;
            screenImage.raycastTarget = false;

            // Original 3-layer grey picture bezel (Pic_Popup_01b: 176x136) rendered cleanly over Pic_Preview.
            LovePlusWindowFrame.Create(
                card.transform, "Movie Popup Outline", LovePlusWindowStyle.PopupOutline, Vector2.zero, PreviewOutlineSize);

            // Original centered "■ 停 止" button directly underneath the popup card.
            var stopButton = LovePlusMyroomListStyle.TextButton(
                root, font, "Movie Close Button", "停  止", StopButtonPosition, StopButtonSize, Close, fontSize: 13);
            var stopRow = stopButton.transform.parent;
            var labelTransform = stopRow != null ? stopRow.Find("Label") as RectTransform : null;
            if (labelTransform != null)
            {
                labelTransform.anchoredPosition = new Vector2(9f, 0f);
                labelTransform.sizeDelta = new Vector2(StopButtonSize.x - 28f, StopButtonSize.y - 4f);
            }
            if (stopRow != null)
            {
                var squareRect = CreateRect("Stop Icon", stopRow, new Vector2(-24f, 0f), new Vector2(8.5f, 8.5f));
                var squareImage = squareRect.gameObject.AddComponent<Image>();
                squareImage.color = LovePlusMyroomListStyle.Ink;
                squareImage.raycastTarget = false;
                // Keep touch target on top so the icon never intercepts button events.
                stopButton.transform.SetAsLastSibling();
            }
        }

        private void StartExternalVideoPlayback(string path, string artworkKey)
        {
            try
            {
                mediaPlayback.PauseBackgroundMusicForExternalVideo(itemId);
                usingExternalVideo = true;
                isPaused = false;

                videoRenderTexture = new RenderTexture(640, 384, 0, RenderTextureFormat.ARGB32)
                {
                    name = "LovePlusMovieRT_" + itemId
                };
                videoRenderTexture.Create();
                screenImage.texture = videoRenderTexture;
                screenImage.uvRect = new Rect(0f, 0f, 1f, 1f);
                EnsureAspectFitter(400f / 240f);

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
                videoPlayer.isLooping = true;
                videoPlayer.skipOnDrop = true;

                videoPlayer.prepareCompleted += OnVideoPrepared;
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
            if (h > 0)
                EnsureAspectFitter((float)w / h);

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
            RemoveAspectFitter();

            mediaPlayback.PlayFilmAudio(itemId);
            if (!TryLoadOriginalCinemaStill())
                TryLoadDvdJacketFallback(artworkKey);
        }

        private bool TryLoadOriginalCinemaStill()
        {
            if (screenImage == null || string.IsNullOrEmpty(PreviewAssetName))
                return false;
            try
            {
                var tex = LovePlusResources.Load<Texture2D>(EventBackgroundTextureRoot + PreviewAssetName);
                if (tex == null)
                    return false;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                screenImage.texture = tex;
                screenImage.uvRect = NativeEventBgUvRect;
                screenImage.color = Color.white;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void TryLoadDvdJacketFallback(string artworkKey)
        {
            if (screenImage == null)
                return;
            if (string.IsNullOrWhiteSpace(artworkKey))
            {
                screenImage.color = new Color32(36, 38, 52, 255);
                return;
            }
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
                    screenImage.color = new Color32(36, 38, 52, 255);
                    return;
                }
                ownedFallbackTexture = tex;
                screenImage.texture = ownedFallbackTexture;
                screenImage.uvRect = new Rect(0f, 0f, 1f, 1f);
                screenImage.color = Color.white;
                if (tex.height > 0)
                    EnsureAspectFitter((float)tex.width / tex.height);
            }
            catch
            {
                screenImage.color = new Color32(36, 38, 52, 255);
            }
        }

        private void Update()
        {
            if (closed) return;
            if (Input.GetKeyDown(KeyCode.Escape))
                Close();
        }

        public void TogglePlayPause()
        {
            if (closed) return;
            if (usingExternalVideo && videoPlayer != null)
            {
                isPaused = !isPaused;
                if (Application.isPlaying)
                {
                    if (isPaused) videoPlayer.Pause();
                    else videoPlayer.Play();
                }
                return;
            }

            if (isPaused)
            {
                isPaused = false;
                if (mediaPlayback != null && !mediaPlayback.PlayingItem.HasValue)
                    mediaPlayback.PlayFilmAudio(itemId);
            }
            else
            {
                isPaused = true;
                mediaPlayback?.Stop();
            }
        }

        public void Replay()
        {
            if (closed) return;
            isPaused = false;

            if (usingExternalVideo && videoPlayer != null)
            {
                videoPlayer.time = 0;
                if (Application.isPlaying)
                    videoPlayer.Play();
                return;
            }

            mediaPlayback?.Stop();
            mediaPlayback?.PlayFilmAudio(itemId);
        }

        public void Close()
        {
            if (closed) return;
            closed = true;

            ReleaseExternalVideoComponents();
            if (ownedFallbackTexture != null)
            {
                DestroyUnityObject(ownedFallbackTexture);
                ownedFallbackTexture = null;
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

        private void EnsureAspectFitter(float ratio)
        {
            if (screenImage == null) return;
            if (screenAspect == null)
                screenAspect = screenImage.gameObject.GetComponent<AspectRatioFitter>() ??
                               screenImage.gameObject.AddComponent<AspectRatioFitter>();
            screenAspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            screenAspect.aspectRatio = ratio;
        }

        private void RemoveAspectFitter()
        {
            if (screenAspect == null) return;
            DestroyUnityObject(screenAspect);
            screenAspect = null;
            if (screenImage != null)
            {
                var rect = screenImage.rectTransform;
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = Vector2.zero;
                rect.offsetMax = Vector2.zero;
            }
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

        private static RectTransform CreateRect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static void DestroyUnityObject(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
