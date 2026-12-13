using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original type5 sprites over the live model viewport. Both
    /// original screen2/3 targets share this portrait presentation surface.</summary>
    public sealed class LovePlusSkinshipStarPresenter : MonoBehaviour
    {
        private sealed class Instance
        {
            public LovePlusSkinshipStarEffect State;
            public readonly RawImage[] Images = new RawImage[3];
        }
        private readonly List<Instance> instances = new List<Instance>();
        private readonly Dictionary<uint, Texture2D> textures = new Dictionary<uint, Texture2D>();
        private Canvas canvas;
        private Func<Rect> viewport;
        private Func<bool> paused;
        private Action<uint> playSound;
        private bool disposed;
        public int ActiveEffects => instances.Count;

        public void Initialize(Canvas target, Func<Rect> modelViewport, Func<bool> isPaused, Action<uint> sound)
        {
            if (canvas != null) throw new InvalidOperationException("Star presenter already initialized.");
            canvas = target != null ? target : throw new ArgumentNullException(nameof(target));
            viewport = modelViewport ?? throw new ArgumentNullException(nameof(modelViewport));
            paused = isPaused; playSound = sound ?? throw new ArgumentNullException(nameof(sound));
            var root = (RectTransform)transform;
            root.SetParent(canvas.transform, false);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
        }

        public LovePlusSkinshipStarEffect Present(ScenarioGameState game, short variant, bool sound, short x, short y)
        {
            if (disposed || canvas == null) throw new ObjectDisposedException(nameof(LovePlusSkinshipStarPresenter));
            // Check actual art before consuming process RNG or publishing sound.
            // Invalid variants still have their original sound and no particles.
            if (unchecked((ushort)variant) < 7)
                foreach (var id in new uint[] { 0x550011, 0x550003, 0x55000c, 0x55000f })
                    LovePlusNativeSpriteUv.For(id, LoadTexture(id));
            if (sound) playSound(variant == 0 ? 0x0100034fu : 0x01000349u);
            var effect = new LovePlusSkinshipStarEffect(game, variant, sound, x, y);
            if (effect.IsComplete) return effect;
            var item = new Instance { State = effect };
            for (var index = 0; index < 3; index++)
            {
                var particle = effect.Particles[index];
                if (particle == null) continue;
                var child = new GameObject("Original star particle " + index, typeof(RectTransform), typeof(LovePlusHighDefinitionUiRawImage));
                var image = child.GetComponent<RawImage>();
                image.transform.SetParent(transform, false);
                image.texture = textures[particle.Texture]; image.raycastTarget = false;
                image.uvRect = LovePlusNativeSpriteUv.For(particle.Texture, textures[particle.Texture]);
                var rect = (RectTransform)image.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.pivot = new Vector2(.5f, .5f);
                item.Images[index] = image;
            }
            instances.Add(item);
            Render(item);
            return effect;
        }

        private Texture2D LoadTexture(uint id)
        {
            if (textures.TryGetValue(id, out var value)) return value;
            var name = id == 0x550011 ? "efsp_025" : id == 0x550003 ? "efsp_001" :
                id == 0x55000c ? "efsp_020" : id == 0x55000f ? "efsp_023" :
                throw new ArgumentOutOfRangeException(nameof(id));
            value = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/LegacyInteraction/" + name) ??
                throw new InvalidOperationException("Original star effect texture unavailable: " + name);
            textures.Add(id, value);
            return value;
        }

        private void Update() => Advance(Time.unscaledDeltaTime * 1000f);

        public void Advance(float milliseconds)
        {
            if (disposed || paused?.Invoke() == true) return;
            for (var index = instances.Count - 1; index >= 0; index--)
            {
                var item = instances[index];
                item.State.Step(milliseconds);
                if (item.State.IsComplete) { Release(item); instances.RemoveAt(index); }
                else Render(item);
            }
        }

        private void Render(Instance item)
        {
            var bounds = viewport();
            var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            for (var index = 0; index < 3; index++)
            {
                var image = item.Images[index]; if (image == null) continue;
                var particle = item.State.Particles[index];
                var pixel = new Vector2(bounds.x + (.5f + particle.X / 240f) * bounds.width,
                    bounds.y + (.5f + particle.Y / 320f) * bounds.height);
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, pixel, uiCamera, out var local);
                var rect = (RectTransform)image.transform;
                rect.anchoredPosition = local;
                rect.sizeDelta = new Vector2(particle.Width * bounds.width / 240f, particle.Height * bounds.height / 320f) / canvas.scaleFactor;
                rect.localScale = new Vector3(particle.Scale, particle.Scale, 1);
                rect.localRotation = Quaternion.Euler(0, 0, particle.RotationRadians * Mathf.Rad2Deg);
                image.color = new Color(1, 1, 1, particle.Alpha);
            }
        }

        private static void Release(Instance item)
        {
            foreach (var image in item.Images)
                if (image != null)
                {
                    image.gameObject.SetActive(false);
                    if (Application.isPlaying) Destroy(image.gameObject);
                    else DestroyImmediate(image.gameObject);
                }
        }
        public void Release()
        {
            if (disposed) return;
            disposed = true;
            gameObject.SetActive(false);
            foreach (var item in instances) Release(item);
            instances.Clear(); textures.Clear();
        }
        private void OnDestroy() => Release();
    }
}
