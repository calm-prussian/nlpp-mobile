using System;
using System.Collections.Generic;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>TownVoice presentation. The host supplies region names and commits/cancels the local selection.</summary>
    public sealed class LovePlusTownVoiceUi : MonoBehaviour
    {
        private const string Art = "LovePlusDemo/UI/TownVoice/";
        private sealed class Variant { public RawImage Original; public GameObject HD; }
        private readonly List<Variant> variants = new List<Variant>();
        private RectTransform panel;
        private InputField message;
        private Font font;
        private Text area;
        private int selectedSlot;
        private Func<int, string> regionName;

        public void Build(Font fallback, string initialMessage, int initialSlot, Func<int, string> resolveRegion,
            Action<string, int> confirm, Action back, Action<uint> playSound = null)
        {
            font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular") ?? fallback;
            regionName = resolveRegion ?? throw new ArgumentNullException(nameof(resolveRegion));
            LovePlusTownVoiceSelection.NameIndex(initialSlot); selectedSlot = initialSlot;
            panel = Rect("Original Town Voice Panel", transform, Vector2.zero, new Vector2(226, 170));
            var frame = panel.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            frame.ConfigureBorder(4, 3, new Color32(186, 186, 186, 255)); frame.color = Color.white; frame.raycastTarget = false;
            var originalPattern = Picture(panel, "Original Panel Pattern", "T_Voice_Win01", Vector2.zero, panel.sizeDelta);
            var hdPattern = Rect("HD Panel Pattern", panel, Vector2.zero, panel.sizeDelta).gameObject.AddComponent<LovePlusTownVoicePatternGraphic>();
            hdPattern.raycastTarget = false; variants.Add(new Variant { Original = originalPattern, HD = hdPattern.gameObject });
            Caption("Message Heading", "T_Voice_Title", "消息", new Vector2(-70, 63), new Vector2(72, 16), 13);
            var bubble = Rect("Town Voice Message", panel, new Vector2(-5, 25), new Vector2(208, 56));
            var originalBubble = Picture(bubble, "Original Message Balloon", "T_Voice_Balloon01", Vector2.zero, bubble.sizeDelta);
            var hdBubble = Rect("HD Message Balloon", bubble, Vector2.zero, bubble.sizeDelta).gameObject.AddComponent<LovePlusSpeechBalloonGraphic>();
            hdBubble.color = new Color32(255, 255, 240, 255); hdBubble.raycastTarget = false;
            variants.Add(new Variant { Original = originalBubble, HD = hdBubble.gameObject });
            // Keep the original Tex_Balloon position; tap the balloon itself to
            // invoke the platform keyboard (the separate Edit button is omitted).
            var inputText = Label(bubble, "Message Text", "", new Vector2(0, 7), new Vector2(192, 20), 12);
            inputText.alignment = TextAnchor.MiddleLeft;
            inputText.horizontalOverflow = HorizontalWrapMode.Overflow;
            var hit = bubble.gameObject.AddComponent<Image>(); hit.color = Color.clear;
            message = bubble.gameObject.AddComponent<InputField>();
            message.targetGraphic = hit; message.transition = Selectable.Transition.None;
            message.textComponent = inputText; message.characterLimit = LovePlusTownVoiceSelection.MessageCharacterLimit;
            message.contentType = InputField.ContentType.Standard; message.lineType = InputField.LineType.SingleLine;
            message.shouldHideMobileInput = true; message.customCaretColor = true; message.caretColor = Color.black;
            message.selectionColor = new Color(.58f, .79f, .97f, .5f);
            message.SetTextWithoutNotify(initialMessage ?? "");
            BindPointerSound(message, EventTriggerType.PointerClick, 0x0100032du, playSound);
            Caption("Region Heading", "T_Voice_Text_Area", "显示的区域", new Vector2(-60, -30), new Vector2(88, 16), 13);
            area = Label(panel, "Selected Region", regionName(LovePlusTownVoiceSelection.NameIndex(selectedSlot)),
                new Vector2(-3, -58), new Vector2(132, 20), 12);
            area.resizeTextForBestFit = true; area.resizeTextMinSize = 9; area.resizeTextMaxSize = 12;
            foreach (var right in new[] { false, true })
            {
                var direction = right ? "R" : "L";
                LovePlusUiNavigationArrow.Create(panel, "Town Voice Region " + direction,
                    new Vector2(right ? 80 : -85, -57), right,
                    Art + "T_Voice_Btn_Area_Arrow_" + direction + "_Off",
                    Art + "T_Voice_Btn_Area_Arrow_" + direction + "_On", () =>
                    {
                        playSound?.Invoke(0x0100031au);
                        selectedSlot = LovePlusTownVoiceSelection.Move(selectedSlot, right ? 1 : -1);
                        area.text = regionName(LovePlusTownVoiceSelection.NameIndex(selectedSlot));
                    });
            }
            var backButton = LovePlusMyroomBackButton.Create(transform, font, () =>
            {
                playSound?.Invoke(0x0100031bu);
                message.DeactivateInputField(); back?.Invoke();
            }, "Town Voice Back");
            var confirmButton = LovePlusMyroomBackButton.Create(transform, font, () =>
            {
                playSound?.Invoke(0x0100031au);
                message.DeactivateInputField(); confirm?.Invoke(message.text, selectedSlot);
            }, "Town Voice Confirm", "确定", alignRight: true);
            BindPointerSound(backButton, EventTriggerType.PointerDown, 0x01000319u, playSound);
            BindPointerSound(confirmButton, EventTriggerType.PointerDown, 0x01000319u, playSound);
            Refresh(); Resize();
        }

        private static void BindPointerSound(Selectable control, EventTriggerType type, uint selector, Action<uint> playSound)
        {
            if (playSound == null) return;
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(data =>
            {
                if (data is PointerEventData pointer && pointer.button == PointerEventData.InputButton.Left &&
                    control.IsActive() && control.IsInteractable())
                    playSound(selector);
            });
            control.gameObject.AddComponent<EventTrigger>().triggers.Add(entry);
        }
        private void Caption(string name, string resource, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var original = Picture(panel, "Original " + name, resource, position, size);
            var text = Label(panel, "HD " + name, value, position, size, fontSize);
            text.fontStyle = FontStyle.Bold;
            variants.Add(new Variant { Original = original, HD = text.gameObject });
        }
        private RawImage Picture(Transform parent, string name, string resource, Vector2 position, Vector2 size)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(Art + resource); image.raycastTarget = false; return image;
        }
        private Text Label(Transform parent, string name, string value, Vector2 position, Vector2 size, int fontSize)
        {
            var text = Rect(name, parent, position, size).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.fontSize = fontSize; text.text = value; text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter; text.alignByGeometry = true; text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow; text.verticalOverflow = VerticalWrapMode.Truncate;
            return text;
        }
        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
            => LovePlusOriginalWebUi.Rect(name, parent, position, size);
        private void Resize()
        {
            if (panel == null) return;
            var size = ((RectTransform)transform).rect.size;
            panel.localScale = Vector3.one * Mathf.Clamp(Mathf.Min((size.x - 12) / 226, (size.y - 70) / 170), .25f, 1);
        }
        private void Refresh()
        {
            foreach (var variant in variants)
            {
                var hd = LovePlusHighDefinitionUi.Enabled || variant.Original.texture == null;
                variant.Original.gameObject.SetActive(!hd); variant.HD.SetActive(hd);
            }
        }
        private void OnEnable() { LovePlusHighDefinitionUi.Changed += Refresh; Refresh(); }
        private void OnDisable()
        {
            LovePlusHighDefinitionUi.Changed -= Refresh;
            if (message != null) message.DeactivateInputField();
        }
        private void OnRectTransformDimensionsChange() => Resize();
    }
}
