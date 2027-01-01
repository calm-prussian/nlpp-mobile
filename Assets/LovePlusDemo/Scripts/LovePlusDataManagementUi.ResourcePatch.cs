using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDataManagementUi
    {
        private enum ResourceUpdateMode
        {
            FullLpkReimport,
            UpgradeLpk,
            ExtraZip,
        }

        private const float ResourcePatchPanelHeight = 368f;
        private bool patchPage;
        private bool patchBusy;
        private bool patchRestartPending;
        private bool fullReimportCancelRequested;
        private int patchVisit;
        private ResourceUpdateMode resourceUpdateMode = ResourceUpdateMode.UpgradeLpk;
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

        /// <summary>Optional test/host override invoked when the user confirms restarting after a resource patch completes.</summary>
        internal Action<LovePlusOfflineContent.PatchApplyResult> OnResourcePatchApplied { get; set; }

        /// <summary>Optional test/host override invoked when the user confirms restarting after a full .lpk re-import completes.</summary>
        internal Action<string> OnFullResourceReimported { get; set; }

        /// <summary>Optional test/host override invoked when the user confirms restarting the application after resource import.</summary>
        internal Action OnApplicationRestartRequested { get; set; }

        /// <summary>Optional persistent path override for isolated Editor smoke tests.</summary>
        internal string ResourcePatchPersistentOverride { get; set; }

        private string ActivePatchPersistentPath =>
            !string.IsNullOrWhiteSpace(ResourcePatchPersistentOverride)
                ? ResourcePatchPersistentOverride
                : Application.persistentDataPath;

        public void ShowResourcePatch()
        {
            if (slotsBusy || importBusy || localBusy || patchBusy || patchRestartPending || patchPage) return;
            if (TryTitlePageTransition?.Invoke(ShowResourcePatch) == true) return;
            ReleaseResourcePatchFile();
            importPage = false;
            slotList = false;
            localMode = LocalTransferMode.None;
            patchPage = true;
            patchRestartPending = false;
            resourceUpdateMode = ResourceUpdateMode.UpgradeLpk;
            patchSummary = null;
            fullPackSummary = null;
            patchStatusMessage = null;
            patchStatusLabel = null;
            patchDialogRoot = null;
            Render();
        }

        private void ResetResourcePatch()
        {
            patchVisit++;
            patchPage = false;
            patchBusy = false;
            patchRestartPending = false;
            fullReimportCancelRequested = false;
            resourceUpdateMode = ResourceUpdateMode.UpgradeLpk;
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
            if (patchBusy || patchRestartPending) return;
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

            Label(body, "Installed Resource Heading", "当前已装资源", new Vector2(0, 160), new Vector2(198, 16), 11);
            var installedBox = Card("Installed Resource Summary", body, new Vector2(0, 129), new Vector2(198, 40), true);
            Label(installedBox, "Version Text", $"{curVerLabel}（{rawBadge}{patchBadge}）",
                new Vector2(0, 8), new Vector2(188, 18), 10);
            var subText = !string.IsNullOrWhiteSpace(status.LastAppliedPatchName)
                ? "最近覆盖：" + status.LastAppliedPatchName
                : "支持完整 .lpk、资源升级包 .lpk 与附加资源包 .zip";
            var hintLbl = Label(installedBox, "Hint Text", subText,
                new Vector2(0, -10), new Vector2(188, 16), 9);
            hintLbl.resizeTextForBestFit = true;
            hintLbl.resizeTextMinSize = 7;
            hintLbl.resizeTextMaxSize = 9;

            var fullBtn = LovePlusTexturedButton.Create(body, font, "Choose Full Resource Lpk",
                "重新导入完整资源lpk",
                new Vector2(0, 86), new Vector2(198, 27),
                ChooseFullResourceLpkFile, fontSize: 11);
            fullBtn.interactable = !patchBusy && !patchRestartPending;
            fullBtn.Selected = fullPackSummary != null;

            var upgradeBtn = LovePlusTexturedButton.Create(body, font, "Choose Upgrade Resource Lpk",
                "导入资源升级包lpk",
                new Vector2(0, 54), new Vector2(198, 27),
                ChooseUpgradeResourceLpkFile, fontSize: 11);
            upgradeBtn.interactable = !patchBusy && !patchRestartPending;
            upgradeBtn.Selected = patchSummary != null && patchSummary.Group != "zip";

            var zipBtn = LovePlusTexturedButton.Create(body, font, "Choose Extra Resource Zip",
                "导入附加资源包zip",
                new Vector2(0, 22), new Vector2(198, 27),
                ChooseExtraResourceZipFile, fontSize: 11);
            zipBtn.interactable = !patchBusy && !patchRestartPending;
            zipBtn.Selected = patchSummary != null && patchSummary.Group == "zip";

            var detailBox = Card("Patch Inspection Summary", body, new Vector2(0, -56), new Vector2(198, 110), true);
            var detailContent = resourceUpdateMode == ResourceUpdateMode.FullLpkReimport && fullPackSummary != null
                ? BuildFullPackSummaryDetailText()
                : BuildPatchSummaryDetailText();
            var detailText = Label(detailBox, "Patch Details", detailContent,
                Vector2.zero, new Vector2(186, 98), 9, TextAnchor.MiddleLeft);
            detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
            detailText.verticalOverflow = VerticalWrapMode.Truncate;

            patchStatusLabel = Label(body, "Resource Patch Status", patchStatusMessage ?? DefaultPatchStatusPrompt(),
                new Vector2(0, -140), new Vector2(198, 34), 10);

            var isFullMode = resourceUpdateMode == ResourceUpdateMode.FullLpkReimport;
            var canApply = !patchBusy && !patchRestartPending && !string.IsNullOrEmpty(selectedPatchPath) && File.Exists(selectedPatchPath) &&
                           (isFullMode ? fullPackSummary != null : patchSummary != null);
            var applyBtn = LovePlusTexturedButton.CreateArced(safeArea, font, "Apply Resource Patch", "导入",
                Vector2.zero, false, AskApplyCurrentResourcePackage);
            Anchor((RectTransform)applyBtn.transform, new Vector2(1, 0));
            applyBtn.interactable = canApply;
        }

        private string BuildPatchSummaryDetailText()
        {
            if (patchSummary == null)
            {
                return "・重新导入完整资源lpk：全量替换并清理旧缓存\n" +
                       "・导入资源升级包lpk：导入增量补丁与高清 extra.lpk\n" +
                       "・导入附加资源包zip：导入汉化或 rom/extra 覆盖 .zip\n" +
                       "・所有存档完整保留，异常自动回滚";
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

        private string BuildFullPackSummaryDetailText()
        {
            if (fullPackSummary == null)
                return BuildPatchSummaryDetailText();

            return $"文件：{fullPackSummary.ArchiveName}\n" +
                   $"类型：完整游戏资源包 (.lpk)\n" +
                   $"版本：v{fullPackSummary.ContentVersion}\n" +
                   $"条目：共 {fullPackSummary.FileCount:N0} 个资源文件\n" +
                   $"解压大小：{FormatPatchBytes(fullPackSummary.TotalBytes)}\n" +
                   "说明：激活成功后自动删除旧版资源释放空间";
        }

        private string DefaultPatchStatusPrompt()
        {
            if (resourceUpdateMode == ResourceUpdateMode.FullLpkReimport && fullPackSummary != null)
                return "完整包核验通过！点击右下角「导入」开始安装。";
            if (patchSummary != null)
                return "校验通过！点击右下角「导入」即可覆盖生效。";
            return "请点击上方按钮选择要导入的 .lpk 或 .zip 资源包。";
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

        private void ChooseUpgradeResourceLpkFile()
        {
            if (patchBusy || patchRestartPending) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.UpgradeLpk;
            patchBusy = true;
            patchStatusMessage = "正在等待选择资源升级包 (.lpk)…";
            Render();
            try
            {
#if UNITY_EDITOR
                var picked = UnityEditor.EditorUtility.OpenFilePanel("选择资源升级包 (.lpk)", "", "lpk,lpcontent");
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

        private void ChooseExtraResourceZipFile()
        {
            if (patchBusy || patchRestartPending) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.ExtraZip;
            patchBusy = true;
            patchStatusMessage = "正在等待选择附加资源包 (.zip)…";
            Render();
            try
            {
#if UNITY_EDITOR
                var picked = UnityEditor.EditorUtility.OpenFilePanel("选择附加资源包 (.zip)", "", "zip");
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
            if (patchBusy || patchRestartPending) return;
            PlaySoundEffect?.Invoke(0x0100031au);
            resourceUpdateMode = ResourceUpdateMode.FullLpkReimport;
            patchBusy = true;
            patchStatusMessage = "正在等待选择完整资源包 (.lpk)…";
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
                if (mode != ResourceUpdateMode.FullLpkReimport)
                {
                    var summary = await Task.Run(() => LovePlusOfflineContent.InspectPatchArchive(path, persistent));
                    if (mode == ResourceUpdateMode.UpgradeLpk && summary.Group == "zip")
                        throw new InvalidDataException("所选文件是 .zip 附加资源包，请点击「导入附加资源包zip」进行导入。");
                    if (mode == ResourceUpdateMode.ExtraZip && summary.Group != "zip")
                        throw new InvalidDataException("所选文件是 .lpk 资源升级包，请点击「导入资源升级包lpk」进行导入。");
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
            resourceUpdateMode = summary?.Group == "zip"
                ? ResourceUpdateMode.ExtraZip
                : ResourceUpdateMode.UpgradeLpk;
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
            if (patchBusy || patchRestartPending || patchDialogRoot != null ||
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

        private void ConfirmApplyResourcePatch()
        {
            if (patchBusy || patchRestartPending || patchSummary == null || string.IsNullOrEmpty(selectedPatchPath))
                return;
            PlaySoundEffect?.Invoke(0x0100031au);
            DismissResourcePatchDialog();

            var visit = patchVisit;
            var archivePath = selectedPatchPath;
            var persistent = ActivePatchPersistentPath;
            var totalBytes = Math.Max(1L, patchSummary.TotalBytes);
            var available = QueryAvailableStorageBytes(persistent);

            if (!Application.isPlaying)
            {
                try
                {
                    var syncResult = LovePlusOfflineContent.ApplyPatch(
                        archivePath,
                        persistent,
                        progress: null,
                        cancelled: null,
                        availableBytes: available);
                    CompleteResourcePatchImport(syncResult, archivePath, persistent, visit);
                }
                catch (Exception ex)
                {
                    HandleResourcePatchApplyFailure(ex, visit);
                }
                return;
            }

            ConfirmApplyResourcePatchAsync(archivePath, persistent, totalBytes, available, visit);
        }

        private async void ConfirmApplyResourcePatchAsync(
            string archivePath,
            string persistent,
            long totalBytes,
            long available,
            int visit)
        {
            patchBusy = true;
            patchStatusMessage = "正在校验并写入覆盖资源，请勿关闭游戏…";
            Render();
            var loadingDialog = CreateResourcePatchDialog("Resource Patch Progress", "正在导入资源");
            loadingDialog.ShowLoading("正在计算 SHA-256 并合并资源…");

            long progressDone = 0;
            long progressTotal = totalBytes;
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
                HandleResourcePatchApplyFailure(ex, visit);
                return;
            }

            CompleteResourcePatchImport(result, archivePath, persistent, visit);
        }

        private void HandleResourcePatchApplyFailure(Exception ex, int visit)
        {
            if (this == null || visit != patchVisit) return;
            patchBusy = false;
            patchStatusMessage = "导入未完成：" + ex.Message;
            Render();
            CreateResourcePatchDialog("Resource Patch Failed", "导入失败")
                .ShowAcknowledgement("已自动回滚，原资源未受影响：\n" + ex.Message, DismissResourcePatchDialog, "确定");
        }

        private void CompleteResourcePatchImport(
            LovePlusOfflineContent.PatchApplyResult result,
            string archivePath,
            string persistent,
            int visit)
        {
            CleanupConsumedInboxOrTempFile(archivePath, persistent);
            if (this == null || visit != patchVisit) return;
            FlushStateBeforeResourceRestart();
            patchBusy = false;
            patchRestartPending = true;
            patchSummary = null;
            var verNote = !string.IsNullOrEmpty(result.EffectiveVersion) ? $"\n当前资源版本：v{result.EffectiveVersion}" : "";
            patchStatusMessage = $"导入完成（新增 {result.AddedFiles} / 覆盖 {result.OverwrittenFiles}），请重启应用生效。";
            Render();

            var patchAppliedHook = OnResourcePatchApplied;
            Action completionOverride = patchAppliedHook != null
                ? () => patchAppliedHook(result)
                : null;
            CreateResourcePatchDialog("Resource Patch Complete", "导入完成")
                .ShowAcknowledgement(
                    $"资源覆盖与校验成功！\n新增 {result.AddedFiles} 项，覆盖 {result.OverwrittenFiles} 项。{verNote}\n{BuildPostImportRestartPrompt()}",
                    () => ConfirmRestartAfterResourceUpdate(completionOverride),
                    "确定");
        }

        private void ConfirmReimportFullResourcePack()
        {
            if (patchBusy || patchRestartPending || fullPackSummary == null || string.IsNullOrEmpty(selectedPatchPath))
                return;
            PlaySoundEffect?.Invoke(0x0100031au);
            DismissResourcePatchDialog();

            var visit = patchVisit;
            var archivePath = selectedPatchPath;
            var persistent = ActivePatchPersistentPath;
            var minVer = LovePlusOfflineContent.LoadMinimumResourceVersion();
            var maxVer = LovePlusOfflineContent.LoadRequiredResourceVersion();
            var targetVer = fullPackSummary.ContentVersion;
            var totalBytes = Math.Max(1L, fullPackSummary.TotalBytes);
            var available = QueryAvailableStorageBytes(persistent);

            if (!Application.isPlaying)
            {
                try
                {
                    var syncDest = LovePlusOfflineContent.Import(
                        archivePath,
                        persistent,
                        progress: null,
                        cancelled: null,
                        availableBytes: available,
                        requireComplete: true,
                        minimumContentVersion: minVer,
                        maximumContentVersion: maxVer,
                        allowReinstallActive: true,
                        cleanupPreviousVersions: true);
                    CompleteFullResourcePackReimport(syncDest, targetVer, archivePath, persistent, visit);
                }
                catch (Exception ex)
                {
                    HandleFullResourcePackReimportFailure(ex, visit);
                }
                return;
            }

            ConfirmReimportFullResourcePackAsync(archivePath, persistent, minVer, maxVer, targetVer, totalBytes, available, visit);
        }

        private async void ConfirmReimportFullResourcePackAsync(
            string archivePath,
            string persistent,
            string minVer,
            string maxVer,
            string targetVer,
            long totalBytes,
            long available,
            int visit)
        {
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

            long progressDone = 0;
            long progressTotal = totalBytes;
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
                HandleFullResourcePackReimportFailure(ex, visit);
                return;
            }

            CompleteFullResourcePackReimport(installedDest, targetVer, archivePath, persistent, visit);
        }

        private void HandleFullResourcePackReimportFailure(Exception ex, int visit)
        {
            if (this == null || visit != patchVisit) return;
            patchBusy = false;
            fullReimportCancelRequested = false;
            patchStatusMessage = "安装未完成：" + ex.Message;
            Render();
            CreateResourcePatchDialog("Full Pack Reimport Failed", "安装失败")
                .ShowAcknowledgement("原有资源与存档未受影响：\n" + ex.Message, DismissResourcePatchDialog, "确定");
        }

        private void CompleteFullResourcePackReimport(
            string installedDest,
            string targetVer,
            string archivePath,
            string persistent,
            int visit)
        {
            CleanupConsumedInboxOrTempFile(archivePath, persistent);
            if (this == null || visit != patchVisit) return;
            FlushStateBeforeResourceRestart();
            patchBusy = false;
            patchRestartPending = true;
            fullPackSummary = null;
            patchStatusMessage = $"完整资源包 v{targetVer} 安装完成，请重启应用生效。";
            Render();

            var fullReimportedHook = OnFullResourceReimported;
            Action completionOverride = fullReimportedHook != null
                ? () => fullReimportedHook(installedDest)
                : null;
            CreateResourcePatchDialog("Full Pack Reimport Complete", "安装完成")
                .ShowAcknowledgement(
                    $"完整资源包 v{targetVer} 已激活并清理旧版缓存！\n所有游戏存档均已完整保留。\n{BuildPostImportRestartPrompt()}",
                    () => ConfirmRestartAfterResourceUpdate(completionOverride),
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

        private static string BuildPostImportRestartPrompt()
        {
            if (!Application.isEditor && Application.platform == RuntimePlatform.IPhonePlayer)
                return "请完全退出并重新打开游戏以加载新资源。";
            return "点击「确定」后将重启应用以加载新资源。";
        }

        private static void FlushStateBeforeResourceRestart()
        {
            try { LovePlusPhotoAlbum.WaitPendingSaves(); }
            catch (Exception ex) { Debug.LogWarning("LOVEPLUS_PHOTO_FLUSH_BEFORE_RESTART: " + ex.Message); }
            try { PlayerPrefs.Save(); }
            catch (Exception ex) { Debug.LogWarning("LOVEPLUS_PREFS_SAVE_BEFORE_RESTART: " + ex.Message); }
        }

        private void ConfirmRestartAfterResourceUpdate(Action completionOverride)
        {
            FlushStateBeforeResourceRestart();

            var restartOverride = OnApplicationRestartRequested;
            if (completionOverride != null || restartOverride != null)
            {
                patchRestartPending = false;
                DismissResourcePatchDialog();
                completionOverride?.Invoke();
                restartOverride?.Invoke();
                Render();
                return;
            }

            if (!Application.isEditor && Application.platform == RuntimePlatform.Android)
            {
                CreateResourcePatchDialog("Resource Patch Restarting", "正在重启")
                    .ShowLoading("正在重新启动应用…");
                TryRestartAndroidApplication();
                return;
            }

            if (!Application.isEditor && Application.platform == RuntimePlatform.IPhonePlayer)
            {
                CreateResourcePatchDialog("Resource Patch Manual Restart Required", "请重启游戏")
                    .ShowMessage("资源更新已生效。\n请从系统后台上滑关闭游戏，\n再重新打开以加载新资源。");
                return;
            }

#if UNITY_EDITOR
            patchRestartPending = false;
            DismissResourcePatchDialog();
            Render();
            Debug.Log("LOVEPLUS_RESOURCE_UPDATE_RESTART_REQUESTED");
            if (Application.isPlaying && !Application.isBatchMode)
                UnityEditor.EditorApplication.isPlaying = false;
#else
            DismissResourcePatchDialog();
            Application.Quit(0);
#endif
        }

        private static void TryRestartAndroidApplication()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
                if (activity != null)
                {
                    try
                    {
                        activity.Call("restartApplication");
                        return;
                    }
                    catch (Exception bridgeEx)
                    {
                        Debug.LogWarning("LOVEPLUS_ANDROID_RESTART_BRIDGE_FALLBACK: " + bridgeEx.Message);
                    }

                    var packageName = activity.Call<string>("getPackageName");
                    using var pm = activity.Call<AndroidJavaObject>("getPackageManager");
                    using var launchIntent = pm?.Call<AndroidJavaObject>("getLaunchIntentForPackage", packageName);
                    using var component = launchIntent?.Call<AndroidJavaObject>("getComponent")
                                          ?? activity.Call<AndroidJavaObject>("getComponentName");
                    if (component != null)
                    {
                        using var intentClass = new AndroidJavaClass("android.content.Intent");
                        using var restartIntent = intentClass.CallStatic<AndroidJavaObject>("makeRestartActivityTask", component);
                        restartIntent.Call<AndroidJavaObject>("setPackage", packageName);
                        activity.Call("startActivity", restartIntent);
                        using var runtimeClass = new AndroidJavaClass("java.lang.Runtime");
                        using var runtime = runtimeClass.CallStatic<AndroidJavaObject>("getRuntime");
                        runtime.Call("exit", 0);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("LOVEPLUS_ANDROID_RESTART_FAILED: " + ex);
            }
            Application.Quit(0);
#endif
        }
    }
}
