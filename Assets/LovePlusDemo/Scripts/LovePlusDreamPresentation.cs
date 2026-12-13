using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using LovePlus.UiAnimation;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// Sixty original dream subclasses use original layouts, expressions and BCLANs.
    /// Its 640 x 320 sideways composition is rotated as one unit for the phone;
    /// input is inverse-transformed to the unrotated script coordinates.
    /// </summary>
    public sealed class LovePlusDreamPresentation : ILovePlusDreamProfilePresentation, ILovePlusDreamInputPresentation,
        ILovePlusDreamSpeechPresentation, ILovePlusDreamCommandPresentation, IDisposable
    {
        [Serializable]
        private sealed class Document
        {
            public string schema;
            public string dream;
            public Part[] parts;
            public NativeProfile native;
        }

        [Serializable]
        private sealed class Catalog { public CatalogEntry[] entries; }
        [Serializable]
        private sealed class CatalogEntry { public string token; public string profile; }
        [Serializable]
        private sealed class NativeProfile
        {
            public string initializer;
            public Binding[] bindings;
            public InitialCall[] initial;
            public bool groupedEyes;
            public Dictionary<string, string> vtableMethods;
            public InitialCall[] helpers;
            public NextStage[] nextStages;
        }
        [Serializable]
        private sealed class NextStage { public int trigger, next; public InitialCall[] calls; }
        [Serializable]
        private sealed class Binding
        {
            public string kind, layout, anchor;
            public string[] acts;
            public int slot;
        }
        [Serializable]
        private sealed class InitialCall { public string address; public int[] args; }
        private sealed class ExpressionSlot
        {
            public Layer Layer;
            public readonly Queue<int> Queue = new Queue<int>();
            public int Act = -1, Expression, Blink, MouthShape = -1;
            public bool Playing, DoubleBlink;
        }

        [Serializable]
        private sealed class Part
        {
            public string name, source_sha256;
            public LovePlusUiLayoutDocument layout;
            public LovePlusBclanDocument[] acts;
            public TextureEntry[] textures;
            public MaterialEntry[] materials;
            public Dictionary<string, float[]> paneUvBounds;
        }

        [Serializable]
        private sealed class MaterialEntry
        {
            public string name;
            public int[] blend;
            public int[][] texturePalette;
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
            public void Play(LovePlusBclanDocument act, bool hold)
            {
                Act = act; Frame = 0; Frozen = false;
                Player.Play(act, hold);
                ApplyTextureTransform();
            }
            public void Advance(float delta)
            {
                if (Frozen) return;
                Player.Advance(delta);
                if (Act == null) return;
                Frame += delta * 60;
                if (Act.sections.pai1.loop) Frame %= Act.sections.pai1.frame_size;
                else Frame = Mathf.Min(Frame, Act.sections.pai1.frame_size - 1);
                ApplyTextureTransform();
            }
            public void FreezeAt(float frame)
            {
                var animation = Act.sections.pai1;
                var last = Mathf.Max(0, animation.frame_size - 1);
                Frame = frame < last ? frame : animation.loop ? 0 : last;
                Player.Sample(Frame);
                ApplyTextureTransform();
                Frozen = true;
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

        private sealed class Petal
        {
            public Layer Layer;
            public float Angle;
            public float Speed;
            public float Phase;
            public float PhaseSpeed;
        }

        private readonly RectTransform parent;
        private readonly RectTransform root;
        private readonly RectTransform native;
        private readonly RectTransform scene;
        private readonly string profile;
        private readonly NativeProfile nativeProfile;
        private Layer background;
        private readonly Dictionary<int, ExpressionSlot> eyeSlots = new Dictionary<int, ExpressionSlot>();
        private readonly Dictionary<int, ExpressionSlot> mouthSlots = new Dictionary<int, ExpressionSlot>();
        private readonly Dictionary<int, Layer> otherSlots = new Dictionary<int, Layer>();
        private readonly Dictionary<string, Material> nativeMaterials = new Dictionary<string, Material>();
        private readonly Dictionary<string, Layer> extras = new Dictionary<string, Layer>();
        private readonly Dictionary<string, Layer> hints = new Dictionary<string, Layer>();
        private Layer selectedHint;
        private float moveRemaining, moveDuration;
        private Vector2 moveFrom, moveTarget;
        private bool wipeEnabled, oilApplying, catMunya, auxiliaryHint;
        private float wipeProgress, pendingWipeProgress;
        private int oilAlpha = 255;
        private bool groupedEyes;
        private readonly Queue<int> eyeQueue = new Queue<int>();
        private int eyeAct = -1;
        private int blinkCountdown;
        private bool doubleBlink;
        private float subclassAccumulator;
        private readonly List<Layer> fireflies = new List<Layer>();
        private int fireflyCountdown;
        private bool effectsStopped;
        private int starIndex;
        private int inputType;
        private Vector2? touchLayoutOrigin;
        private Vector2 baseScenePosition;
        private Vector2 interactionFocusOffset;
        private Vector2 interactionFocusTarget;
        private const float InteractionFocusEdgePadding = 10f;
        private const float InteractionFocusSmoothSpeed = 12f;
        private bool shakeHintEntering;
        private Vector2 pointerPosition;
        private int wipeStarFrames;
        private int shakeFrames, wetShirtAct;
        private int nativeState = 7;
        private int nextReleaseStage;
        private int movementState;
        private int nextCount;
        private bool swipeWaiting, pointerPressed;
        private bool beardWaiting, beardGrabbed, beardReturning, beardSucceeded;
        private Vector2 beardPosition, beardVelocity;
        public event Action<uint> SoundEffectRequested;
        private int pointerFrames;
        private Vector2 pointerStart;
        private Layer waitAnimation;
        private int particleType = -1;
        private int pikaMode, pikaFrame;
        private int shabonCountdown, shabonProgress, sprayFrames;
        private bool letterFading;
        private int letterAlpha = 255;
        private readonly int[] bubbleAlpha = new int[4];
        private readonly bool[] bubbleGrowing = new bool[4];
        private int[] heartValues, heartPrevious;
        private int heartFeedback;
        private readonly List<Layer> dynamicEffects = new List<Layer>();
        private readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();
        private readonly List<Layer> layers = new List<Layer>();
        private readonly List<Petal> petals = new List<Petal>();
        private readonly System.Random random = new System.Random(0x3924f0);
        private readonly Image fadeOverlay;
        private readonly bool landscape;
        private readonly Layer eye;
        private readonly Layer mouth;
        private readonly Layer transition;
        private readonly Part sparklePart;
        private readonly RectTransform sparkleAnchor;
        private readonly List<Layer> sparkles = new List<Layer>();
        private bool sparklesEnabled = true;
        private int sparkleCountdown;
        private float effectAccumulator;
        private readonly RectTransform hint;
        private readonly Layer touchHint;
        private readonly Layer microphoneHint;
        private bool touchHintTracking;
        private int touchHintAct;
        private bool petalsEnabled;
        private bool mouthPlaying;
        private int mouthExpression;
        private float fadeRemaining;
        private float fadeDuration;
        private float fadeFrom;
        private float fadeTo;
        private float elapsed;
        private bool waking;
        private bool wakeSecondPhase;
        private float startRemaining;
        private int nextFrames;
        private float nextAccumulator;
        private float petalAccumulator;
        private bool disposed;
        private Material additiveMaterial;

        public bool NativeBeardRequested => beardWaiting;
        public bool NativeSwipeRequested => swipeWaiting;
        public bool SwipeRequested => swipeWaiting;
        public bool IsInputFeedbackPlaying => touchHintAct == 2 && selectedHint != null &&
            selectedHint.Root.gameObject.activeInHierarchy && !selectedHint.Player.Finished;
        public bool IsNextStageReady => nextReleaseStage == 0 && nativeState is 7 or 12 or 16 or 20 or 24 or 28;
        public bool IsWakingUp => waking;
        public int MovementState => movementState;
        public bool IsBusy => !IsNextStageReady || sprayFrames > 0 || fadeRemaining > 0f || startRemaining > 0f ||
            moveRemaining > 0f || IsInputFeedbackPlaying || shakeFrames > 0;

        public bool IsActionComplete(int selector) => selector switch
        {
            4 or 5 or 6 or 7 => fadeRemaining <= 0,
            8 => shakeFrames == 0,
            9 => sprayFrames == 0,
            _ => true
        };
        public RectTransform Root => root;
        public RectTransform NativeContent => scene;
        public int LayerCount => layers.Count;
        public int TextureCount => sprites.Count;
        public bool HintVisible => hint != null && hint.gameObject.activeSelf;
        public float FadeCoverAlpha => fadeOverlay.color.a;
        public Color FadeCoverColor => fadeOverlay.color;
        public Vector2 TouchHintNativePosition => hint.anchoredPosition;
        public int TouchHintAnimation => touchHintAct;
        public bool FillViewport { get; set; }
        public void RefreshViewport() => Fit();

        public static LovePlusDreamPresentation Create(RectTransform parent) => Create(parent, 0x14002a0000000000UL);

        public static LovePlusDreamPresentation Create(RectTransform parent, ulong token, bool landscape = false)
        {
            var catalogAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Dream/catalog");
            if (catalogAsset == null) throw new InvalidDataException("Dream presentation catalog is not staged.");
            var entry = JsonConvert.DeserializeObject<Catalog>(catalogAsset.text).entries.FirstOrDefault(item => item.token == token.ToString("x16"));
            if (entry == null) throw new NotSupportedException("Unknown dream presentation token " + token.ToString("x16"));
            var profile = entry.profile;
            return new LovePlusDreamPresentation(parent, profile, landscape);
        }

        private LovePlusDreamPresentation(RectTransform owner, string profile, bool landscape)
        {
            this.profile = profile;
            this.landscape = landscape;
            parent = owner != null ? owner : throw new ArgumentNullException(nameof(owner));
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/Dream/" + profile + "/presentation");
            if (asset == null) throw new InvalidOperationException("Dream presentation is not staged. Run Stage Original Dream Presentation.");
            var document = JsonConvert.DeserializeObject<Document>(asset.text);
            if (document?.schema != "loveplus-dream-presentation-v1")
                throw new InvalidDataException("Unsupported dream presentation schema.");
            nativeProfile = document.native ?? throw new InvalidDataException("Missing native layout bindings.");
            root = Rect(profile + "Presentation", parent, landscape ? new Vector2(640, 320) : new Vector2(320, 640));
            if (!landscape) root.gameObject.AddComponent<RectMask2D>();
            native = Rect("NativeDreamCoordinates", root, new Vector2(640, 320));
            native.localEulerAngles = new Vector3(0, 0, landscape ? 0 : 90);
            scene = Rect("SceneCoordinates", native, new Vector2(640, 320));
            try
            {
                var definitions = new Dictionary<string, Part>();
                foreach (var part in document.parts)
                {
                    definitions.Add(part.name, part);
                    LoadTextures(part);
                }
                if (nativeProfile.initializer == "00394784") BuildHeartBackdrop();
                groupedEyes = nativeProfile.groupedEyes;
                var bgBinding = nativeProfile.bindings.Single(binding => binding.kind == "bg");
                var bg = background = BuildBinding(bgBinding, definitions, scene);
                foreach (var binding in nativeProfile.bindings)
                {
                    if (binding.kind == "bg") continue;
                    var container = string.IsNullOrEmpty(binding.anchor) ? scene : bg.Panes[binding.anchor];
                    var layer = BuildBinding(binding, definitions, container);
                    switch (binding.kind)
                    {
                        case "eye": eyeSlots.Add(binding.slot, new ExpressionSlot { Layer = layer }); break;
                        case "mouth": mouthSlots.Add(binding.slot, new ExpressionSlot { Layer = layer }); break;
                        case "other":
                            otherSlots.Add(binding.slot, layer);
                            if (!extras.ContainsKey(layer.Part.name)) extras.Add(layer.Part.name, layer);
                            break;
                        case "transition": transition = layer; layer.Root.gameObject.SetActive(false); break;
                        default: throw new InvalidDataException("Unknown native binding kind " + binding.kind);
                    }
                }
                eye = eyeSlots.TryGetValue(0, out var primaryEye) ? primaryEye.Layer : null;
                mouth = mouthSlots.TryGetValue(0, out var primaryMouth) ? primaryMouth.Layer : null;
                if (bg.Panes.TryGetValue("Pos_Kira", out sparkleAnchor))
                    definitions.TryGetValue("Effect_Kira", out sparklePart);
                sparklesEnabled = sparklePart != null;
                if (HasNativeHelper("00375304"))
                {
                    particleType = nativeProfile.helpers.First(call => call.address == "00375304").args[0];
                    // Native 375304 pools: leaf 3, petal/Sakura 8.
                    for (var index = 0; index < (particleType == 0 ? 3 : 8); index++)
                    {
                        var part = definitions[particleType == 0 ? "Leaf" : particleType == 1 ? "Petal" : "Sakura0" + index % 3];
                        var petal = new Petal { Layer = BuildLayer(part, scene) };
                        petals.Add(petal);
                        ResetPetal(petal);
                        petal.Layer.Root.gameObject.SetActive(false);
                    }
                }
                if (definitions.TryGetValue("Star", out var star))
                    for (var index = 0; index < 16; index++)
                    {
                        var layer = BuildLayer(star, scene);
                        extras.Add("Star" + index, layer);
                        layer.Root.gameObject.SetActive(false);
                    }
                if (definitions.TryGetValue("Firefly", out var firefly))
                {
                    BindFireflyPalette(firefly);
                    for (var index = 0; index < 5; index++)
                    {
                        var layer = BuildLayer(firefly, bg.Panes.TryGetValue("Pos_Firefly0" + index % 3, out var fireflyPosition) ? fireflyPosition : bg.Panes["Pos_Firefly"]);
                        fireflies.Add(layer);
                        layer.Root.gameObject.SetActive(false);
                    }
                }
                foreach (var name in new[] { "EF", "Shabon", "Spray" })
                    if (definitions.TryGetValue(name, out var effectPart))
                    {
                        var count = name == "Spray" ? 8 : name == "Shabon" ? 19 : 1;
                        for (var index = 0; index < count; index++)
                        {
                            var layer = BuildLayer(effectPart, scene);
                            dynamicEffects.Add(layer);
                            if (name == "EF") extras.Add("EF", layer);
                            layer.Root.gameObject.SetActive(false);
                        }
                    }
                if (HasNativeHelper("00372814") && definitions.TryGetValue("Effect_Shakou", out var sunlight))
                    for (var index = 0; index < 2; index++)
                    {
                        var layer = BuildLayer(sunlight, scene);
                        var sunlightType = nativeProfile.helpers.First(call => call.address == "00372814").args[0];
                        var scale = sunlightType == 1 ? new Vector3(-1.6f, 1.6f, 1) :
                            sunlightType == 4 || sunlightType == 9 ? Vector3.one : new Vector3(-1, 1, 1);
                        layer.Root.localScale = scale;
                        if (sunlightType == 3) { layer.Root.anchoredPosition = new Vector2(22, 28); layer.Root.localEulerAngles = new Vector3(0, 0, -15); }
                        if (sunlightType == 8) { layer.Root.anchoredPosition = new Vector2(-70, -18); layer.Root.localEulerAngles = new Vector3(0, 0, -20); }
                        var alpha = sunlightType == 2 || sunlightType == 7 ? 64 : sunlightType == 6 ? 128 : sunlightType == 4 ? 255 : 100;
                        SetLayerAlpha(layer, alpha / 255f); // 373314 per-subclass light configuration.
                        layer.Play(layer.Part.acts[0], true);
                        extras.Add("Sunlight" + index, layer);
                    }
                // The pointer belongs to the viewport, not to the moving BG.
                // Incoming touch positions are still in untransformed BG units.
                hint = Rect("TouchHint", native, new Vector2(16, 16));
                hint.localEulerAngles = new Vector3(0, 0, landscape ? 0 : -90);
                foreach (var name in definitions.Keys.Where(name => name.StartsWith("Touch", StringComparison.Ordinal) || name == "IconShake"))
                    if (definitions.TryGetValue(name, out var part))
                    {
                        var layer = BuildLayer(part, hint);
                        hints.Add(name, layer);
                        layer.Play(part.acts[0], true);
                        layer.Root.gameObject.SetActive(false);
                    }
                touchHint = hints["TouchHand"];
                hints.TryGetValue("TouchMike", out microphoneHint);
                selectedHint = touchHint;
                touchHint.Root.gameObject.SetActive(true);
                hint.gameObject.SetActive(false);
                foreach (var slot in eyeSlots.Keys) SetEye(0, slot);
                foreach (var slot in mouthSlots.Keys) SetMouth(0, slot);
                foreach (var call in nativeProfile.initial) ApplyNativeCall(call);
                // DreamSequence 39ff90..39ffb0 creates an opaque white cover
                // with zero duration. The script's drAction6/7 reveals the scene;
                // drStart changes its transform but does not clear this cover.
                var cover = Rect("Dream Native Fade Cover", root, Vector2.zero);
                cover.anchorMin = Vector2.zero;
                cover.anchorMax = Vector2.one;
                cover.offsetMin = cover.offsetMax = Vector2.zero;
                fadeOverlay = cover.gameObject.AddComponent<Image>();
                fadeOverlay.color = Color.white;
                fadeOverlay.raycastTarget = false;
                Fit();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void ApplyNativeCall(InitialCall call)
        {
            switch (call.address)
            {
                case "0037f8a8": SetEye(call.args[0], call.args[1]); break;
                case "0037fdc4": SetMouth(call.args[0], call.args[1]); break;
                case "0037fb40": PlayOther(call.args[0], call.args[1]); break;
                case "0037f860": background.Play(background.Part.acts[call.args[0]], true); break;
                case "0037fd08": eyeSlots[call.args[0]].Layer.Root.gameObject.SetActive(call.args[1] != 0); break;
                case "00380094": mouthSlots[call.args[0]].Layer.Root.gameObject.SetActive(call.args[1] != 0); break;
                case "0037b45c": case "00380204": SetOtherVisible(call.args[1], call.args[0] != 0); break;
            }
        }

        private bool HasNativeHelper(string address) => nativeProfile.helpers != null && Array.Exists(nativeProfile.helpers, call => call.address == address);

        private void LoadTextures(Part part)
        {
            foreach (var entry in part.textures)
            {
                Texture2D texture = null;
                if (part.name == "IconShake" && string.Equals(entry.name, "Icon_Shake.png", StringComparison.OrdinalIgnoreCase))
                    texture = LovePlus.Content.LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/DreamAuxiliary/Icon_Shake_Phone");
                if (texture == null)
                    texture = LovePlus.Content.LovePlusResources.Load<Texture2D>(entry.resource);
                if (texture == null) throw new InvalidDataException("Missing dream texture: " + entry.resource);
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapModeU = NativeWrap(entry.wrap_s);
                texture.wrapModeV = NativeWrap(entry.wrap_t);
                sprites.Add(part.name + "/" + Path.GetFileNameWithoutExtension(entry.name),
                    Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f, 1));
            }
        }

        private void BuildHeartBackdrop()
        {
            var part = LoadAuxiliary<Part>("scroll");
            LoadTextures(part);
            var scroll = BuildLayer(part, native);
            scroll.Root.SetAsFirstSibling();
            // 395cc4 selects one Scroll pane per screen mode. The combined
            // Unity view uses the horizontal pane across both logical screens.
            scroll.Panes["Null_SVR"].gameObject.SetActive(false);
            scroll.Panes["Null_SVL"].gameObject.SetActive(false);
            scroll.Play(part.acts[0], true);
        }

        private static void BindFireflyPalette(Part part)
        {
            var palettes = LoadAuxiliary<Dictionary<string, Dictionary<string, int[][]>>>("firefly-palettes");
            if (!palettes.TryGetValue(part.source_sha256, out var materials))
                throw new InvalidDataException("Missing authored dream firefly palette: " + part.source_sha256);
            foreach (var material in part.materials)
                material.texturePalette = materials[material.name];
        }

        private static T LoadAuxiliary<T>(string name)
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/UI/DreamAuxiliary/" + name);
            if (asset == null) throw new InvalidDataException("Missing original dream auxiliary resource: " + name);
            return JsonConvert.DeserializeObject<T>(asset.text);
        }

        private Layer BuildBinding(Binding binding, Dictionary<string, Part> definitions, RectTransform container)
        {
            var original = definitions[Path.GetFileNameWithoutExtension(binding.layout)];
            var part = new Part { name = original.name, layout = original.layout, textures = original.textures, materials = original.materials,
                acts = binding.acts.Select(name => original.acts.Single(act => act.sections.pat1.name == Path.GetFileNameWithoutExtension(name).Substring(original.name.Length + 1))).ToArray() };
            return BuildLayer(part, container);
        }

        private void PlayOther(int slot, int act)
        {
            if (!otherSlots.TryGetValue(slot, out var layer)) throw new InvalidDataException("Missing native other slot " + slot);
            if (act < 0 || act >= layer.Part.acts.Length) throw new ArgumentOutOfRangeException(nameof(act), "Unknown native other act for " + profile);
            layer.Play(layer.Part.acts[act], true);
        }

        private Layer BuildLayer(Part part, RectTransform container)
        {
            var layer = new Layer { Part = part, Root = Rect(part.name, container, Vector2.zero) };
            layers.Add(layer);
            foreach (var entry in part.textures)
                layer.Player.RegisterTexture(entry.name, sprites[part.name + "/" + Path.GetFileNameWithoutExtension(entry.name)]);
            foreach (var pane in part.layout.panes)
            {
                var paneParent = !string.IsNullOrEmpty(pane.parent) ? layer.Panes[pane.parent] : layer.Root;
                var rect = Rect(pane.name, paneParent, new Vector2(pane.width, pane.height));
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
                    if (part.paneUvBounds != null && part.paneUvBounds.TryGetValue(pane.name, out var uv))
                        dreamImage.SetTextureRegion(new Rect(uv[0], uv[1], uv[2], uv[3]));
                    image = dreamImage;
                    image.sprite = sprites[part.name + "/" + Path.GetFileNameWithoutExtension(pane.default_texture)];
                    image.raycastTarget = false;
                    var material = Array.Find(part.materials, candidate => candidate.name == pane.material);
                    if (material?.blend == null || material.blend.Length != 4)
                        throw new InvalidDataException("Missing native blend record: " + part.name + "/" + pane.material);
                    image.material = ResolveMaterial(material.blend, material.texturePalette);
                    image.color = new Color(pane.color_r / 255f, pane.color_g / 255f, pane.color_b / 255f,
                        pane.color_a / 255f * (HasAlphaAct(part, pane.name) ? 1f : pane.alpha / 255f));
                }
                rect.gameObject.SetActive(pane.visible);
                layer.Panes.Add(pane.name, rect);
                layer.Player.RegisterPane(pane.name, rect, image);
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

        private Material ResolveMaterial(int[] blend, int[][] palette)
        {
            var key = string.Join(",", blend);
            if (palette != null) key += ":" + string.Join(",", palette.SelectMany(color => color));
            if (palette == null && key == "1,4,5,0") return null;
            if (nativeMaterials.TryGetValue(key, out var cached)) return cached;
            string shaderName;
            if (key == "1,4,1,0") shaderName = "DreamAdditive";
            else if (palette != null || key == "1,3,1,0" || key == "1,0,2,0") shaderName = "DreamNativeBlend";
            else throw new NotSupportedException("Unsupported native material " + key);
            var shader = LovePlus.Content.LovePlusResources.Load<Shader>("LovePlusDemo/Shaders/" + shaderName);
            if (shader == null) throw new InvalidDataException("Missing native dream shader " + shaderName);
            var result = new Material(shader) { name = "Dream Native " + key };
            if (palette != null)
            {
                result.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                result.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                result.SetFloat("_UseTexturePalette", 1);
                result.SetVector("_TextureBlack", new Vector4(palette[0][0], palette[0][1], palette[0][2], palette[0][3]) / 255f);
                result.SetVector("_TextureWhite", new Vector4(palette[1][0], palette[1][1], palette[1][2], palette[1][3]) / 255f);
            }
            else if (shaderName == "DreamNativeBlend")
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

        private void Fit()
        {
            var size = root.sizeDelta;
            var scale = FillViewport
                ? Mathf.Max(parent.rect.width / size.x, parent.rect.height / size.y)
                : Mathf.Min(parent.rect.width / size.x, parent.rect.height / size.y);
            root.localScale = Vector3.one * Mathf.Max(.01f, scale);
            ClampSceneToViewport();
        }

        private Vector2 GetViewportMargin()
        {
            if (!FillViewport || root == null || parent == null) return Vector2.zero;
            var scale = Mathf.Max(.01f, root.localScale.x);
            return new Vector2(
                Mathf.Max(0, (640f - (landscape ? parent.rect.width : parent.rect.height) / scale) * .5f),
                Mathf.Max(0, (320f - (landscape ? parent.rect.height : parent.rect.width) / scale) * .5f));
        }

        private void ApplyScenePosition()
        {
            if (scene == null) return;
            var combined = baseScenePosition + interactionFocusOffset;
            if (!FillViewport)
            {
                scene.anchoredPosition = combined;
                return;
            }
            var margin = GetViewportMargin();
            scene.anchoredPosition = new Vector2(
                Mathf.Clamp(combined.x, -margin.x, margin.x),
                Mathf.Clamp(combined.y, -margin.y, margin.y));
        }

        private void ClampSceneToViewport() => ApplyScenePosition();

        public Vector2 CurrentSceneOffset => scene != null ? scene.anchoredPosition : Vector2.zero;

        /// <summary>
        /// Smoothly pans within the cover-cropped margin during touch/wipe interaction so targets near
        /// the top/bottom (or left/right) artwork edges remain fully visible and tappable, then returns
        /// to center when interaction ends.
        /// </summary>
        public void SetInteractionFocusBounds(bool active, float minX, float maxX, float minY, float maxY)
        {
            if (!FillViewport || !active)
            {
                interactionFocusTarget = Vector2.zero;
                return;
            }
            var margin = GetViewportMargin();
            if (margin.sqrMagnitude <= 0.01f)
            {
                interactionFocusTarget = Vector2.zero;
                return;
            }
            var clampedBase = new Vector2(
                Mathf.Clamp(baseScenePosition.x, -margin.x, margin.x),
                Mathf.Clamp(baseScenePosition.y, -margin.y, margin.y));
            interactionFocusTarget = new Vector2(
                ComputeAxisFocusOffset(minX, maxX, clampedBase.x, 320f - margin.x, margin.x),
                ComputeAxisFocusOffset(minY, maxY, clampedBase.y, 160f - margin.y, margin.y));
        }

        private static float ComputeAxisFocusOffset(float minVal, float maxVal, float basePos, float visibleHalf, float axisMargin)
        {
            if (axisMargin <= 0.5f) return 0f;
            var safeHalf = Mathf.Max(0f, visibleHalf - InteractionFocusEdgePadding);
            var needNegative = Mathf.Max(0f, (maxVal + basePos) - safeHalf);
            var needPositive = Mathf.Max(0f, (-safeHalf) - (minVal + basePos));
            float delta = 0f;
            if (needNegative > 0f && needPositive <= 0f) delta = -needNegative;
            else if (needPositive > 0f && needNegative <= 0f) delta = needPositive;
            else if (needNegative > 0f && needPositive > 0f) delta = (needPositive - needNegative) * 0.5f;
            var desiredTotal = Mathf.Clamp(basePos + delta, -axisMargin, axisMargin);
            return desiredTotal - basePos;
        }

        public bool TryScreenToNative(Vector2 screen, out Vector2 point)
        {
            var canvas = parent.GetComponentInParent<Canvas>();
            var camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(root, screen, camera))
            {
                point = default;
                return false;
            }
            return RectTransformUtility.ScreenPointToLocalPointInRectangle(scene, screen, camera, out point);
        }

        public void Start() { startRemaining = 20f / 60f; ResetPosition(); }
        public void Next()
        {
            // Wedding 0x37df80: 7 -> next 8. On the next update
            // 0x392bdc writes next 12; 0x37a44c releases only at 12.
            nextCount++;
            var trigger = nativeState + 1;
            var stage = nativeProfile.nextStages?.FirstOrDefault(item => item.trigger == trigger);
            if (stage != null) foreach (var call in stage.calls) ApplyNativeCall(call);
            nextReleaseStage = stage != null && stage.next is 12 or 16 or 20 or 24 or 28
                ? stage.next : Math.Min(28, Math.Max(12, ((trigger / 4) + 1) * 4));
            nativeState = trigger;
            nextFrames = profile == "NeneTaisho" ? 34 : 0;
            if (profile == "Manaka10") MoveTo(0, 0, 0);
            if (profile == "Rinko17") MoveTo(nextCount == 1 ? -30 : 60, 0, 0);
            if (profile == "Rinko02" && nextCount <= 3)
            {
                beardWaiting = true;
                beardGrabbed = beardReturning = false;
                pointerPressed = false;
            }
            if (profile == "Rinko12" && nextCount <= 2)
            {
                swipeWaiting = true;
                pointerPressed = false;
            }
            if (profile == "Rinko03" && nextCount <= 3)
            {
                pikaMode = nextCount == 2 ? 2 : 1;
                pikaFrame = 0;
                var anchor = background.Panes["Pos_Star0" + nextCount];
                for (var index = 0; index < 16; index++)
                {
                    var star = extras["Star" + index];
                    star.Root.SetParent(anchor, false);
                    star.Root.anchoredPosition = Vector2.zero;
                    star.Root.localScale = Vector3.one * (pikaMode == 1 ? .05f : 1f);
                    star.Root.gameObject.SetActive(true);
                    star.Play(star.Part.acts[pikaMode == 1 ? 4 : random.Next(3)], true);
                    var angle = (45 + index * 5.625f) * Mathf.Deg2Rad;
                    var speed = ((float)random.NextDouble() + .5f) * 15;
                    star.Drift = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * speed;
                }
            }
            if (profile == "Rinko08" && nextCount == 2) waitAnimation = otherSlots[0];
            effectsStopped = true;
            foreach (var firefly in fireflies) firefly.Root.gameObject.SetActive(false);
            foreach (var pair in extras)
                if (pair.Key.StartsWith("Sunlight", StringComparison.Ordinal)) pair.Value.Root.gameObject.SetActive(false);
            sparklesEnabled = false;
            foreach (var sparkle in sparkles) sparkle.Root.gameObject.SetActive(false);
            nextAccumulator = 0;
            ClearHint();
        }
        public void Wakeup() { ClearHint(); waking = true; wakeSecondPhase = false; SetFadeColor(Color.white); BeginFade(0, 720); }

        public void SetAction(int selector, uint durationMilliseconds)
        {
            switch (selector)
            {
                case 2: // Native mode flag 2.
                case 1: // Native mode flag 1; presentation has already built the HV scene.
                    break;
                case 13: // Original dispatcher and waiter both have no side effect.
                case 3: // Original 0x37e0b8 stores this selector without another side effect.
                    break;
                case 4:
                    SetFadeColor(Color.black);
                    BeginFade(0, durationMilliseconds);
                    break;
                case 5:
                    SetFadeColor(Color.white);
                    BeginFade(0, durationMilliseconds);
                    break;
                case 6:
                case 7:
                    BeginFade(1, durationMilliseconds);
                    break;
                case 12: // Sets bit 0x80; wedding 0x392a0c then updates the petal system.
                    petalsEnabled = true;
                    foreach (var petal in petals) petal.Layer.Root.gameObject.SetActive(true);
                    break;
                case 8:
                    shakeFrames = 15; // Native 37a44c: independent random -3..3 XY offsets for 15 updates.
                    break;
                case 9:
                    if (nativeProfile.vtableMethods["0x128"] == "00381c44")
                    {
                        wetShirtAct = Mathf.Min(12, wetShirtAct + 1);
                        PlayOther(0, Mathf.Min(wetShirtAct, otherSlots[0].Part.acts.Length - 1));
                        SetOtherVisible(0, true);
                        StartSpray();
                    }
                    else if (nativeProfile.vtableMethods["0x128"] != "0037b960") throw new NotSupportedException("Unknown native action9 implementation");
                    break;
                case 10:
                    if (nativeProfile.vtableMethods["0x138"] == "0037d24c") break;
                    if (profile != "RinkoCat") throw new NotSupportedException("Unknown native action10 implementation");
                    catMunya = !catMunya; // 391ab4 toggles +4b0; 391af4 gates it by voice activity.
                    ApplyMouth();
                    break;
                case 11: SelectHint("TouchMatch", true); break;
                case 14: SelectHint("TouchHand", true); break;
                case 15: SelectHint("TouchRaket", true); break;
                case 16: SelectHint("TouchHtowel", true); break;
                case 17: SelectHint("TouchSpoon", true); break;
                case 21: SelectHint("TouchKatana", true); break;
                case 22: SelectHint("IconShake", true); break;
                case 23: SelectHint("TouchMouth", true); break;
                case 24: SelectHint("TouchVolleyball", true); break;
                case 18: SelectHint("TouchPalm", true); break;
                case 19: SelectHint("TouchOil", true); break;
                case 20: SelectHint("TouchMike", true); break;
                case 25:
                    auxiliaryHint = !auxiliaryHint; // Native e3 bit 0x40, passed to the subclass hint helper.
                    SelectHint(HasNativeHelper("0039f824") ? "TouchMike" : "IconShake", auxiliaryHint);
                    break;
                default:
                    throw new NotSupportedException("Unsupported dream action selector " + selector);
            }
        }

        private void SelectHint(string name, bool enabled)
        {
            if (!hints.TryGetValue(name, out selectedHint))
                throw new NotSupportedException("Hint " + name + " is not staged for " + profile);
            foreach (var layer in hints.Values) layer.Root.gameObject.SetActive(layer == selectedHint);
            selectedHint.Play(selectedHint.Part.acts[0], true);
            touchHintAct = 0;
            shakeHintEntering = enabled && name == "IconShake";
            hint.gameObject.SetActive(enabled);
        }

        public void SetSpeechInputActive(bool active)
        {
            if (microphoneHint != null && ReferenceEquals(selectedHint, microphoneHint))
                hint.gameObject.SetActive(active);
        }

        public void PlayInputAccepted()
        {
            // Native 37ba9c/37c774 select act 2 on successful touch/wipe.
            // drWaitTouchIcon waits for that finite feedback, never for idle-loop act 0.
            if (!HintVisible || selectedHint == null || selectedHint.Part.acts.Length < 3) return;
            if (selectedHint.Part.acts[2].sections.pai1.loop) return;
            selectedHint.Play(selectedHint.Part.acts[2], true);
            touchHintAct = 2;
            shakeHintEntering = false;
        }

        public void MoveTo(float x, float y, int frames)
        {
            moveFrom = baseScenePosition;
            moveTarget = new Vector2(x, y);
            moveDuration = moveRemaining = Mathf.Max(0, frames) / 60f;
            movementState = frames > 0 ? 3 : 0;
            if (frames <= 0)
            {
                baseScenePosition = moveTarget;
                ApplyScenePosition();
            }
        }

        public void ResetPosition()
        {
            // Both currently authored reset sites return to the portrait's
            // base pose. Children and input stay on the same scene transform.
            touchLayoutOrigin = null;
            MoveTo(0, 0, 20);
            movementState = 2;
        }
        public void SetPointerPosition(float x, float y)
        {
            pointerPosition = new Vector2(x, y);
            if (HintVisible && (touchHintTracking || wipeEnabled))
                hint.anchoredPosition = native.InverseTransformPoint(scene.TransformPoint(pointerPosition));
            if (beardGrabbed && !beardReturning) UpdateBeardDrag(false);
        }
        public void ResetPointerInput()
        {
            pointerPressed = false;
            pointerFrames = 0;
            UpdateTouchHintAnimation();
            // Focus loss cancels input; it must never synthesize a successful release.
            if (beardGrabbed)
            {
                beardReturning = true;
                beardSucceeded = false;
                beardVelocity = Vector2.zero;
            }
        }

        public void SetPointerPressed(bool pressed)
        {
            if (pressed)
            {
                pointerStart = pointerPosition;
                pointerFrames = 0;
                pointerPressed = true;
                if (beardWaiting && !beardReturning && InsideNativePane(background.Panes["BeardDefault"], pointerPosition))
                {
                    beardGrabbed = true;
                    SetEye(3); SetMouth(3); PlayOther(0, 3); SetOtherVisible(1, true);
                    UpdateBeardDrag(false);
                }
            }
            else
            {
                if (profile == "Nene19" && pointerPressed &&
                    (Mathf.Abs(pointerPosition.x + 27) <= 36.5f && Mathf.Abs(pointerPosition.y - 6) <= 33.5f ||
                     Mathf.Abs(pointerPosition.x - 8) <= 38.5f && Mathf.Abs(pointerPosition.y + 72) <= 36))
                    SoundEffectRequested?.Invoke(0x010004df); // 3890fc native release hit regions.
                if (beardGrabbed && !beardReturning) UpdateBeardDrag(true);
                if (swipeWaiting && pointerPressed && pointerFrames < 30 && (pointerPosition - pointerStart).sqrMagnitude > 10000)
                {
                    swipeWaiting = false;
                    var effect = extras["EF"];
                    effect.Root.gameObject.SetActive(true);
                    effect.Play(effect.Part.acts[0], true);
                    SoundEffectRequested?.Invoke(0x010006b9);
                    waitAnimation = effect;
                }
                pointerPressed = false;
            }
            UpdateTouchHintAnimation();
        }

        private void UpdateTouchHintAnimation()
        {
            // 37d848 preserves a finite successful act2 before accepting the
            // next idle/pressed act. Repeated movement never restarts an act.
            if (!HintVisible || !(touchHintTracking || wipeEnabled) || selectedHint == null ||
                IsInputFeedbackPlaying || selectedHint.Part.acts.Length < 2) return;
            var act = pointerPressed ? 1 : 0;
            if (touchHintAct == act) return;
            selectedHint.Play(selectedHint.Part.acts[act], true);
            touchHintAct = act;
        }

        private bool InsideNativePane(RectTransform pane, Vector2 point) =>
            pane.rect.Contains(pane.InverseTransformPoint(scene.TransformPoint(point)));

        private Vector2 BeardPoint(string name) => scene.InverseTransformPoint(otherSlots[1].Panes[name].position);

        private void UpdateBeardDrag(bool released)
        {
            var origin = BeardPoint("BeardPull01");
            var length = Vector2.Distance(origin, BeardPoint("BeardPull_Length"));
            var distance = (pointerPosition - origin).sqrMagnitude;
            var limit = length * length * .8f;
            beardPosition = pointerPosition;
            var second = distance > limit * .5f;
            PlayOther(0, second ? 6 : 3);
            DrawBeard(second ? "BeardPull02" : "BeardPull01", pointerPosition, length);
            if (released || distance > limit || !InsideNativePane(background.Panes["BeardLimit"], pointerPosition))
            {
                beardReturning = true;
                beardSucceeded = distance > limit;
                beardVelocity = Vector2.zero;
                PlayOther(0, 3);
            }
        }

        private void DrawBeard(string name, Vector2 tip, float length)
        {
            var layer = otherSlots[1];
            var originPane = layer.Panes[name];
            var origin = (Vector2)scene.InverseTransformPoint(originPane.position);
            var direction = tip - origin;
            layer.Panes["BeardPull01"].gameObject.SetActive(name == "BeardPull01");
            layer.Panes["BeardPull02"].gameObject.SetActive(name == "BeardPull02");
            originPane.localScale = Vector3.one * Mathf.Max(.2f, direction.magnitude / length);
            originPane.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
        }

        private void AdvanceBeard()
        {
            if (!beardReturning) return;
            var rest = (Vector2)scene.InverseTransformPoint(background.Panes["BeardDefault"].position);
            beardVelocity = (beardPosition - rest) * .625f + beardVelocity * .625f;
            beardPosition -= beardVelocity;
            var length = Vector2.Distance(BeardPoint("BeardPull01"), BeardPoint("BeardPull_Length"));
            DrawBeard("BeardPull01", beardPosition, length);
            var difference = beardPosition - rest;
            if (Mathf.Abs(beardVelocity.x) > 1 || Mathf.Abs(beardVelocity.y) > 1 || Mathf.Abs(difference.x) > 1 || Mathf.Abs(difference.y) > 1) return;
            SetOtherVisible(1, false);
            SetEye(0); SetMouth(0); PlayOther(0, 4);
            beardReturning = beardGrabbed = false;
            if (beardSucceeded) beardWaiting = false;
        }

        public void SetInputType(int value) { inputType = value; }
        public void SetTouchLayoutActive(bool active)
        {
            // Save the visible portrait position before the scripted pan. The
            // same scene transform drives rendering and inverse hit testing.
            if (active)
            {
                if (inputType == 1 && !touchLayoutOrigin.HasValue)
                    touchLayoutOrigin = baseScenePosition;
                return;
            }
            if (!touchLayoutOrigin.HasValue) return;
            var origin = touchLayoutOrigin.Value;
            touchLayoutOrigin = null;
            MoveTo(origin.x, origin.y, 20);
            movementState = 2;
        }
        public void SetWipeEnabled(bool enabled) { wipeEnabled = enabled; wipeProgress = pendingWipeProgress = 0; }
        public void SetWipeProgress(float squaredDistance) { pendingWipeProgress = squaredDistance; }

        public void ChangeOther(int selector)
        {
            switch (nativeProfile.vtableMethods["0x11c"])
            {
                case "00392dd4": // Oil overlays: 0 no-op, 1 show, 2 rub-in.
                    if (selector == 0) return;
                    if (selector != 1 && selector != 2) throw new ArgumentOutOfRangeException(nameof(selector));
                    oilApplying = selector == 2;
                    oilAlpha = oilApplying ? 0 : 255;
                    ApplyOilAlpha();
                    return;
                case "0039745c": SetOtherVisible(0, true); return; // sweet-potato cheek
                case "0038c770": case "00383ec8": SetOtherVisible(0, selector >= 0); return;
                case "0038ea68": SetOtherVisible(0, selector == 1); return;
                case "00390320":
                    if (selector < 0 || selector > 5) throw new ArgumentOutOfRangeException(nameof(selector));
                    SetOtherVisible(selector / 2, selector % 2 == 0); return;
                case "00381388":
                    letterFading = selector < 0; letterAlpha = 255;
                    SetOtherVisible(0, true); SetLayerAlpha(otherSlots[0], 1); return;
                case "00381bf0": PlayOther(2, selector); return;
                case "0038861c":
                    if (selector < 0 || selector > 3) throw new ArgumentOutOfRangeException(nameof(selector));
                    bubbleGrowing[selector] = true; shabonProgress = selector + 1; return;
                case "0039529c": return; // original bx lr
                case "0037b40c": SetOtherVisible(0, true); PlayOther(0, selector); return;
                case "003838dc": SetOtherVisible(0, true); PlayOther(0, selector); return;
                case "0037b440": PlayOther(0, selector); return;
                default: throw new NotSupportedException("Unimplemented native other method " + nativeProfile.vtableMethods["0x11c"]);
            }
        }

        public void SetOtherVisible(int index, bool visible)
        {
            if (!otherSlots.TryGetValue(index, out var layer))
                throw new NotSupportedException("Unknown original extra layer " + index + " for " + profile);
            layer.Root.gameObject.SetActive(visible);
        }

        private void ApplyOilAlpha()
        {
            foreach (var name in new[] { "Body", "Arm", "Hip" })
                if (extras.TryGetValue(name, out var layer)) SetLayerAlpha(layer, oilAlpha / 255f);
        }

        private static void SetLayerAlpha(Layer layer, float alpha)
        {
            var group = layer.Root.GetComponent<CanvasGroup>();
            if (group == null) group = layer.Root.gameObject.AddComponent<CanvasGroup>();
            group.alpha = alpha;
        }

        private void AdvanceSubclass(float delta)
        {
            if (extras.TryGetValue("Eye01b", out var eyeExtra))
                eyeExtra.Root.gameObject.SetActive(eye != null && eyeAct == 0 && eye.Player.Finished);
            if (profile == "NeneTaisho" && nextFrames > 0 && extras.TryGetValue("FlowerMouth", out var flower))
            {
                SetLayerAlpha(flower, Mathf.Clamp01((nextFrames - 2) * 8 / 255f));
                if (nextFrames <= 2) flower.Root.gameObject.SetActive(false);
            }
            subclassAccumulator += delta * 60;
            while (subclassAccumulator >= 1)
            {
                subclassAccumulator -= 1;
                AdvanceEye();
                AdvanceBeard();
                if (pointerPressed) pointerFrames++;
                if (pikaMode != 0)
                {
                    pikaFrame++;
                    for (var index = 0; index < 16; index++)
                    {
                        var star = extras["Star" + index];
                        if (pikaMode == 1)
                        {
                            var progress = Mathf.Max(0, pikaFrame - index % 8) / 45f;
                            star.Root.localScale = Vector3.one * (.05f + progress);
                            star.Root.anchoredPosition = new Vector2((index < 8 ? 1 : -1) * Mathf.Pow(progress * 27, 2), 0);
                            star.Root.localEulerAngles += new Vector3(0, 0, 41);
                            if (progress > .25f && star.Act != star.Part.acts[3]) star.Play(star.Part.acts[3], true);
                        }
                        else
                        {
                            star.Root.anchoredPosition += star.Drift;
                            star.Drift.y -= .735f;
                        }
                    }
                    if (pikaFrame > (pikaMode == 1 ? 45 : 60))
                    {
                        pikaMode = 0;
                        for (var index = 0; index < 16; index++) extras["Star" + index].Root.gameObject.SetActive(false);
                    }
                }
                if (shakeFrames > 0)
                {
                    shakeFrames--;
                    background.Root.anchoredPosition = shakeFrames > 0 ? new Vector2(random.Next(7) - 3, random.Next(7) - 3) : Vector2.zero;
                }
                if (letterFading && otherSlots.TryGetValue(0, out var letter))
                {
                    letterAlpha = Mathf.Max(0, letterAlpha - 8);
                    SetLayerAlpha(letter, letterAlpha / 255f);
                    if (letterAlpha == 0) { letterFading = false; letter.Root.gameObject.SetActive(false); }
                }
                if (profile == "Nene18" && extras.TryGetValue("Bubble", out var bubble))
                    for (var index = 0; index < 4; index++)
                        if (bubbleGrowing[index])
                        {
                            bubbleAlpha[index] = Mathf.Min(255, bubbleAlpha[index] + 3);
                            var pane = bubble.Panes["Group0" + (index + 1)];
                            var group = pane.GetComponent<CanvasGroup>() ?? pane.gameObject.AddComponent<CanvasGroup>();
                            group.alpha = bubbleAlpha[index] / 255f;
                            bubbleGrowing[index] = bubbleAlpha[index] < 255;
                        }

                AdvanceDynamicEffects();
                foreach (var pair in extras)
                    if (!effectsStopped && pair.Key.StartsWith("Sunlight", StringComparison.Ordinal) && pair.Value.Player.Finished)
                        pair.Value.Play(pair.Value.Part.acts[0], true);
                if (profile == "ManakaSuntanOil")
                {
                    // 392eb4 compares the cumulative squared stroke distance once per update.
                    if (oilApplying && pendingWipeProgress > wipeProgress)
                    {
                        oilAlpha = Mathf.Min(255, oilAlpha + 4);
                        ApplyOilAlpha();
                    }
                    if (wipeEnabled && pendingWipeProgress > wipeProgress)
                    {
                        if (++wipeStarFrames % 2 == 0)
                        {
                            var star = extras["Star" + starIndex++ % 16];
                            star.Root.anchoredPosition = pointerPosition;
                            star.Root.gameObject.SetActive(true);
                            star.Play(star.Part.acts[0], true);
                        }
                    }
                    wipeProgress = pendingWipeProgress;
                    foreach (var pair in extras)
                    {
                        if (pair.Key.StartsWith("Star", StringComparison.Ordinal) && pair.Value.Player.Finished)
                            pair.Value.Root.gameObject.SetActive(false);
                        if (!effectsStopped && pair.Key.StartsWith("Sunlight", StringComparison.Ordinal) && pair.Value.Player.Finished)
                            pair.Value.Play(pair.Value.Part.acts[0], true);
                    }
                }
                if (fireflies.Count > 0 && !effectsStopped)
                {
                    if (--fireflyCountdown < 0)
                    {
                        fireflyCountdown = 90; // 38321c: 90 - 11 * +498; constructor initializes +498 to zero.
                        foreach (var layer in fireflies)
                            if (!layer.Root.gameObject.activeSelf)
                            {
                                layer.Root.anchoredPosition = new Vector2(-20 + (float)random.NextDouble() * 280, -190);
                                layer.Root.localScale = Vector3.one * (.5f + (float)random.NextDouble() * .5f);
                                layer.Root.gameObject.SetActive(true);
                                layer.Play(layer.Part.acts[0], true);
                                break;
                            }
                    }
                    foreach (var layer in fireflies)
                        if (layer.Root.gameObject.activeSelf)
                        {
                            // 3704fc chooses a new normalised drift vector every 15 native frames.
                            var position = layer.Root.anchoredPosition;
                            if (--layer.DriftFrames < 0)
                            {
                                layer.DriftFrames = 15;
                                layer.Drift = new Vector2(((float)random.NextDouble() * 5) * (random.Next(2) == 0 ? -1 : 1),
                                    (float)random.NextDouble() * 1.5f).normalized;
                            }
                            position += layer.Drift;
                            layer.Root.anchoredPosition = position;
                            if (position.y > 190 || Mathf.Abs(position.x) > 320) layer.Root.gameObject.SetActive(false);
                        }
                }
            }
        }

        private void StartSpray()
        {
            sprayFrames = 107; // 3760b8: ten travel updates, ninety-frame feedback, seven blink updates.
            foreach (var spray in dynamicEffects.Where(layer => layer.Part.name == "Spray"))
            {
                spray.Origin = new Vector2(-170, -130);
                var direction = pointerPosition - spray.Origin;
                var angle = (10 - (float)random.NextDouble() * 20) * Mathf.Deg2Rad;
                direction = new Vector2(direction.x * Mathf.Cos(angle) - direction.y * Mathf.Sin(angle), direction.x * Mathf.Sin(angle) + direction.y * Mathf.Cos(angle));
                direction *= 1.2f - (float)random.NextDouble() * .4f;
                spray.Target = spray.Origin + direction;
                spray.Drift = new Vector2(direction.y, -direction.x).normalized;
                spray.Root.anchoredPosition = spray.Origin;
                spray.Root.gameObject.SetActive(true);
                spray.Play(spray.Part.acts[random.Next(5)], true);
            }
        }

        private void AdvanceDynamicEffects()
        {
            if (profile == "Nene18" && !effectsStopped && --shabonCountdown <= 0)
            {
                shabonCountdown = 90 - 17 * shabonProgress;
                var bubble = dynamicEffects.FirstOrDefault(layer => layer.Part.name == "Shabon" && !layer.Root.gameObject.activeSelf);
                if (bubble != null)
                {
                    bubble.Root.anchoredPosition = new Vector2((float)random.NextDouble() * 400 - 200, -190);
                    bubble.Root.localScale = Vector3.one * (.5f + (float)random.NextDouble() * .5f);
                    bubble.Drift = new Vector2(0, 1 + (float)random.NextDouble() * 4);
                    bubble.Amplitude = (float)random.NextDouble() * 3;
                    bubble.Phase = 0;
                    bubble.PhaseSpeed = (.01f + (float)random.NextDouble() * .1f) * (random.Next(2) == 0 ? -1 : 1);
                    bubble.Root.gameObject.SetActive(true);
                    bubble.Play(bubble.Part.acts[random.Next(3)], true);
                }
            }
            foreach (var bubble in dynamicEffects.Where(layer => layer.Part.name == "Shabon" && layer.Root.gameObject.activeSelf))
            {
                bubble.Phase += bubble.PhaseSpeed;
                bubble.Root.anchoredPosition += new Vector2(bubble.Amplitude * Mathf.Sin(bubble.Phase), bubble.Drift.y);
                if (bubble.Root.anchoredPosition.y > 190) bubble.Root.gameObject.SetActive(false);
            }
            if (sprayFrames > 0)
            {
                var frame = 107 - sprayFrames--;
                if (frame == 10) SoundEffectRequested?.Invoke(0x010006a7);
                foreach (var spray in dynamicEffects.Where(layer => layer.Part.name == "Spray"))
                {
                    if (frame < 10)
                    {
                        var amount = frame / 10f;
                        spray.Root.anchoredPosition = Vector2.Lerp(spray.Origin, spray.Target, amount) + spray.Drift * (Mathf.Sin(amount * Mathf.PI) * 50);
                    }
                    if (frame >= 100) spray.Root.gameObject.SetActive(frame < 106 && frame % 2 == 0);
                }
            }
        }

        private void BeginFade(float target, uint milliseconds)
        {
            fadeFrom = fadeOverlay.color.a;
            fadeTo = 1f - target;
            fadeDuration = milliseconds / 1000f;
            fadeRemaining = fadeDuration;
            if (fadeDuration == 0) SetFadeAlpha(fadeTo);
        }

        private void SetFadeColor(Color color)
        {
            color.a = fadeOverlay.color.a;
            fadeOverlay.color = color;
        }

        private void SetFadeAlpha(float alpha)
        {
            var color = fadeOverlay.color;
            color.a = alpha;
            fadeOverlay.color = color;
        }

        public void SetEye(int expression) => SetEye(expression, 0);
        public void SetEye(int expression, int slot)
        {
            if (!eyeSlots.TryGetValue(slot, out var state)) throw new ArgumentOutOfRangeException(nameof(slot));
            if (expression < 0 || expression >= state.Layer.Part.acts.Length / (groupedEyes ? 3 : 1)) throw new ArgumentOutOfRangeException(nameof(expression));
            state.Queue.Clear();
            if (groupedEyes)
            {
                state.Queue.Enqueue(Mathf.Clamp(state.Act + 1, 0, state.Layer.Part.acts.Length - 1));
                state.Queue.Enqueue(expression * 3 + 2);
                state.Queue.Enqueue(expression * 3);
                if (!state.Layer.Player.Playing) PlayEye(state, state.Queue.Dequeue());
            }
            else PlayEye(state, expression);
            state.Blink = 10 + random.Next(120);
            state.DoubleBlink = false;
        }
        private void PlayEye(ExpressionSlot state, int act)
        {
            state.Act = act;
            state.Layer.Play(state.Layer.Part.acts[act], true);
            if (eye == state.Layer) eyeAct = act;
        }
        private void AdvanceEye()
        {
            foreach (var state in eyeSlots.Values)
            {
                if (!state.Layer.Player.Finished) continue;
                if (state.Queue.Count > 0)
                {
                    PlayEye(state, state.Queue.Dequeue());
                    state.Blink = 10 + random.Next(120);
                    state.DoubleBlink = false;
                    continue;
                }
                if (--state.Blink >= 0) continue;
                PlayEye(state, state.Act);
                if (!state.DoubleBlink && random.Next(100) < 30) { state.Blink = 0; state.DoubleBlink = true; }
                else { state.DoubleBlink = false; state.Blink = 10 + random.Next(120); }
            }
        }
        public void SetMouth(int expression) => SetMouth(expression, 0);
        public void SetMouth(int expression, int slot)
        {
            if (!mouthSlots.TryGetValue(slot, out var state)) throw new ArgumentOutOfRangeException(nameof(slot));
            if (expression < 0 || expression >= state.Layer.Part.acts.Length / 2) throw new ArgumentOutOfRangeException(nameof(expression));
            state.Expression = expression;
            ApplyMouth(state);
        }
        public void SetMouthPlaying(bool enabled) => SetMouthPlaying(enabled, 0);
        public void SetMouthPlaying(bool enabled, int slot)
        {
            if (!mouthSlots.TryGetValue(slot, out var state))
            {
                if (mouthSlots.Count == 0) return; // Native BG-only Pika sequel has no mouth layers.
                throw new ArgumentOutOfRangeException(nameof(slot));
            }
            if (state.Playing == enabled) return;
            state.Playing = enabled;
            ApplyMouth(state);
        }

        public void SetMouthShape(int slot, int shape)
        {
            if (!mouthSlots.TryGetValue(slot, out var state) || state.MouthShape == shape) return;
            state.MouthShape = shape;
            ApplyMouth(state);
        }
        private void ApplyMouth()
        {
            foreach (var state in mouthSlots.Values) ApplyMouth(state);
        }
        private void ApplyMouth(ExpressionSlot state)
        {
            var open = state.Playing && state.MouthShape != 0;
            state.Layer.Play(state.Layer.Part.acts[state.Expression * 2 + (open ? 0 : 1)], true);
            if (open && state.MouthShape > 0)
                // 379334/3795b8 feed the voiced mouth animation an explicit sample.
                state.Layer.FreezeAt((state.MouthShape - 1) * 5f);
            if (state.Layer == mouth && extras.TryGetValue("MunyaMouth", out var munya))
            {
                munya.Root.gameObject.SetActive(catMunya && open);
                munya.Play(munya.Part.acts[catMunya && open ? 0 : 1], true);
            }
        }

        public bool TryGetHeartPart(Vector2 nativePoint, out int part)
        {
            var names = new[] { "Bod_Head", "Bod_Ear", "Bod_Eye", "Bod_Mouth", "Bod_Heart", "Bod_Arm", "Bod_CRibbon", "Bod_HRibbon" };
            var ids = new[] { 3, 8, 1, 5, 7, 6, 0, 2 };
            var world = scene.TransformPoint(nativePoint);
            for (var index = 0; index < names.Length; index++)
                if (background.Panes.TryGetValue(names[index], out var pane) && pane.gameObject.activeInHierarchy && pane.rect.Contains(pane.InverseTransformPoint(world)))
                { part = ids[index]; return true; }
            part = -1; return false;
        }

        public void SetHeartPanelState(IReadOnlyList<int> values, int selected, int feedbackFrames)
        {
            if (profile != "Manaka05") throw new InvalidOperationException("Heart panel belongs to native dream:0:5.");
            if (values == null || values.Count != 9) throw new ArgumentException("Heart panel requires nine native values.");
            if (heartValues == null || !values.SequenceEqual(heartValues)) heartPrevious = heartValues;
            var previous = heartPrevious;
            heartValues = values.ToArray();
            heartFeedback = feedbackFrames;
            // 39538c: three original Num layers per row; freeze each at digit * 4 frames.
            for (var row = 0; row < 9; row++)
                for (var digit = 0; digit < 3; digit++)
                {
                    var layer = otherSlots[row * 3 + digit];
                    var act = feedbackFrames > 0 && previous != null ? (values[row] > previous[row] ? 1 : values[row] < previous[row] ? 2 : 0) : 0;
                    layer.Play(layer.Part.acts[act], true);
                    var number = Mathf.Clamp(feedbackFrames > 10 && previous != null ? previous[row] : values[row], 0, 999);
                    var value = digit == 0 ? number / 100 : digit == 1 ? number % 100 / 10 : number % 10;
                    layer.Advance(value * 4 / 60f);
                    layer.Frozen = true;
                    var changed = previous != null && values[row] != previous[row];
                    layer.Root.localScale = new Vector3(changed && feedbackFrames > 0 ? Mathf.Abs(Mathf.Cos(feedbackFrames * Mathf.PI / 20)) : 1, 1, 1);
                }
        }

        public void SetTouchHint(bool enabled, float x, float y)
        {
            touchHintTracking = enabled;
            if (enabled)
            {
                hint.anchoredPosition = new Vector2(x, y);
                touchHintAct = -1;
            }
            foreach (var layer in hints.Values) layer.Root.gameObject.SetActive(layer == selectedHint);
            hint.gameObject.SetActive(enabled);
            UpdateTouchHintAnimation();
        }

        public void ClearHint()
        {
            hint.gameObject.SetActive(false);
            touchHintTracking = false;
            selectedHint = touchHint;
            touchHintAct = -1;
            shakeHintEntering = false;
        }

        public void Advance(float deltaSeconds)
        {
            if (disposed) return;
            Fit();
            var delta = Mathf.Max(0, deltaSeconds);
            elapsed += delta;
            var feedbackWasPlaying = IsInputFeedbackPlaying;
            if (shakeHintEntering && selectedHint.Player.Finished)
            {
                selectedHint.Play(selectedHint.Part.acts[2], true);
                shakeHintEntering = false;
            }
            if (moveRemaining > 0)
            {
                moveRemaining = Mathf.Max(0, moveRemaining - delta);
                var amount = .5f - .5f * Mathf.Cos((1 - moveRemaining / moveDuration) * Mathf.PI);
                baseScenePosition = Vector2.Lerp(moveFrom, moveTarget, amount * amount);
                if (moveRemaining <= 0) movementState = 0;
            }
            if ((interactionFocusOffset - interactionFocusTarget).sqrMagnitude > 0.0001f)
            {
                var blend = 1f - Mathf.Exp(-delta * InteractionFocusSmoothSpeed);
                interactionFocusOffset = Vector2.Lerp(interactionFocusOffset, interactionFocusTarget, blend);
                if ((interactionFocusOffset - interactionFocusTarget).sqrMagnitude <= 0.01f)
                    interactionFocusOffset = interactionFocusTarget;
            }
            ApplyScenePosition();
            AdvanceSubclass(delta);
            startRemaining = Mathf.Max(0, startRemaining - delta);
            if (nextFrames > 0)
            {
                nextAccumulator += delta * 60;
                var frames = Mathf.FloorToInt(nextAccumulator + .0001f);
                nextFrames = Mathf.Max(0, nextFrames - frames);
                nextAccumulator -= frames;
            }
            foreach (var layer in layers) layer.Advance(delta);
            if (feedbackWasPlaying && !IsInputFeedbackPlaying) UpdateTouchHintAnimation();
            if (waitAnimation != null && waitAnimation.Player.Finished)
            {
                if (waitAnimation.Part.name == "EF") waitAnimation.Root.gameObject.SetActive(false);
                waitAnimation = null;
            }
            if (nextReleaseStage != 0 && nextFrames == 0 && !beardWaiting && !swipeWaiting && pikaMode == 0 && waitAnimation == null)
            {
                nativeState = nextReleaseStage;
                nextReleaseStage = 0;
            }
            if (sparklesEnabled)
            {
                foreach (var sparkle in sparkles)
                    if (sparkle.Player.Finished) sparkle.Root.gameObject.SetActive(false);
                effectAccumulator += delta * 60;
                while (effectAccumulator >= 1)
                {
                    effectAccumulator -= 1;
                    if (--sparkleCountdown < 0)
                    {
                        SpawnSparkle();
                        sparkleCountdown = random.Next(5);
                    }
                }
            }
            if (fadeRemaining > 0)
            {
                fadeRemaining = Mathf.Max(0, fadeRemaining - delta);
                // Native 6a9444 / 6a9580 use a constant alpha velocity.
                SetFadeAlpha(Mathf.Lerp(fadeFrom, fadeTo, 1 - fadeRemaining / fadeDuration));
            }
            if (waking && fadeRemaining <= 0)
            {
                if (!wakeSecondPhase)
                {
                    native.gameObject.SetActive(false);
                    scene.gameObject.SetActive(false);
                    petalsEnabled = false;
                    wakeSecondPhase = true;
                    BeginFade(1, 720);
                }
                else waking = false;
            }
            
            if (petalsEnabled)
            {
                // Native particle updates are fixed frame steps; retaining that
                // clock makes captures deterministic at different host frame rates.
                petalAccumulator += delta * 60;
                while (petalAccumulator >= 1)
                {
                    petalAccumulator -= 1;
                    foreach (var petal in petals)
                    {
                        var angle = (petal.Angle + Mathf.Sin(petal.Phase * Mathf.Deg2Rad) * 27) * Mathf.Deg2Rad;
                        petal.Layer.Root.anchoredPosition += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * petal.Speed;
                        petal.Phase += petal.PhaseSpeed;
                        var position = petal.Layer.Root.anchoredPosition;
                        if (position.x < -320 || position.y < -200 || position.y > 300) ResetPetal(petal);
                    }
                }
            }
        }

        private void SpawnSparkle()
        {
            Layer sparkle = null;
            foreach (var candidate in sparkles)
                if (!candidate.Root.gameObject.activeSelf) { sparkle = candidate; break; }
            if (sparkle == null)
            {
                if (sparkles.Count >= 31) return;
                sparkle = BuildLayer(sparklePart, sparkleAnchor);
                sparkles.Add(sparkle);
            }
            // 0x392a0c attaches type-1 Effect_Kira to Pos_Kira. The source
            // animation is preserved; its RNG seed is deterministic for replay.
            Vector2 position;
            do
            {
                position = new Vector2((float)random.NextDouble() * 640 - 320,
                    (float)random.NextDouble() * 320 - 160);
            } while (SparkleExcluded(position));
            sparkle.Root.anchoredPosition = position;
            sparkle.Root.localScale = Vector3.one * (.5f + (float)random.NextDouble());
            sparkle.Root.gameObject.SetActive(true);
            sparkle.Play(sparklePart.acts[0], true);
        }

        private static bool SparkleExcluded(Vector2 point)
        {
            // Original ARM 0x3718cc/0x3718f4/0x37191c/0x371944,
            // s2..s5 arguments to 0x37147c, excluded from type-1 sparkles.
            return Inside(182, 40, 90, 90) || Inside(28, 25, 218, 62) ||
                Inside(-91, -42, 458, 75) || Inside(-148, -119, 344, 82);
            bool Inside(float x, float y, float width, float height) =>
                point.x > x - width / 2 && point.x < x + width / 2 &&
                point.y > y - height / 2 && point.y < y + height / 2;
        }

        private void ResetPetal(Petal petal)
        {
            // 0x36dcec type 1: three spawn bands, angle 190..260,
            // speed 1..3 and phase speed +/-3..9 degrees per native frame.
            var band = random.Next(3);
            petal.Layer.Root.anchoredPosition = new Vector2((float)random.NextDouble() * 100 + band * 150,
                (float)random.NextDouble() * 120 + (band == 2 ? 60 : 120));
            petal.Angle = 190 + (float)random.NextDouble() * 70;
            petal.Speed = particleType == 0 ? 2.5f + (float)random.NextDouble() * 2 : particleType == 2 ? 4 + (float)random.NextDouble() * 2 : particleType == 3 ? 2 + (float)random.NextDouble() * 3 : 1 + (float)random.NextDouble() * 2;
            petal.Phase = 0;
            petal.PhaseSpeed = (3 + (float)random.NextDouble() * 6) * (random.Next(2) == 0 ? -1 : 1);
            petal.Layer.Play(petal.Layer.Part.acts[random.Next(petal.Layer.Part.acts.Length)], true);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (root != null) DestroyOwned(root.gameObject);
            foreach (var sprite in sprites.Values) DestroyOwned(sprite);
            sprites.Clear();
            if (additiveMaterial != null) DestroyOwned(additiveMaterial);
            foreach (var material in nativeMaterials.Values) DestroyOwned(material);
        }

        private static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
