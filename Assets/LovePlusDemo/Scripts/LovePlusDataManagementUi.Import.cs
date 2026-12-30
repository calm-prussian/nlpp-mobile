using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDataManagementUi
    {
        private const float ImportPanelHeight = 300;
        private LovePlusJsonSaveStore importStore;
        private Func<int, string> slotName;
        private Action<int> onImported;
        private LovePlusOriginal3dsArchive originalArchive;
        private GameObject importConfirmation;
        private Text importStatusLabel;
        private string importStatus;
        private bool importPage, importBusy;
        private int importSource = -1, importTarget = -1, importVisit;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_save_choose(string receiver, string cache);
#endif

        private static string ImportCache => Path.Combine(Application.temporaryCachePath, "loveplus-save-import");

        public void ShowImport()
        {
            if (importStore == null || importPage) return;
            if (TryTitlePageTransition?.Invoke(ShowImport) == true) return;
            importPage = true;
            slotList = false;
            Render();
        }

        private void ResetImport()
        {
            importVisit++;
            importPage = importBusy = false;
            originalArchive = null;
            importSource = importTarget = -1;
            importStatus = null;
            importStatusLabel = null;
            importConfirmation = null;
        }

        private void BackFromImport()
        {
            if (importBusy) return;
            if (importConfirmation != null)
            {
                LovePlusGalleryMenuStyle.Remove(importConfirmation);
                importConfirmation = null;
                return;
            }
            ShowHome();
        }

        private void RenderImport()
        {
            var paper = LovePlusWindowFrame.Create(layout, "Import Panel", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(220, ImportPanelHeight));
            var body = paper.transform;
            LovePlusTexturedButton.Create(body, font, "Import Copy Instructions", "说明",
                new Vector2(-81, 124), new Vector2(38, 27), ShowImportInstructions, fontSize: 11).interactable = !importBusy;
            var archiveTitle = originalArchive?.IsPredecessorArchive == true ? "前作引继" : "3DS 存档";
            Label(body, "Original Slot Heading", archiveTitle, new Vector2(-10, 124), new Vector2(82, 24), 12);
            LovePlusTexturedButton.Create(body, font, "Choose Save Zip", "选择存档ZIP",
                new Vector2(66, 124), new Vector2(72, 27), ChooseZip, fontSize: 10).interactable = !importBusy;
            for (var i = 0; i < LovePlusOriginal3dsArchive.SlotCount; i++)
            {
                var slot = i;
                var occupied = originalArchive?.IsOccupied(i) == true;
                var mode = occupied ? originalArchive.RelationshipMode(i) : 0;
                var modeLabel = mode == 1 ? "朋友" : mode == 2 ? "恋人" : mode == 3 ? "回想" : occupied ? "不支持" : originalArchive == null ? "—" : "空";
                ImportChoice(body, "Original Slot " + i, "存档 " + (i + 1) + "\n" + modeLabel, new Vector2((i - 1) * 68, 85),
                    !importBusy && (mode == 1 || mode == 2 || mode == 3), importSource == i,
                    () => { importSource = slot; importStatus = null; Render(); });
            }

            var arrow = Rect("Import Direction", body, new Vector2(0, 45), new Vector2(26, 26));
            var direction = arrow.gameObject.AddComponent<LovePlusTransferArrowGraphic>();
            direction.raycastTarget = false;
            Label(body, "Destination Slot Heading", "当前存档", new Vector2(0, 12), new Vector2(194, 22), 12);
            for (var i = 0; i < LovePlusJsonSaveStore.StorySlotCount; i++)
            {
                var slot = i;
                var occupied = importStore.SlotHasFiles(slotName(i));
                ImportChoice(body, "Destination Slot " + i, "存档 " + (i + 1).ToString("00") + (occupied ? "\n已占用" : "\n空闲"),
                    new Vector2((i % 3 - 1) * 68, -24 - i / 3 * 40), !importBusy && !occupied,
                    importTarget == i && !occupied, () => { importTarget = slot; importStatus = null; Render(); });
            }
            importStatusLabel = Label(body, "Import Status", importStatus ?? DefaultImportStatus(),
                new Vector2(0, -113), new Vector2(194, 36), 10);
            var confirmButton = LovePlusTexturedButton.CreateArced(safeArea, font, "Import Save", "导入", Vector2.zero, false, AskImport);
            Anchor((RectTransform)confirmButton.transform, new Vector2(1, 0));
            confirmButton.interactable = !importBusy && importSource >= 0 && importTarget >= 0 &&
                originalArchive != null &&
                !importStore.SlotHasFiles(slotName(importTarget));
        }

        private string DefaultImportStatus()
        {
            if (originalArchive == null) return "请选择已解密的 3DS / 前作存档 ZIP。\n仅可导入本游戏的空闲存档位。";
            var sd = originalArchive.IsPredecessorArchive
                ? "已识别《NEW LovePlus》前作存档，导入将自动发放引继特典。"
                : originalArchive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.Missing
                    ? "未附 SD 扩展资料，仅迁移主档。"
                    : originalArchive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MismatchedIdentifier
                        ? "SD 与主档不配对，将跳过 SD 仅导入主档。"
                        : "已匹配 SD 扩展资料。";
            var transferTag = importSource >= 0 && originalArchive.HasSlotTransferHistory(importSource)
                ? "［含前作引继］"
                : "";
            var selection = importSource < 0 ? "请选择要导入的 3DS 存档。" : importTarget < 0 ? "请选择本游戏的空闲存档位。" :
                "3DS " + (importSource + 1).ToString("00") + transferTag + " → 本游戏 " + (importTarget + 1).ToString("00");
            return selection + "\n" + sd;
        }

        private void ImportChoice(Transform parent, string name, string label, Vector2 position, bool enabled, bool selected, Action choose)
        {
            var button = LovePlusTexturedButton.Create(parent, font, name, label, position, new Vector2(64, 34), choose, fontSize: 10);
            button.interactable = enabled;
            if (selected)
            {
                var border = Rect("Selection Border", button.transform, Vector2.zero, new Vector2(64, 34));
                var face = border.gameObject.AddComponent<LovePlusRoundedRectGraphic>();
                face.color = Color.clear;
                face.raycastTarget = false;
                border.gameObject.AddComponent<LovePlusDataSlotSelection>().Selected = true;
            }
        }

        private void ChooseZip()
        {
            if (importBusy) return;
            importBusy = true;
            importStatus = "正在等待文件选择…";
            Render();
            try
            {
#if UNITY_EDITOR
                OnPackSelected(UnityEditor.EditorUtility.OpenFilePanel("选择 3DS 存档 ZIP", "", "zip"));
#elif UNITY_ANDROID
                using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                    picker.CallStatic("chooseSave", gameObject.name, ImportCache);
#elif UNITY_IOS
                lp_save_choose(gameObject.name, ImportCache);
#else
                OnPackError("此版本的文件选择器支持 Android 和 iOS。");
#endif
            }
            catch (Exception exception) { ImportFailed(exception); }
        }

        [UnityEngine.Scripting.Preserve]
        public async void OnPackSelected(string path)
        {
            if (patchPage)
            {
                OnResourcePatchSelected(path);
                return;
            }
            if (localMode == LocalTransferMode.Import)
            {
                OnLocalImportZipSelected(path);
                return;
            }
            if (!importPage || !importBusy || !isActiveAndEnabled)
            {
                DeletePickerCopy(path);
                return;
            }
            if (string.IsNullOrEmpty(path))
            {
                importBusy = false;
                importStatus = null;
                Render();
                return;
            }

            var visit = importVisit;
            SetImportStatus("正在检查原版存档…");
            try
            {
                var archive = await Task.Run(() => LovePlusOriginal3dsArchive.Read(path));
                if (this == null || visit != importVisit) return;
                UseImportArchive(archive);
            }
            catch (Exception exception)
            {
                if (this != null && visit == importVisit) ImportFailed(exception);
            }
            finally { DeletePickerCopy(path); }
        }

        internal void UseImportArchive(LovePlusOriginal3dsArchive archive)
        {
            originalArchive = archive;
            importBusy = false;
            importSource = importTarget = -1;
            importStatus = archive.ExtensionStatus == LovePlusOriginal3dsArchive.SdStatus.MismatchedIdentifier
                ? "SD 与主档不配对，导入时将跳过 SD 扩展资料。" : null;
            Render();
        }

        [UnityEngine.Scripting.Preserve]
        public void OnPackError(string error)
        {
            if (patchPage)
            {
                OnResourcePatchError(error);
                return;
            }
            if (localMode == LocalTransferMode.Import)
            {
                OnLocalImportZipError(error);
                return;
            }
            if (!importPage || !importBusy) return;
            importBusy = false;
            importStatus = string.IsNullOrEmpty(error) ? "无法从手机读取文件。" : error;
            Render();
        }

        [UnityEngine.Scripting.Preserve]
        public void OnPackCopyProgress(string value)
        {
            if (patchPage)
            {
                OnResourcePatchCopyProgress(value);
                return;
            }
            if (localMode == LocalTransferMode.Import)
            {
                OnLocalImportCopyProgress(value);
                return;
            }
            if (importPage && importBusy && int.TryParse(value, out var mib)) SetImportStatus("正在读取文件… " + mib + " MiB");
        }

        private void SetImportStatus(string value)
        {
            importStatus = value;
            if (importStatusLabel != null) importStatusLabel.text = value;
        }

        private void AskImport()
        {
            if (importBusy || importConfirmation != null || importSource < 0 || importTarget < 0) return;
            if (importStore.SlotHasFiles(slotName(importTarget)))
            {
                OnTargetOccupied();
                return;
            }
            var dialog = CreateImportDialog("Import Confirmation", "3DS 存档导入");
            dialog.ShowConfirmation("将 3DS 存档 " + (importSource + 1).ToString("00") + " 导入\n本游戏的存档 " + (importTarget + 1).ToString("00") + "。\n确定要导入吗？",
                ConfirmImport, BackFromImport);
        }

        private LovePlusInformationDialog CreateImportDialog(string name, string title)
        {
            importConfirmation = FullScreen(name, page).gameObject;
            importConfirmation.AddComponent<Image>().color = new Color(0, 0, 0, .12f);
            var area = FullScreen("Import Dialog Safe Area", importConfirmation.transform);
            area.gameObject.AddComponent<LovePlusSafeArea>();
            return LovePlusInformationDialog.Create(area, font, "Import Information Dialog", Vector2.zero, title);
        }

        private void ShowImportResult(string title, string message)
            => CreateImportDialog("Import Result", title).ShowAcknowledgement(message, BackFromImport, "确定");

        private async void ConfirmImport()
        {
            if (importBusy || importConfirmation == null) return;
            BackFromImport();
            var archive = originalArchive;
            var source = importSource;
            var target = importTarget;
            var store = importStore;
            var destination = slotName(target);
            if (store.SlotHasFiles(destination))
            {
                OnTargetOccupied();
                return;
            }

            var visit = importVisit;
            importBusy = true;
            importStatus = "正在转换存档…";
            Render();
            CreateImportDialog("Import Progress", "3DS 存档导入").ShowLoading("正在导入，请稍候…");
            LovePlusOriginal3dsSaveImporter.ImportResult result;
            try
            {
                result = await Task.Run(() => LovePlusOriginal3dsSaveImporter.Import(archive, source, store, destination));
            }
            catch (Exception exception)
            {
                if (this != null && visit == importVisit) ImportFailed(exception);
                return;
            }
            if (this == null) return;
            if (result.Published) onImported?.Invoke(target);
            if (visit != importVisit) return;
            if (!result.Published)
            {
                OnTargetOccupied();
                return;
            }
            importBusy = false;
            importTarget = -1;
            var summary = "已导入本游戏的存档 " + (target + 1).ToString("00") + "。" +
                (archive.IsPredecessorArchive
                    ? "\n已完成前作《NEW LovePlus》存档引继并发放地点 Lv.2、约会券与限定相机配件特典。"
                    : result.HasSd
                        ? "\n日记 " + result.DiaryDays + " 天，相册 " + result.Photos + " 张，照片邮件 " + result.PhotoMail + " 张。"
                        : "\n未附 SD，仅迁移主档。");
            var dialogMessage = summary;
            if (result.Warnings.Count > 0)
            {
                Debug.LogWarning("LOVEPLUS_3DS_IMPORT_WARNINGS: " + string.Join(" | ", result.Warnings));
                var suffix = result.Warnings.Count > 1 ? $"（共 {result.Warnings.Count} 项提醒）" : "";
                importStatus = "已导入本游戏的存档 " + (target + 1).ToString("00") + "。\n注意：" + result.Warnings[0] + suffix;
                dialogMessage = summary + "\n\n以下异常内容已自动跳过或修正：\n・" + string.Join("\n・", result.Warnings);
            }
            else
            {
                importStatus = summary;
            }
            Render();
            ShowImportResult("导入完成", dialogMessage);
        }

        private void OnTargetOccupied()
        {
            importBusy = false;
            importTarget = -1;
            importStatus = "目标存档位已占用。请选择其他空闲位。";
            Render();
            ShowImportResult("未能导入", importStatus);
        }

        private void ImportFailed(Exception exception)
        {
            Debug.LogWarning("LOVEPLUS_3DS_IMPORT_FAILED: " + exception);
            importBusy = false;
            importStatus = exception is InvalidDataException && exception.Message.Length <= 100
                ? exception.Message : "无法导入。请检查 ZIP、存档版本及手机可用空间。";
            Render();
            ShowImportResult("导入失败", importStatus);
        }

        private static void DeletePickerCopy(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
            try
            {
                var file = Path.GetFullPath(path);
                if (string.Equals(Path.GetDirectoryName(file), ImportCache, StringComparison.Ordinal) &&
                    Path.GetFileName(file).StartsWith("selected-", StringComparison.Ordinal))
                    File.Delete(file);
            }
            catch (IOException exception) { Debug.LogWarning("LOVEPLUS_3DS_IMPORT_CACHE: " + exception.Message); }
            catch (UnauthorizedAccessException exception) { Debug.LogWarning("LOVEPLUS_3DS_IMPORT_CACHE: " + exception.Message); }
#endif
        }
    }
}
