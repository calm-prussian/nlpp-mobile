using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    // Original UI package BCLYT hierarchy and BCLAN tracks. This adapter only
    // presents data supplied by the host; it has no game rules or RNG.
    public class LovePlusOriginalLayoutUi : MonoBehaviour
    {
        [Serializable] private sealed class Entry { public string name; public LovePlusUiLayoutDocument layout; }
        [Serializable] private sealed class AnimationSlots { public string name; public string[] acts; }
        [Serializable] private sealed class Catalog
        {
            public Entry[] layouts;
            public bool native_base_positions;
            public AnimationSlots[] animation_slots;
        }
        private sealed class CachedCatalog
        {
            public Catalog Catalog;
            public Dictionary<string, LovePlusUiLayoutDocument> LayoutsByName;
            public Dictionary<string, string[]> AnimationSlotsByName;
        }
        private static readonly Dictionary<string, CachedCatalog> SharedCatalogs =
            new Dictionary<string, CachedCatalog>(StringComparer.Ordinal);
        private static readonly Dictionary<string, LovePlusBclanDocument> SharedAnimations =
            new Dictionary<string, LovePlusBclanDocument>(StringComparer.Ordinal);

        internal static void ClearSharedCaches()
        {
            SharedCatalogs.Clear();
            SharedAnimations.Clear();
        }

        public string ResourceRoot { get; set; } = "LovePlusDemo/UI/Web/";
        private CachedCatalog cachedCatalog;
        private Catalog catalog => cachedCatalog?.Catalog;
        private string textureFallbackRoot;
        private string textureOverrideRoot;
        private bool parentPaneAlpha;
        private readonly Dictionary<RectTransform, LovePlusBclanPanePlayer> players = new Dictionary<RectTransform, LovePlusBclanPanePlayer>();
        private readonly Dictionary<RectTransform, Dictionary<string, RectTransform>> partPanes = new Dictionary<RectTransform, Dictionary<string, RectTransform>>();
        private readonly HashSet<RectTransform> frozen = new HashSet<RectTransform>();
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private readonly Dictionary<string, LovePlusBclanDocument> animations = new Dictionary<string, LovePlusBclanDocument>();
        public void ConfigureResourceRoot(string root, bool useParentPaneAlpha = false, string fallbackTextures = null,
            string overrideTextures = null)
        {
            if (catalog != null || players.Count != 0) throw new InvalidOperationException("Configure UI resources before creating parts.");
            ResourceRoot = root.EndsWith("/", StringComparison.Ordinal) ? root : root + "/";
            parentPaneAlpha = useParentPaneAlpha;
            textureFallbackRoot = fallbackTextures;
            textureOverrideRoot = overrideTextures;
        }

        public void RemovePart(RectTransform root)
        {
            players.Remove(root); partPanes.Remove(root); frozen.Remove(root);
            if (root != null) DisposeObject(root.gameObject);
        }

        public void SetTexture(RectTransform root, string paneName, string texture) =>
            players[root].SetPaneSprite(paneName, Sprite(texture));

        public void SetPaneRgb(RectTransform root, string paneName, Color color) =>
            players[root].SetPaneRgb(paneName, color);

        public void SetVisible(RectTransform root, string paneName, bool visible) =>
            players[root].SetPaneVisible(paneName, visible);

        public void SetSize(RectTransform root, string paneName, Vector2 size) =>
            players[root].SetPaneSize(paneName, size);

        private CachedCatalog EnsureCatalog()
        {
            if (cachedCatalog != null) return cachedCatalog;
            if (!SharedCatalogs.TryGetValue(ResourceRoot, out var entry))
            {
                var asset = LovePlusResources.Load<TextAsset>(ResourceRoot + "layouts");
                if (asset == null) throw new InvalidOperationException("Original UI layout catalog is missing.");
                var parsed = JsonUtility.FromJson<Catalog>(asset.text);
                var layoutMap = new Dictionary<string, LovePlusUiLayoutDocument>(StringComparer.Ordinal);
                if (parsed?.layouts != null)
                    foreach (var row in parsed.layouts)
                        if (row != null && !string.IsNullOrEmpty(row.name))
                            layoutMap[row.name] = row.layout;
                var slotMap = new Dictionary<string, string[]>(StringComparer.Ordinal);
                if (parsed?.animation_slots != null)
                    foreach (var row in parsed.animation_slots)
                        if (row != null && !string.IsNullOrEmpty(row.name))
                            slotMap[row.name] = row.acts;
                if (slotMap.Count == 0 &&
                    string.Equals(ResourceRoot, "LovePlusDemo/UI/RenewalFeedback/", StringComparison.Ordinal))
                {
                    // Fallback to verified MenuRenewalSkinship01/02.dmst 10-slot mapping for older offline packs.
                    int[] dmstOrder = { 0, 1, 2, 3, 4, 5, 8, 6, 7, 9 };
                    foreach (var transition in new[] { "skinship_mov_left", "skinship_mov_right" })
                        slotMap[transition] = dmstOrder.Select(n => $"{transition}_tag_act0{n}").ToArray();
                }
                entry = new CachedCatalog { Catalog = parsed, LayoutsByName = layoutMap, AnimationSlotsByName = slotMap };
                SharedCatalogs[ResourceRoot] = entry;
            }
            cachedCatalog = entry;
            return entry;
        }

        private LovePlusUiLayoutDocument Layout(string name)
        {
            var entry = EnsureCatalog();
            if (entry.LayoutsByName.TryGetValue(name, out var found)) return found;
            throw new InvalidOperationException("Original UI layout not found: " + name);
        }

        public string AnimationForSlot(string layoutName, int slot) =>
            EnsureCatalog().AnimationSlotsByName[layoutName][slot];

        public RectTransform Part(string name, Transform parent, Vector2 position, Func<string, bool> include = null,
            Action<LovePlusUiPaneData, RectTransform> configure = null)
        {
            var layout = Layout(name);
            var root = Rect(name, parent, position, new Vector2(layout.canvas_width, layout.canvas_height));
            var panes = new Dictionary<string, RectTransform>();
            var excluded = new HashSet<string>();
            var player = new LovePlusBclanPanePlayer { UseAuthoredPaneChannels = true, UseParentPaneAlpha = parentPaneAlpha };
            foreach (var pane in layout.panes)
            {
                var owner = panes.TryGetValue(pane.parent ?? string.Empty, out var found) ? found : root;
                var rect = Rect(pane.name, owner, new Vector2(pane.x, pane.y), new Vector2(pane.width, pane.height));
                // BCLYT transforms are relative to the parent's transform origin,
                // independently of where its own quad is placed around that origin.
                rect.anchorMin = rect.anchorMax = owner.pivot;
                rect.pivot = catalog.native_base_positions
                    ? new Vector2(OriginX(pane.origin_x), OriginY(pane.origin_y)) : Vector2.one * .5f;
                rect.localEulerAngles = new Vector3(0, 0, pane.rotation_z);
                rect.localScale = new Vector3(pane.scale_x, pane.scale_y, 1);
                configure?.Invoke(pane, rect);
                var allowed = !excluded.Contains(pane.parent ?? string.Empty) && (include == null || include(pane.name));
                if (!allowed) excluded.Add(pane.name);
                rect.gameObject.SetActive(pane.visible && allowed);
                panes[pane.name] = rect;
                if (!allowed) continue;
                Image image = null;
                if (pane.type == "pic1" && !string.IsNullOrEmpty(pane.default_texture) &&
                    !pane.name.StartsWith("Txt", StringComparison.Ordinal))
                {
                    image = rect.gameObject.AddComponent<LovePlusTextureScrollImage>();
                    image.sprite = Sprite(pane.default_texture);
                    image.color = new Color(pane.color_r / 255f, pane.color_g / 255f, pane.color_b / 255f, pane.alpha / 255f);
                    image.raycastTarget = false;
                }
                player.RegisterAuthoredPane(pane.name, rect, image, pane.alpha/255f,
                    new Color(pane.color_r/255f,pane.color_g/255f,pane.color_b/255f,pane.color_a/255f));
            }
            players[root] = player;
            partPanes[root] = panes;
            return root;
        }
        private static float OriginX(string value) => value == "Left" ? 0f : value == "Right" ? 1f : .5f;
        private static float OriginY(string value) => value == "Up" || value == "Top" ? 1f :
            value == "Down" || value == "Bottom" ? 0f : .5f;

        public RectTransform Pane(RectTransform root, string name) => partPanes[root][name];

        public Text TextInPane(RectTransform root, string name, string value, Font font, int size,
            Color color, TextAnchor alignment)
        {
            var pane = Pane(root, name);
            var oldImage = pane.GetComponent<Image>();
            if (oldImage != null) oldImage.enabled = false;
            var rect = Rect("Text", pane, Vector2.zero, pane.sizeDelta);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var text = rect.gameObject.AddComponent<Text>();
            text.text = value; LovePlusFonts.Bind(text, font); text.fontSize = size;
            text.color = color; text.alignment = alignment; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            return text;
        }
        public LovePlusBclanPanePlayer Play(RectTransform root, string act, bool hold = true, bool playOnce = false)
        {
            var key = ResourceRoot + act;
            if (!animations.TryGetValue(key, out var document))
            {
                if (!SharedAnimations.TryGetValue(key, out document))
                {
                    var source = LovePlusResources.Load<TextAsset>(key + ".bclan");
                    if (source == null) throw new InvalidOperationException("Original UI act is missing: " + act);
                    document = JsonConvert.DeserializeObject<LovePlusBclanDocument>(source.text);
                    SharedAnimations[key] = document;
                }
                animations.Add(key, document);
            }
            var player = players[root];
            foreach (var texture in document.sections.pai1.textures) player.RegisterTexture(texture, Sprite(texture));
            frozen.Remove(root);
            player.Play(document, hold, playOnce);
            return player;
        }
        // Native one-pose acts need their authored texture/tint once, without
        // dirtying every date's uGUI mesh each frame. Animated acts use Play.
        public void Pose(RectTransform root, string act)
        {
            Play(root, act);
            frozen.Add(root);
        }

        public void SamplePose(RectTransform root, float frame)
        {
            players[root].Sample(frame);
            frozen.Add(root);
        }

        private Sprite Sprite(string file)
        {
            var key = Path.GetFileNameWithoutExtension(file);
            if (sprites.TryGetValue(key, out var result)) return result;
            var texture = textureOverrideRoot == null ? null : LovePlusResources.Load<Texture2D>(textureOverrideRoot + key);
            if (texture == null) texture = LovePlusResources.Load<Texture2D>(ResourceRoot + key);
            if (texture == null && textureFallbackRoot != null)
                texture = LovePlusResources.Load<Texture2D>(textureFallbackRoot + key);
            if (texture == null) return null;
            return sprites[key] = UnityEngine.Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f, 100);
        }
        public RectTransform AtlasPicture(string name, Transform parent, string textureName, Rect pixels, Vector2 position)
        {
            var texture = LovePlusResources.Load<Texture2D>(ResourceRoot + textureName);
            if (texture == null) throw new InvalidOperationException("Original atlas missing: " + textureName);
            var key = textureName + ":" + pixels;
            if (!sprites.TryGetValue(key, out var sprite))
                sprites[key] = sprite = UnityEngine.Sprite.Create(texture, pixels, Vector2.one * .5f, 100);
            var rect = Rect(name, parent, position, pixels.size);
            var image = rect.gameObject.AddComponent<LovePlusTextureScrollImage>();
            image.sprite = sprite; image.raycastTarget = false;
            return rect;
        }

        public void SetPicture(RectTransform picture, string texture) => picture.GetComponent<Image>().sprite = Sprite(texture);

        public RectTransform Picture(string name, Transform parent, string texture, Vector2 position, Vector2 size)
        {
            var result = Rect(name, parent, position, size);
            var image = result.gameObject.AddComponent<LovePlusHighDefinitionUiImage>();
            image.sprite = Sprite(texture); image.raycastTarget = false;
            return result;
        }
        public RectTransform AuthoredPicture(string name, Transform parent, string layoutName, string paneName,
            Vector2 position, Vector2 size)
        {
            var pane = Layout(layoutName).panes.First(value => value.name == paneName);
            var result = Rect(name, parent, position, size);
            var image = result.gameObject.AddComponent<LovePlusVertexColorImage>();
            image.sprite = Sprite(pane.default_texture);
            image.raycastTarget = false;
            image.color = new Color(1, 1, 1, pane.alpha / 255f);
            image.SetVertexColors(
                new Color32((byte)pane.color_r, (byte)pane.color_g, (byte)pane.color_b, (byte)pane.color_a),
                new Color32((byte)pane.color_tr_r, (byte)pane.color_tr_g, (byte)pane.color_tr_b, (byte)pane.color_tr_a),
                new Color32((byte)pane.color_bl_r, (byte)pane.color_bl_g, (byte)pane.color_bl_b, (byte)pane.color_bl_a),
                new Color32((byte)pane.color_br_r, (byte)pane.color_br_g, (byte)pane.color_br_b, (byte)pane.color_br_a));
            return result;
        }
        public static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var result = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            result.SetParent(parent, false); result.anchoredPosition = position; result.sizeDelta = size;
            return result;
        }
        public static Button Hit(RectTransform root, Action clicked)
        {
            var touch = Rect("Touch", root, Vector2.zero, root.sizeDelta);
            var image = touch.gameObject.AddComponent<Image>(); image.color = new Color(1, 1, 1, .001f);
            var button = touch.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.onClick.AddListener(() => clicked()); return button;
        }
        public void Advance(float seconds)
        {
            foreach (var pair in players) if (pair.Key != null && pair.Key.gameObject.activeInHierarchy && !frozen.Contains(pair.Key)) pair.Value.Advance(seconds);
        }
        protected virtual void Update() => Advance(Time.unscaledDeltaTime);
        internal static void DisposeObject(UnityEngine.Object target)
        {
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }
        protected virtual void OnDestroy() { foreach (var sprite in sprites.Values) if (sprite != null) DisposeObject(sprite); }
    }
}
