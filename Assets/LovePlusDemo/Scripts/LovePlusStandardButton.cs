using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>The flat, two-state SysPopup button with independent interface text.</summary>
    public sealed class LovePlusStandardButton : Button
    {
        private const string ResourceRoot = "LovePlusDemo/UI/Components/StandardButton";
        private const string HighDefinitionRoot = "LovePlusDemo/UI/Components/HighDefinition/StandardButton";
        private static Sprite normalSkin;
        private static Sprite pressedSkin;
        private Vector2 pressOffset;

        internal static void ClearCache()
        {
            normalSkin = null;
            pressedSkin = null;
        }

        public Text Label { get; private set; }

        public static LovePlusStandardButton Create(Transform parent, Font font, string name, string label,
            Vector2 position, Vector2 size, Action onClick)
        {
            var root = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var surface = root.AddComponent<LovePlusStandardButtonImage>();
            if (normalSkin == null) normalSkin = LoadSkin("Normal");
            else EnsureHighDefinitionSkinRegistered(normalSkin, "Normal");
            surface.sprite = normalSkin;
            surface.type = Image.Type.Sliced;

            var labelObject = new GameObject("Label", typeof(RectTransform));
            var labelRect = (RectTransform)labelObject.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(7, 2);
            labelRect.offsetMax = new Vector2(-7, 0);
            var text = labelObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font);
            text.text = label;
            text.fontSize = 16;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 8;
            text.resizeTextMaxSize = 16;
            text.alignment = TextAnchor.MiddleCenter;
            text.alignByGeometry = true;
            text.supportRichText = false;
            text.raycastTarget = false;

            var button = root.AddComponent<LovePlusStandardButton>();
            button.Label = text;
            button.targetGraphic = surface;
            if (pressedSkin == null) pressedSkin = LoadSkin("Pressed");
            else EnsureHighDefinitionSkinRegistered(pressedSkin, "Pressed");
            button.spriteState = new SpriteState
            {
                pressedSprite = pressedSkin
            };
            button.transition = Transition.SpriteSwap;
            button.onClick.AddListener(() =>
            {
                if (button != null && button.IsActive() && button.IsInteractable()) onClick?.Invoke();
            });
            return button;
        }

        private static Sprite LoadSkin(string state)
        {
            var sprite = LovePlusResources.Load<Sprite>(ResourceRoot + state);
            EnsureHighDefinitionSkinRegistered(sprite, state);
            return sprite;
        }

        private static void EnsureHighDefinitionSkinRegistered(Sprite sprite, string state)
        {
            if (sprite != null && sprite.texture != null)
                LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(sprite.texture,
                    LovePlusResources.Load<Texture2D>(HighDefinitionRoot + state));
        }

        protected override void OnDisable()
        {
            SetPressOffset(Vector2.zero);
            base.OnDisable();
        }

        private void SetPressOffset(Vector2 offset)
        {
            if (targetGraphic is LovePlusStandardButtonImage surface) surface.VisualOffset = offset;
            if (Label != null) Label.rectTransform.anchoredPosition += offset - pressOffset;
            pressOffset = offset;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            base.DoStateTransition(state, instant);
            SetPressOffset(state == SelectionState.Pressed ? new Vector2(2, -2) : Vector2.zero);
            var disabled = state == SelectionState.Disabled;
            if (targetGraphic != null)
                targetGraphic.canvasRenderer.SetColor(disabled ? new Color(1, 1, 1, .55f) : Color.white);
            if (Label != null)
                Label.color = disabled ? new Color32(110, 110, 110, 255) : new Color32(34, 34, 34, 255);
        }
    }
}
