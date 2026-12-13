using System;
using UnityEngine;
using UnityEngine.UI;
using static LovePlus.Demo.LovePlusIconMenuFrame;
using static LovePlus.Demo.LovePlusRoundedRectGraphic;

namespace LovePlus.Demo
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LovePlusInformationDialog : MaskableGraphic
    {
        public static readonly Vector2 ReferenceSize = new Vector2(228, 198);
        private static readonly Vector2[] BluePlus = { new Vector2(13.5f, 149.5f), new Vector2(75.5f, 153.5f),
            new Vector2(127.5f, 164.5f), new Vector2(203.5f, 191) };
        private static readonly Vector2[] PalePlus = { new Vector2(60.5f, 171.5f), new Vector2(178.5f, 174.5f),
            new Vector2(211.5f, 177.5f) };
        private static readonly Vector2[] DotPlus = { new Vector2(44.5f, 155.5f), new Vector2(105.5f, 175.5f),
            new Vector2(161.5f, 165.5f) };
        private static readonly string[] Heart = { "1110111", "1111111", "1111111", "0111110", "0011100", "0001000" };
        private Text message;
        private bool hasSubtitle;
        private RectTransform messageViewport;
        private ScrollRect messageScroll;
        private RectTransform scrollbarTrack;
        private Scrollbar messageScrollbar;
        private string laidOutMessage;
        private Font laidOutFont;
        private Vector2 laidOutSize;
        private LovePlusStandardButton cancelButton;
        private LovePlusStandardButton confirmButton;
        private LovePlusLoadingSpinner spinner;
        private Action cancel;
        private Action confirm;
        private Action<uint> sysPopupSound;
        private bool sysPopupSoundBound;

        public Text TitleLabel { get; private set; }
        public Text MessageLabel => message;
        public LovePlusStandardButton CancelButton => cancelButton;
        public LovePlusStandardButton ConfirmButton => confirmButton;
        public LovePlusLoadingSpinner LoadingIndicator => spinner;

        public LovePlusInformationDialog()
        {
            useLegacyMeshGeneration = false;
        }

        internal static RectTransform CreateModalLayer(Transform parent, string name)
        {
            var layer = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            layer.SetParent(parent, false);
            layer.anchorMin = Vector2.zero;
            layer.anchorMax = Vector2.one;
            layer.offsetMin = layer.offsetMax = Vector2.zero;
            layer.GetComponent<Image>().color = Color.clear;
            return layer;
        }

        public static LovePlusInformationDialog Create(Transform parent, Font font, string name,
            Vector2 position, string title = "I N F O R M A T I O N", string subtitle = null)
        {
            var root = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            root.SetParent(parent, false);
            root.sizeDelta = ReferenceSize;
            root.anchoredPosition = position;
            var dialog = root.gameObject.AddComponent<LovePlusInformationDialog>();
            dialog.raycastTarget = false;
            var heading = AddText("Information Title", title, 11, new Color32(106, 106, 106, 255));
            heading.rectTransform.anchoredPosition = new Vector2(0, 84);
            heading.rectTransform.sizeDelta = new Vector2(200, 16);
            heading.fontStyle = FontStyle.Bold;
            dialog.TitleLabel = heading;
            if (!string.IsNullOrWhiteSpace(subtitle))
            {
                var subheading = AddText("Information Subtitle", subtitle, 12, new Color32(58, 58, 58, 255));
                subheading.rectTransform.anchoredPosition = new Vector2(0, 62);
                subheading.rectTransform.sizeDelta = new Vector2(196, 16);
                dialog.hasSubtitle = true;
            }
            dialog.message = AddText("Information Message", string.Empty, 12, new Color32(58, 58, 58, 255));
            dialog.message.resizeTextForBestFit = false;
            dialog.message.lineSpacing = 1.2f;
            dialog.message.horizontalOverflow = HorizontalWrapMode.Wrap;
            dialog.message.verticalOverflow = VerticalWrapMode.Overflow;
            dialog.messageViewport = new GameObject("Information Body", typeof(RectTransform),
                typeof(RectMask2D)).GetComponent<RectTransform>();
            dialog.messageViewport.SetParent(root, false);
            var bodyHit = dialog.messageViewport.gameObject.AddComponent<Image>();
            bodyHit.color = Color.clear;
            dialog.message.transform.SetParent(dialog.messageViewport, false);
            dialog.message.rectTransform.anchorMin = dialog.message.rectTransform.anchorMax = new Vector2(.5f, 1);
            dialog.message.rectTransform.pivot = new Vector2(.5f, 1);
            dialog.messageScroll = dialog.messageViewport.gameObject.AddComponent<ScrollRect>();
            dialog.messageScroll.viewport = dialog.messageViewport;
            dialog.messageScroll.content = dialog.message.rectTransform;
            dialog.messageScroll.horizontal = false;
            dialog.messageScroll.movementType = ScrollRect.MovementType.Clamped;
            dialog.scrollbarTrack = new GameObject("Information Scrollbar", typeof(RectTransform),
                typeof(Image)).GetComponent<RectTransform>();
            dialog.scrollbarTrack.SetParent(root, false);
            dialog.scrollbarTrack.GetComponent<Image>().color = new Color(.88f, .9f, .9f);
            var handleArea = new GameObject("Sliding Area", typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(dialog.scrollbarTrack, false);
            handleArea.anchorMin = Vector2.zero;
            handleArea.anchorMax = Vector2.one;
            handleArea.offsetMin = handleArea.offsetMax = Vector2.zero;
            var handle = new GameObject("Handle", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
            handle.SetParent(handleArea, false);
            handle.offsetMin = handle.offsetMax = Vector2.zero;
            var handleImage = handle.GetComponent<Image>();
            handleImage.color = new Color(.55f, .8f, .8f);
            dialog.messageScrollbar = dialog.scrollbarTrack.gameObject.AddComponent<Scrollbar>();
            dialog.messageScrollbar.handleRect = handle;
            dialog.messageScrollbar.targetGraphic = handleImage;
            dialog.messageScrollbar.direction = Scrollbar.Direction.BottomToTop;
            dialog.messageScroll.verticalScrollbar = dialog.messageScrollbar;
            dialog.scrollbarTrack.gameObject.SetActive(false);
            dialog.cancelButton = LovePlusStandardButton.Create(root, font, "Information Cancel", "否",
                new Vector2(-54, -69), new Vector2(94, 37), () =>
                {
                    dialog.sysPopupSound?.Invoke(0x0100031au);
                    dialog.cancel?.Invoke();
                });
            dialog.confirmButton = LovePlusStandardButton.Create(root, font, "Information Confirm", "是",
                new Vector2(54, -69), new Vector2(94, 37), () =>
                {
                    dialog.sysPopupSound?.Invoke(0x0100031au);
                    dialog.confirm?.Invoke();
                });
            dialog.confirmButton.Label.fontSize = dialog.confirmButton.Label.resizeTextMaxSize = 12;
            dialog.cancelButton.Label.fontSize = dialog.cancelButton.Label.resizeTextMaxSize = 12;
            dialog.spinner = LovePlusLoadingSpinner.Create(root, "Information Loading", LovePlusLoadingColor.Blue,
                new Vector2(0, -28), size: 27);
            dialog.ShowMessage(string.Empty);
            return dialog;

            Text AddText(string childName, string value, int fontSize, Color32 tint)
            {
                var label = new GameObject(childName, typeof(RectTransform)).AddComponent<Text>();
                label.transform.SetParent(root, false);
                LovePlusFonts.Bind(label, font);
                label.text = value;
                label.color = tint;
                label.alignment = TextAnchor.MiddleCenter;
                label.fontSize = fontSize;
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 8;
                label.resizeTextMaxSize = fontSize;
                label.supportRichText = false;
                label.raycastTarget = false;
                return label;
            }
        }

        public void ConfigureSysPopupSounds(Action<uint> playSound)
        {
            sysPopupSound = playSound;
            if (sysPopupSoundBound || playSound == null) return;
            sysPopupSoundBound = true;
            LovePlusButtonPressSound.Bind(cancelButton, () => sysPopupSound?.Invoke(0x01000319u));
            LovePlusButtonPressSound.Bind(confirmButton, () => sysPopupSound?.Invoke(0x01000319u));
        }

        public void ShowMessage(string text) => SetContent(text, buttons: false, loading: false);

        public void ShowConfirmation(string text, Action onConfirm, Action onCancel,
            string confirmLabel = "是", string cancelLabel = "否")
        {
            confirmButton.Label.text = confirmLabel;
            cancelButton.Label.text = cancelLabel;
            SetContent(text, buttons: true, loading: false, onConfirm: onConfirm, onCancel: onCancel);
        }

        public void ShowAcknowledgement(string text, Action onConfirm, string label = "O K")
        {
            confirmButton.Label.text = label;
            SetContent(text, buttons: true, loading: false, onConfirm: onConfirm, singleButton: true);
        }

        public void ShowLoading(string text) => SetContent(text, buttons: false, loading: true);

        private void SetContent(string text, bool buttons, bool loading, Action onConfirm = null, Action onCancel = null,
            bool singleButton = false)
        {
            confirm = onConfirm;
            cancel = onCancel;
            message.text = text;
            var bodyY = loading ? 53 : 16;
            var bodyHeight = loading ? 42 : 110;
            if (hasSubtitle)
            {
                bodyY -= loading ? 24 : 8;
                if (!loading) bodyHeight -= 24;
            }
            messageViewport.anchoredPosition = new Vector2(0, bodyY);
            messageViewport.sizeDelta = new Vector2(196, bodyHeight);
            if (scrollbarTrack != null)
            {
                scrollbarTrack.anchoredPosition = new Vector2(102, bodyY);
                scrollbarTrack.sizeDelta = new Vector2(4, bodyHeight);
            }
            LayoutMessage();
            messageScroll.StopMovement();
            messageScroll.verticalNormalizedPosition = 1;
            var confirmRect = (RectTransform)confirmButton.transform;
            confirmRect.anchoredPosition = new Vector2(singleButton ? 0 : 54, -69);
            confirmRect.sizeDelta = new Vector2(singleButton ? 150 : 94, 37);
            confirmButton.gameObject.SetActive(buttons);
            cancelButton.gameObject.SetActive(buttons && !singleButton);
            spinner.gameObject.SetActive(loading);
        }

        private void LateUpdate() => LayoutMessage();

        private void LayoutMessage()
        {
            if (message == null || messageViewport == null) return;
            var size = messageViewport.rect.size;
            if (laidOutMessage == message.text && laidOutFont == message.font && laidOutSize == size) return;
            laidOutMessage = message.text;
            laidOutFont = message.font;
            laidOutSize = size;
            message.rectTransform.sizeDelta = size;
            // Long notices wrap and scroll instead of silently shrinking.
            var height = Mathf.Max(size.y, message.preferredHeight);
            var scrollable = height > size.y + 0.5f;
            message.rectTransform.sizeDelta = new Vector2(size.x, height);
            message.alignment = scrollable ? TextAnchor.UpperCenter : TextAnchor.MiddleCenter;
            messageScroll.vertical = scrollable;
            if (scrollbarTrack != null && scrollbarTrack.gameObject.activeSelf != scrollable)
                scrollbarTrack.gameObject.SetActive(scrollable);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = rectTransform.rect;
            if (rect.width <= 8 || rect.height <= 8) return;
            const float borderWidth = 4;
            var outline = Contour(rect, 0, 11);
            var inner = Contour(rect, borderWidth, 7);
            var shadow = new Rect(rect.position + new Vector2(0, -1.25f), rect.size);
            AddRing(mesh, Contour(shadow, -1.6f, 12.6f), Contour(shadow, 0, 11), Color.clear, new Color(0, 0, 0, .13f));
            var border = new Color32(204, 204, 204, 255);
            var clear = border;
            clear.a = 0;
            AddRing(mesh, Contour(rect, -.45f, 11.45f), outline, clear, border);
            AddRing(mesh, outline, inner, border, border);
            AddFace(mesh, inner, rect.center, Color.white);

            for (var y = 24; y < 142; y += 5)
            for (var x = 12; x < 215; x += 5)
                Quad(x, y, 3, 3, new Color32(238, 238, 238, 255));

            foreach (var center in BluePlus) Plus(center, 11, new Color32(204, 221, 238, 255));
            foreach (var center in PalePlus) Plus(center, 13, new Color32(211, 233, 233, 255));
            foreach (var center in DotPlus)
            {
                for (var row = 0; row < 8; row++)
                for (var column = 0; column < 8; column++)
                    if (row is 3 or 4 || column is 3 or 4)
                        Quad(center.x + column * 3 - 11.5f, center.y + row * 3 - 11.5f,
                            2, 2, new Color32(204, 204, 204, 255));
            }
            DrawHeart(new Vector2(21, 179));
            DrawHeart(new Vector2(196, 156.5f));

            void Plus(Vector2 center, float size, Color32 tint)
            {
                var half = size / 2;
                Quad(center.x - half, center.y - 1.5f, size, 3, tint);
                Quad(center.x - 1.5f, center.y - half, 3, half - 1.5f, tint);
                Quad(center.x - 1.5f, center.y + 1.5f, 3, half - 1.5f, tint);
            }

            void DrawHeart(Vector2 center)
            {
                for (var row = 0; row < Heart.Length; row++)
                for (var column = 0; column < Heart[row].Length; column++)
                    if (Heart[row][column] == '1')
                        Quad(center.x + column * 3.7f - 12.5f, center.y + row * 3.7f - 10.6f,
                            2.6f, 2.6f, new Color32(221, 221, 221, 255));
            }

            void Quad(float x, float y, float width, float height, Color32 tint)
            {
                var left = rect.xMin + x / ReferenceSize.x * rect.width;
                var right = rect.xMin + (x + width) / ReferenceSize.x * rect.width;
                var top = rect.yMax - y / ReferenceSize.y * rect.height;
                var bottom = Mathf.Max(rect.yMin + borderWidth, rect.yMax - (y + height) / ReferenceSize.y * rect.height);
                if (bottom >= top) return;
                var first = mesh.currentVertCount;
                mesh.AddVert(new Vector2(left, bottom), tint, Vector2.zero);
                mesh.AddVert(new Vector2(left, top), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, top), tint, Vector2.zero);
                mesh.AddVert(new Vector2(right, bottom), tint, Vector2.zero);
                mesh.AddTriangle(first, first + 1, first + 2);
                mesh.AddTriangle(first, first + 2, first + 3);
            }
        }

        private static System.Collections.Generic.List<Vector2> Contour(Rect rect, float inset, float radius) =>
            Points(Rect.MinMaxRect(rect.xMin + inset, rect.yMin + inset, rect.xMax - inset, rect.yMax - inset),
                Vector2.one * radius);
    }
}
