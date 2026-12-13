using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace LovePlus.Demo
{
    /// <summary>Read-only, modal photograph browser. Owns decoded textures and
    /// releases them on navigation, close, disable and parent destruction.</summary>
    public sealed class LovePlusPhotoViewer : MonoBehaviour
    {
        private IReadOnlyList<LovePlusPhotoAlbumEntry> entries;
        private Texture2D texture;
        private RawImage image;
        private AspectRatioFitter fit;
        private Text status;
        private Button previous;
        private Button next;
        private int index;
        private GameObject previousFocus;
        private bool ownsFocus;
        private readonly List<Selectable> blocked = new List<Selectable>();
        public int Index => index;

        private static readonly Color TitleInk = new Color(0.24f, 0.30f, 0.34f, 1f);
        private static readonly Color CounterInk = new Color(0.39f, 0.45f, 0.49f, 1f);

        public static LovePlusPhotoViewer Open(Transform parent, Font font,
            IReadOnlyList<LovePlusPhotoAlbumEntry> photographs, string title, Action<uint> playSound = null)
        {
            if (photographs == null || photographs.Count == 0) throw new ArgumentException("No photographs.", nameof(photographs));
            var existing = parent.GetComponentInChildren<LovePlusPhotoViewer>();
            if (existing != null) return existing;
            var controls = parent.GetComponentsInChildren<Selectable>();
            var root = LovePlusOriginalLayoutUi.Rect("Calendar photographs", parent, Vector2.zero, Vector2.zero);
            root.anchorMin = Vector2.zero; root.anchorMax = Vector2.one;
            root.offsetMin = root.offsetMax = Vector2.zero;
            root.SetAsLastSibling();
            var ownerCanvas = parent.GetComponentInParent<Canvas>();
            if (ownerCanvas != null && ownerCanvas.renderMode != RenderMode.WorldSpace)
            {
                var modalCanvas = root.gameObject.AddComponent<Canvas>();
                modalCanvas.overrideSorting = true;
                modalCanvas.sortingOrder = ownerCanvas.sortingOrder + 20;
                root.gameObject.AddComponent<GraphicRaycaster>();
            }
            var backdrop = root.gameObject.AddComponent<Image>();
            backdrop.color = new Color(0.04f, 0.08f, 0.11f, 0.78f);
            var viewer = root.gameObject.AddComponent<LovePlusPhotoViewer>();
            viewer.entries = photographs;
            viewer.previousFocus = EventSystem.current?.currentSelectedGameObject;
            viewer.ownsFocus = EventSystem.current != null;
            foreach (var control in controls)
                if (control.interactable) { viewer.blocked.Add(control); control.interactable = false; }

            const float cardWidth = 232f;
            const float cardHeight = 368f;
            var dialog = LovePlusOriginalLayoutUi.Rect("Viewer content", root, Vector2.zero, new Vector2(cardWidth, cardHeight));
            var availW = root.rect.width > 1f ? root.rect.width - 12f : cardWidth;
            var availH = root.rect.height > 1f ? root.rect.height - 24f : cardHeight;
            var scale = Mathf.Min(1f, availW / cardWidth, availH / cardHeight);
            dialog.localScale = Vector3.one * Mathf.Max(.1f, scale);

            var frame = LovePlusWindowFrame.Create(dialog, "Photo Frame", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(cardWidth, cardHeight));
            frame.raycastTarget = false;

            // Smaller, refined date title with subtle divider.
            AddText(dialog, font, title, new Vector2(0, 161), new Vector2(204, 22), 11, TitleInk);
            var divider = LovePlusOriginalLayoutUi.Rect("Header Divider", dialog, new Vector2(0, 148), new Vector2(198, 1))
                .gameObject.AddComponent<Image>();
            divider.color = new Color(0.75f, 0.82f, 0.85f, 0.7f);
            divider.raycastTarget = false;

            // Clean light photo mat around the image bounds.
            var mat = LovePlusOriginalLayoutUi.Rect("Photo Mat", dialog, new Vector2(0, 14), new Vector2(208, 250))
                .gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            mat.Configure(6f);
            mat.color = new Color(0.92f, 0.95f, 0.96f, 1f);
            mat.raycastTarget = false;

            // A fixed parent box confines both portrait and landscape photos.
            var box = LovePlusOriginalLayoutUi.Rect("Image bounds", dialog, new Vector2(0, 14), new Vector2(198, 240));
            var area = LovePlusOriginalLayoutUi.Rect("Photograph area", box, Vector2.zero, new Vector2(198, 240));
            viewer.image = area.gameObject.AddComponent<RawImage>(); viewer.image.raycastTarget = false;
            viewer.fit = area.gameObject.AddComponent<AspectRatioFitter>();
            viewer.fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;

            viewer.status = AddText(dialog, font, "", new Vector2(0, -122), new Vector2(196, 22), 10, CounterInk);
            viewer.previous = AddCommonButton(dialog, font, "Photo ‹", "‹", new Vector2(-72, -154), new Vector2(44, 28), 14,
                () => Page(-1), playSound);
            var close = AddCommonButton(dialog, font, "Photo 关闭", "关闭", new Vector2(0, -154), new Vector2(88, 28), 11, () =>
            {
                if (!viewer.isActiveAndEnabled) return;
                playSound?.Invoke(0x0100031bu);
                viewer.Close();
            }, playSound);
            viewer.next = AddCommonButton(dialog, font, "Photo ›", "›", new Vector2(72, -154), new Vector2(44, 28), 14,
                () => Page(1), playSound);
            viewer.Show(0);
            EventSystem.current?.SetSelectedGameObject(close.gameObject);
            return viewer;

            void Page(int direction)
            {
                if (!viewer.isActiveAndEnabled) return;
                var oldIndex = viewer.Index;
                viewer.Move(direction);
                if (viewer.Index != oldIndex) playSound?.Invoke(0x0100031au);
            }
        }
        public void Move(int direction)
        {
            if (direction != -1 && direction != 1) throw new ArgumentOutOfRangeException(nameof(direction));
            var target = index + direction;
            if (target >= 0 && target < entries.Count) Show(target);
        }
        private void Show(int target)
        {
            ReleaseTexture(); index = target;
            var entry = entries[index];
            image.enabled = false;
            try
            {
                if (!entry.IsAvailable) throw new IOException(entry.Error);
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!texture.LoadImage(File.ReadAllBytes(entry.ImagePath))) throw new IOException("照片无法解码。");
                image.texture = texture; image.enabled = true;
                fit.aspectRatio = (float)texture.width / texture.height;
                status.text = $"{index + 1} / {entries.Count}";
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                ReleaseTexture(); status.text = $"{index + 1} / {entries.Count}\n照片无法读取";
                Debug.LogWarning("Calendar photograph: " + error.Message);
            }
            previous.interactable = index > 0;
            next.interactable = index + 1 < entries.Count;
            SetButtonVisualEnabled(previous, previous.interactable);
            SetButtonVisualEnabled(next, next.interactable);
        }
        public void Close() { ReleaseTexture(); RestoreControls(); gameObject.SetActive(false); LovePlusOriginalLayoutUi.DisposeObject(gameObject); }
        private void ReleaseTexture()
        {
            if (image != null) image.texture = null;
            if (texture != null) { LovePlusOriginalLayoutUi.DisposeObject(texture); texture = null; }
        }
        private void RestoreControls()
        {
            foreach (var control in blocked) if (control != null) control.interactable = true;
            blocked.Clear();
            if (ownsFocus && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(previousFocus != null && previousFocus.activeInHierarchy ? previousFocus : null);
                ownsFocus = false;
            }
        }
        private void OnDisable() { ReleaseTexture(); RestoreControls(); }
        private void OnDestroy() { ReleaseTexture(); RestoreControls(); }
        private static Text AddText(Transform parent, Font font, string value, Vector2 position, Vector2 size,
            int fontSize, Color color)
        {
            var text = LovePlusOriginalLayoutUi.Rect("Label", parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.fontSize = fontSize; text.text = value;
            text.alignment = TextAnchor.MiddleCenter; text.color = color; text.raycastTarget = false;
            return text;
        }
        private static Button AddCommonButton(Transform parent, Font font, string name, string value,
            Vector2 position, Vector2 size, int fontSize, Action action, Action<uint> playSound)
        {
            var button = LovePlusStandardButton.Create(parent, font, name, value, position, size, action);
            button.Label.fontSize = button.Label.resizeTextMaxSize = fontSize;
            button.Label.color = TitleInk;
            if (playSound != null) LovePlusButtonPressSound.Bind(button, () => playSound(0x01000319u));
            return button;
        }
        private static void SetButtonVisualEnabled(Button button, bool enabled)
        {
            if (button == null) return;
            var group = button.GetComponent<CanvasGroup>();
            if (group == null) group = button.gameObject.AddComponent<CanvasGroup>();
            group.alpha = enabled ? 1f : 0.42f;
        }
    }
}
