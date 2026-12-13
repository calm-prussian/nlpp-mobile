using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Room bar shared by Mail and Telephone; icon sampling follows the global HD setting.</summary>
    internal static class LovePlusMyroomIconMenuButton
    {
        internal static Button Create(Transform parent, Font font, string name, string label,
            string iconPath, Vector2 position, Action onClick, float labelWidth = 100, Rect? iconUvRect = null)
        {
            const string room = "LovePlusDemo/UI/Myroom/";
            var root = Rect(name, parent, position, new Vector2(240, LovePlusDemoBootstrap.MyroomMainBarHeight));
            Texture(root, "Base", room + "main_flame_RGBA4", Vector2.zero,
                new Vector2(224, LovePlusDemoBootstrap.MyroomMainBarHeight));
            var circle = Vector2.one * LovePlusDemoBootstrap.MyroomMainBarCircleSize;
            Texture(root, "Circle", room + "main_flame01_RGBA4", new Vector2(-72, -1), circle);
            Texture(root, "Circle Emphasis", room + "main_flame01_RGBA4", new Vector2(-72, -1), circle)
                .color = new Color(1, 1, 1, .72f);
            Texture(root, "Pattern", room + "main_icon_plus_RGBA4_NEW", new Vector2(26, 1), new Vector2(136, 31));
            var source = LovePlusResources.Load<Texture2D>(iconPath);
            var uv = iconUvRect ?? new Rect(0, 0, 1, 1);
            var size = source != null ? new Vector2(source.width * uv.width, source.height * uv.height) : new Vector2(30, 30);
            var scale = Mathf.Min(30 / size.x, 30 / size.y) * LovePlusDemoBootstrap.MyroomMainBarContentScale;
            var icon = Texture(root, "Icon", iconPath, new Vector2(-76, 3), size * scale);
            icon.uvRect = uv;
            icon.PreserveMappedAspect = true;
            var text = Rect("Label", root, new Vector2(16, 2), new Vector2(labelWidth, 28)).gameObject.AddComponent<Text>();
            text.text = label;
            text.font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular") ?? font;
            text.fontSize = 14;
            text.color = new Color(.25f, .26f, .27f, 1);
            text.alignment = TextAnchor.MiddleCenter;
            text.alignByGeometry = true;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            var touch = Rect("Touch", root, Vector2.zero, new Vector2(214, LovePlusDemoBootstrap.MyroomMainBarTouchHeight));
            var hit = touch.gameObject.AddComponent<Image>();
            hit.color = new Color(1, 1, 1, .001f);
            var button = touch.gameObject.AddComponent<Button>();
            button.targetGraphic = hit;
            button.onClick.AddListener(() => onClick?.Invoke());
            return button;
        }

        private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            return rect;
        }

        private static LovePlusHighDefinitionUiRawImage Texture(Transform parent, string name,
            string path, Vector2 position, Vector2 size)
        {
            var image = Rect(name, parent, position, size).gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            image.texture = LovePlusResources.Load<Texture2D>(path);
            image.raycastTarget = false;
            return image;
        }
    }
}
