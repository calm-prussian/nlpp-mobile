using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDataManagementUi
    {
        private enum ResourceUpdateMode
        {
            OverlayZipOrPatch,
            FullLpkReimport,
        }

        private const float ResourcePatchPanelHeight = 336f;
        private bool patchPage;
        private bool patchBusy;
        private bool fullReimportCancelRequested;
        private int patchVisit;
        private ResourceUpdateMode resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
        private string selectedPatchPath;
        private bool selectedPatchIsTempCopy;
        private LovePlusOfflineContent.PatchInspectionSummary patchSummary;
        private LovePlusOfflineContent.FullPackInspectionSummary fullPackSummary;
        private string patchStatusMessage;
        private Text patchStatusLabel;
        private GameObject patchDialogRoot;

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void lp_content_choose(string receiver, string cache);
        [DllImport("__Internal")]
        private static extern void lp_patch_choose(string receiver, string cache);
        [DllImport("__Internal")]
        private static extern void lp_content_cancel();
        [DllImport("__Internal")]
        private static extern long lp_content_available_bytes(string path);
#endif

        private static string ResourcePatchPickerCache =>
            Path.Combine(Application.temporaryCachePath, "loveplus-patch-import");

        /// <summary>Optional test/host override invoked right after a resource patch completes instead of reloading Scene 0.</summary>
        internal Action<LovePlusOfflineContent.PatchApplyResult> OnResourcePatchApplied { get; set; }

        /// <summary>Optional test/host override invoked right after a full .lpk re-import completes instead of reloading Scene 0.</summary>
        internal Action<string> OnFullResourceReimported { get; set; }

        /// <summary>Optional persistent path override for isolated Editor smoke tests.</summary>
        internal string ResourcePatchPersistentOverride { get; set; }

        private string ActivePatchPersistentPath =>
            !string.IsNullOrWhiteSpace(ResourcePatchPersistentOverride)
                ? ResourcePatchPersistentOverride
                : Application.persistentDataPath;

        public void ShowResourcePatch()
        {
            if (slotsBusy || importBusy || localBusy || patchBusy || patchPage) return;
            if (TryTitlePageTransition?.Invoke(ShowResourcePatch) == true) return;
            ReleaseResourcePatchFile();
            importPage = false;
            slotList = false;
            localMode = LocalTransferMode.None;
            patchPage = true;
            resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
            patchSummary = null;
            fullPackSummary = null;
            patchStatusMessage = null;
            patchStatusLabel = null;
            patchDialogRoot = null;
            Render();
        }

        private void SwitchResourceUpdateMode(ResourceUpdateMode nextMode)
        {
            if (patchBusy || resourceUpdateMode == nextMode) return;
            PlaySoundEffect?.Invoke(0x01000319u);
            ReleaseResourcePatchFile();
            resourceUpdateMode = nextMode;
            patchSummary = null;
            fullPackSummary = null;
            patchStatusMessage = null;
            Render();
        }

        private void ResetResourcePatch()
        {
            patchVisit++;
            patchPage = false;
            patchBusy = false;
            fullReimportCancelRequested = false;
            resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
            patchSummary = null;
            fullPackSummary = null;
            patchStatusMessage = null;
            patchStatusLabel = null;
            patchDialogRoot = null;
            ReleaseResourcePatchFile();
        }

        private void ReleaseResourcePatchFile()
        {
            var old = selectedPatchPath;
            var wasTemp = selectedPatchIsTempCopy;
            selectedPatchPath = null;
            selectedPatchIsTempCopy = false;
            if (wasTemp && !string.IsNullOrEmpty(old))
            {
                try
                {
                    var full = Path.GetFullPath(old);
                    var cacheDir = Path.GetFullPath(ResourcePatchPickerCache) + Path.DirectorySeparatorChar;
                    if (full.StartsWith(cacheDir, StringComparison.Ordinal) && File.Exists(full))
                        File.Delete(full);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("LOVEPLUS_PATCH_IMPORT_CACHE: " + ex.Message);
                }
            }
        }

        private void BackFromResourcePatch()
        {
            if (patchBusy) return;
            if (patchDialogRoot != null)
            {
                DismissResourcePatchDialog();
                return;
            }
            PlaySoundEffect?.Invoke(0x0100031bu);
            ShowHome();
        }

        private void DismissResourcePatchDialog()
        {
            if (patchDialogRoot == null) return;
            LovePlusGalleryMenuStyle.Remove(patchDialogRoot);
            patchDialogRoot = null;
        }

        private LovePlusInformationDialog CreateResourcePatchDialog(string name, string title)
        {
            DismissResourcePatchDialog();
            patchDialogRoot = FullScreen(name, page).gameObject;
            patchDialogRoot.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.14f);
            var area = FullScreen("Resource Patch Dialog Safe Area", patchDialogRoot.transform);
            area.gameObject.AddComponent<LovePlusSafeArea>();
            var dialog = LovePlusInformationDialog.Create(area, font, "Resource Patch Information Dialog", Vector2.zero, title);
            dialog.ConfigureSysPopupSounds(PlaySoundEffect);
            return dialog;
        }

        private void RenderResourcePatch()
        {
            var paper = LovePlusWindowFrame.Create(layout, "Resource Patch Panel", LovePlusWindowStyle.TelephonePlus,
                Vector2.zero, new Vector2(220, ResourcePatchPanelHeight));
            var body = paper.transform;

            var status = LovePlusOfflineContent.GetInstalledResourceStatus(ActivePatchPersistentPath);
            var curVerLabel = string.IsNullOrWhiteSpace(status.ContentVersion) ? "开发目录 / 未知" : "v" + status.ContentVersion;
            var rawBadge = status.HasRawRomArchive ? "已含全量兜底库" : "未含全量兜底库";
            var patchBadge = status.AppliedPatchCount > 0 ? $" · 已叠加 {status.AppliedPatchCount} 次" : "";

            Label(body, "Installed Resource Heading", "当前已装资源", new Vector2(0, 144), new Vector2(198, 16), 11);
            var installedBox = Card("Installed Resource Summary", body, new Vector2(0, 113), new Vector2(198, 40), true);
            Label(installedBox, "Version Text", $"{curVerLabel}（{rawBadge}{patchBadge}）",
                new Vector2(0, 8), new Vector2(188, 18), 10);
            var subText = !string.IsNullOrWhiteSpace(status.LastAppliedPatchName)
                ? "最近覆盖：" + status.LastAppliedPatchName
                : "支持覆盖 .zip / 补丁包与重导完整 .lpk";
            var hintLbl = Label(installedBox, "Hint Text", subText,
                new Vector2(0, -10), new Vector2(188, 16), 9);
            hintLbl.resizeTextForBestFit = true;
            hintLbl.resizeTextMinSize = 7;
            hintLbl.resizeTextMaxSize = 9;

            // Mode selector row: Overlay (.zip / patch .lpk) vs Re-import Full (.lpk)
            var isOverlayMode = resourceUpdateMode == ResourceUpdateMode.OverlayZipOrPatch;
            var overlayTabBtn = LovePlusTexturedButton.Create(body, font, "Switch Overlay Patch Mode",
                isOverlayMode ? "● 覆盖小包 (.zip)" : "覆盖小包 (.zip)",
                new Vector2(-50, 72), new Vector2(96, 25),
                () => SwitchResourceUpdateMode(ResourceUpdateMode.OverlayZipOrPatch), fontSize: 9);
            overlayTabBtn.interactable = !patchBusy;

            var fullTabBtn = LovePlusTexturedButton.Create(body, font, "Switch Full Lpk Mode",
                !isOverlayMode ? "● 重导完整 (.lpk)" : "重导完整 (.lpk)",
                new Vector2(50, 72), new Vector2(96, 25),
                () => SwitchResourceUpdateMode(ResourceUpdateMode.FullLpkReimport), fontSize: 9);
            fullTabBtn.interactable = !patchBusy;

            if (isOverlayMode)
            {
                var stagedCandidate = LovePlusOfflineContent.FindStagedPatchPack(ActivePatchPersistentPath);
                var hasStaged = !string.IsNullOrEmpty(stagedCandidate);
                if (hasStaged)
                {
                    LovePlusTexturedButton.Create(body, font, "Choose Resource Patch", "选择 .zip / 补丁",
                        new Vector2(-50, 36), new Vector2(96, 27), ChooseResourcePatchFile, fontSize: 9).interactable = !patchBusy;
                    LovePlusTexturedButton.Create(body, font, "Use Staged Resource Patch", "应用目录内补丁",
                        new Vector2(50, 36), new Vector2(96, 27), () => SelectStagedResourcePatch(stagedCandidate), fontSize: 9).interactable = !patchBusy;
                }
                else
                {
                    LovePlusTexturedButton.Create(body, font, "Choose Resource Patch", "选择覆盖包 (.zip / .lpk)",
                        new Vector2(0, 36), new Vector2(168, 27), ChooseResourcePatchFile, fontSize: 10).interactable = !patchBusy;
                }

                var detailBox = Card("Patch Inspection Summary", body, new Vector2(0, -41), new Vector2(198, 110), true);
                var detailText = Label(detailBox, "Patch Details", BuildPatchSummaryDetailText(stagedCandidate),
                    Vector2.zero, new Vector2(186, 98), 9, TextAnchor.MiddleLeft);
                detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
                detailText.verticalOverflow = VerticalWrapMode.Truncate;
            }
            else
            {
                var stagedFull = LovePlusOfflineContent.FindStagedPack(
                    ActivePatchPersistentPath,
                    LovePlusOfflineContent.LoadRequiredResourceVersion());
                var hasStagedFull = !string.IsNullOrEmpty(stagedFull);
                if (hasStagedFull)
                {
                    LovePlusTexturedButton.Create(body, font, "Choose Full Resource Lpk", "选择完整 .lpk",
                        new Vector2(-50, 36), new Vector2(96, 27), ChooseFullResourceLpkFile, fontSize: 9).interactable = !patchBusy;
                    LovePlusTexturedButton.Create(body, font, "Use Staged Full Resource Lpk", "安装目录内完整包",
                        new Vector2(50, 36), new Vector2(96, 27), () => SelectStagedFullResourceLpk(stagedFull), fontSize: 9).interactable = !patchBusy;
                }
                else
                {
                    LovePlusTexturedButton.Create(body, font, "Choose Full Resource Lpk", "选择新版完整资源包 (.lpk)",
                        new Vector2(0, 36), new Vector2(168, 27), ChooseFullResourceLpkFile, fontSize: 10).interactable = !patchBusy;
                }

                var detailBox = Card("Patch Inspection Summary", body, new Vector2(0, -41), new Vector2(198, 110), true);
                var detailText = Label(detailBox, "Patch Details", BuildFullPackSummaryDetailText(stagedFull),
                    Vector2.zero, new Vector2(186, 98), 9, TextAnchor.MiddleLeft);
                detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
                detailText.verticalOverflow = VerticalWrapMode.Truncate;
            }

            patchStatusLabel = Label(body, "Resource Patch Status", patchStatusMessage ?? DefaultPatchStatusPrompt(),
                new Vector2(0, -124), new Vector2(198, 34), 10);

            var canApply = !patchBusy && !string.IsNullOrEmpty(selectedPatchPath) && File.Exists(selectedPatchPath) &&
                           (isOverlayMode ? patchSummary != null : fullPackSummary != null);
            var applyBtn = LovePlusTexturedButton.CreateArced(safeArea, font, "Apply Resource Patch", "导入",
                Vector2.zero, false, AskApplyCurrentResourcePackage);
            Anchor((RectTransform)applyBtn.transform, new Vector2(1, 0));
            applyBtn.interactable = canApply;
        }

        private string BuildPatchSummaryDetailText(string stagedCandidate)
        {
            if (patchSummary == null)
            {
                var extraLine = !string.IsNullOrEmpty(stagedCandidate)
                    ? "\n・已发现目录内包：" + Path.GetFileName(stagedCandidate)
                    : "";
                return "・可导入汉化转换 .zip 或任意 rom/extra\n" +
                       "  目录结构的覆盖 .zip（同名直接覆盖）\n" +
                       "・可导入增量升级包与高清包 extra.lpk\n" +
                       "・所有存档保留，异常自动完整回滚" + extraLine;
            }

            var kindLabel = patchSummary.PatchKind == "chinese-overlay-zip" ? "汉化补丁覆盖包 (.zip)" :
                patchSummary.Group == "zip" ? "标准资源覆盖包 (.zip)" :
                patchSummary.Group == "extra" ? "高清重绘扩展包 (extra.lpk)" :
                patchSummary.PatchKind == "rom-upgrade" ? "ROM 增量升级包 (.lpk)" :
                patchSummary.PatchKind == "diff-upgrade" ? "版本差值补丁包 (.lpk)" : "自定义覆盖补丁包 (.lpk)";
            var verLine = !string.IsNullOrEmpty(patchSummary.TargetVersion)
                ? $"目标版本：v{patchSummary.TargetVersion}"
                : "版本策略：保持当前版本，原地覆盖资源";
            return $"文件：{patchSummary.ArchiveName}\n" +
                   $"类型：{kindLabel}\n" +
                   $"{verLine}\n" +
                   $"变更：新增 {patchSummary.AddedFiles} 项 / 覆盖 {patchSummary.OverwrittenFiles} 项\n" +
                   $"组成：rom {patchSummary.RomFiles} 项 + extra {patchSummary.ExtraFiles} 项\n" +
                   $"大小：{FormatPatchBytes(patchSummary.TotalBytes)}";
        }

        private string BuildFullPackSummaryDetailText(string stagedFull)
        {
            if (fullPackSummary == null)
            {
                var extraLine = !string.IsNullOrEmpty(stagedFull)
                    ? "\n・已发现目录内完整包：" + Path.GetFileName(stagedFull)
                    : "";
                return "・选择构建器生成的完整资源包 (.lpk)\n" +
                       "  （如 1.0.1.lpk / 1.1.0.lpk / 1.1.1.lpk）\n" +
                       "・全量校验通过切换后自动清理旧资源目录\n" +
                       "・建议预留 5~6 GB 空间，全部存档保留" + extraLine;
            }

            return $"文件：{fullPackSummary.ArchiveName}\n" +
                   $"类型：完整游戏资源包 (.lpk)\n" +
                   $"版本：v{fullPackSummary.ContentVersion}\n" +
                   $"条目：共 {fullPackSummary.FileCount:N0} 个资源文件\n" +
                   $"解压大小：{FormatPatchBytes(fullPackSummary.TotalBytes)}\n" +
                   "说明：激活成功后自动删除旧版资源释放空间";
        }

        private string DefaultPatchStatusPrompt()
        {
            if (resourceUpdateMode == ResourceUpdateMode.OverlayZipOrPatch)
            {
                return patchSummary == null
                    ? "请选择要覆盖导入的 .zip 或 .lpk 小资源包。"
                    : "校验通过！点击右下角「导入」即可覆盖生效。";
            }
            return fullPackSummary == null
                ? "请选择要重新导入的完整 .lpk 资源包。"
                : "完整包核验通过！点击右下角「导入」开始安装。";
        }

        private static string FormatPatchBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("F1") + " KiB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024.0)).ToString("F1") + " MiB";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("F2") + " GiB";
        }

        private void SetResourcePatchStatus(string text)
        {
            patchStatusMessage = text;
            if (patchStatusLabel != null) patchStatusLabel.text = text;
        }

        private void ChooseResourcePatchFile()
        {
            if (patchBusy) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
            patchBusy = true;
            patchStatusMessage = "正在等待选择 .zip 或 .lpk 覆盖包…";
            Render();
            try
            {
#if UNITY_EDITOR
                var picked = UnityEditor.EditorUtility.OpenFilePanel("选择覆盖资源包 (.zip / .lpk)", "", "zip,lpk,lpcontent");
                InspectSelectedResourcePackage(picked, isTempCopy: false);
#elif UNITY_ANDROID
                using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                    picker.CallStatic("choosePatch", gameObject.name, ResourcePatchPickerCache);
#elif UNITY_IOS
                lp_patch_choose(gameObject.name, ResourcePatchPickerCache);
#else
                OnResourcePatchError("当前平台暂不支持系统文件选择器。");
#endif
            }
            catch (Exception ex)
            {
                OnResourcePatchError(ex.Message);
            }
        }

        private void ChooseFullResourceLpkFile()
        {
            if (patchBusy) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.FullLpkReimport;
            patchBusy = true;
            patchStatusMessage = "正在等待选择完整 .lpk 资源包…";
            Render();
            try
            {
#if UNITY_EDITOR
                var picked = UnityEditor.EditorUtility.OpenFilePanel("选择完整资源包 (.lpk)", "", "lpk,lpcontent");
                InspectSelectedResourcePackage(picked, isTempCopy: false);
#elif UNITY_ANDROID
                using (var picker = new AndroidJavaClass("dev.loveplus.content.ContentPicker"))
                    picker.CallStatic("choose", gameObject.name, ResourcePatchPickerCache);
#elif UNITY_IOS
                lp_content_choose(gameObject.name, ResourcePatchPickerCache);
#else
                OnResourcePatchError("当前平台暂不支持系统文件选择器。");
#endif
            }
            catch (Exception ex)
            {
                OnResourcePatchError(ex.Message);
            }
        }

        private void SelectStagedResourcePatch(string stagedPath)
        {
            if (patchBusy || string.IsNullOrEmpty(stagedPath)) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
            patchBusy = true;
            InspectSelectedResourcePackage(stagedPath, isTempCopy: false);
        }

        private void SelectStagedFullResourceLpk(string stagedPath)
        {
            if (patchBusy || string.IsNullOrEmpty(stagedPath)) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.FullLpkReimport;
            patchBusy = true;
            InspectSelectedResourcePackage(stagedPath, isTempCopy: false);
        }

        private void OnResourcePatchSelected(string path) =>
            InspectSelectedResourcePackage(path, isTempCopy: true);

        internal async void InspectSelectedResourcePackage(string path, bool isTempCopy)
        {
            if (!patchPage || !isActiveAndEnabled)
            {
                if (isTempCopy && !string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    try { File.Delete(path); } catch { }
                }
                return;
            }
            if (string.IsNullOrEmpty(path))
            {
                patchBusy = false;
                patchStatusMessage = null;
                Render();
                return;
            }

            var visit = patchVisit;
            var mode = resourceUpdateMode;
            ReleaseResourcePatchFile();
            patchSummary = null;
            fullPackSummary = null;
            SetResourcePatchStatus("正在核对资源包清单与目录结构…");
            var persistent = ActivePatchPersistentPath;
            try
            {
                if (mode == ResourceUpdateMode.OverlayZipOrPatch)
                {
                    var summary = await Task.Run(() => LovePlusOfflineContent.InspectPatchArchive(path, persistent));
                    if (this == null || visit != patchVisit)
                    {
                        if (isTempCopy && File.Exists(path)) try { File.Delete(path); } catch { }
                        return;
                    }
                    UseInspectedResourcePatch(summary, path, isTempCopy);
                }
                else
                {
                    var minVer = LovePlusOfflineContent.LoadMinimumResourceVersion();
                    var maxVer = LovePlusOfflineContent.LoadRequiredResourceVersion();
                    var fullSum = await Task.Run(() => LovePlusOfflineContent.InspectFullPackArchive(path, minVer, maxVer));
                    if (this == null || visit != patchVisit)
                    {
                        if (isTempCopy && File.Exists(path)) try { File.Delete(path); } catch { }
                        return;
                    }
                    UseInspectedFullResourcePack(fullSum, path, isTempCopy);
                }
            }
            catch (Exception ex)
            {
                if (isTempCopy && File.Exists(path)) try { File.Delete(path); } catch { }
                if (this == null || visit != patchVisit) return;
                patchBusy = false;
                patchSummary = null;
                fullPackSummary = null;
                patchStatusMessage = ex.Message;
                Render();
                CreateResourcePatchDialog("Patch Inspect Failed", "无法导入")
                    .ShowAcknowledgement(ex.Message, DismissResourcePatchDialog, "确定");
            }
        }

        internal void UseInspectedResourcePatch(
            LovePlusOfflineContent.PatchInspectionSummary summary,
            string archivePath,
            bool isTempCopy = false)
        {
            ReleaseResourcePatchFile();
            resourceUpdateMode = ResourceUpdateMode.OverlayZipOrPatch;
            patchSummary = summary;
            fullPackSummary = null;
            selectedPatchPath = archivePath;
            selectedPatchIsTempCopy = isTempCopy;
            patchBusy = false;
            patchStatusMessage = null;
            Render();
        }

        internal void UseInspectedFullResourcePack(
            LovePlusOfflineContent.FullPackInspectionSummary summary,
            string archivePath,
            bool isTempCopy = false)
        {
            ReleaseResourcePatchFile();
            resourceUpdateMode = ResourceUpdateMode.FullLpkReimport;
            fullPackSummary = summary;
            patchSummary = null;
            selectedPatchPath = archivePath;
            selectedPatchIsTempCopy = isTempCopy;
            patchBusy = false;
            patchStatusMessage = null;
            Render();
        }

        private void OnResourcePatchError(string error)
        {
            if (!patchPage) return;
            patchBusy = false;
            patchStatusMessage = string.IsNullOrWhiteSpace(error) ? "读取所选资源文件失败。" : error;
            Render();
        }

        private void OnResourcePatchCopyProgress(string value)
        {
            if (patchPage && patchBusy && int.TryParse(value, out var mib))
                SetResourcePatchStatus("正在读取文件… " + mib + " MiB");
        }

        private void AskApplyCurrentResourcePackage()
        {
            if (patchBusy || patchDialogRoot != null ||
                string.IsNullOrEmpty(selectedPatchPath) || !File.Exists(selectedPatchPath))
                return;

            if (resourceUpdateMode == ResourceUpdateMode.FullLpkReimport)
            {
                if (fullPackSummary == null) return;
                PlaySoundEffect?.Invoke(0x0100031au);
                var fullDialog = CreateResourcePatchDialog("Full Pack Reimport Confirmation", "重导完整资源包");
                fullDialog.ShowConfirmation(
                    $"将导入完整包 v{fullPackSummary.ContentVersion}（{FormatPatchBytes(fullPackSummary.TotalBytes)}）。\n切换成功后自动清理旧版资源，存档全部保留。\n确定要开始安装吗？",
                    ConfirmReimportFullResourcePack,
                    () =>
                    {
                        PlaySoundEffect?.Invoke(0x0100031bu);
                        DismissResourcePatchDialog();
                    });
                return;
            }

            if (patchSummary == null) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            var overwriteWarn = patchSummary.OverwrittenFiles > 0
                ? $"新增 {patchSummary.AddedFiles} 项，覆盖替换 {patchSummary.OverwrittenFiles} 项同名资源。"
                : $"向现有资源补充新增 {patchSummary.AddedFiles} 个文件。";
            var dialog = CreateResourcePatchDialog("Resource Patch Confirmation", "资源覆盖导入");
            dialog.ShowConfirmation(
                $"{overwriteWarn}\n大小 {FormatPatchBytes(patchSummary.TotalBytes)}，所有存档保留。\n确定要开始导入吗？",
                ConfirmApplyResourcePatch,
                () =>
                {
                    PlaySoundEffect?.Invoke(0x0100031bu);
                    DismissResourcePatchDialog();
                });
        }

        private long QueryAvailableStorageBytes(string persistent)
        {
            long available = long.MaxValue;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var stat = new AndroidJavaObject("android.os.StatFs", persistent);
                available = stat.Call<long>("getAvailableBytes");
            }
            catch { available = long.MaxValue; }
