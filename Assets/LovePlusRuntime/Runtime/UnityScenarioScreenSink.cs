using System;
using System.Collections;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Scenario
{
    public interface IScenarioAutoFadeScreenSink
    {
        void AutoFadeInOnSceneDispatch();
    }

    /// <summary>
    /// Original full-screen fade-controller semantics projected onto Unity's
    /// single portrait viewport, plus the original submenu stack.
    /// </summary>
    public sealed class UnityScenarioScreenSink : MonoBehaviour, IScenarioScreenSink, IScenarioNormalizedSubMenuSink,
        IScenarioTicketCompletionSource, IScenarioMiniDreamScreenSink, IScenarioAutoFadeScreenSink
    {
        // 8a8030, through the highest staged GameUI mode. 456b90 applies
        // these bits to child controls; the phone uses the matching controls.
        private static readonly ushort[] SubMenuMasks = {
            0x001, 0x47f, 0x471, 0x477, 0x57b, 0x001, 0x02b, 0x001, 0x001, 0x47b, 0x47f, 0x47b,
            0x47f, 0x5ff, 0x101, 0x001, 0x009, 0x401, 0x001, 0x401, 0x401, 0x401, 0x001, 0x001,
            0x003, 0x003, 0x001, 0x003
        };
        private readonly Stack<uint> subMenus = new Stack<uint>();
        private Image fadeImage;
        private Coroutine fadeCoroutine;
        private ScenarioAsyncTicket pendingFadeWait;
        private uint lastFadeMode;
        private uint fadeTargetProfile;
        private Color fadeColor = Color.black;
        private RectTransform miniDreamArtworkRoot;
        private GameObject miniDreamOverlay;
        private readonly RawImage[] miniDreamTiles = new RawImage[4];
        private ScenarioRuntime miniDreamOwner;
        private int miniDreamReadyFrame;
        private const float MinimumOpaqueCoverSeconds = 0.45f;
        private double miniDreamFadeStarted;
        private bool miniDreamFadeFinished;
        private Func<bool> revealBlocked;
        private float coveredSinceRealtime;
        private bool fadeOutActive;

        public bool HasRetainedBoundaryCover { get; private set; }

        public event Action<bool, uint, uint> FadeRequested;
        public event Action FadeCovered;
        public event Action<IReadOnlyCollection<uint>> SubMenuStackChanged;
        public event Action MiniDreamRetired;

        public bool IsFading => fadeCoroutine != null;
        public uint LastFadeMode => lastFadeMode;
        public uint FadeTargetProfile => fadeTargetProfile;
        public Color FadeColor => fadeColor;
        public int SubMenuDepth => subMenus.Count;
        public uint? CurrentSubMenu => subMenus.Count == 0 ? (uint?)null : subMenus.Peek();
        public bool AllowsStoryCamera => subMenus.Count == 0 || HasSubMenuControl(2);
        public bool ShowsCostumeSkip => CurrentSubMenu == 13 && HasSubMenuControl(8);
        public bool HasActiveMiniDream => miniDreamOwner != null;
        public float OverlayAlpha => fadeImage == null ? 0f : fadeImage.color.a;

        private bool HasSubMenuControl(int bit) => CurrentSubMenu is uint mode && mode < SubMenuMasks.Length &&
            (SubMenuMasks[(int)mode] & (1 << bit)) != 0;

        public ScenarioAsyncTicket CreateFadeWaitTicket()
        {
            pendingFadeWait = IsFading
                ? new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation, label: "cmdAllWait:screenFade")
                : null;
            return pendingFadeWait;
        }

        public bool IsComplete(ScenarioAsyncTicket ticket)
        {
            if (ticket == null || ticket != pendingFadeWait || IsFading) return false;
            pendingFadeWait = null;
            return true;
        }

        public void Initialize(Canvas targetCanvas, Transform insertBefore = null)
        {
            if (targetCanvas == null)
            {
                throw new ArgumentNullException(nameof(targetCanvas));
            }
            var overlay = new GameObject(
                "LovePlus Scenario Fade Overlay",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));
            overlay.transform.SetParent(targetCanvas.transform, false);
            var rect = (RectTransform)overlay.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            fadeImage = overlay.GetComponent<Image>();
            fadeImage.color = new Color(0f, 0f, 0f, 0f);
            fadeImage.raycastTarget = false;
            PlaceBefore(insertBefore);
        }

        public void PlaceBefore(Transform insertBefore)
        {
            if (fadeImage == null) return;
            var overlay = fadeImage.transform;
            if (insertBefore != null && insertBefore.parent == overlay.parent)
            {
                var targetIndex = insertBefore.GetSiblingIndex();
                if (overlay.GetSiblingIndex() < targetIndex) targetIndex--;
                overlay.SetSiblingIndex(targetIndex);
            }
            else
            {
                overlay.SetAsLastSibling();
            }
        }

        public void ConfigureMiniDreamRoot(RectTransform artworkRoot) => miniDreamArtworkRoot = artworkRoot;

        public void BindRevealReadiness(Func<bool> isBlocked) => revealBlocked = isBlocked;

        public bool BeginMiniDream(ScenarioRuntime process)
        {
            if (process == null) throw new ArgumentNullException(nameof(process));
            ReleaseMiniDream(notify: !OwnsMiniDream(process));
            if (miniDreamArtworkRoot == null) return false;
            var texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/RenewalLegacy/whiteout01");
            if (texture == null) return false;

            miniDreamOverlay = new GameObject("Mini Dream Whiteout", typeof(RectTransform));
            miniDreamOverlay.SetActive(false);
            var root = (RectTransform)miniDreamOverlay.transform;
            root.SetParent(miniDreamArtworkRoot, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            // Native COBJ 13 creates four copies from 00550023 with mirrored
            // axes. Fit that mask to the phone artwork area.
            for (var y = 0; y < 2; y++)
            for (var x = 0; x < 2; x++)
            {
                var tile = new GameObject("Whiteout Quadrant", typeof(RectTransform), typeof(RawImage));
                var rect = (RectTransform)tile.transform;
                rect.SetParent(root, false);
                rect.anchorMin = new Vector2(x * .5f, y * .5f);
                rect.anchorMax = rect.anchorMin + Vector2.one * .5f;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                var image = tile.GetComponent<RawImage>();
                image.texture = texture;
                image.color = new Color(1f, 1f, 1f, 0f);
                image.raycastTarget = false;
                image.uvRect = new Rect(x, 1 - y, x == 0 ? 1 : -1, y == 0 ? -1 : 1);
                miniDreamTiles[y * 2 + x] = image;
            }
            miniDreamOwner = process;
            miniDreamReadyFrame = Time.frameCount + 2; // Process +4e: 1 -> 2 -> 3.
            miniDreamFadeFinished = false;
            process.ExecutionFinalizing += OnMiniDreamFinalizing;
            process.ExecutionFaulted += OnMiniDreamFaulted;
            return true;
        }

        public bool OwnsMiniDream(ScenarioRuntime process) => process != null && ReferenceEquals(miniDreamOwner, process);

        public bool IsMiniDreamPending(ScenarioRuntime process)
        {
            if (!OwnsMiniDream(process)) return false;
            if (Time.frameCount < miniDreamReadyFrame) return true;
            if (!miniDreamOverlay.activeSelf)
            {
                miniDreamOverlay.SetActive(true);
                miniDreamFadeStarted = Time.realtimeSinceStartupAsDouble;
            }
            return false;
        }

        public void EndMiniDream(ScenarioRuntime process)
        {
            if (OwnsMiniDream(process)) ReleaseMiniDream();
        }

        private void Update()
        {
            if (miniDreamOwner == null || IsMiniDreamPending(miniDreamOwner) || miniDreamFadeFinished) return;
            // 6e368c -> 6e3614/6e34d0 interpolates the RGBA multiplier
            // from (1,1,1,0) to (1,1,1,.8) in half a second.
            var progress = Mathf.Clamp01((float)((Time.realtimeSinceStartupAsDouble - miniDreamFadeStarted) / .5));
            foreach (var image in miniDreamTiles) image.color = new Color(1f, 1f, 1f, .8f * progress);
            miniDreamFadeFinished = progress == 1f;
        }
        private void OnMiniDreamFinalizing(uint _, int __) => ReleaseMiniDream();
        private void OnMiniDreamFaulted(Exception _) => ReleaseMiniDream();
        private void OnDestroy() => ReleaseMiniDream();

        private void ReleaseMiniDream(bool notify = true)
        {
            if (miniDreamOwner == null) return;
            miniDreamOwner.ExecutionFinalizing -= OnMiniDreamFinalizing;
            miniDreamOwner.ExecutionFaulted -= OnMiniDreamFaulted;
            miniDreamOwner = null;
            if (miniDreamOverlay != null)
            {
                miniDreamOverlay.SetActive(false);
                Destroy(miniDreamOverlay);
                miniDreamOverlay = null;
                Array.Clear(miniDreamTiles, 0, miniDreamTiles.Length);
            }
            if (notify) MiniDreamRetired?.Invoke();
        }

        public void Fade(bool fadeOut, uint mode, uint durationMilliseconds)
        {
            if (fadeImage == null)
            {
                throw new InvalidOperationException("Initialize UnityScenarioScreenSink before fading.");
            }

            HasRetainedBoundaryCover = false;
            fadeOutActive = fadeOut;
            lastFadeMode = mode;
            ConfigureFadeMode(fadeOut, mode);
            if (durationMilliseconds == 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(durationMilliseconds),
                    "The original fade handler normalizes zero to one millisecond.");
            }
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            // A 1 ms transition cannot span two Unity frames, but the requested
            // duration remains observable as 1 rather than the old fake 0 sentinel.
            if (durationMilliseconds == 1 && (fadeOut || OverlayAlpha == 0f || revealBlocked?.Invoke() != true))
            {
                SetAlpha(fadeOut ? 1f : 0f);
                if (fadeOut)
                {
                    FadeCovered?.Invoke();
                }
            }
            else
            {
                fadeCoroutine = StartCoroutine(
                    FadeCoroutine(fadeOut, durationMilliseconds));
            }
            FadeRequested?.Invoke(fadeOut, lastFadeMode, durationMilliseconds);
        }

        /// <summary>
        /// Clears state owned by an original inner scenario when returning to
        /// the portable host UI. The real outer event normally performs the
        /// matching fade-in and submenu cleanup; the standalone demo has no
        /// such caller, so it must establish a visible boundary explicitly.
        /// </summary>
        public void RetainOpaqueCoverAtBoundary()
        {
            if (fadeImage == null || OverlayAlpha <= 0.01f && !IsFading)
            {
                ResetAtPortableBoundary();
                return;
            }
            ReleaseMiniDream();
            pendingFadeWait = null;
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            SetAlpha(1f);
            ApplyFadeColor();
            fadeOutActive = true;
            HasRetainedBoundaryCover = true;
            if (subMenus.Count > 0)
            {
                subMenus.Clear();
                SubMenuStackChanged?.Invoke(subMenus.ToArray());
            }
        }

        public void CoverForScenarioEntry(uint mode = 1u)
        {
            if (fadeImage == null) return;
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            pendingFadeWait = null;
            lastFadeMode = mode;
            ConfigureFadeMode(true, mode);
            SetAlpha(1f);
            if (Application.isPlaying) coveredSinceRealtime = Time.realtimeSinceStartup;
            fadeOutActive = true;
            HasRetainedBoundaryCover = true;
        }

        /// <summary>
        /// Mirrors original 3DS ScriptProcess::Step (FUN_003ea3ac cases 5/6 with
        /// ScriptProcess+0x30c == 1 from FUN_003efbec): when a dialogue or choice
        /// record dispatches while ScreenFade is faded out or fading out, execute
        /// fadein(duration_ms: 500, mode: 0) via FUN_003e95f4.
        /// </summary>
        public void AutoFadeInOnSceneDispatch()
        {
            if (fadeImage == null || !fadeOutActive) return;
            if (HasRetainedBoundaryCover)
                Fade(false, lastFadeMode, 550u);
            else
                Fade(false, 0u, 500u);
        }

        public void ResetAtPortableBoundary()
        {
            ReleaseMiniDream();
            pendingFadeWait = null;
            fadeOutActive = false;
            HasRetainedBoundaryCover = false;
            if (fadeImage == null)
            {
                return;
            }
            if (fadeCoroutine != null)
            {
                StopCoroutine(fadeCoroutine);
                fadeCoroutine = null;
            }
            SetAlpha(0f);
            lastFadeMode = 0;
            fadeTargetProfile = 0;
            fadeColor = Color.black;
            ApplyFadeColor();
            if (subMenus.Count > 0)
            {
                subMenus.Clear();
                SubMenuStackChanged?.Invoke(subMenus.ToArray());
            }
        }

        public void PushSubMenu(uint menuType)
        {
            subMenus.Push(menuType);
            SubMenuStackChanged?.Invoke(subMenus.ToArray());
        }

        public void NormalizeSubMenu(uint menuType)
        {
            if (menuType != 1 && menuType != 4) throw new ArgumentOutOfRangeException(nameof(menuType));
            //456b2c appends the resolved mode and retains older nodes. This
            //single-viewport sink has no native queued pane transition (+84);
            //publishing the node uses the same observable stack as1015/1016.
            PushSubMenu(menuType);
        }

        public uint? PopSubMenu()
        {
            if (subMenus.Count == 0)
            {
                return null;
            }
            var value = subMenus.Pop();
            SubMenuStackChanged?.Invoke(subMenus.ToArray());
            return value;
        }

        public static float SmoothTransitionProgress(float progress) =>
            0.5f - Mathf.Cos(Mathf.Clamp01(progress) * Mathf.PI) * 0.5f;

        private IEnumerator FadeCoroutine(bool fadeOut, uint durationMilliseconds)
        {
            var interactive = Application.isPlaying && !Application.isBatchMode;
            if (!fadeOut && OverlayAlpha > 0f)
            {
                var wasRevealBlocked = revealBlocked?.Invoke() == true;
                while (revealBlocked?.Invoke() == true) yield return null;
                if (interactive && OverlayAlpha >= 0.99f && durationMilliseconds > 1u)
                {
                    while (Time.realtimeSinceStartup - coveredSinceRealtime < MinimumOpaqueCoverSeconds)
                        yield return null;
                    // Let the active 3D camera render and upload SkinnedMeshRenderer
                    // skinning/bone buffers behind full opaque cover before revealing.
                    yield return new WaitForEndOfFrame();
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    yield return null;
                    yield return null;
                }
                else if (interactive && OverlayAlpha >= 0.99f && wasRevealBlocked)
                {
                    // 1 ms instant cuts that waited behind full opaque cover for async
                    // model/background staging still need one end-of-frame GPU skinning
                    // pass before uncovering so an unposed frame never flashes.
                    yield return new WaitForEndOfFrame();
                    yield return null;
                }
            }
            var target = fadeOut ? 1f : 0f;
            var initial = fadeImage.color.a;
            var duration = durationMilliseconds / 1000f;
            if (interactive && !fadeOut && initial >= 0.99f && durationMilliseconds > 1u)
            {
                duration = Mathf.Max(duration, 0.55f);
            }
            if (duration > 0f)
            {
                var elapsed = 0f;
                while (elapsed < duration)
                {
                    var step = interactive
                        ? Mathf.Min(Time.unscaledDeltaTime, 1f / 30f)
                        : Time.unscaledDeltaTime;
                    elapsed += step;
                    SetAlpha(Mathf.Lerp(
                        initial,
                        target,
                        SmoothTransitionProgress(elapsed / duration)));
                    yield return null;
                }
            }
            SetAlpha(target);
            fadeCoroutine = null;
            if (fadeOut)
            {
                FadeCovered?.Invoke();
            }
        }

        private void ConfigureFadeMode(bool fadeOut, uint mode)
        {
            if (mode == 1u || mode == 3u || mode == 9u)
            {
                fadeColor = Color.white;
            }
            else if (mode != 12u)
            {
                fadeColor = Color.black;
            }

            if (fadeOut)
            {
                fadeTargetProfile = mode < 8u
                    ? 0u
                    : mode < 10u
                        ? 4u
                        : 3u;
            }
            ApplyFadeColor();
        }

        private void ApplyFadeColor()
        {
            if (fadeImage == null)
            {
                return;
            }
            var alpha = fadeImage.color.a;
            fadeImage.color = new Color(
                fadeColor.r, fadeColor.g, fadeColor.b, alpha);
        }

        private void SetAlpha(float alpha)
        {
            var wasOpaque = fadeImage.color.a >= 0.99f;
            var color = fadeImage.color;
            color.a = alpha;
            fadeImage.color = color;
            if (!wasOpaque && alpha >= 0.99f && Application.isPlaying)
                coveredSinceRealtime = Time.realtimeSinceStartup;
        }
    }
}
