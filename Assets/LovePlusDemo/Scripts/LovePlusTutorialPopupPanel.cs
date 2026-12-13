using System;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Type9 view. The presenter reports completion after its actual
    /// closing window update, independently of the button's selected result.</summary>
    public sealed class LovePlusTutorialPopupPanel : MonoBehaviour
    {
        [Serializable] private sealed class ImageEntry { public int index; public string resource; }
        [Serializable] private sealed class Catalog
        {
            public string schema;
            public ImageEntry[] images;
        }
        private const string ResourceRoot = "LovePlusDemo/UI/TutorialPopup/";
        private Transform parent;
        private Font font;
        private Func<int, string> text;
        private Catalog catalog;
        private GameObject root;
        private CanvasGroup group;
        private LovePlusTutorialPopupFade fade;
        private bool closing;
        private double frameRemainder;
        private Action closed;
        private Action<Exception> failed;
        private Action<uint> playSound;
        private int generation;
        public bool IsVisible => root != null && root.activeInHierarchy;
        public bool CanSelect => IsVisible && group != null && group.interactable;

        public void Initialize(Transform parent, Font font, Func<int, string> text, Action<uint> playSound = null)
        {
            this.parent = parent ?? throw new ArgumentNullException(nameof(parent));
            this.font = font ?? throw new ArgumentNullException(nameof(font));
            this.text = text ?? throw new ArgumentNullException(nameof(text));
            this.playSound = playSound;
        }

        public void Show(LovePlusTutorialPopupSession.Request request, Func<uint, bool> select, Action closed,
            Action<Exception> failed)
        {
            HideImmediately();
            this.closed = closed ?? throw new ArgumentNullException(nameof(closed));
            this.failed = failed ?? throw new ArgumentNullException(nameof(failed));
            if (catalog == null)
            {
                var asset = LovePlusResources.Load<TextAsset>(ResourceRoot + "catalog");
                if (asset == null) throw new InvalidOperationException("Matching tutorial popup content is not installed.");
                catalog = JsonConvert.DeserializeObject<Catalog>(asset.text);
                if (catalog?.schema != "loveplus-tutorial-popup-v1" || catalog.images?.Length != 44)
                    throw new FormatException("Invalid retail tutorial popup catalog.");
                for (var i = 0; i < 44; i++)
                    if (catalog.images[i]?.index != i || string.IsNullOrEmpty(catalog.images[i].resource))
                        throw new FormatException("Tutorial image indices are incomplete.");
            }
            var version = generation;
            root = Rect("Original Tutorial Popup", parent, Vector2.zero, Vector2.zero);
            LovePlusUiOverlayLayer.Apply(root);
            var area = (RectTransform)root.transform;
            area.anchorMin = Vector2.zero; area.anchorMax = Vector2.one;
            area.offsetMin = area.offsetMax = Vector2.zero;
            var blocker = root.AddComponent<Image>();
            blocker.color = new Color(0, 0, 0, .25f);
            group = root.AddComponent<CanvasGroup>();
            fade = new LovePlusTutorialPopupFade(false);
            group.alpha = 0; group.interactable = false;
            var hasImage = request.ImageIndex >= 0;
            if (hasImage)
            {
                if (request.ImageIndex >= 44) throw new NotSupportedException("Unknown native tutorial image index.");
                Picture("Tutorial Image " + request.ImageIndex, root.transform,
                    catalog.images[request.ImageIndex].resource, new Vector2(0, 110), new Vector2(224, 200));
            }
            var window = Picture("Tutorial Text Window", root.transform, ResourceRoot + "C_Com_Win01",
                new Vector2(0, hasImage ? -110 : 0), new Vector2(228, 198));
            Picture("Tutorial Title Bar", window, ResourceRoot + "C_Com_Win01_t09", new Vector2(0, 73), new Vector2(128, 12));
            Picture("Tutorial Left Mark", window, ResourceRoot + "C_Com_Win01_Obj09_L01", new Vector2(-75, 50), new Vector2(72, 16));
            Picture("Tutorial Right Mark", window, ResourceRoot + "C_Com_Win01_Obj09_R01", new Vector2(75, 50), new Vector2(72, 16));
            Label("Tutorial Title", window, text(request.TitleIndex), new Vector2(0, 50), new Vector2(188, 18), 11);
            var viewport = Rect("Tutorial Body Viewport", window, new Vector2(-2, -5), new Vector2(190, 90));
            viewport.AddComponent<RectMask2D>();
            viewport.AddComponent<Image>().color = Color.clear;
            var body = Label("Tutorial Body", viewport.transform, text(request.TextIndex), Vector2.zero, new Vector2(190, 90), 11);
            body.alignment = TextAnchor.UpperCenter;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.rectTransform.anchorMin = new Vector2(0, 1); body.rectTransform.anchorMax = Vector2.one;
            body.rectTransform.pivot = new Vector2(.5f, 1); body.rectTransform.sizeDelta = new Vector2(0, 90);
            body.gameObject.AddComponent<LayoutElement>().minHeight = 90;
            body.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.AddComponent<ScrollRect>();
            scroll.viewport = (RectTransform)viewport.transform; scroll.content = body.rectTransform;
            scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 18;
            var track = Rect("Tutorial Scrollbar", window, new Vector2(100, -5), new Vector2(4, 90));
            track.AddComponent<Image>().color = new Color(.88f, .9f, .9f);
            var handle = Rect("Tutorial Scroll Handle", track.transform, Vector2.zero, new Vector2(4, 20));
            ((RectTransform)handle.transform).sizeDelta = Vector2.zero;
            var handleImage = handle.AddComponent<Image>(); handleImage.color = new Color(.55f, .8f, .8f);
            var scrollbar = track.AddComponent<Scrollbar>();
            scrollbar.handleRect = (RectTransform)handle.transform; scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;
            Canvas.ForceUpdateCanvases(); scroll.verticalNormalizedPosition = 1;

            void Choose(uint result)
            {
                var onFailure = failed;
                try
                {
                    if (version != generation || root == null || !group.interactable || !select(result)) return;
                    group.interactable = false;
                    closing = true;
                    fade = new LovePlusTutorialPopupFade(true);
                    group.alpha = 1;
                }
                catch (Exception error) { HideImmediately(); onFailure?.Invoke(error); }
            }
            if (request.Buttons == 2)
            {
                Button("Tutorial Yes", window, "C_Com_Win_Btn_Yes_Off", "C_Com_Win_Btn_Yes_Press",
                    new Vector2(54, -74), new Vector2(96, 40), version, () => Choose(1));
                Button("Tutorial No", window, "C_Com_Win_Btn_No_Off", "C_Com_Win_Btn_No_Press",
                    new Vector2(-54, -74), new Vector2(96, 40), version, () => Choose(2));
            }
            else
            {
                var next = request.Buttons == 6;
                Button(next ? "Tutorial Next" : "Tutorial OK", window,
                    next ? "C_Com_Win01_Btn01_Next_Off" : "C_Com_Win01_Btn01_Off",
                    next ? "C_Com_Win01_Btn01_Next_Press" : "C_Com_Win01_Btn01_Ok_Press",
                    new Vector2(0, -74), new Vector2(148, 40), version, () => Choose(1));
            }
        }

        private void Update()
        {
            if (root == null) return;
            var onFailure = failed;
            try
            {
                //The native app supplies an integer60Hz delta. Keep fractional
                //Unity frames across open/close, then sample BEFORE adding it.
                frameRemainder += Time.unscaledDeltaTime * 60.0;
                var delta = (uint)Math.Floor(frameRemainder);
                frameRemainder -= delta;
                if (fade == null) return;
                fade.Advance(delta);
                group.alpha = fade.Alpha / 255f;
                if (!fade.IsComplete) return;
                fade = null;
                if (!closing) { group.interactable = true; return; }
                var callback = closed;
                HideImmediately();
                callback();
            }
            catch (Exception error)
            {
                HideImmediately();
                onFailure?.Invoke(error);
            }
        }

        public void HideImmediately()
        {
            generation++;
            fade = null; closing = false; group = null;
            closed = null; failed = null; frameRemainder = 0;
            if (root == null) return;
            root.SetActive(false);
            Destroy(root); root = null;
        }

        private static GameObject Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var value = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)value.transform; rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = position; rect.sizeDelta = size;
            return value;
        }

        private static Transform Picture(string name, Transform parent, string resource, Vector2 position, Vector2 size)
        {
            var value = Rect(name, parent, position, size);
            var image = value.AddComponent<RawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(resource) ??
                throw new InvalidOperationException("Missing tutorial texture: " + resource);
            image.raycastTarget = false;
            return value.transform;
        }

        private Text Label(string name, Transform parent, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var label = Rect(name, parent, position, size).AddComponent<Text>();
            label.text = value; label.font = font; label.fontSize = fontSize;
            label.color = new Color32(58, 58, 58, 255); label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.raycastTarget = false;
            return label;
        }

        private void Button(string name, Transform parent, string normal, string pressed,
            Vector2 position, Vector2 size, int version, Action action)
        {
            var node = Picture(name, parent, ResourceRoot + normal, position, size);
            var image = node.GetComponent<RawImage>(); image.raycastTarget = true;
            var button = node.gameObject.AddComponent<UnityEngine.UI.Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.None;
            var normalTexture = image.texture;
            var pressedTexture = LovePlusResources.Load<Texture2D>(ResourceRoot + pressed) ??
                throw new InvalidOperationException("Missing tutorial pressed texture: " + pressed);
            var trigger = node.gameObject.AddComponent<EventTrigger>();
            var rect = (RectTransform)node;
            bool Current() => version == generation && CanSelect && button != null &&
                button.IsInteractable() && button.gameObject.activeInHierarchy;
            void Release()
            {
                if (version != generation || image == null) return;
                image.texture = normalTexture;
                rect.anchoredPosition = position;
            }
            var down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
            down.callback.AddListener(_ =>
            {
                if (!Current()) return;
                image.texture = pressedTexture;
                rect.anchoredPosition = position + new Vector2(LovePlusTutorialPopupMotionData.PressX,
                    LovePlusTutorialPopupMotionData.PressY);
                try { playSound?.Invoke(LovePlusTutorialPopupMotionData.PressSound); }
                catch (Exception error)
                {
                    var callback = failed; HideImmediately(); callback?.Invoke(error);
                }
            });
            var up = new EventTrigger.Entry { eventID = EventTriggerType.PointerUp };
            up.callback.AddListener(_ => Release());
            var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => Release());
            trigger.triggers.Add(down); trigger.triggers.Add(up); trigger.triggers.Add(exit);
            button.onClick.AddListener(() =>
            {
                if (!Current()) return;
                var onFailure = failed;
                try
                {
                    playSound?.Invoke(LovePlusTutorialPopupMotionData.ReleaseSound);
                    action();
                }
                catch (Exception error) { HideImmediately(); onFailure?.Invoke(error); }
            });
        }

        private void OnDestroy() => HideImmediately();
    }
}
