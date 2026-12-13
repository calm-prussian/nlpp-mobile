using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Map list frame and original textured action rows, shared with anchored photo actions.</summary>
    internal static class LovePlusMyroomActionList
    {
        internal static void Frame(RectTransform panel)
        {
            var frame = panel.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            frame.ConfigureBorder(8, 2, new Color32(186, 186, 186, 255)); frame.color = Color.white;
        }
        internal static RectTransform Row(Transform parent, Font font, string name, string label,
            Vector2 topPosition, Vector2 size, Action selected)
        {
            var row = LovePlusPhotoAlbumView.Rect(name, parent, topPosition, size);
            row.anchorMin = row.anchorMax = row.pivot = new Vector2(.5f, 1);
            var background = LovePlusPhotoAlbumView.Rect("List Row Background", row, Vector2.zero, size)
                .gameObject.AddComponent<LovePlusHighDefinitionUiRawImage>();
            background.texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/TownMap/List_Btn01_Off"); background.raycastTarget = false;
            var outline = LovePlusPhotoAlbumView.Rect("List Row Pressed Border", row, new Vector2(0, 1), size - new Vector2(3, 2))
                .gameObject.AddComponent<LovePlusRoundedRectGraphic>();
            outline.ConfigureBorder(size.y * .35f, 2, new Color32(113, 255, 255, 255)); outline.color = Color.clear; outline.raycastTarget = false;
            var text = LovePlusPhotoAlbumView.Rect("Place Name", row, new Vector2(0, -1), size - new Vector2(16, 6)).gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text, font); text.text = label; text.fontSize = 10; text.color = Color.black;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            text.resizeTextForBestFit = true; text.resizeTextMinSize = 6; text.resizeTextMaxSize = 10;
            row.gameObject.AddComponent<Image>().color = Color.clear;
            var button = row.gameObject.AddComponent<Button>(); button.targetGraphic = outline;
            var colors = button.colors; colors.normalColor = colors.highlightedColor = colors.selectedColor = colors.disabledColor = Color.clear;
            colors.pressedColor = Color.white; colors.fadeDuration = 0; button.colors = colors;
            button.onClick.AddListener(() => { if (button != null && button.IsActive() && button.IsInteractable()) selected?.Invoke(); }); return row;
        }
    }
}
