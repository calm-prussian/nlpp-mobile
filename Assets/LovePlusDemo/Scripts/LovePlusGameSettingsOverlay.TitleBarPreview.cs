using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private void BuildTitleBarSamples(Transform parent)
        {
            AddPreviewCaption(parent, "LovePlusTitleBar", 112, 12);
            AddPreviewCaption(parent, "图集标题 · 实时文字", 87);
            var gallerySlot = Slot("Gallery Title Slot", 48);
            LovePlusTitleBar.Create(gallerySlot, font, "Gallery Title Bar", "图集");

            AddPreviewCaption(parent, "实时文字 · 随界面字体切换", -5);
            var textSlot = Slot("Text Title Slot", -44);
            var textBar = LovePlusTitleBar.Create(textSlot, font, "Text Title Bar", "通用标题栏");
            textBar.ShowShadow = false;
            textBar.ThinShadowPixels = 2;
            var longTitle = false;
            LovePlusStandardButton.Create(parent, font, "Title Bar Change Text", "切换长短标题",
                new Vector2(-57, -113), new Vector2(106, 30), () =>
                {
                    longTitle = !longTitle;
                    textBar.Label.text = longTitle ? "这是一段较长的通用页面标题示例" : "通用标题栏";
                });
            LovePlusStandardButton.Create(parent, font, "Title Bar Change Shadow", "切换阴影",
                new Vector2(57, -113), new Vector2(106,30), () => textBar.ShowShadow = !textBar.ShowShadow);

            RectTransform Slot(string name, float y)
            {
                var slot = (RectTransform)CreateRectObject(name, parent).transform;
                slot.anchoredPosition = new Vector2(0, y);
                slot.sizeDelta = LovePlusTitleBar.ReferenceSize;
                return slot;
            }
        }
    }
}
