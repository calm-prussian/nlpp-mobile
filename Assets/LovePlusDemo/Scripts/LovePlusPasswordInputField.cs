using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Ten visible character cells backed by Unity's keyboard and text editing.</summary>
    public sealed class LovePlusPasswordInputField : InputField
    {
        private readonly Text[] characters = new Text[10];
        private readonly Image[] cells = new Image[10];
        private int? requestedCaret;

        public static LovePlusPasswordInputField Create(Transform parent, Font font)
        {
            var card = Rect(parent, "Password Card", Vector2.zero, new Vector2(230, 68));
            var border = card.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            border.color = Color.white;
            border.ConfigureBorder(3, 3, new Color32(205, 205, 205, 255));
            border.raycastTarget = false;
            var heading = Label(card, font, "Password Heading", new Vector2(0, 22), new Vector2(220, 18), 13);
            heading.text = "P a s s w o r d";
            var divider = Rect(card, "Password Divider", new Vector2(0, 10), new Vector2(224, 2));
            divider.gameObject.AddComponent<Image>().color = new Color32(205, 205, 205, 255);
            divider.GetComponent<Image>().raycastTarget = false;

            var area = Rect(card, "Password Input", new Vector2(0, -13), new Vector2(212, 26));
            var frame = area.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            frame.color = Color.white;
            frame.ConfigureBorder(0, .75f, new Color32(205, 205, 205, 255));
            var input = area.gameObject.AddComponent<LovePlusPasswordInputField>();
            input.targetGraphic = frame;
            input.transition = Transition.None;
            input.contentType = ContentType.Standard;
            input.lineType = LineType.SingleLine;
            input.keyboardType = TouchScreenKeyboardType.ASCIICapable;
            input.characterLimit = 10;
            input.customCaretColor = true;
            input.caretColor = Color.clear;
            input.selectionColor = Color.clear;
            var editor = Label(area, font, "Keyboard Text", Vector2.zero, new Vector2(208, 24), 20);
            editor.color = Color.clear;
            editor.alignment = TextAnchor.MiddleLeft;
            input.textComponent = editor;
            for (var i = 0; i < 10; i++)
            {
                var position = new Vector2((i - 4.5f) * 20.8f, 0);
                var cell = Rect(area, "Character Cell " + i, position, new Vector2(20, 23));
                input.cells[i] = cell.gameObject.AddComponent<Image>();
                input.cells[i].raycastTarget = false;
                input.characters[i] = Label(cell, font, "Character", Vector2.zero, new Vector2(20, 25), 20);
            }
            input.onValueChanged.AddListener(_ => input.RefreshCells());
            input.RefreshCells();
            return input;
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            base.OnPointerDown(eventData);
            requestedCaret = CharacterAt(eventData);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (!interactable || !isFocused) return;
            selectionFocusPosition = CharacterAt(eventData);
            RefreshCells();
        }

        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (requestedCaret.HasValue && isFocused)
            {
                caretPosition = requestedCaret.Value;
                requestedCaret = null;
            }
            RefreshCells();
        }

        protected override void OnDisable()
        {
            requestedCaret = null;
            base.OnDisable();
        }

        private int CharacterAt(PointerEventData pointer)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform,
                pointer.position, pointer.pressEventCamera, out var point);
            return Mathf.Clamp(Mathf.FloorToInt((point.x + 104) / 20.8f), 0, text.Length);
        }

        private void RefreshCells()
        {
            var start = Mathf.Min(selectionAnchorPosition, selectionFocusPosition);
            var end = Mathf.Max(selectionAnchorPosition, selectionFocusPosition);
            for (var i = 0; i < characters.Length; i++)
            {
                if (characters[i] == null) continue;
                characters[i].text = i < text.Length ? text[i].ToString() : string.Empty;
                var selected = isFocused && (start == end ? i == caretPosition : i >= start && i < end);
                cells[i].color = selected ? new Color32(119, 255, 255, 255) :
                    i % 2 == 0 ? new Color32(214, 235, 235, 255) : Color.white;
            }
        }

        private static RectTransform Rect(Transform parent, string name, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static Text Label(Transform parent, Font font, string name, Vector2 position, Vector2 size, int fontSize)
        {
            var label = Rect(parent, name, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(label, font);
            label.fontSize = fontSize;
            label.color = new Color32(50, 52, 52, 255);
            label.alignment = TextAnchor.MiddleCenter;
            label.supportRichText = false;
            label.raycastTarget = false;
            return label;
        }
    }
}
