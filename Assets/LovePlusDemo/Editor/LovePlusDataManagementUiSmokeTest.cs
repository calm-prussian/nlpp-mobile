using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDataManagementUiSmokeTest
    {
        public static void BuildAndroidFromCommandLine()
        {
            RunFromCommandLine();
            LovePlusDemoBuilder.BuildAndroidDevelopmentExistingAssetsFromCommandLine();
        }

        public static void RunBatchFromCommandLine()
        {
            try
            {
                var content = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
                if (!string.IsNullOrEmpty(content) && LovePlus.Content.LovePlusResources.MountedRoot == null)
                {
                    if (File.Exists(Path.Combine(content, "rom-index.json")))
                        content = Directory.GetParent(content).FullName;
                    var mount = LovePlus.Content.LovePlusResources.Mount(content);
                    while (mount.MoveNext()) { }
                }
                RunFromCommandLine();
                EditorApplication.Exit(0);
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("LovePlus/Verify Data Management, Import and Deletion")]
        public static void RunFromCommandLine()
        {
            var jpegFixture = Environment.GetEnvironmentVariable("LOVEPLUS_ORIGINAL_JPEG_FIXTURE");
            if (!string.IsNullOrWhiteSpace(jpegFixture))
            {
                var image = new Texture2D(2, 2);
                try { Require(image.LoadImage(File.ReadAllBytes(jpegFixture)) && image.width == 2 && image.height == 3,
                    "imported original JPEG decodes with the album's Unity image path"); }
                finally { UnityEngine.Object.DestroyImmediate(image); }
            }
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-delete-" + Guid.NewGuid().ToString("N"));
            var output = Path.GetFullPath("Builds/Validation/data-management");
            Directory.CreateDirectory(directory);
            Directory.CreateDirectory(output);
            var root = new GameObject("Data Test Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Data Test Camera");
            var oldTarget = RenderTexture.active;
            RenderTexture target = null;
            Texture2D capture = null;
            try
            {
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var ui = root.AddComponent<LovePlusDataManagementUi>();
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                var originalArchive = ReadOriginalFixture();
                foreach (var height in new[] { 960, 1600 })
                {
                    var store = new LovePlusJsonSaveStore(directory);
                    var session = new LovePlusPersistentSession(store, "save01");
                    session.StartNewGame(); session.Save(); session.Save();
                    File.WriteAllText(Path.Combine(directory, "save01.tmp"), "incomplete write");
                    var other = new LovePlusPersistentSession(store, "save02");
                    other.StartNewGame(); other.Save();
                    var otherBefore = File.ReadAllText(Path.Combine(directory, "save02.json"));
                    foreach (var gallery in new[] { "event", "dream", "special" })
                        File.WriteAllText(Path.Combine(directory, gallery + "-gallery.json"), "gallery sentinel " + gallery);
                    var deletes = 0;
                    var exits = 0;
                    var fail = false;
                    var patchPersistent = Path.Combine(directory, "patch-persistent-" + height);
                    var stagedPatchLpk = CreatePatchUiFixture(patchPersistent);
                    typeof(LovePlusDataManagementUi).GetProperty("ResourcePatchPersistentOverride", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(ui, patchPersistent);
                    ui.Initialize(font, i => store.TryLoad("save" + (i + 1).ToString("00"), out var doc) ? doc : null,
                        i => { if (fail) throw new IOException("fixture failure"); deletes++; if (i == 0) session.DeleteSave(); else store.Delete("save" + (i + 1).ToString("00")); },
                        () => exits++, store, i => "save" + (i + 1).ToString("00"));
                    camera.targetTexture = null;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                    target = new RenderTexture(720, height, 24);
                    capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                    ui.ShowHome();
                    Require(!root.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Gallery Data Delete"),
                        "Gallery Data Delete menu item must be removed from Data Management");
                    Require(Button("Local Save Transfer").IsInteractable(), "local save transfer card is available on all platforms");
                    Require(Button("Resource Patch Import").IsInteractable(), "resource patch import card is available on all platforms");
                    Render("home");

                    Click("Resource Patch Import");
                    Require(!Button("Apply Resource Patch").IsInteractable(), "apply resource patch disabled until package inspected");
                    var fullBtn = Button("Choose Full Resource Lpk").GetComponent<LovePlusTexturedButton>();
                    var upgradeBtn = Button("Choose Upgrade Resource Lpk").GetComponent<LovePlusTexturedButton>();
                    var zipBtn = Button("Choose Extra Resource Zip").GetComponent<LovePlusTexturedButton>();
                    Require(fullBtn != null && upgradeBtn != null && zipBtn != null &&
                        fullBtn.IsInteractable() && upgradeBtn.IsInteractable() && zipBtn.IsInteractable(),
                        "resource update page exposes three full-width single-column action buttons");
                    Require(fullBtn.Label.text == "重新导入完整资源lpk" &&
                        upgradeBtn.Label.text == "导入资源升级包lpk" &&
                        zipBtn.Label.text == "导入附加资源包zip",
                        "resource update buttons match exact required labels");
                    var fullRect = (RectTransform)fullBtn.transform;
                    var upgradeRect = (RectTransform)upgradeBtn.transform;
                    var zipRect = (RectTransform)zipBtn.transform;
                    Require(Mathf.Approximately(fullRect.anchoredPosition.x, 0f) &&
                        Mathf.Approximately(upgradeRect.anchoredPosition.x, 0f) &&
                        Mathf.Approximately(zipRect.anchoredPosition.x, 0f) &&
                        fullRect.sizeDelta == upgradeRect.sizeDelta &&
                        upgradeRect.sizeDelta == zipRect.sizeDelta &&
                        fullRect.anchoredPosition.y > upgradeRect.anchoredPosition.y &&
                        upgradeRect.anchoredPosition.y > zipRect.anchoredPosition.y,
                        "three resource update buttons are single-column full-width in required top-to-bottom order");
                    Render("resource-patch");

                    var restartCount = 0;
                    LovePlusOfflineContent.PatchApplyResult lastPatchResult = null;
                    string lastFullReimportedRoot = null;
                    var restartHookProp = typeof(LovePlusDataManagementUi).GetProperty("OnApplicationRestartRequested", BindingFlags.Instance | BindingFlags.NonPublic);
                    var patchAppliedProp = typeof(LovePlusDataManagementUi).GetProperty("OnResourcePatchApplied", BindingFlags.Instance | BindingFlags.NonPublic);
                    var fullReimportedProp = typeof(LovePlusDataManagementUi).GetProperty("OnFullResourceReimported", BindingFlags.Instance | BindingFlags.NonPublic);
                    restartHookProp.SetValue(ui, (Action)(() => restartCount++));
                    patchAppliedProp.SetValue(ui, (Action<LovePlusOfflineContent.PatchApplyResult>)(res => lastPatchResult = res));
                    fullReimportedProp.SetValue(ui, (Action<string>)(dest => lastFullReimportedRoot = dest));

                    var inspectedPatch = LovePlusOfflineContent.InspectPatchArchive(stagedPatchLpk, patchPersistent);
                    typeof(LovePlusDataManagementUi).GetMethod("UseInspectedResourcePatch", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(ui, new object[] { inspectedPatch, stagedPatchLpk, false });
                    Require(Button("Apply Resource Patch").IsInteractable() &&
                        Button("Choose Upgrade Resource Lpk").GetComponent<LovePlusTexturedButton>().Selected,
                        "inspected patch package enables Apply button and highlights upgrade lpk button");
                    Render("resource-patch-selected");
                    Click("Apply Resource Patch");
                    Render("resource-patch-confirmation");
                    ui.Back();

                    Click("Apply Resource Patch");
                    Click("Information Confirm");
                    Require(ui.IsResourceRestartPending && restartCount == 0,
                        "applying resource patch enters mandatory restart-pending dialog before invoking restart");
                    var patchCompleteModal = root.GetComponentsInChildren<Transform>().SingleOrDefault(t => t.name == "Resource Patch Complete");
                    Require(patchCompleteModal != null, "Resource Patch Complete modal dialog is displayed after patch import");
                    var patchRestartDialog = patchCompleteModal.GetComponentInChildren<LovePlusInformationDialog>();
                    Require(patchRestartDialog != null &&
                        patchRestartDialog.TitleLabel.text == "导入完成" &&
                        patchRestartDialog.MessageLabel.text.Contains("重启") &&
                        patchRestartDialog.ConfirmButton.Label.text == "确定" &&
                        !patchRestartDialog.CancelButton.gameObject.activeSelf,
                        "resource patch completion uses single-button LovePlusInformationDialog prompting restart");
                    Require(!Button("返回").IsInteractable() && !Button("Apply Resource Patch").IsInteractable(),
                        "navigation and apply buttons are locked while restart confirmation is pending");
                    ui.Back();
                    Require(ui.IsResourceRestartPending &&
                        root.GetComponentsInChildren<Transform>().Any(t => t.name == "Resource Patch Complete"),
                        "Back/Escape cannot dismiss mandatory restart dialog without restarting");
                    Render("resource-patch-restart-prompt");
                    Click("Information Confirm");
                    Require(!ui.IsResourceRestartPending && restartCount == 1 &&
                        lastPatchResult != null && lastPatchResult.EffectiveVersion == "1.1.0" &&
                        Button("返回").IsInteractable(),
                        "confirming restart dialog triggers application restart hook cleanly");

                    var stagedOverlayZip = CreateOverlayZipFixture(directory, height);
                    var inspectedZip = LovePlusOfflineContent.InspectPatchArchive(stagedOverlayZip, patchPersistent);
                    typeof(LovePlusDataManagementUi).GetMethod("UseInspectedResourcePatch", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(ui, new object[] { inspectedZip, stagedOverlayZip, false });
                    Require(Button("Apply Resource Patch").IsInteractable() &&
                        Button("Choose Extra Resource Zip").GetComponent<LovePlusTexturedButton>().Selected,
                        "inspected standard .zip overlay enables Apply button and highlights extra zip button");
                    Render("resource-zip-selected");
                    Click("Apply Resource Patch");
                    Click("Information Confirm");
                    Require(ui.IsResourceRestartPending && restartCount == 1,
                        "applying extra .zip overlay also requires restart confirmation");
                    Click("Information Confirm");
                    Require(!ui.IsResourceRestartPending && restartCount == 2,
                        "confirming extra .zip restart dialog invokes application restart hook");

                    var sampleFullLpk = CreateFullLpkUiFixture(directory, height);
                    var inspectedFull = LovePlusOfflineContent.InspectFullPackArchive(sampleFullLpk, "1.0.0", "1.1.0");
                    typeof(LovePlusDataManagementUi).GetMethod("UseInspectedFullResourcePack", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(ui, new object[] { inspectedFull, sampleFullLpk, false });
                    Require(Button("Apply Resource Patch").IsInteractable() &&
                        Button("Choose Full Resource Lpk").GetComponent<LovePlusTexturedButton>().Selected,
                        "inspected full .lpk enables Apply button and highlights full lpk button");
                    Render("resource-full-reimport-selected");
                    Click("Apply Resource Patch");
                    Render("resource-full-reimport-confirmation");
                    ui.Back();
                    Click("Apply Resource Patch");
                    Click("Information Confirm");
                    var fullCompleteModal = root.GetComponentsInChildren<Transform>().SingleOrDefault(t => t.name == "Full Pack Reimport Complete");
                    Require(ui.IsResourceRestartPending && fullCompleteModal != null,
                        "full .lpk reimport displays mandatory restart dialog");
                    var fullRestartDialog = fullCompleteModal.GetComponentInChildren<LovePlusInformationDialog>();
                    Require(fullRestartDialog != null &&
                        fullRestartDialog.TitleLabel.text == "安装完成" &&
                        fullRestartDialog.MessageLabel.text.Contains("重启") &&
                        fullRestartDialog.ConfirmButton.Label.text == "确定",
                        "full .lpk reimport dialog prompts user to restart app");
                    Render("resource-full-reimport-restart-prompt");
                    Click("Information Confirm");
                    Require(!ui.IsResourceRestartPending && restartCount == 3 &&
                        !string.IsNullOrEmpty(lastFullReimportedRoot) && Directory.Exists(lastFullReimportedRoot),
                        "confirming full .lpk reimport restart dialog invokes restart hook after activating new pack");
                    restartHookProp.SetValue(ui, null);
                    patchAppliedProp.SetValue(ui, null);
                    fullReimportedProp.SetValue(ui, null);
                    ui.Back();

                    Click("Local Save Transfer");
                    Require(Button("Local Save Import Menu").IsInteractable() && Button("Local Save Export Menu").IsInteractable(),
                        "local save submenu exposes import and export items");
                    Render("local-menu");

                    Click("Local Save Export Menu");
                    Require(Button("Export Slot 0").IsInteractable() && Button("Export Slot 1").IsInteractable() &&
                        !Button("Export Slot 2").IsInteractable() && !Button("Confirm Local Export").IsInteractable(),
                        "export page enables only occupied slots and requires selection");
                    Click("Export Slot 0");
                    Click("Export Slot 1");
                    Require(Button("Confirm Local Export").IsInteractable(), "multi-selecting slots enables export confirmation");
                    Render("local-export");
                    var sampleZip = Path.Combine(directory, "sample-local-backup.zip");
                    if (File.Exists(sampleZip)) File.Delete(sampleZip);
                    Require(LovePlusLocalBackup.ExportSlots(directory, sampleZip, new[] { 0, 1 }) == "01、02",
                        "ExportSlots wrote two selected slots");
                    ui.Back();

                    Click("Local Save Import Menu");
                    var inspected = LovePlusLocalBackup.InspectArchive(sampleZip);
                    typeof(LovePlusDataManagementUi).GetMethod("UseLocalImportArchive", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(ui, new object[] { inspected, sampleZip });
                    Require(Button("Backup Slot 0").IsInteractable() && Button("Backup Slot 1").IsInteractable() &&
                        !Button("Backup Slot 2").IsInteractable(), "backup slots reflect exported ZIP contents");
                    Click("Backup Slot 1");
                    Click("Local Destination Slot 3");
                    Require(Button("Local Import Save").IsInteractable(), "selecting source and destination enables local import");
                    Render("local-import");
                    Click("Local Import Save");
                    Render("local-import-confirmation");
                    ui.Back();
                    File.Delete(sampleZip);
                    ui.Back();
                    ui.Back();
                    Click("3DS Save Import");
                    Require(!Button("Destination Slot 0").IsInteractable() && !Button("Destination Slot 1").IsInteractable(),
                        "existing saves are unavailable as import destinations");
                    Require(Button("Destination Slot 5").IsInteractable() && !Button("Import Save").IsInteractable(),
                        "slot six is an empty destination and input is required");
                    Render("import");
                    Click("Import Copy Instructions");
                    var instructions = root.GetComponentsInChildren<LovePlusWindowFrame>()
                        .Single(frame => frame.name == "Import Instructions Panel");
                    var instructionsBody = instructions.GetComponentInChildren<ScrollRect>().content.GetComponent<Text>();
                    Require(instructionsBody.fontSize == 9 && instructionsBody.alignment == TextAnchor.UpperLeft &&
                        Button("Import Instructions Close") is LovePlusTexturedButton,
                        "long SD copy instructions use compact text and a shared acknowledgement inside PlayData");
                    Render("import-copy-instructions");
                    ui.Back();
                    if (originalArchive != null)
                    {
                        typeof(LovePlusDataManagementUi).GetMethod("UseImportArchive", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(ui, new[] { originalArchive });
                        Require(Button("Original Slot 0").IsInteractable() && Button("Original Slot 1").IsInteractable() &&
                            !Button("Original Slot 2").IsInteractable(), "two original saves and one empty original slot");
                        Click("Original Slot 0"); Click("Destination Slot 5"); Click("Import Save");
                        Require(!store.SlotHasFiles("save06"), "opening confirmation does not write the destination");
                        Render("import-confirmation");
                        ui.Back();
                        VerifyOriginalConversion(originalArchive, store);
                        store.Delete("save05"); store.Delete("save06");
                    }
                    ui.Back();
                    Click("Game Data Delete");
                    Require(!Button("Save Slot 5").IsInteractable(), "empty slot six cannot be deleted");
                    Require(!Button("Save Slot 2").IsInteractable(), "empty slot disabled");
                    ui.SelectSlot(2); Require(ui.SelectedSlot == -1, "empty selection ignored");
                    Click("Save Slot 0"); Render("selected");
                    Require(ui.SelectedSlot == 0 && deletes == 0, "selection never deletes");
                    Click("确定"); Render("confirmation");
                    Require(deletes == 0 && File.Exists(Path.Combine(directory, "save01.json")), "first confirmation never deletes");
                    Click("否"); Require(!ui.ConfirmationVisible && ui.SelectedSlot == 0, "No retains selection");
                    Click("确定"); ui.Back(); Require(deletes == 0 && !ui.ConfirmationVisible, "Back cancels confirmation");
                    fail = true; Click("确定"); Click("是");
                    Require(ui.LastError != null && ui.SelectedSlot == 0 && store.TryLoad("save01", out _), "I/O failure retains save and allows retry");
                    fail = false; Click("确定"); Click("是"); ui.ConfirmDelete();
                    Require(deletes == 1 && ui.SelectedSlot == -1 && !session.HasLoadedSave && !session.CanSave, "one final Yes deletes and invalidates active state");
                    foreach (var suffix in new[] { ".json", ".bak", ".tmp" })
                        Require(!File.Exists(Path.Combine(directory, "save01" + suffix)), "all slot files deleted");
                    var saveRejected = false;
                    try { session.Save(); } catch (InvalidOperationException) { saveRejected = true; }
                    Require(saveRejected && !new LovePlusPersistentSession(store, "save01").TryLoad(), "autosave and backup cannot resurrect deleted slot");
                    Require(File.ReadAllText(Path.Combine(directory, "save02.json")) == otherBefore, "other slot preserved");
                    foreach (var gallery in new[] { "event", "dream", "special" })
                        Require(File.ReadAllText(Path.Combine(directory, gallery + "-gallery.json")) == "gallery sentinel " + gallery, "gallery state preserved");
                    Render("deleted");
                    // A backup-only slot remains selectable and is also deleted completely.
                    File.Move(Path.Combine(directory, "save02.json"), Path.Combine(directory, "save06.bak"));
                    ui.Back(); Click("3DS Save Import");
                    Require(!Button("Destination Slot 5").IsInteractable(), "backup-only slot cannot be overwritten");
                    ui.Back(); ui.ShowSlots(); Click("Save Slot 5"); Click("确定"); Click("是");
                    Require(!store.TryLoad("save06", out _), "backup-only slot six deleted");
                    Render("empty");
                    ui.Back();
                    ui.Back(); Require(exits == 1 && !ui.IsVisible, "home Back returns to title");
                    session.StartNewGame(false); session.Save();
                    Require(session.CanSave && session.HasLoadedSave, "explicit new game can reuse slot");
                }
                VerifyPostPatchFileSelectReload(directory);
                Debug.Log("LOVEPLUS_DATA_MANAGEMENT_UI_OK: " + output);

                Button Button(string name) => root.GetComponentsInChildren<Transform>().Single(t => t.name == name).GetComponentInChildren<Button>();
                void Click(string name)
                {
                    var button = Button(name);
                    Require(button != null && button.IsInteractable(), "clickable " + name);
                    button.onClick.Invoke();
                }
                void Render(string name)
                {
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    foreach (var button in root.GetComponentsInChildren<Button>())
                    {
                        // Rows outside a scroll viewport are intentionally clipped.
                        if (button.GetComponentInParent<ScrollRect>() != null) continue;
                        var corners = new Vector3[4];
                        ((RectTransform)button.transform).GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = camera.WorldToViewportPoint(corner);
                            Require(point.x >= -.001f && point.x <= 1.001f && point.y >= -.001f && point.y <= 1.001f,
                                "touch target fits portrait screen: " + button.transform.parent.name);
                        }
                    }
                    if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
                    camera.Render(); RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); capture.Apply();
                    Require(capture.GetPixels32().Count(pixel => pixel.r > 235 && pixel.g > 235 && pixel.b > 235) > target.width * target.height / 16,
                        "transparent page renders its white controls");
                    File.WriteAllBytes(Path.Combine(output, name + "-720x" + target.height + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = oldTarget;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraHost);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                Directory.Delete(directory, true);
            }
        }

        private static object ReadOriginalFixture()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_ORIGINAL_SAVE_FIXTURE");
            if (string.IsNullOrWhiteSpace(path)) return null;
            var archive = typeof(LovePlusJsonSaveStore).Assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
            return archive.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { path, null });
        }

        private static void VerifyOriginalConversion(object archive, LovePlusJsonSaveStore store)
        {
            var converter = typeof(LovePlusJsonSaveStore).Assembly.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true)
                .GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic);
            var first = (LovePlusSaveDocument)converter.Invoke(null, new object[] { archive, 0, store });
            var second = (LovePlusSaveDocument)converter.Invoke(null, new object[] { archive, 1, store });
            Require(!store.TryImportEmptySlot("save01", first), "existing save rejected by the storage layer");
            var import = converter.DeclaringType.GetMethod("Import", BindingFlags.Static | BindingFlags.NonPublic);
            object Publish(int slot, string destination) => import.Invoke(null, new object[] { archive, slot, store, destination });
            bool Published(object value) => (bool)value.GetType().GetField("Published", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(value);
            Require(Published(Publish(0,"save06")) && Published(Publish(1,"save05")), "new slots import with SD assets");
            var mode = archive.GetType().GetMethod("RelationshipMode", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var pair in new[] { (0, "save06", first), (1, "save05", second) })
            {
                var loaded = new LovePlusPersistentSession(store, pair.Item2);
                var sourceMode = (int)mode.Invoke(archive, new object[] { pair.Item1 });
                var lover = sourceMode == 2 || sourceMode == 3;
                Require(loaded.TryLoad() && loaded.Progression.LoverMode.IsActive == lover &&
                    loaded.StoryMode.Phase == (lover ? LovePlusStoryModePhase.LoverHome : LovePlusStoryModePhase.Planning),
                    "imported source mode cold-loads without assuming the lover is in source slot one");
                Require(loaded.Progression.Calendar.Day == pair.Item3.progression.calendar.day &&
                    loaded.Progression.OpeningProfile.RoomStyle == pair.Item3.progression.opening_profile.room_style &&
                    loaded.Progression.OpeningProfile.RoomStyle >= 0, "day and valid room style survive the cold load");
            }
        }
        private static string CreatePatchUiFixture(string patchPersistent)
        {
            Directory.CreateDirectory(patchPersistent);
            var activeRoot = Path.Combine(patchPersistent, "LovePlusContent", "versions", new string('a', 64));
            Directory.CreateDirectory(Path.Combine(activeRoot, "rom", "packs"));
            Directory.CreateDirectory(Path.Combine(activeRoot, "rom", "scene-data"));
            var lpar = Encoding.ASCII.GetBytes("LPAR0001{}");
            var sceneBytes = Encoding.ASCII.GetBytes("LPSD_FIXTURE");
            File.WriteAllBytes(Path.Combine(activeRoot, "rom", "packs", "runtime-000.lpar"), lpar);
            File.WriteAllBytes(Path.Combine(activeRoot, "rom", "scene-data", "scenes.pack"), sceneBytes);
            using var sha = SHA256.Create();
            string HexHash(byte[] b) => BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            File.WriteAllText(Path.Combine(activeRoot, "rom", "rom-index.json"), JsonConvert.SerializeObject(new
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[] { new { path = "rom/packs/runtime-000.lpar", size = lpar.Length, sha256 = HexHash(lpar) } },
                entries = new[] { new { resource = "LovePlusDemo/Test", pack = "rom/packs/runtime-000.lpar", offset = 8, length = 2, kind = "text", format = "json" } },
            }));
            File.WriteAllText(Path.Combine(activeRoot, "rom", "catalog.json"), JsonConvert.SerializeObject(new
            {
                schema = "loveplus-external-content-v1",
                runtimeVersion = 1,
                contentVersion = "1.0.0",
                packages = new[]
                {
                    new
                    {
                        id = "core",
                        dependencies = Array.Empty<string>(),
                        files = new[]
                        {
                            new { id = "scene-data-pack", path = "scene-data/scenes.pack", size = sceneBytes.Length, sha256 = HexHash(sceneBytes) }
                        },
                    }
                },
            }));
            LovePlusOfflineContent.SelectRoot(patchPersistent, activeRoot);

            var payload = Encoding.UTF8.GetBytes("L2RG_PATCH_FIXTURE");
            var manifest = new LovePlusOfflineManifest
            {
                schema = LovePlusOfflineContent.Schema,
                runtimeVersion = 3,
                contentId = new string('b', 64),
                contentVersion = "1.1.0",
                baseContentVersion = "1.0.0",
                targetContentVersion = "1.1.0",
                patchKind = "rom-upgrade",
                group = "patch",
                requiredGroups = new[] { "patch" },
                totalBytes = payload.Length,
                files = new[]
                {
                    new LovePlusOfflineFile
                    {
                        path = "rom/ui/minigames/Package_00132/EnemyStage1.l2rg",
                        size = payload.Length,
                        sha256 = HexHash(payload),
                    }
                },
            };
            var stagedLpk = Path.Combine(patchPersistent, "LovePlus-patch-1.0.0-to-1.1.0.lpk");
            using (var zip = ZipFile.Open(stagedLpk, ZipArchiveMode.Create))
            {
                using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                    w.Write(JsonConvert.SerializeObject(manifest));
                using (var s = zip.CreateEntry("rom/ui/minigames/Package_00132/EnemyStage1.l2rg").Open())
                    s.Write(payload, 0, payload.Length);
            }
            return stagedLpk;
        }

        private static string CreateOverlayZipFixture(string directory, int height)
        {
            var zipPath = Path.Combine(directory, "LovePlus-chinese-overlay-" + height + ".zip");
            if (File.Exists(zipPath)) File.Delete(zipPath);
            using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
            var pngPayload = Encoding.UTF8.GetBytes("PNG_CN_UI_FIXTURE");
            var scenePayload = Encoding.UTF8.GetBytes("CN_SCENE_FIXTURE");
            using (var s1 = zip.CreateEntry("rom/images/patch-overlay/00001.png").Open())
                s1.Write(pngPayload, 0, pngPayload.Length);
            using (var s2 = zip.CreateEntry("rom/scene-data/scenes.pack").Open())
                s2.Write(scenePayload, 0, scenePayload.Length);
            return zipPath;
        }

        private static string CreateFullLpkUiFixture(string directory, int height)
        {
            var fullLpk = Path.Combine(directory, "LovePlus-resources-1.0.1-" + height + ".lpk");
            if (File.Exists(fullLpk)) File.Delete(fullLpk);
            var lpar = Encoding.ASCII.GetBytes("LPAR0001{}");
            var sceneBytes = Encoding.ASCII.GetBytes("LPSD_FULL_101");
            using var sha = SHA256.Create();
            string HexHash(byte[] b) => BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            var romIndexBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[] { new { path = "rom/packs/runtime-000.lpar", size = lpar.Length, sha256 = HexHash(lpar) } },
                entries = new[] { new { resource = "LovePlusDemo/Test", pack = "rom/packs/runtime-000.lpar", offset = 8, length = 2, kind = "text", format = "json" } },
            }));
            var catBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new
            {
                schema = "loveplus-external-content-v1",
                runtimeVersion = 1,
                contentVersion = "1.0.1",
                packages = new[]
                {
                    new
                    {
                        id = "core",
                        dependencies = Array.Empty<string>(),
                        files = new[]
                        {
                            new { id = "scene-data-pack", path = "scene-data/scenes.pack", size = sceneBytes.Length, sha256 = HexHash(sceneBytes) }
                        },
                    }
                },
            }));
            var entries = new (string Path, byte[] Bytes)[]
            {
                ("rom/catalog.json", catBytes),
                ("rom/rom-index.json", romIndexBytes),
                ("rom/packs/runtime-000.lpar", lpar),
                ("rom/scene-data/scenes.pack", sceneBytes),
            };
            var manifest = new LovePlusOfflineManifest
            {
                schema = LovePlusOfflineContent.Schema,
                runtimeVersion = 3,
                contentId = new string('c', 64),
                contentVersion = "1.0.1",
                group = "all",
                requiredGroups = new[] { "all" },
                totalBytes = entries.Sum(e => (long)e.Bytes.Length),
                files = entries.Select(e => new LovePlusOfflineFile
                {
                    path = e.Path,
                    size = e.Bytes.Length,
                    sha256 = HexHash(e.Bytes),
                }).ToArray(),
            };
            using var zip = ZipFile.Open(fullLpk, ZipArchiveMode.Create);
            using (var w = new StreamWriter(zip.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                w.Write(JsonConvert.SerializeObject(manifest));
            foreach (var e in entries)
            {
                using var s = zip.CreateEntry(e.Path).Open();
                s.Write(e.Bytes, 0, e.Bytes.Length);
            }
            return fullLpk;
        }

        private static void VerifyPostPatchFileSelectReload(string directory)
        {
            var previousMount = LovePlusResources.MountedRoot;
            var reloadPersistent = Path.Combine(directory, "reload-persistent");
            var patchLpk = CreatePatchUiFixture(reloadPersistent);
            var activeRoot = Path.Combine(reloadPersistent, "LovePlusContent", "versions", new string('a', 64));

            // Register FileSelectNative PNGs in rom/rom-index.json (exact on-device LovePlusRomDirectStore path)
            // + loose HD UI replacement in extra/HighDefinition/UI/ (LovePlusLooseExtraStore path).
            var samplePng = CreateTinyValidPng(new Color32(80, 180, 240, 255));
            var upgradedPng = CreateTinyValidPng(new Color32(240, 120, 160, 255));
            var romNativeDir = Path.Combine(activeRoot, "rom", "ui", "file-select-native");
            var hdDir = Path.Combine(activeRoot, "extra", "HighDefinition", "UI");
            Directory.CreateDirectory(romNativeDir);
            Directory.CreateDirectory(hdDir);
            File.WriteAllBytes(Path.Combine(romNativeDir, "D_Select_mode_Plate.png"), samplePng);
            File.WriteAllBytes(Path.Combine(romNativeDir, "D_Select_b_btn_r01_a.png"), samplePng);
            var lparBytes = File.ReadAllBytes(Path.Combine(activeRoot, "rom", "packs", "runtime-000.lpar"));
            string ShaHex(byte[] b)
            {
                using var s = SHA256.Create();
                return BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLowerInvariant();
            }
            File.WriteAllText(Path.Combine(activeRoot, "rom", "rom-index.json"), JsonConvert.SerializeObject(new
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[] { new { path = "rom/packs/runtime-000.lpar", size = lparBytes.Length, sha256 = ShaHex(lparBytes) } },
                entries = new object[]
                {
                    new { resource = "LovePlusDemo/Test", pack = "rom/packs/runtime-000.lpar", offset = 8, length = 2, kind = "text", format = "json" },
                    new { resource = "LovePlusDemo/UI/FileSelectNative/D_Select_mode_Plate", path = "rom/ui/file-select-native/D_Select_mode_Plate.png", kind = "texture", format = "png" },
                    new { resource = "LovePlusDemo/UI/FileSelectNative/D_Select_b_btn_r01_a", path = "rom/ui/file-select-native/D_Select_b_btn_r01_a.png", kind = "texture", format = "png" },
                },
            }));
            File.WriteAllBytes(Path.Combine(hdDir, "mode_plate_hd.png"), samplePng);
            File.WriteAllText(Path.Combine(hdDir, "catalog.json"), JsonConvert.SerializeObject(new
            {
                entries = new[]
                {
                    new
                    {
                        resource = "LovePlusDemo/UI/FileSelectNative/D_Select_mode_Plate",
                        highDefinition = "LovePlusDemo/HighDefinition/UI/mode_plate_hd",
                        sourceBounds = new { x = 0f, y = 0f, width = 1f, height = 1f },
                        targetBounds = new { x = 0f, y = 0f, width = 1f, height = 1f },
                    }
                }
            }));

            LovePlusResources.UnmountForReload();
            try
            {
                var mount1 = LovePlusResources.Mount(activeRoot);
                while (mount1.MoveNext()) { }

                var beforePlate = LovePlusFileSelectArt.Load("D_Select_mode_Plate");
                var beforeBtn = LovePlusFileSelectArt.Load("D_Select_b_btn_r01_a");
                Require(beforePlate != null && beforePlate.texture != null && beforeBtn != null && beforeBtn.texture != null,
                    "initial FileSelectNative sprites load from mounted content");
                var beforeHd = LovePlusHighDefinitionUi.Resolve(beforePlate.texture);
                Require(beforeHd != null && beforeHd.Texture != null,
                    "initial HD UI replacement resolves from mounted content");

                // Apply patch in-place (preserving exact same MountedRoot path) + overwrite HD PNG via patch
                LovePlusOfflineContent.ApplyPatch(patchLpk, reloadPersistent);
                File.WriteAllBytes(Path.Combine(hdDir, "mode_plate_hd.png"), upgradedPng);

                // Simulate ReloadGameAfterResourcePatchCoroutine(): unmount & remount the identical directory path
                LovePlusHighDefinitionUi.ClearAllUiResourceCaches();
                LovePlusResources.UnmountForReload();
                Require(beforePlate == null || beforePlate.texture == null,
                    "unmounting destroyed old store-backed textures");

                var mount2 = LovePlusResources.Mount(activeRoot);
                while (mount2.MoveNext()) { }

                var afterPlate = LovePlusFileSelectArt.Load("D_Select_mode_Plate");
                var afterBtn = LovePlusFileSelectArt.Load("D_Select_b_btn_r01_a");
                Require(afterPlate != null && afterPlate.texture != null &&
                    afterBtn != null && afterBtn.texture != null,
                    "post-patch reload of identical MountedRoot returns fresh live FileSelectNative sprites instead of destroyed references");

                var testHolder = new GameObject("PostPatchHDImageProbe", typeof(RectTransform));
                try
                {
                    var hdImg = testHolder.AddComponent<LovePlusHighDefinitionUiImage>();
                    hdImg.sprite = afterPlate;
                    Require(hdImg.mainTexture != null && hdImg.mainTexture != Texture2D.whiteTexture,
                        "post-patch LovePlusHighDefinitionUiImage resolves live texture instead of falling back to solid white square");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(testHolder);
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.ClearAllUiResourceCaches();
                LovePlusResources.UnmountForReload();
                if (!string.IsNullOrEmpty(previousMount) && Directory.Exists(previousMount))
                {
                    var remount = LovePlusResources.Mount(previousMount);
                    while (remount.MoveNext()) { }
                }
            }
        }

        private static byte[] CreateTinyValidPng(Color32 color)
        {
            var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            try
            {
                var pixels = Enumerable.Repeat(color, 16).ToArray();
                tex.SetPixels32(pixels);
                tex.Apply(false, false);
                return tex.EncodeToPNG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Data management smoke failed: " + message);
        }
    }
}
