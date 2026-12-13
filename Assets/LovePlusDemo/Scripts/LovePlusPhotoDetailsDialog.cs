using System;
using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>The original Album data panel: editable title, metadata and immediate ON/OFF selection.</summary>
    public sealed class LovePlusPhotoDetailsDialog : MonoBehaviour
    {
        private InputField titleInput;
        private Text error;
        private LovePlusRoundedRectGraphic onFrame, offFrame;
        private Action<string, bool?> save;
        private Action closed;
        private Action<uint> playSound;
        private string savedTitle;
        private bool? favorite, savedFavorite;
        private bool closing, ownsFocus;
        private GameObject previousFocus;
        private readonly List<Selectable> blocked = new List<Selectable>();
        public bool? Favorite => favorite;
        private static readonly Color Gray = new Color32(214, 214, 214, 255);
        private static readonly Color Cyan = new Color32(67, 239, 232, 255);

        public static LovePlusPhotoDetailsDialog Open(RectTransform parent, Font font, string title, string date,
            string location, string effect, bool? isFavorite, Action<string, bool?> persist, Action dismissed,
            Action<uint> playSound = null)
        {
            var controls = parent.GetComponentsInChildren<Selectable>();
            var root = LovePlusPhotoAlbumView.Rect("Album Details Overlay", parent, Vector2.zero, Vector2.zero);
            Stretch(root); var dialog = root.gameObject.AddComponent<LovePlusPhotoDetailsDialog>();
            dialog.save = persist; dialog.closed = dismissed;
            dialog.playSound = playSound;
            dialog.savedTitle = (title ?? string.Empty).Trim(); dialog.favorite = dialog.savedFavorite = isFavorite;
            dialog.previousFocus = EventSystem.current?.currentSelectedGameObject; dialog.ownsFocus = EventSystem.current != null;
            foreach (var control in controls) if (control.interactable) { dialog.blocked.Add(control); control.interactable = false; }
            root.gameObject.AddComponent<Image>().color = new Color(1, 1, 1, .4f);
            var outside = root.gameObject.AddComponent<Button>(); outside.name = "Album Details Outside";
            outside.transition = Selectable.Transition.None;
            outside.onClick.AddListener(() =>
            {
                if (dialog.closing) return;
                dialog.playSound?.Invoke(0x0100031bu);
                dialog.Dismiss();
            });
            var panel = LovePlusPhotoAlbumView.Rect("Original Photo Details", root, Vector2.zero, new Vector2(216, 200));
            var scale = Mathf.Min((parent.rect.width - 16) / 216, (parent.rect.height - 74) / 200, 224f / 216);
            panel.localScale = Vector3.one * Mathf.Max(.1f, scale);
            var background = panel.gameObject.AddComponent<LovePlusPhotoDetailsBackground>();
            background.texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/Album/Alb_DataPnl01a");
            var inside = panel.gameObject.AddComponent<Button>(); inside.transition = Selectable.Transition.None;
            Header(panel, font, "标题", 84);
            Header(panel, font, "拍摄日期", 34);
            Header(panel, font, "拍摄地点", -2);
            Header(panel, font, "特殊效果", -38);
            Header(panel, font, "最爱的照片", -74);
            Label(panel, font, "Photo Date Value", date, new Vector2(0, 16), new Vector2(192, 20), 12);
            Label(panel, font, "Photo Location Value", location, new Vector2(0, -20), new Vector2(192, 20), 12);
            Label(panel, font, "Photo Effect Value", effect, new Vector2(0, -56), new Vector2(192, 20), 12);
            var inputRoot = LovePlusPhotoAlbumView.Rect("Album Title Input", panel, new Vector2(0, 59), new Vector2(196, 24));
            var border = inputRoot.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); border.ConfigureBorder(1.5f, 2, Gray); border.color = Color.white;
            inputRoot.gameObject.AddComponent<RectMask2D>();
            dialog.titleInput = inputRoot.gameObject.AddComponent<InputField>();
            dialog.titleInput.targetGraphic = border; dialog.titleInput.transition = Selectable.Transition.None;
            var text = Label(inputRoot, font, "Editable Title", title ?? string.Empty, Vector2.zero, new Vector2(182, 20), 12);
            text.supportRichText = false; text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Truncate;
            dialog.titleInput.textComponent = text; dialog.titleInput.text = title ?? string.Empty;
            dialog.titleInput.characterLimit = 40; dialog.titleInput.lineType = InputField.LineType.SingleLine;
            dialog.titleInput.contentType = InputField.ContentType.Standard;
            dialog.titleInput.selectionColor = new Color(.25f, .9f, .95f, .35f);
            dialog.titleInput.onEndEdit.AddListener(_ => dialog.TrySave());
            if (playSound != null)
            {
                var click = new EventTrigger.Entry { eventID = EventTriggerType.PointerClick };
                click.callback.AddListener(data =>
                {
                    if (!dialog.closing && dialog.titleInput.IsInteractable() &&
                        data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left)
                        playSound(0x0100031au);
                });
                inputRoot.gameObject.AddComponent<EventTrigger>().triggers.Add(click);
            }
            dialog.onFrame = dialog.Choice(panel, font, "ON", new Vector2(33, -74), true);
            dialog.offFrame = dialog.Choice(panel, font, "OFF", new Vector2(75, -74), false);
            dialog.error = Label(panel, font, "Details Save Error", string.Empty, new Vector2(0, -92), new Vector2(192, 14), 7);
            dialog.error.color = new Color32(180, 65, 65, 255); dialog.error.gameObject.SetActive(false);
            dialog.RefreshChoice(); EventSystem.current?.SetSelectedGameObject(panel.gameObject);
            return dialog;
        }
        private static void Header(Transform parent, Font font, string value, float y)
        {
            var rect = LovePlusPhotoAlbumView.Rect("Details Header " + value, parent, new Vector2(-47, y), new Vector2(102, 17));
            var blue = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); blue.Configure(3); blue.color = new Color32(62, 205, 241, 255); blue.raycastTarget = false;
            var text = Label(rect, font, "Header Text", value, new Vector2(0, 0), new Vector2(90, 17), 12); text.color = Color.white;
        }
        private LovePlusRoundedRectGraphic Choice(Transform parent, Font font, string label, Vector2 position, bool value)
        {
            var rect = LovePlusPhotoAlbumView.Rect("Album Favorite " + label, parent, position, new Vector2(38, 24));
            var frame = rect.gameObject.AddComponent<LovePlusRoundedRectGraphic>(); frame.color = Color.white;
            var text = Label(rect, font, "Choice Label", label, Vector2.zero, new Vector2(36, 23), 13); text.alignment = TextAnchor.MiddleCenter;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = frame; button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (closing) return;
                playSound?.Invoke(0x0100031au);
                favorite = value; RefreshChoice(); TrySave();
            });
            return frame;
        }
        private void RefreshChoice()
        {
            onFrame.ConfigureBorder(3, favorite == true ? 2.3f : 1.8f, favorite == true ? Cyan : Gray);
            offFrame.ConfigureBorder(3, favorite == false ? 2.3f : 1.8f, favorite == false ? Cyan : Gray);
        }
        private bool TrySave()
        {
            if (closing) return true;
            var currentTitle = titleInput.text.Trim();
            if (currentTitle == savedTitle && favorite == savedFavorite) return true;
            try
            {
                save?.Invoke(currentTitle, favorite); savedTitle = currentTitle; savedFavorite = favorite;
                error.gameObject.SetActive(false); return true;
            }
            catch (Exception failure)
            {
                error.text = "保存失败，请稍后重试。"; error.gameObject.SetActive(true);
                Debug.LogWarning("Photo details save failed: " + failure.Message); return false;
            }
        }
        public void Dismiss()
        {
            if (closing || !TrySave()) return;
            var callback = closed; DisposeImmediately(); callback?.Invoke();
        }
        public void DisposeImmediately()
        {
            if (closing) return;
            closing = true; titleInput?.DeactivateInputField(); RestoreControls(); closed = null; save = null;
            LovePlusPhotoAlbumView.Remove(gameObject);
        }
        private void RestoreControls()
        {
            foreach (var control in blocked) if (control != null) control.interactable = true;
            blocked.Clear();
            if (ownsFocus && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(previousFocus != null && previousFocus.activeInHierarchy ? previousFocus : null);
            ownsFocus = false;
            previousFocus = null;
        }
        private void OnDisable() { closing = true; RestoreControls(); save = null; closed = null; }
        private static Text Label(Transform parent, Font font, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var text = LovePlusPhotoAlbumView.Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = value; text.fontSize = fontSize; text.color = new Color32(34, 34, 34, 255);
            text.alignment = TextAnchor.MiddleLeft; text.raycastTarget = false; text.verticalOverflow = VerticalWrapMode.Overflow; return text;
        }
        private static void Stretch(RectTransform rect) { rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero; }
    }
    /// <summary>High-DPI drawing in the original 216x200 background coordinates; original texture remains the fallback.</summary>
    public sealed class LovePlusPhotoDetailsBackground : RawImage
    {
        public override UnityEngine.Texture mainTexture => LovePlusHighDefinitionUi.Enabled ? Texture2D.whiteTexture : base.mainTexture;
        protected override void OnEnable() { base.OnEnable(); LovePlusHighDefinitionUi.Changed += SetAllDirty; }
        protected override void OnDisable() { LovePlusHighDefinitionUi.Changed -= SetAllDirty; base.OnDisable(); }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if (!LovePlusHighDefinitionUi.Enabled) { base.OnPopulateMesh(mesh); return; }
            mesh.Clear();
            var cyan = new Color32(166, 220, 232, 255); var lightCyan = new Color32(148, 223, 242, 255);
            // The original slanted edges taper in opposite directions, with white outside both.
            Box(mesh, 0, 0, 216, 200, Color.white);
            Triangle(mesh, new Vector2(5, 1), new Vector2(211, 7), new Vector2(5, 7), new Color32(125, 125, 125, 255));
            Triangle(mesh, new Vector2(5, 193), new Vector2(211, 193), new Vector2(211, 198), new Color32(168, 224, 224, 255));
            Plus(mesh, 18, 48, 15, 2, cyan); Plus(mesh, 113, 30, 13, 2, cyan);
            Plus(mesh, 125, 80, 16, 2.5f, lightCyan); Plus(mesh, 180, 103, 18, 2.5f, lightCyan);
            Plus(mesh, 201, 130, 17, 2.5f, cyan); Plus(mesh, 26, 153, 11, 1.8f, lightCyan);
            Plus(mesh, 47, 173, 13, 2, cyan); Plus(mesh, 119, 172, 12, 2, cyan); Plus(mesh, 64, 67, 10, 1.5f, cyan);
            Dots(mesh, 70, 35, new[] { "0110110", "1111111", "1111111", "0111110", "0011100", "0001000" });
            Dots(mesh, 143, 145, new[] { "0110110", "1111111", "1111111", "0111110", "0011100", "0001000" });
            var cross = new[] { "001100", "001100", "111111", "111111", "001100", "001100" };
            Dots(mesh, 178, 22, cross); Dots(mesh, 15, 78, cross); Dots(mesh, 79, 119, cross);
        }
        private void Plus(VertexHelper mesh, float x, float y, float size, float stroke, Color tint)
        {
            Box(mesh, x - size / 2, y - stroke / 2, size, stroke, tint);
            Box(mesh, x - stroke / 2, y - size / 2, stroke, size, tint);
        }
        private void Dots(VertexHelper mesh, float x, float y, string[] rows)
        {
            for (var r = 0; r < rows.Length; r++) for (var c = 0; c < rows[r].Length; c++)
                if (rows[r][c] == '1') Box(mesh, x + c * 3.3f, y + r * 3.3f, 1.7f, 1.7f, new Color32(203, 203, 203, 220));
        }
        private void Box(VertexHelper mesh, float x, float y, float width, float height, Color tint)
        {
            var rect = rectTransform.rect; var sx = rect.width / 216; var sy = rect.height / 200;
            LovePlusRoundedMesh.Fill(mesh, new Rect(rect.xMin + x * sx, rect.yMax - (y + height) * sy, width * sx, height * sy), 0, tint, .12f);
        }
        private void Triangle(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Color tint)
        {
            var rect = rectTransform.rect; var start = mesh.currentVertCount;
            foreach (var point in new[] { a, b, c })
                mesh.AddVert(new Vector3(rect.xMin + point.x * rect.width / 216, rect.yMax - point.y * rect.height / 200), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
        }
    }

}
