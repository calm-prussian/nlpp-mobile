using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Renders the original 3DS subcharacter 2D portrait window (opcode 583 setFaceWindow,
    /// TalkWindow 0x23c0c4 / 0x23caec / 0x23ce0c / 0x23f2a4) using authentic Package_04131/sc_*.png
    /// artwork and 150 ms cross-fade timing, while dynamically avoiding HUD chrome and the active
    /// 3D heroine's projected face area on a single portrait screen.
    /// </summary>
    public sealed class LovePlusFaceWindowPresenter : MonoBehaviour
    {
        public enum PlacementSlot
        {
            LowerLeftAboveDialogue = 0,
            LowerRightAboveDialogue = 1,
            UpperLeftBelowTopBar = 2,
            UpperRightBelowTopBar = 3,
        }

        // Native 128x128 sprite on 320px touch screen -> crisp 66x66 in 240px portrait reference canvas.
        public const float WindowSize = 66f;
        private const float HalfSize = WindowSize * 0.5f;
        private const float Margin = 6f;
        // Native 0x23ce0c: 0.006666667f per millisecond (150 ms full fade), max step 0.4f per frame.
        private const float FadeRatePerSecond = 1f / 0.15f;
        private const float MaxFadeStepPerFrame = 0.4f;
        // MCB bone 33 head sphere center & radius (LovePlusRenewalCollisionCatalog region 9).
        private static readonly Vector3 HeadBoneLocalFaceCenter = new Vector3(0f, 1676f, 483f) * (0.01f / 256f);
        private const float HeadBoneLocalFaceRadius = 1950f * (0.01f / 256f);

        private RectTransform parentRect;
        private RectTransform windowRect;
        private CanvasGroup canvasGroup;
        private LovePlusHighDefinitionUiRawImage portraitImage;
        private LovePlusDialoguePresenter dialoguePresenter;
        private LovePlusDialogueWindowCollapseController collapseController;
        private RectTransform topBarRoot;
        private RectTransform optionsRoot;
        private Func<GameObject> activeHeroineVisualProvider;
        private Func<Camera> worldCameraProvider;
        private Func<bool> messageSurfaceVisibleProvider;
        private readonly List<Func<RectTransform>> extraObstructionProviders = new List<Func<RectTransform>>(4);

        private readonly Dictionary<uint, Texture2D> textureCache = new Dictionary<uint, Texture2D>(16);
        private GameObject cachedHeroineVisual;
        private Transform cachedHeadBone;

        // Native state machine: 0=hidden, 1=loading/ready-to-fade-in, 2=fading-in, 3=steady, 4=fading-out.
        private int fadePhase;
        private float fadeAlpha;
        private uint targetDirectIndex;
        private uint displayedDirectIndex;
        private bool armedForNextDialogueLine;
        private PlacementSlot currentSlot = PlacementSlot.LowerLeftAboveDialogue;

        public uint TargetDirectIndex => targetDirectIndex;
        public uint DisplayedDirectIndex => displayedDirectIndex;
        public bool IsArmedForNextDialogueLine => armedForNextDialogueLine;
        public float CurrentAlpha => fadeAlpha;
        public PlacementSlot CurrentSlot => currentSlot;
        public bool IsVisible => windowRect != null && windowRect.gameObject.activeSelf && fadeAlpha > 0.001f;

        public void Initialize(
            RectTransform dialogueRoot,
            LovePlusDialoguePresenter presenter,
            LovePlusDialogueWindowCollapseController collapse,
            RectTransform topBar,
            RectTransform options,
            Func<GameObject> heroineVisual,
            Func<Camera> cameraProvider,
            Func<bool> messageVisible = null)
        {
            parentRect = dialogueRoot != null ? dialogueRoot : throw new ArgumentNullException(nameof(dialogueRoot));
            dialoguePresenter = presenter;
            collapseController = collapse;
            topBarRoot = topBar;
            optionsRoot = options;
            activeHeroineVisualProvider = heroineVisual;
            worldCameraProvider = cameraProvider;
            messageSurfaceVisibleProvider = messageVisible;

            var node = new GameObject("Subcharacter Face Window", typeof(RectTransform), typeof(CanvasGroup));
            windowRect = node.GetComponent<RectTransform>();
            windowRect.SetParent(parentRect, false);
            windowRect.anchorMin = new Vector2(0.5f, 0.5f);
            windowRect.anchorMax = new Vector2(0.5f, 0.5f);
            windowRect.pivot = new Vector2(0.5f, 0.5f);
            windowRect.sizeDelta = new Vector2(WindowSize, WindowSize);

            // Keep below modal choice buttons if optionsRoot exists.
            if (optionsRoot != null && optionsRoot.parent == parentRect)
                windowRect.SetSiblingIndex(Mathf.Max(0, optionsRoot.GetSiblingIndex()));

            canvasGroup = node.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 0f;

            portraitImage = node.AddComponent<LovePlusHighDefinitionUiRawImage>();
            portraitImage.raycastTarget = false;
            portraitImage.color = Color.white;
            node.SetActive(false);
        }

        public void RegisterObstruction(Func<RectTransform> rectProvider)
        {
            if (rectProvider != null)
                extraObstructionProviders.Add(rectProvider);
        }

        /// <summary>
        /// Applies native 583 setFaceWindow (0x23caec).
        /// </summary>
        public void RequestSelector(uint rawSelector, int season, uint flag02000019, uint flag03000016)
        {
            var resolved = LovePlusFaceWindowCatalog.ResolveDirectIndex(
                rawSelector, season, flag02000019, flag03000016);
            if (resolved == 0u)
            {
                armedForNextDialogueLine = false;
                if (targetDirectIndex != 0u || fadePhase != 0)
                {
                    targetDirectIndex = 0u;
                    fadePhase = fadeAlpha > 0.001f ? 4 : 0;
                    if (fadePhase == 0) ApplyHidden();
                }
                return;
            }

            // Re-arm +0xdce even when the same subcharacter speaks consecutive lines
            // so 0x23f2a4 does not drop the portrait on line 2+.
            armedForNextDialogueLine = true;
            if (targetDirectIndex == resolved && displayedDirectIndex == resolved &&
                (fadePhase == 2 || fadePhase == 3))
            {
                return;
            }

            targetDirectIndex = resolved;
            if (fadeAlpha > 0.001f && displayedDirectIndex != 0u && displayedDirectIndex != resolved)
            {
                fadePhase = 4; // Fade out previous speaker first, then swap at alpha 0.
            }
            else
            {
                BeginDisplayingTarget();
            }
        }

        /// <summary>
        /// Native 0x23f2a4: called when TalkWindow starts presenting a new dialogue line.
        /// Consumes +0xdce if armed; otherwise fades out any lingering FaceWindow.
        /// </summary>
        public void OnDialogueLineStarting()
        {
            if (armedForNextDialogueLine)
            {
                armedForNextDialogueLine = false;
                return;
            }

            targetDirectIndex = 0u;
            if (fadePhase is 1 or 2 or 3)
            {
                fadePhase = fadeAlpha > 0.001f ? 4 : 0;
                if (fadePhase == 0) ApplyHidden();
            }
        }

        public void ClearImmediate()
        {
            armedForNextDialogueLine = false;
            targetDirectIndex = 0u;
            displayedDirectIndex = 0u;
            fadePhase = 0;
            fadeAlpha = 0f;
            ApplyHidden();
        }

        private void BeginDisplayingTarget()
        {
            if (targetDirectIndex == 0u)
            {
                ApplyHidden();
                return;
            }
            var tex = ResolveOrLoadTexture(targetDirectIndex);
            if (tex == null)
            {
                // Headless or unmounted ROM environment: keep logical state without showing a white square.
                displayedDirectIndex = targetDirectIndex;
                fadePhase = 0;
                fadeAlpha = 0f;
                if (windowRect != null) windowRect.gameObject.SetActive(false);
                return;
            }

            displayedDirectIndex = targetDirectIndex;
            portraitImage.texture = tex;
            fadePhase = 2;
            if (windowRect != null && !windowRect.gameObject.activeSelf)
            {
                windowRect.gameObject.SetActive(true);
                UpdatePlacement(forceImmediate: true);
            }
        }

        private void ApplyHidden()
        {
            fadeAlpha = 0f;
            displayedDirectIndex = 0u;
            if (canvasGroup != null) canvasGroup.alpha = 0f;
            if (windowRect != null && windowRect.gameObject.activeSelf)
                windowRect.gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (windowRect == null) return;
            if (fadePhase == 0) return;

            var dt = Mathf.Max(0f, Time.unscaledDeltaTime);
            var step = Mathf.Min(dt * FadeRatePerSecond, MaxFadeStepPerFrame);

            if (fadePhase == 2)
            {
                fadeAlpha = Mathf.Min(1f, fadeAlpha + step);
                if (fadeAlpha >= 0.999f)
                {
                    fadeAlpha = 1f;
                    fadePhase = 3;
                }
            }
            else if (fadePhase == 4)
            {
                fadeAlpha = Mathf.Max(0f, fadeAlpha - step);
                if (fadeAlpha <= 0.001f)
                {
                    fadeAlpha = 0f;
                    if (targetDirectIndex == 0u)
                    {
                        fadePhase = 0;
                        ApplyHidden();
                        return;
                    }
                    BeginDisplayingTarget();
                }
            }

            var allowDisplay = ShouldDisplaySurface();
            if (!allowDisplay)
            {
                canvasGroup.alpha = 0f;
                return;
            }

            UpdatePlacement(forceImmediate: false);
            canvasGroup.alpha = fadeAlpha;
        }

        private bool ShouldDisplaySurface()
        {
            if (parentRect == null || !parentRect.gameObject.activeInHierarchy) return false;
            if (collapseController != null && collapseController.IsCollapsed) return false;
            if (messageSurfaceVisibleProvider != null && !messageSurfaceVisibleProvider()) return false;
            if (dialoguePresenter != null && !dialoguePresenter.IsScenarioWindowVisible) return false;
            return portraitImage != null && portraitImage.texture != null;
        }

        public void UpdatePlacement(bool forceImmediate)
        {
            if (parentRect == null || windowRect == null) return;
            var parentBounds = parentRect.rect;
            if (parentBounds.width <= 1f || parentBounds.height <= 1f) return;

            var leftX = parentBounds.xMin + Margin + HalfSize;
            var rightX = parentBounds.xMax - Margin - HalfSize;

            // 1. Measure top edge of expanded dialogue box (including speaker nameplate & auto button).
            var dialogueTopY = parentBounds.yMin + 128f;
            if (collapseController?.ExpandedWindowRoot != null &&
                TryGetLocalBounds(collapseController.ExpandedWindowRoot.transform as RectTransform, out var boxBounds))
            {
                dialogueTopY = boxBounds.yMax;
                if (collapseController.SpeakerLayerRoot != null)
                {
                    foreach (var graphic in collapseController.SpeakerLayerRoot.GetComponentsInChildren<Graphic>(false))
                    {
                        if (graphic != null && TryGetLocalBounds(graphic.rectTransform, out var spBounds))
                            dialogueTopY = Mathf.Max(dialogueTopY, spBounds.yMax);
                    }
                }
            }

            // 2. Measure bottom edge of top bar & corner buttons.
            var topBarBottomY = parentBounds.yMax - 40f;
            if (topBarRoot != null && topBarRoot.gameObject.activeInHierarchy &&
                TryGetLocalBounds(topBarRoot, out var topBounds))
            {
                topBarBottomY = topBounds.yMin;
            }

            var topLeftClearY = topBarBottomY;
            var topRightClearY = topBarBottomY;
            var uiObstacles = new List<Rect>(6);
            for (var i = 0; i < extraObstructionProviders.Count; i++)
            {
                var rt = extraObstructionProviders[i]?.Invoke();
                if (rt == null || !rt.gameObject.activeInHierarchy) continue;
                if (!TryGetLocalBounds(rt, out var ob)) continue;
                uiObstacles.Add(ob);
                if (ob.center.y > 0f)
                {
                    if (ob.center.x <= 0f) topLeftClearY = Mathf.Min(topLeftClearY, ob.yMin);
                    if (ob.center.x >= 0f) topRightClearY = Mathf.Min(topRightClearY, ob.yMin);
                }
            }

            if (dialoguePresenter != null && dialoguePresenter.HasActiveOptions && optionsRoot != null)
            {
                for (var i = 0; i < optionsRoot.childCount; i++)
                {
                    var child = optionsRoot.GetChild(i) as RectTransform;
                    if (child != null && child.gameObject.activeSelf && TryGetLocalBounds(child, out var optBounds))
                        uiObstacles.Add(optBounds);
                }
            }

            var hasFace = TryGetHeroineFaceLocalRect(out var faceRect);
            var bestSlot = ChooseBestSlot(
                parentBounds,
                dialogueTopY,
                topBarBottomY,
                topLeftClearY,
                topRightClearY,
                uiObstacles,
                hasFace,
                faceRect,
                currentSlot,
                forceImmediate,
                out var chosenPos);

            currentSlot = bestSlot;
            windowRect.anchoredPosition = chosenPos;
        }

        public static PlacementSlot ChooseBestSlot(
            Rect parentBounds,
            float dialogueTopY,
            float topBarBottomY,
            float topLeftClearY,
            float topRightClearY,
            IReadOnlyList<Rect> uiObstacles,
            bool hasFace,
            Rect faceRect,
            PlacementSlot currentSlot,
            bool forceImmediate,
            out Vector2 chosenCenter)
        {
            var leftX = parentBounds.xMin + Margin + HalfSize;
            var rightX = parentBounds.xMax - Margin - HalfSize;
            var lowerY = dialogueTopY + Margin + HalfSize;
            var upperLeftY = Mathf.Max(lowerY, topLeftClearY - Margin - HalfSize);
            var upperRightY = Mathf.Max(lowerY, topRightClearY - Margin - HalfSize);

            Vector2 PosForSlot(PlacementSlot slot) => slot switch
            {
                PlacementSlot.LowerLeftAboveDialogue => new Vector2(leftX, lowerY),
                PlacementSlot.LowerRightAboveDialogue => new Vector2(rightX, lowerY),
                PlacementSlot.UpperLeftBelowTopBar => new Vector2(leftX, upperLeftY),
                _ => new Vector2(rightX, upperRightY),
            };

            var bestSlot = currentSlot;
            var bestPenalty = float.PositiveInfinity;
            for (var s = 0; s < 4; s++)
            {
                var slot = (PlacementSlot)s;
                var center = PosForSlot(slot);
                var candidate = new Rect(center.x - HalfSize, center.y - HalfSize, WindowSize, WindowSize);

                var penalty = 0f;
                // Keep strictly inside vertical safe corridor between dialogue window and top bar.
                if (candidate.yMin < dialogueTopY + 2f)
                    penalty += (dialogueTopY + 2f - candidate.yMin) * 500f;
                if (candidate.yMax > topBarBottomY - 2f)
                    penalty += (candidate.yMax - (topBarBottomY - 2f)) * 500f;

                // Avoid active HUD / choice button overlap.
                if (uiObstacles != null)
                {
                    for (var i = 0; i < uiObstacles.Count; i++)
                        penalty += OverlapArea(candidate, uiObstacles[i]) * 25f;
                }

                // Strongly avoid covering the 3D heroine's FACE (lower body/torso is totally fine!).
                if (hasFace)
                {
                    var faceOverlap = OverlapArea(candidate, faceRect);
                    if (faceOverlap > 0f)
                        penalty += 50000f + faceOverlap * 100f;
                }

                // Natural preference: Lower-Left above speaker nameplate (matches original 3DS left side),
                // then Lower-Right, then Upper-Left, then Upper-Right, plus hysteresis for stability.
                penalty += s * 8f;
                if (!forceImmediate && slot == currentSlot)
                    penalty -= 14f;

                if (penalty < bestPenalty)
                {
                    bestPenalty = penalty;
                    bestSlot = slot;
                }
            }

            chosenCenter = PosForSlot(bestSlot);
            return bestSlot;
        }

        public static float OverlapArea(Rect a, Rect b)
        {
            var xOverlap = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
            if (xOverlap <= 0f) return 0f;
            var yOverlap = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
            return yOverlap <= 0f ? 0f : xOverlap * yOverlap;
        }

        private bool TryGetHeroineFaceLocalRect(out Rect faceRect)
        {
            faceRect = default;
            var cam = worldCameraProvider?.Invoke();
            var visual = activeHeroineVisualProvider?.Invoke();
            if (cam == null || visual == null || !visual.activeInHierarchy) return false;

            if (!ReferenceEquals(cachedHeroineVisual, visual) || cachedHeadBone == null)
            {
                cachedHeroineVisual = visual;
                cachedHeadBone = null;
                var identity = visual.GetComponent<LovePlusModelIdentity>();
                if (identity != null && identity.BoneIds != null)
                {
                    var bones = identity.BoneTransforms();
                    bones.TryGetValue(33, out cachedHeadBone);
                }
            }

            if (cachedHeadBone == null) return false;

            var faceWorldCenter = cachedHeadBone.TransformPoint(HeadBoneLocalFaceCenter);
            var screenCenter = cam.WorldToScreenPoint(faceWorldCenter);
            if (screenCenter.z <= 0.05f) return false;

            var faceWorldTop = faceWorldCenter + cam.transform.up * HeadBoneLocalFaceRadius;
            var faceWorldRight = faceWorldCenter + cam.transform.right * HeadBoneLocalFaceRadius;
            var screenTop = cam.WorldToScreenPoint(faceWorldTop);
            var screenRight = cam.WorldToScreenPoint(faceWorldRight);

            var uiCam = GetUiCamera();
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenCenter, uiCam, out var localCenter) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenTop, uiCam, out var localTop) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenRight, uiCam, out var localRight))
            {
                return false;
            }

            var radiusY = Mathf.Clamp(Vector2.Distance(localCenter, localTop) * 1.15f, 22f, 95f);
            var radiusX = Mathf.Clamp(Vector2.Distance(localCenter, localRight) * 1.10f, 20f, 85f);
            faceRect = new Rect(localCenter.x - radiusX, localCenter.y - radiusY, radiusX * 2f, radiusY * 2f);
            return true;
        }

        private bool TryGetLocalBounds(RectTransform target, out Rect localBounds)
        {
            localBounds = default;
            if (target == null || parentRect == null) return false;
            var corners = new Vector3[4];
            target.GetWorldCorners(corners);
            var uiCam = GetUiCamera();
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (var i = 0; i < 4; i++)
            {
                var sp = RectTransformUtility.WorldToScreenPoint(uiCam, corners[i]);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, sp, uiCam, out var lp))
                    return false;
                min = Vector2.Min(min, lp);
                max = Vector2.Max(max, lp);
            }
            localBounds = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return true;
        }

        private Camera GetUiCamera()
        {
            var canvas = parentRect != null ? parentRect.GetComponentInParent<Canvas>() : null;
            return canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? canvas.worldCamera
                : null;
        }

        private Texture2D ResolveOrLoadTexture(uint directIndex)
        {
            if (textureCache.TryGetValue(directIndex, out var cached) && cached != null)
                return cached;

            var artworkPath = LovePlusFaceWindowCatalog.ResolveArtworkPath(directIndex);
            if (string.IsNullOrEmpty(artworkPath)) return null;

            var stem = Path.GetFileNameWithoutExtension(artworkPath);
            var resourceKey = "LovePlusDemo/UI/FaceWindow/" + stem;
            var directResource = LovePlusResources.Load<Texture2D>(resourceKey);
            if (directResource != null)
            {
                textureCache[directIndex] = directResource;
                return directResource;
            }

            var romRoot = LovePlusResources.ActiveRomDirectoryPath ?? LovePlusResources.RomRoot ?? LovePlusExternalContentRoot.DefaultPath;
            if (string.IsNullOrEmpty(romRoot)) return null;

            byte[] bytes = null;
            try
            {
                bytes = LovePlusInventoryPanelUi.ReadPicture(romRoot, artworkPath);
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (IOException) { }

            if (bytes == null || bytes.Length == 0) return null;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(bytes, true))
            {
                Destroy(texture);
                return null;
            }
            texture.name = resourceKey;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            LovePlusHighDefinitionUi.RegisterExternalSource(texture, resourceKey);
            textureCache[directIndex] = texture;
            return texture;
        }

        private void OnDestroy()
        {
            foreach (var pair in textureCache)
            {
                var tex = pair.Value;
                if (tex == null) continue;
                LovePlusHighDefinitionUi.UnregisterExternalSource(tex);
                // Only destroy runtime-decoded textures (not Unity Resources assets).
                if (tex.name != null && tex.name.StartsWith("LovePlusDemo/UI/FaceWindow/", StringComparison.Ordinal) &&
                    LovePlusResources.Load<Texture2D>(tex.name) != tex)
                {
                    Destroy(tex);
                }
            }
            textureCache.Clear();
        }
    }
}
