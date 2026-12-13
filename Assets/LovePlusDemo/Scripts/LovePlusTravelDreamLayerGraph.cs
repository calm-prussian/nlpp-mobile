using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original TripDream BCLYT/BCLAN layer graph. Command lifecycle and
    /// gameplay stay outside this primitive; rendering never completes input.</summary>
    public sealed class LovePlusTravelDreamLayerGraph : IDisposable
    {
        [Serializable] private sealed class Document
        { public string schema; public Profile[] rows; public Part[] parts; }
        [Serializable] private sealed class Profile
        { public int scene, hair; public Binding[] bindings; public NativeProfile native; }
        [Serializable] public sealed class NativeProfile
        { public int[] counts; public int background, initial_background; public bool grouped; public NativeTransform[] transforms; }
        [Serializable] public sealed class NativeTransform
        { public string method; public float[] value, position, rotation, scale, secondary_scale; public int slot, frames; }
        [Serializable] private sealed class Binding
        { public string kind, anchor, part; public int slot; }
        [Serializable]
        private sealed class Part
        {
            public string id, name;
            public LovePlusUiLayoutDocument layout;
            public LovePlusBclanDocument[] acts;
            public TextureEntry[] textures;
            public MaterialEntry[] materials;
        }

        [Serializable]
        private sealed class MaterialEntry
        {
            public string name;
            public int[] blend;
        }

        [Serializable]
        private sealed class TextureEntry
        {
            public string name;
            public string resource;
            public int wrap_s, wrap_t;
        }

        private sealed class Layer
        {
            public RectTransform Root;
            public readonly Dictionary<string, RectTransform> Panes = new Dictionary<string, RectTransform>();
            public readonly LovePlusBclanPanePlayer Player = new LovePlusBclanPanePlayer();
            public Part Part;
            public Vector2 Drift;
            public Vector2 Origin, Target;
            public float Phase, PhaseSpeed, Amplitude;
            public int DriftFrames;
            public LovePlusBclanDocument Act;
            public float Frame;
            public bool Frozen;
            public int ActIndex = -1;
            public readonly Queue<int> QueuedActs = new Queue<int>();
            public void Play(LovePlusBclanDocument act, bool hold)
            {
                Act = act; Frame = 0; Frozen = false;
                Player.Play(act, hold);
                ApplyTextureTransform();
            }
            public void Advance(float delta)
            {
                if (Frozen) return;
                var finished = Player.Advance(delta);
                if (finished && QueuedActs.Count != 0)
                {
                    ActIndex = QueuedActs.Dequeue();
                    Play(Part.acts[ActIndex], true);
                    return;
                }
                if (Act == null) return;
                Frame += delta * 60;
                if (Act.sections.pai1.loop) Frame %= Act.sections.pai1.frame_size;
                else Frame = Mathf.Min(Frame, Act.sections.pai1.frame_size - 1);
                ApplyTextureTransform();
            }
            private void ApplyTextureTransform()
            {
                if (Act == null) return;
                foreach (var entry in Act.sections.pai1.entries)
                {
                    var textureTags = entry.tags.Where(tag => tag.tag == "CLTS");
                    foreach (var tag in textureTags)
                    {
                        var offset = Vector2.zero;
                        var scale = Vector2.one;
                        float rotation = 0;
                        foreach (var channel in tag.entries)
                        {
                            if (channel.index != 0) continue; // staging verifies unused UV sets are identity.
                            var value = LovePlusUiAnimationEvaluator.Evaluate(channel, Frame);
                            switch (channel.target_name)
                            {
                                case "TranslateS": offset.x = value; break;
                                case "TranslateT": offset.y = value; break;
                                case "ScaleS": scale.x = value; break;
                                case "ScaleT": scale.y = value; break;
                                case "Rotate": rotation = value; break;
                                default: throw new NotSupportedException(channel.target_name);
                            }
                        }
                        foreach (var pane in Part.layout.panes)
                            if ((pane.material == entry.name || pane.name == entry.name) && Panes[pane.name].TryGetComponent<LovePlusDreamPaneImage>(out var image))
                                image.SetTextureTransform(offset, scale, rotation);
                    }
                }
            }
        }

        private readonly List<Layer> layers = new List<Layer>();
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private readonly Dictionary<string, Material> nativeMaterials = new Dictionary<string, Material>();
        private readonly Dictionary<string, Layer> bindings = new Dictionary<string, Layer>();
        private readonly RectTransform root;
        private bool disposed;
        public RectTransform Root => root;
        public int LayerCount => layers.Count;
        public NativeProfile OriginalProfile { get; private set; }

        public LovePlusTravelDreamLayerGraph(Transform parent, int scene, int hair)
            : this(parent, scene, hair, "LovePlusDemo/UI/TravelDream/presentation", "loveplus-travel-dream-presentation-v1") { }

        public LovePlusTravelDreamLayerGraph(Transform parent, int scene, int hair, string resourcePath, string schema)
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(resourcePath);
            if (asset == null) throw new InvalidDataException("Original presentation resources are not staged: " + resourcePath);
            var document = JsonConvert.DeserializeObject<Document>(asset.text);
            if (document?.schema != schema)
                throw new InvalidDataException("Unsupported original presentation manifest: " + resourcePath);
            var profile = document.rows.Single(row => row.scene == scene && row.hair == hair);
            OriginalProfile = profile.native ?? throw new InvalidDataException("TripDream original initialization metadata is missing.");
            var definitions = document.parts.ToDictionary(part => part.id);
            root = Rect("Original TripDream Layers", parent, new Vector2(400, 240));
            try
            {
                foreach (var id in profile.bindings.Select(binding => binding.part).Distinct())
                {
                    var part = definitions[id];
                    foreach (var entry in part.textures)
                    {
                        var texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.resource);
                        if (texture == null) throw new InvalidDataException("Missing original TripDream texture: " + entry.resource);
                        texture.filterMode = FilterMode.Bilinear;
                        texture.wrapModeU = NativeWrap(entry.wrap_s);
                        texture.wrapModeV = NativeWrap(entry.wrap_t);
                        sprites.Add(part.id + "/" + Path.GetFileNameWithoutExtension(entry.name),
                            Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f, 1));
                    }
                }
                Layer background = null;
                foreach (var binding in profile.bindings)
                {
                    RectTransform anchor = root;
                    if (!string.IsNullOrEmpty(binding.anchor))
                    {
                        if (background == null || !background.Panes.TryGetValue(binding.anchor, out anchor))
                            throw new InvalidDataException("Original TripDream attachment pane is missing: " + binding.anchor);
                    }
                    var layer = BuildLayer(definitions[binding.part], anchor, isBackground: binding.kind == "bg");
                    bindings.Add(Key(binding.kind, binding.slot), layer);
                    if (binding.kind == "bg") background = layer;
                }
            }
            catch { Dispose(); throw; }
        }
        private static string Key(string kind, int slot) => kind + ":" + slot;
        public int ActCount(string kind, int slot) => Require(kind, slot).Part.acts.Length;
        public bool HasLayer(string kind, int slot) => bindings.ContainsKey(Key(kind, slot));
        private Layer Require(string kind, int slot)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusTravelDreamLayerGraph));
            if (!bindings.TryGetValue(Key(kind, slot), out var layer))
                throw new InvalidOperationException("Original TripDream layer is unavailable: " + Key(kind, slot));
            return layer;
        }
        public void Play(string kind, int slot, int act, bool hold)
        {
            var layer = Require(kind, slot);
            if (act >= layer.Part.acts.Length) throw new ArgumentOutOfRangeException(nameof(act));
            layer.QueuedActs.Clear();
            layer.ActIndex = act;
            if (act < 0)
            {
                layer.Act = null; layer.Frame = 0; layer.Frozen = false;
                layer.Player.ResetToRest();
                return;
            }
            layer.Play(layer.Part.acts[act], hold);
        }
        public int CurrentAct(string kind, int slot) => Require(kind, slot).ActIndex;
        public void Enqueue(string kind, int slot, int act)
        {
            if (act == -1) return; // A negative native queue slot remains available.
            var layer = Require(kind, slot);
            if (act < 0 || act >= layer.Part.acts.Length) throw new ArgumentOutOfRangeException(nameof(act));
            if (layer.QueuedActs.Count < 2) layer.QueuedActs.Enqueue(act);
        }
        public void Restart(string kind, int slot)
        {
            var layer = Require(kind, slot);
            if (layer.Act == null) { layer.Frame = 0; return; } // Native only clears frame+b8 even when current act is -1.
            layer.Play(layer.Act, true);
        }
        public void FreezeFrame(string kind, int slot, float frame)
        {
            var layer = Require(kind, slot);
            //37811c only seeks a bound current animation. A phoneme may
            //arrive with current act-1; native leaves its frame and rest pose
            //unchanged, while5cf30c still freezes that mouth owner.
            layer.Frozen = true;
            if (layer.Act == null) return;
            // Reapply every authored pane channel at the native absolute frame.
            layer.Player.Play(layer.Act, true);
            layer.Player.Advance(frame / 60f);
            layer.Frame = frame;
        }
        public bool IsPlaying(string kind, int slot) => Require(kind, slot).Player.Playing;
        public bool HasFinished(string kind, int slot) => Require(kind, slot).ActIndex < 0 || (Require(kind, slot).Player.Finished && Require(kind, slot).QueuedActs.Count == 0);
        public bool IsVisible(string kind, int slot) => Require(kind, slot).Root.gameObject.activeSelf;
        public void SetVisible(string kind, int slot, bool visible) => Require(kind, slot).Root.gameObject.SetActive(visible);
        public void Advance(float delta)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusTravelDreamLayerGraph));
            foreach (var layer in layers) layer.Advance(delta);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root != null) { root.gameObject.SetActive(false); UnityEngine.Object.Destroy(root.gameObject); }
            foreach (var sprite in sprites.Values) UnityEngine.Object.Destroy(sprite);
            foreach (var material in nativeMaterials.Values) UnityEngine.Object.Destroy(material);
            sprites.Clear(); nativeMaterials.Clear(); bindings.Clear(); layers.Clear();
        }
        private Layer BuildLayer(Part part, RectTransform container, bool isBackground)
        {
            var layer = new Layer { Part = part, Root = Rect(part.name, container, Vector2.zero) };
            layer.Player.UseParentPaneAlpha = true;
            layers.Add(layer);
            foreach (var entry in part.textures)
                layer.Player.RegisterTexture(entry.name, sprites[part.id + "/" + Path.GetFileNameWithoutExtension(entry.name)]);
            foreach (var pane in part.layout.panes)
            {
                var paneParent = !string.IsNullOrEmpty(pane.parent) ? layer.Panes[pane.parent] : layer.Root;
                // Slightly pad tiled BG picture quads to seal sub-pixel BCLYT seams (e.g. 0.5px gap in Scene 2/5).
                var seamPad = isBackground && pane.type == "pic1" ? 0.6f : 0f;
                var rect = Rect(pane.name, paneParent, new Vector2(pane.width + seamPad, pane.height + seamPad));
                // Preserve the shared native coordinates used by the BG
                // and its Pos_Eye/Pos_Mouth attachment panes.
                rect.anchoredPosition = new Vector2(pane.x, pane.y);
                rect.localScale = new Vector3(pane.scale_x, pane.scale_y, 1);
                rect.localEulerAngles = new Vector3(0, 0, pane.rotation_z);
                Image image = null;
                if (pane.type == "pic1")
                {
                    var dreamImage = rect.gameObject.AddComponent<LovePlusDreamPaneImage>();
                    dreamImage.SetCorners(pane);
                    image = dreamImage;
                    image.sprite = sprites[part.id + "/" + Path.GetFileNameWithoutExtension(pane.default_texture)];
                    image.raycastTarget = false;
                    var material = Array.Find(part.materials, candidate => candidate.name == pane.material);
                    if (material?.blend == null || material.blend.Length != 4)
                        throw new InvalidDataException("Missing native blend record: " + part.id + "/" + pane.material);
                    image.material = ResolveMaterial(material.blend);
                    image.color = new Color(pane.color_r / 255f, pane.color_g / 255f, pane.color_b / 255f,
                        pane.color_a / 255f * (HasAlphaAct(part, pane.name) ? 1f : pane.alpha / 255f));
                }
                rect.gameObject.SetActive(pane.visible);
                layer.Panes.Add(pane.name, rect);
                if (image != null)
                    layer.Player.RegisterPane(pane.name, rect, image);
                else
                    layer.Player.RegisterAuthoredPane(pane.name, rect, null, pane.alpha / 255f, Color.white);
                // CLTP entries target materials, whereas transforms target panes.
                if (!string.IsNullOrEmpty(pane.material) && pane.material != pane.name)
                    layer.Player.RegisterPane(pane.material, rect, image);
            }
            return layer;
        }

        private static TextureWrapMode NativeWrap(int value)
        {
            switch (value)
            {
                case 0: return TextureWrapMode.Clamp;
                case 1: return TextureWrapMode.Repeat;
                case 2: return TextureWrapMode.Mirror;
                default: throw new NotSupportedException("Unsupported native texture wrap " + value);
            }
        }

        private Material ResolveMaterial(int[] blend)
        {
            var key = string.Join(",", blend);
            if (key == "1,4,5,0") return null;
            if (nativeMaterials.TryGetValue(key, out var cached)) return cached;
            string shaderName;
            if (key == "1,4,1,0") shaderName = "DreamAdditive";
            else if (key == "1,3,1,0" || key == "1,0,2,0") shaderName = "DreamNativeBlend";
            else throw new NotSupportedException("Unsupported native material " + key);
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + shaderName);
            if (shader == null) throw new InvalidDataException("Missing native dream shader " + shaderName);
            var result = new Material(shader) { name = "Dream Native " + key };
            if (shaderName == "DreamNativeBlend")
            {
                result.SetFloat("_SrcBlend", key == "1,3,1,0" ? (float)UnityEngine.Rendering.BlendMode.OneMinusDstColor : (float)UnityEngine.Rendering.BlendMode.Zero);
                result.SetFloat("_DstBlend", key == "1,3,1,0" ? (float)UnityEngine.Rendering.BlendMode.One : (float)UnityEngine.Rendering.BlendMode.SrcColor);
                result.SetFloat("_Multiply", key == "1,0,2,0" ? 1 : 0);
            }
            nativeMaterials.Add(key, result);
            return result;
        }

        private static bool HasAlphaAct(Part part, string pane)
        {
            foreach (var act in part.acts)
                foreach (var entry in act.sections.pai1.entries)
                    if (entry.name == pane)
                        foreach (var tag in entry.tags)
                            if (tag.tag == "CLVC")
                                foreach (var channel in tag.entries)
                                    if (channel.target_name == "PaneAlpha") return true;
            return false;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = size;
            return rect;
        }

    }
}
