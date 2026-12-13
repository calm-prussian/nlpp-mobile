using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Presents the recovered 3DS EventBgSpriteProcess lifecycle and its
    /// selector-indexed static TEXI resources.
    /// </summary>
    public sealed class LovePlusEventBackgroundSpritePresentationController :
        MonoBehaviour,
        IScenarioEventBackgroundSpriteSink
    {
        private const string TextureRoot =
            "LovePlusDemo/EventBackgroundSprites/";
        private static readonly Rect NativeUvRect = new Rect(
            0f,
            106f / 256f,
            240f / 256f,
            150f / 256f);

        private RectTransform root;
        private CanvasGroup canvasGroup;
        private RawImage eventImage;
        private LovePlusEventBackgroundLifecycle lifecycle;
        private Texture2D requestedTexture;
        private double previousUpdateTime;

        public int NativePhase => lifecycle?.Phase ?? 0;
        public float Opacity => canvasGroup != null ? canvasGroup.alpha : 0f;

        public uint? CurrentSelector { get; private set; }
        public string CurrentAsset { get; private set; }
        public uint? CurrentResourceId { get; private set; }
        public bool IsVisible =>
            root != null && root.gameObject.activeInHierarchy;

        public event Action<uint, string> EventBackgroundSpriteStarted;
        public event Action EventBackgroundSpriteEnded;

        public void Initialize(RectTransform parent)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            var container = new GameObject(
                "Recovered LovePlus Event Background Sprite",
                typeof(RectTransform));
            root = (RectTransform)container.transform;
            root.SetParent(parent, false);
            root.anchorMin = Vector2.zero;
            root.anchorMax = Vector2.one;
            root.offsetMin = Vector2.zero;
            root.offsetMax = Vector2.zero;
            root.SetAsFirstSibling();

            canvasGroup = container.AddComponent<CanvasGroup>();
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            var backdrop = container.AddComponent<Image>();
            backdrop.color = Color.black;
            backdrop.raycastTarget = false;
            eventImage = CreateImage(root);
            container.SetActive(false);
            lifecycle = new LovePlusEventBackgroundLifecycle();
            previousUpdateTime = Time.realtimeSinceStartupAsDouble;
        }

        public void StartEventBackgroundSprite(uint selector)
        {
            if (root == null || canvasGroup == null)
            {
                throw new InvalidOperationException(
                    "Event background sprite controller is not initialized.");
            }

            if (!lifecycle.CanAcceptStart || !LovePlusEventBackgroundSpriteData.TryResolve(
                    selector,
                    out var entry))
            {
                return;
            }
            if (lifecycle.ResourceId != entry.ResourceId)
            {
                var texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(TextureRoot + entry.Asset);
                if (texture == null)
                {
                    throw new InvalidOperationException(
                        $"Recovered event background texture is missing: {entry.Asset}.png");
                }
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                requestedTexture = texture;
            }
            lifecycle.Start(selector);
            CurrentSelector = selector;
            CurrentAsset = entry.Asset;
            CurrentResourceId = entry.ResourceId;
            EventBackgroundSpriteStarted?.Invoke(selector, entry.Asset);
            Debug.Log(
                $"LOVEPLUS_EVENT_BACKGROUND_SPRITE_STARTED: " +
                $"selector={selector}, texture={entry.Asset}, " +
                $"resource=0x{entry.ResourceId:x8}",
                this);
        }

        public void EndEventBackgroundSprite()
        {
            lifecycle?.End();
        }

        // Host scene disposal is NOT native74. Original 3a7da0 releases the
        // renderer/resource regardless of phase; Unity reuses this component.
        public void ResetForScenarioBoundary()
        {
            if (lifecycle == null) return;
            var hadResource = CurrentResourceId.HasValue;
            CurrentSelector = null;
            CurrentAsset = null;
            CurrentResourceId = null;
            requestedTexture = null;
            eventImage.texture = null;
            canvasGroup.alpha = 0f;
            root.gameObject.SetActive(false);
            lifecycle = new LovePlusEventBackgroundLifecycle();
            previousUpdateTime = Time.realtimeSinceStartupAsDouble;
            if (hadResource) EventBackgroundSpriteEnded?.Invoke();
        }

        private void Update()
        {
            var now = Time.realtimeSinceStartupAsDouble;
            var elapsed = Math.Max(0d, now - previousUpdateTime);
            previousUpdateTime = now;
            AdvancePresentationFrame((long)(elapsed * 1000000000d));
        }

        // Same seam used by Update and deterministic original-ARM replay tests.
        public void AdvancePresentationFrame(long elapsedNanoseconds)
        {
            if (lifecycle == null) return;
            var effect = lifecycle.Tick(elapsedNanoseconds, requestedTexture != null);
            canvasGroup.alpha = lifecycle.Alpha;
            if ((effect & LovePlusEventBackgroundFrameEffect.BindImage) != 0)
            {
                eventImage.texture = requestedTexture;
                eventImage.uvRect = NativeUvRect;
                eventImage.color = Color.white;
                root.gameObject.SetActive(true);
            }
            if ((effect & LovePlusEventBackgroundFrameEffect.ReleaseImage) != 0)
            {
                CurrentSelector = null;
                CurrentAsset = null;
                CurrentResourceId = null;
                requestedTexture = null;
                eventImage.texture = null;
                root.gameObject.SetActive(false);
                EventBackgroundSpriteEnded?.Invoke();
                Debug.Log("LOVEPLUS_EVENT_BACKGROUND_SPRITE_ENDED", this);
            }
        }

        private static RawImage CreateImage(RectTransform parent)
        {
            var layerObject = new GameObject(
                "Event Background Image",
                typeof(RectTransform));
            var rect = (RectTransform)layerObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var layer = layerObject.AddComponent<RawImage>();
            layer.raycastTarget = false;
            var aspect = layerObject.AddComponent<AspectRatioFitter>();
            aspect.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            aspect.aspectRatio = 240f / 150f;
            return layer;
        }
    }
}
