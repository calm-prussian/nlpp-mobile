using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusStage5ParitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyDokodemoMaskCanvasStoreAndDateEditPlay();
            VerifyMeishiCatalogStoreAnd47Prefectures();
            VerifyLidSleepWakeReactions();
            VerifyVertexSkinTopologyReuseAndAsrBoundedQueue();
            Debug.Log("LOVEPLUS_STAGE5_PARITY_SMOKE_OK");
        }

        private static void VerifyDokodemoMaskCanvasStoreAndDateEditPlay()
        {
            // 1. Foreground depth-mask paint primitives + multi-step Undo/Redo
            var mask = new LovePlusDokodemoMaskCanvas(64, 48);
            Need(!mask.CanUndo && !mask.CanRedo && mask.CountForegroundPixels() == 0, "Initial mask state invalid.");
            mask.FillRect(4, 4, 19, 19, erase: false, recordUndo: true);
            var rectCount = mask.CountForegroundPixels();
            Need(rectCount == 16 * 16 && mask.CanUndo, "FillRect pixel count mismatch.");

            mask.FillEllipse(24, 10, 44, 30, erase: false, recordUndo: true);
            var afterEllipse = mask.CountForegroundPixels();
            Need(afterEllipse > rectCount, "FillEllipse did not add foreground pixels.");

            Need(mask.Undo() && mask.CountForegroundPixels() == rectCount && mask.CanRedo, "Mask Undo failed.");
            Need(mask.Redo() && mask.CountForegroundPixels() == afterEllipse, "Mask Redo failed.");

            var filled = mask.FloodFill(0, 0, erase: false, recordUndo: true);
            Need(filled > 0 && mask.CountForegroundPixels() == 64 * 48, "Bucket FloodFill did not fill background.");
            mask.Clear(recordUndo: true);
            Need(mask.CountForegroundPixels() == 0, "Mask Clear failed.");

            // 2. Course store, .lpdate package round-trip & 3DS LP_NET_MY_DATEEDIT binary import
            var tempRoot = Path.Combine(Path.GetTempPath(), "lp-stage5-dokodemo-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusDokodemoDateStore(tempRoot);
                var samplePng = LovePlusDokodemoDateUi.GenerateSampleLandscapePng(0, 1);
                var spot1 = new LovePlusDokodemoSpot
                {
                    SpotId = "spot_a",
                    Title = "公園ベンチ",
                    GuideId = 1,   // standing
                    PoseIndex = 0,
                    Season = 1,
                    TimeSlot = 3,
                    Weather = 1,
                    SpotCategory = 1,
                };
                var spot2 = new LovePlusDokodemoSpot
                {
                    SpotId = "spot_b",
                    Title = "カフェ席",
                    GuideId = 10,  // seated
                    PoseIndex = 0,
                    Season = 2,
                    TimeSlot = 5,
                    Weather = 3,
                    SpotCategory = 14,
                };
                var rawMask = new byte[LovePlusDokodemoDateStore.DefaultMaskWidth * LovePlusDokodemoDateStore.DefaultMaskHeight];
                rawMask[0] = 255;

                var saved = store.SaveCourse(
                    new LovePlusDokodemoCourse
                    {
                        Title = "十羽野さんぽ",
                        Catchphrase = "春の並木道",
                        Transportation = 2, // bus -> 0x01000553
                        CanPutOnSkirt = true,
                        SkipStartScene = false,
                        SkipEndScene = false,
                        Spots = new List<LovePlusDokodemoSpot> { spot1, spot2 },
                    },
                    new Dictionary<string, byte[]> { ["spot_a"] = samplePng, ["spot_b"] = samplePng },
                    new Dictionary<string, byte[]> { ["spot_a"] = rawMask, ["spot_b"] = rawMask });

                Need(store.GetSelfCourses().Count == 1, "Self course was not persisted.");
                var pkg = store.ExportCoursePackageBytes(saved.CourseId);
                var imported = store.ImportCoursePackageBytes(pkg, markAsReceived: true);
                Need(store.GetReceivedCourses().Count == 1 && imported.Spots.Count == 2, ".lpdate round-trip failed.");

                // Synthetic 3DS LP_NET_MY_DATEEDIT 0xE6E00 binary archive check
                var nativeBytes = new byte[4 + LovePlusDokodemoDateStore.NativeCourseRecordBytes];
                BitConverter.GetBytes(1u).CopyTo(nativeBytes, 0);
                BitConverter.GetBytes(1u).CopyTo(nativeBytes, 4);
                var ramBase = 8;
                Encoding.UTF8.GetBytes("3DSテストコース").CopyTo(nativeBytes, ramBase);
                nativeBytes[ramBase + 0x88] = 0x80; // canPutOnSkirt = 1
                nativeBytes[ramBase + 0x98] = 3;    // train
                var spotOff = ramBase + 0x9C;
                Encoding.UTF8.GetBytes("海辺").CopyTo(nativeBytes, spotOff);
                nativeBytes[spotOff + 0x60] = 3; // umbrella guide
                nativeBytes[spotOff + 0x63] = 2; // summer
                nativeBytes[spotOff + 0x64] = 4;
                nativeBytes[spotOff + 0x65] = 3; // rain
                var fakeJpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9 };
                BitConverter.GetBytes((uint)fakeJpeg.Length).CopyTo(nativeBytes, spotOff + 0x6C);
                fakeJpeg.CopyTo(nativeBytes, spotOff + 0x70);
                nativeBytes[spotOff + 0xA076] = 1;
                var extFile = Path.Combine(tempRoot, "LP_NET_MY_DATEE_00");
                File.WriteAllBytes(extFile, nativeBytes);
                Need(store.TryImport3dsExtData(extFile, out var cCount, out _, out _) && cCount == 1,
                    "3DS LP_NET_MY_DATEEDIT binary import failed.");

                // 3. DateEditPlay (0x8e / 0x001de904) strict VM opcode execution & non-mutating sandbox
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0u), progression.Calendar.OriginalDate);
                var state = new ScenarioGameState(1);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var profile = new LovePlusPlayerProfile("高嶺", "太郎", "たかね", "たろう", 4, 1);

                using var play = new LovePlusDokodemoDatePlaySession(saved, "save01", state, progression, profile);
                var sink = new LovePlusScenarioPlayerPresentationSink();
                var registry = LovePlusNativeCommands.CreateDefault(sink);
                var runtime = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                play.Configure(registry, runtime);

                var bgChanges = 0;
                var maskChanges = 0;
                play.BackdropStateChanged += (_, vis) => { if (vis) bgChanges++; };
                play.MaskStateChanged += (_, vis) => { if (vis) maskChanges++; };

                Need(EvalNative(runtime, 676u) == 1u, "Guide 1 pose 0 must be standing (676 == 1).");
                Need(EvalNative(runtime, 688u) == 0x01000553u, "Transport 2 SE must match 0x01000553.");
                Need(EvalNative(runtime, 1074u) == 1u && EvalNative(runtime, 1072u) == 0u && EvalNative(runtime, 1073u) == 0u,
                    "Course flags 1072..1074 mismatch.");

                EvalNative(runtime, 758u);
                EvalNative(runtime, 759u);
                Need(bgChanges == 1 && maskChanges == 1, "758/759 did not publish photo backdrop & mask.");

                EvalNative(runtime, 689u);
                Need(play.IsPushWaitActive && EvalNative(runtime, 690u) == 0u, "689/690 push-wait should start unpushed.");
                play.TriggerAdvanceNextSpot();
                Need(EvalNative(runtime, 690u) == 1u, "690 should report 1 after TriggerAdvanceNextSpot.");
                EvalNative(runtime, 691u);
                EvalNative(runtime, 680u);
                Need(EvalNative(runtime, 681u) == 0u && play.CurrentSpotIndex == 1, "680/681 should advance to spot 2.");
                Need(EvalNative(runtime, 676u) == 0u, "Guide 10 pose 0 must be seated (676 == 0).");
                Need(EvalNative(runtime, 169u) == 0x1C2u, "SpotCategory 14 (0x0E) must map to cafe spot 0x1C2.");

                EvalNative(runtime, 680u);
                Need(EvalNative(runtime, 681u) == 1u, "681 should report end after spot 2.");
                Need(EvalNative(runtime, 1047u) == 1u, "High compatibility course should qualify for 1047 ending kiss.");

                // 4. Dining Guide #45 (1020 setDateEditFoodMode + 816 uiStartFoodShop + 563 kvsGet) & 5+ course pagination
                var foodRuntime = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                play.Configure(registry, foodRuntime);
                LovePlusLoverFoodMenuSession openedFoodMenu = null;
                var zeroWallet = new LovePlusLoverWallet { balance = 0 };
                using var foodMenu = new LovePlusLoverFoodMenuSession(
                    state, zeroWallet, play.ExecutionClock, _ => 0, m => openedFoodMenu = m);
                foodMenu.BindProcessKvs(foodRuntime.ProcessKvs);
                foodMenu.Configure(registry, menu => menu.PendingTicket);
                LovePlusProcessKvsCommands.ConfigureDefault(registry);
                using var foodManager = new LovePlusLoverFoodManagerState(
                    progression.LoverMode.Inventory, 0u, m => m.CompleteInitialLoad(m.PendingTicket), _ => { }, () => foodMenu.ClearProcessResult(),
                    includeMenuResultKey: true);
                foodManager.Configure(registry, foodRuntime);
                play.DateEditFoodModeRequested += foodMenu.EnableDateEditFoodMode;
                foodManager.BeginInitialize();
                EvalNative(foodRuntime, 1020u);
                // Guide #45 passes rawBackground == 1 (which is not a regular map restaurant category) and menuId (e.g. 11)
                foodMenu.Begin(rawBackground: 1, menu: 11u);
                Need(openedFoodMenu == foodMenu && foodMenu.Candidates.Count > 0 && foodMenu.CanPurchase(foodMenu.Candidates[0]),
                    "DateEditFoodMode (1020) must open 816 food menu for rawBackground=1 with zero-cost ordering.");
                var pickedDish = foodMenu.Candidates[0];
                Need(foodMenu.TryComplete(foodMenu.PendingTicket, pickedDish) && foodMenu.PollCompletion() &&
                     EvalNative(foodRuntime, 563u, LovePlusLoverFoodMenuSession.ResultHash) == (uint)pickedDish,
                    "816 completion did not publish selected dish into 563 ProcessKvs ResultHash.");

                for (var extra = 0; extra < 5; extra++)
                {
                    store.SaveCourse(
                        new LovePlusDokodemoCourse
                        {
                            Title = $"ページ検証コース {extra + 1}",
                            Spots = new List<LovePlusDokodemoSpot> { spot1.Clone() },
                        },
                        new Dictionary<string, byte[]> { ["spot_a"] = samplePng },
                        new Dictionary<string, byte[]> { ["spot_a"] = rawMask });
                }
                Need(store.GetSelfCourses().Count >= 6, "Expected >= 6 self courses for scrollable list check.");
                var uiHost = new GameObject("Dokodemo Common UI Test Host", typeof(RectTransform));
                try
                {
                    var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                    var ui = LovePlusDokodemoDateUi.Create(uiHost.transform, font, store, null, () => { }, (_, __) => { });
                    ui.ShowHub();

                    // 4a. First-time intro InformationDialog + TitleBar (when external content is mounted) + 5 Main Menu items
                    var extRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
                    if (!string.IsNullOrWhiteSpace(extRoot) && LovePlus.Content.LovePlusResources.MountedRoot == null)
                    {
                        var mount = LovePlus.Content.LovePlusResources.Mount(extRoot);
                        while (mount.MoveNext()) { }
                        ui.ShowHub();
                    }
                    if (LovePlus.Content.LovePlusResources.Load<Texture2D>(LovePlusTitleBar.PlateResource) != null)
                    {
                        var titleBar = ui.GetComponentInChildren<LovePlusTitleBar>(true);
                        Need(titleBar != null && titleBar.Label.text == "随时随地约会",
                            "Dokodemo Main Menu must render LovePlusTitleBar when resources are mounted.");
                        Need(LovePlusDokodemoOriginalArt.LoadGuideSilhouette(1) != null &&
                             LovePlusDokodemoOriginalArt.LoadGuideSilhouette(46) != null &&
                             LovePlusDokodemoOriginalArt.LoadGuideIcon(1) != null &&
                             LovePlusDokodemoOriginalArt.LoadGuideIcon(46) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.CameraIcon) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.IconPoseList) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.IconPoseHelp) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.IconSort50On) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.IconMaskPencil) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.ArrowCircleLeft) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.StarOn) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.MaskToolSave) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.FileIconManaka) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.FileIconRinko) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.FileIconNene) != null &&
                             LovePlusDokodemoOriginalArt.LoadTexture(LovePlusDokodemoOriginalArt.FileIconNoData) != null,
                            "Original 3DS DateEdit textures & 46 guides must load cleanly from rom/images/all.");
                    }
                    var introDialog = ui.GetComponentInChildren<LovePlusInformationDialog>(true);
                    Need(introDialog != null && introDialog.ConfirmButton != null,
                        "First-time entry must display LovePlusInformationDialog (p1).");
                    introDialog.ConfirmButton.onClick.Invoke();
                    Need(store.HasSeenIntro, "Dismissing intro dialog must persist HasSeenIntro.");

                    var menuItems = ui.GetComponentsInChildren<LovePlusOptionMenuItem>(true);
                    Need(menuItems.Length == 5, $"Main Menu must render 5 LovePlusOptionMenuItems, got {menuItems.Length}.");
                    Need(Mathf.Approximately(((RectTransform)menuItems[0].transform).sizeDelta.y, 44f) &&
                         menuItems[0].Label.fontSize == 14 &&
                         menuItems.Any(m => m.Label.text == "导入导出"),
                        "Main Menu items must match Event Gallery height (44), fontSize (14), and rename 通信菜单 -> 导入导出.");

                    // 4b. Camera Capture (p3) -> Pose Picker 6 pages (p4) -> Pose Description Overlay (p5) -> Save Dialog (p6)
                    var camMenu = menuItems.FirstOrDefault(m => m.name == "Menu Camera");
                    Need(camMenu != null, "Menu Camera option missing.");
                    camMenu.onClick.Invoke();
                    var posePickerBtn = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                        .FirstOrDefault(b => b.name == "Open Pose Picker");
                    var camShutterBtn = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                        .FirstOrDefault(b => b.name == "Toggle Camera");
                    var albumPickBtn = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                        .FirstOrDefault(b => b.name == "Load Local Photo");
                    Need(posePickerBtn != null && camShutterBtn != null && albumPickBtn != null,
                        "Camera Capture page must provide Shutter, Gallery Picker, and Pose Picker controls.");
                    posePickerBtn.onClick.Invoke();

                    var posePageLbl = ui.GetComponentsInChildren<UnityEngine.UI.Text>(true)
                        .FirstOrDefault(t => t.name == "Pose Page Indicator");
                    Need(posePageLbl != null && posePageLbl.text == "1 / 6",
                        "Pose Picker must open on page 1 / 6.");
                    var poseNext = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                        .FirstOrDefault(b => b.name == "Pose Next Page");
                    poseNext.onClick.Invoke();
                    posePageLbl = ui.GetComponentsInChildren<UnityEngine.UI.Text>(true)
                        .FirstOrDefault(t => t.name == "Pose Page Indicator");
                    Need(posePageLbl != null && posePageLbl.text == "2 / 6",
                        "Pose Next Page must advance to 2 / 6.");
                    var helpBtn = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                        .FirstOrDefault(b => b.name == "Pose Help Toggle");
                    helpBtn.onClick.Invoke();
                    Need(ui.GetComponentsInChildren<UnityEngine.UI.Text>(true).Any(t => t.name == "Pose Help Text"),
                        "Pose Help Toggle must show floating description overlay (p5).");

                    // Return to Shutter (p3), trigger Sample Photo -> p6 Save Confirmation -> save 2 photos to 100-slot album
                    ui.GetComponentsInChildren<UnityEngine.UI.Button>(true).First(b => b.name == "确定").onClick.Invoke();
                    ui.TriggerSampleCaptureForTests();
                    var saveConfirm = ui.GetComponentInChildren<LovePlusInformationDialog>(true);
                    Need(saveConfirm != null && saveConfirm.ConfirmButton != null && saveConfirm.MessageLabel.fontSize <= 10,
                        "Capturing a photo must display save confirmation dialog (p6) with non-clipped font size.");
                    saveConfirm.ConfirmButton.onClick.Invoke();
                    Need(store.GetSpotAlbum().Count == 1, "Confirming save dialog must add photo to SpotAlbum.");
                    var albumSpot1 = store.GetSpotAlbum()[0];
                    var secondSpot = new LovePlusDokodemoSpot
                    {
                        SpotId = "spot_second_test",
                        Title = "第二张测试照片",
                        CreatedAtUtc = DateTime.UtcNow.AddSeconds(-30).ToString("O"),
                        GuideId = 2,
                    };
                    store.SaveSpotToAlbum(secondSpot, samplePng, rawMask);

                    // 4b2. Photo Album: no sort button, slot click switches selection, upper info pill opens PhotoInfoEditor
                    store.MarkAlbumHintSeen();
                    ui.ShowHub();
                    ui.GetComponentsInChildren<LovePlusOptionMenuItem>(true).First(m => m.name == "Menu View Photos").onClick.Invoke();
                    Need(!ui.GetComponentsInChildren<UnityEngine.UI.Button>(true).Any(b => b.name == "Album Sort Toggle"),
                        "Album Sort Toggle button should be removed.");
                    var albumSlot1 = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true).FirstOrDefault(b => b.name == "Album Slot 1");
                    Need(albumSlot1 != null && albumSlot1.targetGraphic != null && albumSlot1.targetGraphic.raycastTarget,
                        "Album Slot 1 must have a raycastable hit target.");
                    albumSlot1.onClick.Invoke();
                    var titlePill = ui.GetComponentsInChildren<UnityEngine.UI.Button>(true).FirstOrDefault(b => b.name == "Val 景点名");
                    Need(titlePill != null && titlePill.GetComponentInChildren<UnityEngine.UI.Text>(true)?.text == "第二张测试照片",
                        "Clicking Album Slot 1 must switch the selected photo and update upper info card.");
                    titlePill.onClick.Invoke();
                    Need(ui.GetComponentsInChildren<UnityEngine.UI.InputField>(true).Any(f => f.name == "Spot Title Input"),
                        "Clicking an upper info textbox must open PhotoInfoEditor directly.");

                    Need(store.DeleteSpotFromAlbum(albumSpot1.SpotId) &&
                         store.DeleteSpotFromAlbum(secondSpot.SpotId) &&
                         store.GetSpotAlbum().Count == 0,
                        "DeleteSpotFromAlbum must remove album entries.");

                    // 4c. Play Date directly opens unified Course List (no Self/Received category screen!)
                    ui.ShowHub();
                    ui.GetComponentsInChildren<LovePlusOptionMenuItem>(true).First(m => m.name == "Menu Play Date").onClick.Invoke();
                    var slotItems = ui.GetComponentsInChildren<LovePlusOptionMenuItem>(true)
                        .Where(m => m.name.StartsWith("Course Slot ", StringComparison.Ordinal))
                        .ToArray();
                    Need(slotItems.Length >= 6, $"Unified Play Date list must open directly with >=6 courses, got {slotItems.Length}.");
                    Need(ui.GetComponentsInChildren<UnityEngine.UI.Scrollbar>(true).Length <= 1,
                        "Course List must not create a duplicate manual scrollbar.");

                    // 4d. Multi-course .lpdate bundle export + import into remaining empty slots + full-slot rejection
                    var allBundle = store.ExportAllCoursesPackageBytes();
                    var beforeImport = store.CourseCount;
                    var importRes = store.ImportCoursePackageBundleBytes(allBundle);
                    Need(importRes.ImportedCount == beforeImport && importRes.SkippedDueToFull == 0 &&
                         store.CourseCount == beforeImport * 2,
                        "Importing .lpdate bundle must add courses into remaining empty slots without overwriting.");

                    // Fill up to 50 slots and verify full-slot rejection reminds user cleanly
                    var singlePkg = store.ExportCoursePackageBytes(store.GetAllCourses()[0].CourseId);
                    while (store.FreeCourseSlots > 0)
                        store.ImportCoursePackageBundleBytes(singlePkg);
                    Need(store.CourseCount == LovePlusDokodemoDateStore.MaxCourses && store.FreeCourseSlots == 0,
                        "Course store should cap cleanly at 50 courses.");
                    var fullRes = store.ImportCoursePackageBundleBytes(allBundle);
                    Need(fullRes.SlotsFull && fullRes.ImportedCount == 0 && fullRes.SkippedDueToFull == fullRes.TotalInFile,
                        "Importing when all 50 slots are full must report SlotsFull with 0 imported.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(uiHost);
                }

                // 5. Verify WebCam / EXIF pixel rotation & vertical mirror transform + JPEG EXIF Orientation parser
                // 3x2 Unity bottom-up grid:
                // y=1 (top):    [10, 20, 30]
                // y=0 (bottom): [40, 50, 60]
                var grid = new[]
                {
                    new Color32(40, 0, 0, 255), new Color32(50, 0, 0, 255), new Color32(60, 0, 0, 255),
                    new Color32(10, 0, 0, 255), new Color32(20, 0, 0, 255), new Color32(30, 0, 0, 255),
                };
                // 90 deg CW -> 2x3:
                // y=2 (top):    [40, 10]
                // y=1 (mid):    [50, 20]
                // y=0 (bottom): [60, 30]
                var rot90 = LovePlusDokodemoDateUi.TransformPixels32(grid, 3, 2, 90, false, false, out var w90, out var h90);
                Need(w90 == 2 && h90 == 3 &&
                     rot90[0].r == 60 && rot90[1].r == 30 &&
                     rot90[2].r == 50 && rot90[3].r == 20 &&
                     rot90[4].r == 40 && rot90[5].r == 10,
                    "90 deg CW TransformPixels32 mismatch.");

                // 90 deg CW + verticallyMirrored (flip Y first -> top=[40,50,60], bottom=[10,20,30], then 90 CW):
                // y=2 (top):    [10, 40]
                // y=0 (bottom): [30, 60]
                var rot90Mir = LovePlusDokodemoDateUi.TransformPixels32(grid, 3, 2, 90, true, false, out var w90m, out var h90m);
                Need(w90m == 2 && h90m == 3 &&
                     rot90Mir[0].r == 30 && rot90Mir[1].r == 60 &&
                     rot90Mir[4].r == 10 && rot90Mir[5].r == 40,
                    "90 deg CW + verticallyMirrored TransformPixels32 mismatch.");

                // 270 deg CW (90 CCW) -> 2x3:
                // y=2 (top):    [30, 60]
                // y=0 (bottom): [10, 40]
                var rot270 = LovePlusDokodemoDateUi.TransformPixels32(grid, 3, 2, 270, false, false, out var w270, out var h270);
                Need(w270 == 2 && h270 == 3 &&
                     rot270[0].r == 10 && rot270[1].r == 40 &&
                     rot270[4].r == 30 && rot270[5].r == 60,
                    "270 deg CW TransformPixels32 mismatch.");

                // 180 deg -> 3x2: y=1=[60,50,40], y=0=[30,20,10]
                var rot180 = LovePlusDokodemoDateUi.TransformPixels32(grid, 3, 2, 180, false, false, out var w180, out var h180);
                Need(w180 == 3 && h180 == 2 && rot180[0].r == 30 && rot180[5].r == 40,
                    "180 deg TransformPixels32 mismatch.");

                // JPEG EXIF Orientation tag (0x0112): little-endian (II, orient=6) and big-endian (MM, orient=8)
                var exifLe6 = new byte[]
                {
                    0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x22,
                    (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00,
                    (byte)'I', (byte)'I', 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00,
                    0x01, 0x00,
                    0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00,
                    0x00, 0x00, 0x00, 0x00, 0xFF, 0xD9,
                };
                var exifBe8 = new byte[]
                {
                    0xFF, 0xD8, 0xFF, 0xE1, 0x00, 0x22,
                    (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0x00, 0x00,
                    (byte)'M', (byte)'M', 0x00, 0x2A, 0x00, 0x00, 0x00, 0x08,
                    0x00, 0x01,
                    0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x00, 0x08, 0x00, 0x00,
                    0x00, 0x00, 0x00, 0x00, 0xFF, 0xD9,
                };
                Need(LovePlusDokodemoDateUi.ReadJpegExifOrientation(exifLe6) == 6,
                    "Little-endian JPEG EXIF Orientation 6 parse failed.");
                Need(LovePlusDokodemoDateUi.ReadJpegExifOrientation(exifBe8) == 8,
                    "Big-endian JPEG EXIF Orientation 8 parse failed.");
                Need(LovePlusDokodemoDateUi.ReadJpegExifOrientation(samplePng) == 1,
                    "Non-JPEG bytes should return orientation 1.");

                // 6. Verify Dokodemo d_edit cameras (251..421) route to row 1 for all 3 heroines
                //    and that 672/673/674 never fall back to [tka]963 pose scripts when unmatched.
                foreach (var sel in new[] { 251u, 308u, 365u, 421u })
                {
                    for (var axis = 0; axis < 3; axis++)
                    {
                        Need(LovePlusCameraPresentationController.ResolveNativeCameraOrientationRow(sel, axis) == 1,
                            $"d_edit camera selector {sel} on axis {axis} must resolve to orientation row 1.");
                    }
                }
                Need(LovePlusCameraPresentationController.ResolveNativeCameraOrientationRow(0u, 2) == 2 &&
                     LovePlusCameraPresentationController.ResolveNativeCameraOrientationRow(85u, 2) == 2,
                    "Non-d_edit cameras must keep their native orientation row.");

                // Verify 674/673/672 do NOT synthesize [tka]963 pose callbacks when condition DB is absent
                var resolver = new RecordingScriptResolver();
                var guardRuntime = new ScenarioRuntime(state, registry, scriptResolver: resolver) { RejectGenericPortableCommands = true };
                using (var guardPlay = new LovePlusDokodemoDatePlaySession(saved, "save01", state, progression, profile))
                {
                    guardPlay.Configure(registry, guardRuntime);
                    EvalNative(guardRuntime, 674u, 0u);
                    EvalNative(guardRuntime, 673u, 0u);
                    EvalNative(guardRuntime, 672u, 0u);
                    Need(!resolver.RequestedTokens.Any(tok => ((tok >> 32) & 0xFFFFFFUL) == 0x03C307UL || ((tok >> 32) & 0xFFFFFFUL) == 0x03C308UL),
                        "672/673/674 must never fall back to [tka]963 Guide pose/camera scripts.");
                    // Verify code.bin FUN_0078b4b0 comparison operands (2: >=, 3: <=, 4: >, 5: <) on sel 283 (spotNum=1)
                    Need(guardPlay.EvaluateDateEditPredicate(283, 3, 2),
                        "Operand 3 must be actual <= arg (1 <= 2 == true) for 674 spot queries.");
                    Need(!guardPlay.EvaluateDateEditPredicate(283, 2, 2),
                        "Operand 2 must be actual >= arg (1 >= 2 == false).");
                    Need(guardPlay.EvaluateDateEditPredicate(283, 5, 2),
                        "Operand 5 must be actual < arg (1 < 2 == true).");
                    Need(!guardPlay.EvaluateDateEditPredicate(283, 4, 1),
                        "Operand 4 must be actual > arg (1 > 1 == false).");
                }
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
        }

        private static void VerifyMeishiCatalogStoreAnd47Prefectures()
        {
            // 1. Mount counts & Kira foil flags
            Need(LovePlusMeishiCatalog.GetTotalMountCount(0) == 161 &&
                 LovePlusMeishiCatalog.GetTotalMountCount(1) == 156 &&
                 LovePlusMeishiCatalog.GetTotalMountCount(2) == 158,
                "Heroine Meishi base mount counts must be 161 / 156 / 158.");
            Need(!LovePlusMeishiCatalog.GetMount(0, 151).IsKiraFoil &&
                 LovePlusMeishiCatalog.GetMount(0, 152).IsKiraFoil &&
                 LovePlusMeishiCatalog.GetMount(1, 147).IsKiraFoil &&
                 LovePlusMeishiCatalog.GetMount(2, 149).IsKiraFoil,
                "Kira/Foil mount boundary mismatch.");

            // 2. Binary .sealdat parser verification
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(2);
                bw.Write(0); bw.Write(156); bw.Write(38);
                bw.Write(1005); bw.Write(128); bw.Write(128);
                var parsedSizes = LovePlusMeishiCatalog.ParseSealSizeTable(ms.ToArray());
                Need(parsedSizes.Count == 2 && parsedSizes[0].IsDynamicProfilePlate &&
                     parsedSizes[1005].ImageSubpath == "ExCardCommonP005/timg/Seal_P005.png",
                    "SealSizeTable binary parser mismatch.");
            }

            // 3. Store, 25-sticker budget, LPC1 share code, 3DS 0x1EE import, and 47-prefecture SpecialItem 82..129
            var tempRoot = Path.Combine(Path.GetTempPath(), "lp-stage5-meishi-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusMeishiStore(tempRoot);
                var myCard = new LovePlusMeishiCard
                {
                    FamilyName = "十羽野",
                    GivenName = "太郎",
                    GirlId = 0,
                    PrefectureIndex = 12, // Tokyo
                    MountNumber = 155,    // Kira mount
                    SelfIntroduction = "よろしく！",
                };
                for (var i = 0; i < 30; i++)
                    myCard.PlacedStickers.Add(new LovePlusMeishiPlacedSticker { SealKey = 1000 + i, PosX = i, PosY = -i, ScalePercent = 75 });

                var savedSelf = store.SaveSelfCard("save01", myCard);
                Need(savedSelf.PlacedStickers.Count == LovePlusMeishiStore.MaxStickersPerCard,
                    "Meishi card did not enforce 25-sticker budget cap.");

                var shareCode = store.ExportShareCode(savedSelf);
                Need(shareCode.StartsWith(LovePlusMeishiStore.ShareCodePrefix, StringComparison.Ordinal), "Missing LPC1 prefix.");
                var received = store.ImportCardFromShareCode(shareCode);
                Need(received.MountNumber == 155 && store.IsPrefectureCollected(12),
                    "Share code import did not preserve mount or credit Tokyo prefecture.");

                // Synthetic 3DS LP_NET_MY_CARD (0x7000 B: version 1 + 0x1EE record)
                var nativeMyCard = new byte[LovePlusMeishiStore.NativeMyCardFileBytes];
                BitConverter.GetBytes(1u).CopyTo(nativeMyCard, 0);
                BitConverter.GetBytes(42).CopyTo(nativeMyCard, 4); // cardId = 42
                Encoding.UTF8.GetBytes("北海道").CopyTo(nativeMyCard, 4 + 0x10);
                nativeMyCard[4 + 0x78] = 1; // Rinko
                nativeMyCard[4 + 0x7A] = 8;
                nativeMyCard[4 + 0x7B] = 10;
                nativeMyCard[4 + 0x7C] = 0; // Hokkaido (pref 0)
                BitConverter.GetBytes((ushort)12).CopyTo(nativeMyCard, 4 + 0x85);
                nativeMyCard[4 + 0x19B] = 1; // 1 sticker
                BitConverter.GetBytes((ushort)1001).CopyTo(nativeMyCard, 4 + 0x88);
                nativeMyCard[4 + 0x88 + 10] = 75;
                var myCardFile = Path.Combine(tempRoot, "LP_NET_MY_CARD_00");
                File.WriteAllBytes(myCardFile, nativeMyCard);
                Need(store.TryImport3dsExtData(myCardFile, "save02", out var selfImp, out _, out _) && selfImp == 1,
                    "3DS LP_NET_MY_CARD 0x1EE import failed.");

                // Collect all 47 prefectures and verify SpecialItem 82..128 + SpecialItem 129 ("集齐全国47都道府县的名片")
                for (byte pref = 0; pref < 47; pref++)
                {
                    store.AddOrReceiveFriendCard(new LovePlusMeishiCard
                    {
                        CardUid = "pref_" + pref,
                        FamilyName = "Friend" + pref,
                        PrefectureIndex = pref,
                    });
                }
                Need(store.CollectedPrefectureCount == 47, "Expected all 47 prefectures collected.");

                var gameState = new ScenarioGameState();
                var special = new LovePlusLoverSpecialItemState(gameState);
                special.InitializeNewSave();
                store.SyncSpecialItems(gameState);
                Need(special.TryOwns(82, out var has82) && has82 &&
                     special.TryOwns(128, out var has128) && has128 &&
                     special.TryOwns(129, out var has129) && has129,
                    "Collecting all 47 prefectures must grant SpecialItem 82..128 and 129.");
                Need(LovePlusAchievementCatalog.All.Any(a => a.Condition.Contains("47都道府县") &&
                     LovePlusAchievementCatalog.IsUnlocked(a, gameState, 10)),
                    "Achievement catalog is missing unlocked SpecialItem 129 goal.");
            }
            finally
            {
                if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
            }
        }

        private sealed class StubLplusHost : LovePlusLplusHomeSession.IHost
        {
            private sealed class DoneWait : LovePlusLplusHomeSession.IWait { public bool Complete => true; }
            private sealed class DoneDialog : LovePlusLplusHomeSession.IDialog { public bool Complete => true; public int Result => 2; }
            public int PlayCalls { get; private set; }
            public LovePlusLplusHomeSession.IWait Initialize(LovePlusLplusHomeSession.Context context) => new DoneWait();
            public LovePlusLplusHomeSession.IWait PrepareAppearance(LovePlusLplusHomeSession.Context context) => new DoneWait();
            public LovePlusLplusHomeSession.IWait Fade(bool show) => new DoneWait();
            public LovePlusLplusHomeSession.IDialog ShowGuide(int originalDialogId, int originalButtonKind) => new DoneDialog();
            public LovePlusLplusHomeSession.IWait ShowPendingNotifications(LovePlusLplusHomeSession.Context context) => new DoneWait();
            public ulong SelectObjectScript(LovePlusLplusHomeSession.Context context) => 0;
            public LovePlusLplusHomeSession.IWait Play(LovePlusLplusHomeSession.Context context, LovePlusLplusHomeSession.Playback content)
            {
                PlayCalls++;
                return new DoneWait();
            }
            public void Release(LovePlusLplusHomeSession.Context context) { }
        }

        private static void VerifyLidSleepWakeReactions()
        {
            var state = new ScenarioGameState();
            LovePlusLplusHomeSession.InitializeNewSave(state);
            state.WriteNativeValue(LovePlusLplusHomeSession.GuideStateKey, 1u);
            var now = new DateTime(2026, 5, 10, 14, 0, 0);
            state.WriteNativeValue(LovePlusLplusHomeSession.GreetingPeriodKey, (uint)LovePlusLplusHomeSession.GreetingPeriod(now));

            var host = new StubLplusHost();
            var session = new LovePlusLplusHomeSession(
                girl: 0,
                state: state,
                host: host,
                clock: () => now,
                timetableFactory: at => new LovePlusLplusTimetable(0, at, 3, _ => 0),
                queryVoices: _ => Array.Empty<ushort>(),
                random: max => 0,
                seed: _ => { },
                relationship: () => (0u, (short)100));

            // Advance state machine to idle NativeState == 9
            for (var i = 0; i < 20 && session.NativeState != 9; i++)
                session.Tick(0.05f);
            Need(session.NativeState == 9, "Stub L+ session did not reach idle state 9.");

            var shortWake = session.NotifyLidReopened(5.0, now.AddSeconds(5));
            Need(shortWake == LovePlusLidWakeReaction.SeamlessShortPause, "5s lid reopen must be SeamlessShortPause.");

            var mediumWake = session.NotifyLidReopened(120.0, now.AddMinutes(2));
            Need(mediumWake == LovePlusLidWakeReaction.WakeIdleReaction, "2m lid reopen must arm WakeIdleReaction.");

            Need(!string.IsNullOrWhiteSpace(LovePlusDemoBootstrap.ResolveLoverHomeWakeGreetingText(0, 8)) &&
                 !string.IsNullOrWhiteSpace(LovePlusDemoBootstrap.ResolveLoverHomeWakeGreetingText(1, 14)) &&
                 !string.IsNullOrWhiteSpace(LovePlusDemoBootstrap.ResolveLoverHomeWakeGreetingText(2, 21)),
                "Lover Home wake greetings missing.");
        }

        private static void VerifyVertexSkinTopologyReuseAndAsrBoundedQueue()
        {
            // 1. Verify LovePlusNativeVertexSkin rebinds topology across bindposes change without rebuilding
            LovePlusNativeVertexSkin.ClearCache();
            var rootGo = new GameObject("Stage5SkinTestRoot");
            var bone0 = new GameObject("Bone0").transform;
            var bone1 = new GameObject("Bone1").transform;
            bone0.SetParent(rootGo.transform, false);
            bone1.SetParent(bone0, false);

            var srcMesh = new Mesh { name = "Stage5Body" };
            srcMesh.vertices = new[] { Vector3.zero, Vector3.right, Vector3.up };
            srcMesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back };
            srcMesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up };
            srcMesh.boneWeights = new[]
            {
                new BoneWeight { boneIndex0 = 0, weight0 = 1f },
                new BoneWeight { boneIndex0 = 1, weight0 = 1f },
                new BoneWeight { boneIndex0 = 0, weight0 = 0.5f, boneIndex1 = 1, weight1 = 0.5f },
            };
            srcMesh.bindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(Vector3.up) };
            srcMesh.SetIndices(new[] { 0, 1, 2 }, MeshTopology.Triangles, 0);

            var smrGo = new GameObject("Stage5Renderer", typeof(SkinnedMeshRenderer));
            smrGo.transform.SetParent(rootGo.transform, false);
            var smr = smrGo.GetComponent<SkinnedMeshRenderer>();
            smr.bones = new[] { bone0, bone1 };
            smr.sharedMesh = srcMesh;

            try
            {
                var skin1 = new LovePlusNativeVertexSkin(smr);
                Need(skin1.VertexCount == 3 && smr.sharedMesh.isReadable && LovePlusNativeVertexSkin.CachedEntryCount == 1,
                    "Initial expanded mesh must be readable and cached.");
                var expandedRef = smr.sharedMesh;
                skin1.Dispose();

                // Simulate hairstyle change modifying bindposes on a controller clone pointing back to SourceMesh
                smrGo.AddComponent<LovePlusControllerSkinMesh>();
                var reboundBindposes = new[] { Matrix4x4.identity, Matrix4x4.Translate(Vector3.up * 1.25f) };
                srcMesh.bindposes = reboundBindposes;
                smr.sharedMesh = srcMesh;
                var skin2 = new LovePlusNativeVertexSkin(smr);
                var secondExpanded = smr.sharedMesh;
                Need(!ReferenceEquals(secondExpanded, expandedRef) && secondExpanded.isReadable && LovePlusNativeVertexSkin.CachedEntryCount == 2,
                    "Topology template clone should produce a distinct readable cached mesh without CPU triangle unindexing.");
                skin2.Dispose();

                smr.sharedMesh = srcMesh;
                using (var skin3 = new LovePlusNativeVertexSkin(smr))
                {
                    Need(ReferenceEquals(smr.sharedMesh, secondExpanded) && LovePlusNativeVertexSkin.CachedEntryCount == 2,
                        "Repeating the rebound hairstyle bindposes must hit the cached expanded mesh.");
                }
            }
            finally
            {
                LovePlusNativeVertexSkin.ClearCache();
                UnityEngine.Object.DestroyImmediate(srcMesh);
                UnityEngine.Object.DestroyImmediate(rootGo);
            }

            // 2. Verify LovePlusSpeechVadSegmenter short-command adaptive tail silence (14 frames = 224 ms)
            var vad = new LovePlusSpeechVadSegmenter();
            var completedCount = 0;
            var lastSamples = 0;
            vad.UtteranceCompleted += (_, count) => { completedCount++; lastSamples = count; };
            var activeFrame = Enumerable.Repeat(0.15f, 256).ToArray();
            var quietFrame = new float[256];
            for (var i = 0; i < 18; i++) vad.ProcessFrame(activeFrame, 256, 30); // ~288 ms voiced command
            for (var i = 0; i < 15; i++) vad.ProcessFrame(quietFrame, 256, 0);   // 240 ms quiet (< old 352 ms!)
            Need(completedCount == 1 && lastSamples > 0,
                "Short command should finish within 15 quiet frames (240 ms) via adaptive VAD.");
        }

        private static uint EvalNative(ScenarioRuntime runtime, uint functionId, params uint[] args)
        {
            uint observed = 0;
            void Handler(NativeCommandContext ctx, ScenarioCommandResult res)
            {
                if (ctx.Operation.function_id == (int)functionId)
                    observed = res.ReturnValue;
            }
            runtime.NativeCommandExecuted += Handler;
            try
            {
                var exprs = (args ?? Array.Empty<uint>())
                    .Select(a => new ScenarioArgument { value = new ScenarioExpression { kind = "constant", value = (int)a } })
                    .ToArray();
                var script = new ScenarioObjectIr
                {
                    index = 0,
                    route = new ScenarioDispatchRoute(),
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L0",
                            offset = 0,
                            operations = new[]
                            {
                                new ScenarioOperation
                                {
                                    op = "call_native",
                                    function = "native_" + functionId,
                                    function_id = (int)functionId,
                                    argument_count = exprs.Length,
                                    source_offsets = new[] { 0, 2 },
                                    arguments = exprs,
                                }
                            },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                            },
                            terminator = new ScenarioTerminator
                            {
                                op = "return",
                                value = new ScenarioExpression { kind = "constant", value = 0 }
                            }
                        }
                    }
                };
                var status = runtime.Start(script, 0);
                Need(status == ScenarioRuntimeStatus.Completed, $"Opcode {functionId} status={status}");
                return observed;
            }
            finally
            {
                runtime.NativeCommandExecuted -= Handler;
            }
        }

        private sealed class RecordingScriptResolver : IScenarioScriptResolver
        {
            public readonly List<ulong> RequestedTokens = new List<ulong>();

            public bool TryResolve(uint routeHigh, uint routeLow, out ScenarioObjectIr scenarioObject)
            {
                RequestedTokens.Add(((ulong)routeHigh << 32) | routeLow);
                scenarioObject = new ScenarioObjectIr
                {
                    index = 0,
                    route = new ScenarioDispatchRoute(),
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "L0", code_offset = 0 } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L0",
                            offset = 0,
                            operations = Array.Empty<ScenarioOperation>(),
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                            },
                            terminator = new ScenarioTerminator
                            {
                                op = "return",
                                value = new ScenarioExpression { kind = "constant", value = 0 }
                            }
                        }
                    }
                };
                return true;
            }
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Stage5ParitySmokeTest: " + message);
        }
    }
}