#elif UNITY_IOS && !UNITY_EDITOR
            try { available = lp_content_available_bytes(persistent); }
            catch { available = long.MaxValue; }
#endif
            return available;
        }

        private async void ConfirmApplyResourcePatch()
        {
            if (patchBusy || patchSummary == null || string.IsNullOrEmpty(selectedPatchPath)) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            DismissResourcePatchDialog();

            var visit = patchVisit;
            var archivePath = selectedPatchPath;
            var persistent = ActivePatchPersistentPath;
            patchBusy = true;
            patchStatusMessage = "正在校验并写入覆盖资源，请勿关闭游戏…";
            Render();
            var loadingDialog = CreateResourcePatchDialog("Resource Patch Progress", "正在导入资源");
            loadingDialog.ShowLoading("正在计算 SHA-256 并合并资源…");

            var available = QueryAvailableStorageBytes(persistent);
            long progressDone = 0;
            long progressTotal = Math.Max(1L, patchSummary.TotalBytes);
            LovePlusOfflineContent.PatchApplyResult result;
            try
            {
                var applyTask = Task.Run(() => LovePlusOfflineContent.ApplyPatch(
                    archivePath,
                    persistent,
                    (done, total) =>
                    {
                        Interlocked.Exchange(ref progressDone, done);
                        Interlocked.Exchange(ref progressTotal, Math.Max(1L, total));
                    },
                    cancelled: null,
                    availableBytes: available));

                while (!applyTask.IsCompleted)
                {
                    var curDone = Interlocked.Read(ref progressDone);
                    var curTot = Interlocked.Read(ref progressTotal);
                    SetResourcePatchStatus($"正在覆盖资源… {FormatPatchBytes(curDone)} / {FormatPatchBytes(curTot)}");
                    await Task.Yield();
                }
                result = await applyTask;
            }
            catch (Exception ex)
            {
                if (this == null || visit != patchVisit) return;
                patchBusy = false;
                patchStatusMessage = "导入未完成：" + ex.Message;
                Render();
                CreateResourcePatchDialog("Resource Patch Failed", "导入失败")
                    .ShowAcknowledgement("已自动回滚，原资源未受影响：\n" + ex.Message, DismissResourcePatchDialog, "确定");
                return;
            }

            CleanupConsumedInboxOrTempFile(archivePath, persistent);
            if (this == null || visit != patchVisit) return;
            patchBusy = false;
            patchSummary = null;
            var verNote = !string.IsNullOrEmpty(result.EffectiveVersion) ? $"\n当前资源版本：v{result.EffectiveVersion}" : "";
            patchStatusMessage = $"导入完成（新增 {result.AddedFiles} / 覆盖 {result.OverwrittenFiles}）";
            Render();

            CreateResourcePatchDialog("Resource Patch Complete", "导入完成")
                .ShowAcknowledgement(
                    $"资源覆盖与校验成功！\n新增 {result.AddedFiles} 项，覆盖 {result.OverwrittenFiles} 项。{verNote}\n点击「确定」后将重新加载资源以生效。",
                    () =>
                    {
                        DismissResourcePatchDialog();
                        if (OnResourcePatchApplied != null)
                        {
                            OnResourcePatchApplied(result);
                            return;
                        }
                        if (Application.isPlaying)
                            StartCoroutine(ReloadGameAfterResourcePatchCoroutine());
                    },
                    "确定");
        }

        private async void ConfirmReimportFullResourcePack()
        {
            if (patchBusy || fullPackSummary == null || string.IsNullOrEmpty(selectedPatchPath)) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            DismissResourcePatchDialog();

            var visit = patchVisit;
            var archivePath = selectedPatchPath;
            var persistent = ActivePatchPersistentPath;
            var minVer = LovePlusOfflineContent.LoadMinimumResourceVersion();
            var maxVer = LovePlusOfflineContent.LoadRequiredResourceVersion();
            var targetVer = fullPackSummary.ContentVersion;

            patchBusy = true;
            fullReimportCancelRequested = false;
            patchStatusMessage = "正在解压并校验完整资源包，请勿关闭游戏…";
            Render();

            var loadingDialog = CreateResourcePatchDialog("Full Pack Reimport Progress", "正在导入完整资源包");
            loadingDialog.ShowAcknowledgement(
                "正在解压并校验 SHA-256…\n（中途点击「取消」会保留旧版资源）",
                () =>
                {
                    fullReimportCancelRequested = true;
                    SetResourcePatchStatus("正在取消并清理临时文件…");
                },
                "取消");

            var available = QueryAvailableStorageBytes(persistent);
            long progressDone = 0;
            long progressTotal = Math.Max(1L, fullPackSummary.TotalBytes);
            string installedDest;
            try
            {
                var importTask = Task.Run(() => LovePlusOfflineContent.Import(
                    archivePath,
                    persistent,
                    (done, total) =>
                    {
                        Interlocked.Exchange(ref progressDone, done);
                        Interlocked.Exchange(ref progressTotal, Math.Max(1L, total));
                    },
                    cancelled: () => fullReimportCancelRequested,
                    availableBytes: available,
                    requireComplete: true,
                    minimumContentVersion: minVer,
                    maximumContentVersion: maxVer,
                    allowReinstallActive: true,
                    cleanupPreviousVersions: true));

                while (!importTask.IsCompleted)
                {
                    var curDone = Interlocked.Read(ref progressDone);
                    var curTot = Interlocked.Read(ref progressTotal);
                    var pct = (int)(curDone * 100L / Math.Max(1L, curTot));
                    SetResourcePatchStatus($"正在安装完整包 ({pct}%)… {FormatPatchBytes(curDone)} / {FormatPatchBytes(curTot)}");
                    await Task.Yield();
                }
                installedDest = await importTask;
            }
            catch (OperationCanceledException)
            {
                if (this == null || visit != patchVisit) return;
                patchBusy = false;
                fullReimportCancelRequested = false;
                patchStatusMessage = "已取消导入，原有资源保持不变。";
                Render();
                return;
            }
            catch (Exception ex)
            {
                if (this == null || visit != patchVisit) return;
                patchBusy = false;
                fullReimportCancelRequested = false;
                patchStatusMessage = "安装未完成：" + ex.Message;
                Render();
                CreateResourcePatchDialog("Full Pack Reimport Failed", "安装失败")
                    .ShowAcknowledgement("原有资源与存档未受影响：\n" + ex.Message, DismissResourcePatchDialog, "确定");
                return;
            }

            CleanupConsumedInboxOrTempFile(archivePath, persistent);
            if (this == null || visit != patchVisit) return;
            patchBusy = false;
            fullPackSummary = null;
            patchStatusMessage = $"完整资源包 v{targetVer} 安装完成！";
            Render();

            CreateResourcePatchDialog("Full Pack Reimport Complete", "安装完成")
                .ShowAcknowledgement(
                    $"完整资源包 v{targetVer} 已激活并清理旧版缓存！\n所有游戏存档均已完整保留。\n点击「确定」重新加载游戏。",
                    () =>
                    {
                        DismissResourcePatchDialog();
                        if (OnFullResourceReimported != null)
                        {
                            OnFullResourceReimported(installedDest);
                            return;
                        }
                        if (Application.isPlaying)
                            StartCoroutine(ReloadGameAfterResourcePatchCoroutine());
                    },
                    "确定");
        }

        private void CleanupConsumedInboxOrTempFile(string archivePath, string persistent)
        {
            var fullArchive = Path.GetFullPath(archivePath);
            ReleaseResourcePatchFile();
            if (!string.IsNullOrEmpty(persistent))
            {
                var inboxDir = Path.GetFullPath(Path.Combine(persistent, "Inbox")) + Path.DirectorySeparatorChar;
                if (fullArchive.StartsWith(inboxDir, StringComparison.Ordinal) && File.Exists(fullArchive))
                {
                    try { File.Delete(fullArchive); } catch { }
                }
            }
        }

        private IEnumerator ReloadGameAfterResourcePatchCoroutine()
        {
            patchBusy = true;
            yield return null;
            LovePlusInventoryPanelUi.InvalidateImageIndexCache();
            LovePlusResources.UnmountForReload();
            yield return SceneManager.LoadSceneAsync(gameObject.scene.buildIndex, LoadSceneMode.Single);
        }
    }
}
