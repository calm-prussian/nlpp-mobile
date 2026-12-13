using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDataManagementUi
    {
        private RectTransform importInstructionsArea, importInstructionsPanel;
        private Text importInstructionsTitle, importInstructionsBody;
        private LovePlusTexturedButton importInstructionsClose;
        private ScrollRect importInstructionsScroll;
        private Vector2 importInstructionsLayoutSize;
        private Font importInstructionsLayoutFont;
        private float importInstructionsScrollPosition = 1;

        private void ShowImportInstructions()
        {
            if (importBusy || importConfirmation != null) return;
            importConfirmation = FullScreen("Import Copy Instructions Dialog", page).gameObject;
            importConfirmation.AddComponent<Image>().color = new Color(0, 0, 0, .12f);
            importInstructionsArea = FullScreen("Import Instructions Safe Area", importConfirmation.transform);
            importInstructionsArea.gameObject.AddComponent<LovePlusSafeArea>();
            var frame = LovePlusWindowFrame.Create(importInstructionsArea, "Import Instructions Panel",
                LovePlusWindowStyle.PlayData, Vector2.zero, new Vector2(220, 448));
            importInstructionsPanel = frame.rectTransform;
            importInstructionsTitle = Label(frame.transform, "Import Instructions Title", "3DS 存档导入说明",
                Vector2.zero, new Vector2(194, 24), 12);
            importInstructionsScroll = frame.CreateVerticalScroll(0);
            importInstructionsScroll.viewport.offsetMin = new Vector2(16, 48);
            importInstructionsScroll.viewport.offsetMax = new Vector2(-16, -40);
            importInstructionsBody = importInstructionsScroll.content.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(importInstructionsBody, font);
            importInstructionsBody.fontSize = 9;
            importInstructionsBody.lineSpacing = 1.1f;
            importInstructionsBody.alignment = TextAnchor.UpperLeft;
            importInstructionsBody.color = LovePlusTitleBar.TitleColor;
            importInstructionsBody.horizontalOverflow = HorizontalWrapMode.Wrap;
            importInstructionsBody.verticalOverflow = VerticalWrapMode.Overflow;
            importInstructionsBody.supportRichText = false;
            importInstructionsBody.raycastTarget = false;
            importInstructionsBody.text =
                "可将 3DS《New Love Plus+》的存档导入本游戏。请先在原版正常保存，再导出数据。\n\n" +
                "实机：用 Checkpoint／JKSM 分别导出 Save 与 ExtData。直接复制实机 SD 卡中的加密文件无法使用。\n\n" +
                "Azahar：复制 savedata0 至 savedata80 所在目录，再复制同一账户的 extdata/00000000/00000F4E/user 目录。\n\n" +
                "扩展资料需含 NLPP00000、NLPP、LP_PHOTO、LP_PHOTO_MAIL。把主档和扩展资料两个目录一起压成一份 ZIP，名称可以保留。\n\n" +
                "主档应完整包含 savedata0 至 savedata80。两份数据须来自同一次保存。只提供 Save 时会迁移主档；扩展资料不配对或不完整时会提示错误。\n\n" +
                "选择 ZIP 后，在上方选一个原版存档，再从下方六个存档位中选择一个空闲位。已有数据的存档位不能导入。\n\n" +
                "支持朋友模式、恋人模式及回想模式的主要进度、物品、邮件和旅行。附带配套扩展资料时，还会导入日记及相册。照片邮件的图片进入相册，可用「照片邮件」筛选。\n\n" +
                "房间背景使用本游戏现有图片，不拷贝原版低清背景。网络、自制约会和其他跨存档图集不迁移。\n\n" +
                "原始 ZIP 全程只读。点击「导入」并确认后，才会写入所选空闲位。建议先保留原版备份，导入完成后再检查游戏内容。";
            importInstructionsClose = LovePlusTexturedButton.Create(frame.transform, font, "Import Instructions Close",
                "知道了", Vector2.zero, new Vector2(96, 28), BackFromImport, fontSize: 11);
            importInstructionsLayoutSize = Vector2.zero;
            importInstructionsLayoutFont = null;
            importInstructionsScrollPosition = 1;
            FitImportInstructions();
            importInstructionsScroll.verticalNormalizedPosition = 1;
        }

        private void FitImportInstructions()
        {
            if (importInstructionsPanel == null || !importInstructionsPanel.gameObject.activeInHierarchy) return;
            var available = importInstructionsArea.rect.size;
            var size = new Vector2(Mathf.Min(220, Mathf.Max(80, available.x - 12)),
                Mathf.Min(448, Mathf.Max(120, available.y - 32)));
            if (importInstructionsLayoutSize == size && importInstructionsLayoutFont == importInstructionsBody.font)
            {
                importInstructionsScrollPosition = Mathf.Clamp01(importInstructionsScroll.verticalNormalizedPosition);
                return;
            }
            importInstructionsLayoutSize = size;
            importInstructionsLayoutFont = importInstructionsBody.font;
            importInstructionsPanel.sizeDelta = size;
            importInstructionsTitle.rectTransform.anchoredPosition = new Vector2(0, size.y / 2 - 22);
            importInstructionsTitle.rectTransform.sizeDelta = new Vector2(size.x - 32, 24);
            ((RectTransform)importInstructionsClose.transform).anchoredPosition = new Vector2(0, -size.y / 2 + 26);
            var content = importInstructionsBody.rectTransform;
            content.sizeDelta = Vector2.zero;
            content.sizeDelta = new Vector2(0, Mathf.Max(importInstructionsScroll.viewport.rect.height,
                importInstructionsBody.preferredHeight));
            importInstructionsScroll.vertical = content.rect.height > importInstructionsScroll.viewport.rect.height + .5f;
            importInstructionsScroll.StopMovement();
            importInstructionsScroll.verticalNormalizedPosition = importInstructionsScrollPosition;
        }
    }
}
