using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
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
                    Require(!root.GetComponentsInChildren<Transform>().Any(t => t.name == "Gallery Data Delete"), "gallery deletion entry removed");
                    Require(Button("Local Save Transfer").IsInteractable(), "local save transfer card is available on all platforms");
                    Render("home");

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
                    ui.Back(); ui.Back(); Require(exits == 1 && !ui.IsVisible, "home Back returns to title");
                    session.StartNewGame(false); session.Save();
                    Require(session.CanSave && session.HasLoadedSave, "explicit new game can reuse slot");
                }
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
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Data management smoke failed: " + message);
        }
    }
}
