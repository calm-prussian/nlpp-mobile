using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusGameSettingsOverlay
    {
        private void BuildChoiceButtonPreview(Transform parent)
        {
            AddPreviewCaption(parent, "编号选择框 · 全代码绘制", 116, 12);
            AddPreviewCaption(parent, "宽松型", 94, 10);
            var feedback = AddPreviewCaption(parent, "点击选项切换选中；按住查看反馈", -163, 9);
            LovePlusChoiceButton selected = null;
            Add("Spacious First", "咱也一起去不行吗？", LovePlusChoiceStyle.Spacious, 1, 58, 50);
            selected = Add("Spacious Second", "加油哦", LovePlusChoiceStyle.Spacious, 2, -6, 50);
            selected.Selected = true;
            AddPreviewCaption(parent, "紧凑型", -49, 10);
            Add("Compact First", "咱也一起去不行吗？", LovePlusChoiceStyle.Compact, 1, -76, 30);
            Add("Compact Second", "加油哦", LovePlusChoiceStyle.Compact, 2, -113, 30);
            var disabled = Add("Compact Disabled", "当前不可选择", LovePlusChoiceStyle.Compact, 3, -145, 24);
            disabled.interactable = false;

            LovePlusChoiceButton Add(string name, string label, LovePlusChoiceStyle style, int number, float y, float height)
            {
                LovePlusChoiceButton item = null;
                item = LovePlusChoiceButton.Create(parent, font, "Choice Preview " + name, label,
                    new Vector2(0, y), () =>
                    {
                        if (selected != null) selected.Selected = false;
                        selected = item;
                        item.Selected = true;
                        feedback.text = "已选择 · " + label;
                        Play(cursorSound);
                    }, number, style, new Vector2(216, height));
                return item;
            }
        }
    }
}
