using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Shared HD camera entrance, shutter and put-away button art.</summary>
    public static class LovePlusStoryCameraButton
    {
        public static Button Create(Transform parent, Font font, string name, bool right,
            string asset, string pressedAsset, string label, Action click,
            string disabledAsset = null, float topInset = 40)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(parent, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(right ? 1 : 0, 1);
            rect.pivot = rect.anchorMin;
            var entrance = asset == "Open";
            rect.sizeDelta = entrance ? new Vector2(46, 38) : new Vector2(46, 46);
            rect.anchoredPosition = new Vector2(entrance ? (right ? -2 : 2) : 0,
                entrance ? -topInset - 5 : 0);
            var image = root.GetComponent<Image>();
            var button = root.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => click?.Invoke());
            Sprite Art(string value) => LovePlusResources.Load<Sprite>("LovePlusDemo/UI/StoryCamera/" + value);
            image.sprite = Art(asset);
            image.preserveAspect = true;
            if (image.sprite != null)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                button.spriteState = new SpriteState
                {
                    pressedSprite = Art(pressedAsset),
                    disabledSprite = disabledAsset == null ? null : Art(disabledAsset)
                };
            }
            else
            {
                var fallback = new GameObject("Label", typeof(RectTransform), typeof(Text));
                fallback.transform.SetParent(root.transform, false);
                var textRect = (RectTransform)fallback.transform;
                textRect.anchorMin = Vector2.zero; textRect.anchorMax = Vector2.one;
                textRect.offsetMin = textRect.offsetMax = Vector2.zero;
                var text = fallback.GetComponent<Text>();
                LovePlusFonts.Bind(text, font); text.text = label; text.fontSize = 13;
                text.color = new Color(.18f, .27f, .29f);
                text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            }
            return button;
        }
    }
}
