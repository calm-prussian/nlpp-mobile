#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.IO;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDataManagementUi
    {
        private const string Picker = "dev.loveplus.content.LocalSavePicker";
        private static async Task<string> Answer(AndroidJavaClass picker)
        {
            while (true)
            {
                string result = picker.CallStatic<string>("take");
                if (result == "error") throw new IOException("Android file operation failed.");
                if (!string.IsNullOrEmpty(result)) return result;
                await Task.Delay(100);
            }
        }

        private async void OpenLocalBackup()
        {
            if (slotsBusy || importBusy || importStore == null) return;
            string root = importStore.LocalRoot;
            string file = Path.Combine(Application.temporaryCachePath, "nlpp-transfer-" + Guid.NewGuid().ToString("N") + ".zip");
            slotsBusy = true;
            var blocker = FullScreen("Local Backup Progress", page);
            blocker.gameObject.AddComponent<Image>().color = new Color(1,1,1,.94f);
            var status = Label(blocker, "Status", "本地存档", Vector2.zero, new Vector2(210,90), 12);
            bool queued = false;
            using var picker = new AndroidJavaClass(Picker);
            try
            {
                if (LovePlusLocalBackup.Pending(root))
                {
                    picker.CallStatic("notice", "已有待导入存档，请重启游戏。");
                    return;
                }
                picker.CallStatic("menu", Directory.Exists(LovePlusLocalBackup.Previous(root)));
                var choice = await Answer(picker);
                if (choice == "cancel") return;
                if (choice == "export")
                {
                    picker.CallStatic("exportOptions");
                    var exportChoice = await Answer(picker);
                    if (exportChoice == "cancel") return;
                    if (exportChoice != "full" && exportChoice != "standard")
                        throw new IOException("Unexpected backup type selected.");
                    bool includeExtensions = exportChoice == "full";
                    status.text = "正在读取存档，请稍候…";
                    LovePlusPhotoAlbum.WaitPendingSaves();
                    var slots = await Task.Run(() => LovePlusLocalBackup.Export(root, file, includeExtensions));
                    picker.CallStatic("pick", file, (includeExtensions ? "NLPP-Full-" : "NLPP-Standard-") + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
                    if (await Answer(picker) == "ok") picker.CallStatic("notice", "已导出本地存档  " + slots);
                    return;
                }
                status.text = "正在读取存档，请稍候…";
                if (choice == "rollback")
                    await Task.Run(() => LovePlusLocalBackup.Export(LovePlusLocalBackup.Previous(root), file));
                else
                {
                    picker.CallStatic("pick", file, "");
                    if (await Answer(picker) != "ok") return;
                }
                status.text = "正在校验本地备份…";
                string summary = await Task.Run(() => LovePlusLocalBackup.Prepare(root,file,showContents: true));
                picker.CallStatic("confirm", summary);
                if (await Answer(picker) != "yes") return;
                LovePlusLocalBackup.Confirm(root);
                queued = true;
                status.text = "导入已准备好，请重新打开游戏。";
                Application.Quit();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Local save transfer: " + ex.GetType().Name);
                picker.CallStatic("notice", "操作失败，原存档未改动。请检查备份、可用空间和文件权限。");
            }
            finally
            {
                try { File.Delete(file); if (!queued) LovePlusLocalBackup.Cancel(root); }
                catch (Exception) { Debug.LogWarning("Local transfer cache cleanup deferred."); }
                if (!queued)
                {
                    slotsBusy = false;
                    if (blocker != null) Destroy(blocker.gameObject);
                }
            }
        }
    }
}
#endif
