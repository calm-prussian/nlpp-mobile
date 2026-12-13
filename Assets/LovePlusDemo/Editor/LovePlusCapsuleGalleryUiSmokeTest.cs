using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCapsuleGalleryUiSmokeTest
    {
        public static void RunFromCommandLine()
        {
            //The extracted list also serves existing Memory/MiniDrama pages.
            LovePlusEventGalleryUiSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.CapsuleGalleryCatalogSmokeTest.RunFromCommandLine();
            RunVisualFromCommandLine();
        }

        public static void RunVisualFromCommandLine()
        {
            var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_UI_OUTPUT") ??
                "Builds/Validation/capsule-gallery-ui");
            Directory.CreateDirectory(output);
            var root = new GameObject("Capsule UI Test", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Capsule UI Camera");
            var previousTarget = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            var checks = 0; var captures = 0; var writes = 0; var launches = 0;
            RenderTexture target = null; Texture2D pixels = null;
            try
            {
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true; camera.backgroundColor = Color.magenta;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace; canvas.worldCamera = camera;
                var ui = root.AddComponent<LovePlusEventGalleryUi>();
                var memory = LovePlusEventGalleryCatalog.LoadResource();
                var memoryProgress = new LovePlusEventGalleryProgress(memory);
                var listSounds = new List<uint>();
                ui.Initialize(memory, memoryProgress,
                    LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    entry => throw new InvalidOperationException("Capsule must not dispatch Memory"),
                    () => throw new InvalidOperationException("Capsule must not save Memory"), () => { }, allContentAvailable: true,
                    listSound: listSounds.Add);
                Resize(960); ui.ShowEvents();
                Need(!root.GetComponentsInChildren<Transform>().Any(node => node.name == "迷你剧画廊"), "unbound player advertises no inactive menu");
                var catalog = LovePlusCapsuleGalleryCatalog.LoadResource();
                var store = new LovePlusJsonSaveStore(Path.Combine(output, "isolated-common"));
                var progress = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
                LovePlusCapsuleGalleryCatalog.Entry launched = null;
                var failSave = false; var failLaunch = false; var hideOnSave = false;
                ui.InitializeCapsule(catalog, progress, entry =>
                {
                    launches++;
                    Need(store.LoadCapsuleProgress(catalog).TryReadNew(entry, out var fresh) && !fresh,
                        "actual disk NEW clear precedes any player callback");
                    if (failLaunch) throw new IOException("explicit player launch failure");
                    launched = entry;
                }, snapshot =>
                {
                    writes++;
                    ui.Back(); ui.ShowHome(); ui.SelectCapsuleEntry(0); ui.ConfirmCapsuleSelection();
                    Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries, "save callback reentrancy cannot navigate or confirm again");
                    if (hideOnSave) ui.Hide();
                    if (failSave) throw new IOException("explicit storage failure");
                    store.SaveCapsuleProgress(catalog, snapshot);
                });
                ui.ShowEvents(); Click("迷你剧画廊");
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls, "bound category uses separate mode3 girls page");
                var hiddenGirl = ButtonFor("Gallery Girl 2");
                var hiddenBack = ButtonFor("Gallery Back");
                hiddenGirl.onClick.Invoke();
                ui.AdvanceGirlExit(5 / 60f);
                ui.Hide(); ui.ShowCapsuleGirls();
                hiddenGirl.onClick.Invoke(); hiddenBack.onClick.Invoke();
                ui.AdvanceGirlExit(1);
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls &&
                    ButtonFor("Gallery Girl 2").IsInteractable() && writes == 0 && launches == 0,
                    "hiding mid-confirmation retires the old exit and its inputs");
                for (var girl = 0; girl < 3; girl++)
                {
                    Click("Gallery Girl " + girl);
                    Need(ui.CapsuleGirl == girl && ui.CapsuleDirectoryAvailable && ui.DisplayedCapsuleEntries.Count == 0,
                        "known empty girl list stays empty despite Memory open-access mode");
                    var soundsBeforeEmpty = listSounds.Count;
                    ui.SelectCapsuleEntry(0); ui.ConfirmCapsuleSelection();
                    Need(writes == 0 && launches == 0, "empty list cannot save or dispatch");
                    Need(listSounds.Count == soundsBeforeEmpty, "empty Capsule rows and confirmation stay silent");
                    Click("Gallery Back");
                }
                ButtonFor("Gallery Back").onClick.Invoke();
                ui.AdvanceGirlExit(9 / 60f);
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls, "Capsule footer Back waits for the slide");
                ui.AdvanceGirlExit(2 / 60f);
                Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.Events && writes == 0 && launches == 0,
                    "Capsule footer Back only returns to categories");
                foreach (var entry in catalog.AllEntries) progress.ObserveHistoryWrite(entry.UnlockHistoryId);
                foreach (var height in new[] { 960, 1600 })
                foreach (var hd in new[] { false, true })
                {
                    Resize(height); LovePlusHighDefinitionUi.SetEnabled(hd);
                    ui.ShowHome(); Click("事件画廊"); Capture("categories");
                    Click("迷你剧画廊"); Capture("girls");
                    for (var girl = 0; girl < 3; girl++)
                    {
                        var staleGirl = ButtonFor("Gallery Girl " + girl);
                        Click("Gallery Girl " + girl);
                        Need(ui.DisplayedCapsuleEntries.SequenceEqual(catalog.VisibleMetadata(girl)) &&
                            ui.DisplayedCapsuleEntries.Count == 24 && ui.DisplayedCapsuleEntries.All(entry => !entry.Hidden),
                            "exact sparse original indices, hidden entries excluded even when unlocked");
                        var expected = ui.DisplayedCapsuleEntries.Last();
                        var list = root.GetComponentInChildren<ScrollRect>(); list.verticalNormalizedPosition = 0;
                        Canvas.ForceUpdateCanvases();
                        var oldRow = ButtonFor("Gallery Entry 23");
                        var oldBack = ButtonFor("Gallery Back");
                        var beforeWrites = writes; var beforeLaunches = launches;
                        var beforeSounds = listSounds.Count;
                        Click("Gallery Entry 23");
                        Need(ui.SelectedCapsuleEntry == expected && writes == beforeWrites && launches == beforeLaunches,
                            "first activation preserves NEW and storage");
                        Need(listSounds.Skip(beforeSounds).SequenceEqual(new[] { 0x01000319u }),
                            "first activation plays only the original select sound");
                        Need(Find("Gallery Entry 23").Find("Pic_iconGlos01").gameObject.activeSelf,
                            "Capsule uses the selected cursor pose");
                        Need(progress.TryReadNew(expected, out var fresh) && fresh == (height == 960 && !hd),
                            "selection preserves the actual preexisting NEW state");
                        Capture("selected-girl" + girl);
                        //Real BACK cancels and invalidates the old row/confirm/back callbacks.
                        var oldConfirm = ButtonFor("Gallery OK");
                        oldBack.onClick.Invoke();
                        Need(ui.EntryListTransitionActive && !Find("Gallery Entry 23").Find("Pic_iconGlos01").gameObject.activeSelf,
                            "Back clears the cursor before sliding the list");
                        ui.AdvanceEntryListTransition(1);
                        oldRow.onClick.Invoke(); oldConfirm.onClick.Invoke(); oldBack.onClick.Invoke();
                        Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls && ui.SelectedCapsuleEntry == null &&
                            writes == beforeWrites && launches == beforeLaunches, "retired list callbacks cannot navigate, save or launch");
                        Need(listSounds.Count == beforeSounds + 1, "Back and retired list inputs emit no row feedback");
                        Click("Gallery Girl " + girl); staleGirl.onClick.Invoke();
                        Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries, "retired heroine callback is ignored");
                        root.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition = 0;
                        Click("Gallery Entry 23");
                        //Original351e44 confirms on the second activation of the same row.
                        Click("Gallery Entry 23");
                        Need(launched == expected && launched.Index == catalog.VisibleMetadata(girl).Last().Index &&
                            writes == beforeWrites + 1 && launches == beforeLaunches + 1,
                            "second activation saves once then dispatches the actual original token/index");
                        ui.ConfirmCapsuleSelection();
                        Need(writes == beforeWrites + 1 && launches == beforeLaunches + 1, "duplicate confirmation cannot relaunch");
                        Need(listSounds.Skip(beforeSounds).SequenceEqual(new[] { 0x01000319u, 0x0100031au, 0x01000319u, 0x0100031au }),
                            "heroine re-entry and the second row activation each confirm once");
                        ui.Hide(); ui.ResumeCapsuleList();
                        Need(ui.SelectedCapsuleEntry == expected && Mathf.Abs(root.GetComponentInChildren<ScrollRect>().verticalNormalizedPosition) < .01f,
                            "explicit return restores selection and scroll without launching");
                        Capture("resumed-girl" + girl);
                        Click("Gallery Back");
                    }
                }
                //A single item keeps failures/retries unambiguous; the storage
                //callback above still writes the actual portable common file.
                ui.ShowCapsuleGirls(); Click("Gallery Girl 1"); Click("Gallery Entry 0");
                var pending = ui.SelectedCapsuleEntry; var snapshotBefore = JsonConvert.SerializeObject(progress.Capture());
                var savedBefore = File.ReadAllBytes(Path.Combine(output, "isolated-common/common-capsule-progress.json"));
                var writesBeforeExit = writes; var launchesBeforeExit = launches;
                var cancelledConfirm = ButtonFor("Gallery OK");
                cancelledConfirm.onClick.Invoke();
                ui.AdvanceEntryListTransition(9 / 60f);
                ui.Back();
                Need(ui.EntryListTransitionActive && !cancelledConfirm.IsInteractable() &&
                    ui.SelectedCapsuleEntry == pending && writes == writesBeforeExit && launches == launchesBeforeExit,
                    "Capsule confirm locks the list and preserves disk until the exit ends");
                ui.Hide(); ui.ResumeCapsuleList();
                cancelledConfirm.onClick.Invoke(); ui.AdvanceEntryListTransition(1);
                Need(ui.SelectedCapsuleEntry == pending && writes == writesBeforeExit && launches == launchesBeforeExit &&
                    ButtonFor("Gallery OK").IsInteractable(), "retiring a partial exit preserves the exact retry without saving");
                var failuresBefore = launches; failSave = true; Click("Gallery OK");
                Need(launches == failuresBefore && ui.SelectedCapsuleEntry == pending &&
                    JsonConvert.SerializeObject(progress.Capture()) == snapshotBefore &&
                    File.ReadAllBytes(Path.Combine(output, "isolated-common/common-capsule-progress.json")).SequenceEqual(savedBefore),
                    "failed save preserves exact RAM/disk/pending and makes no player call");
                Need(((RectTransform)Find("Gallery List Motion")).anchoredPosition == Vector2.zero &&
                    ButtonFor("Gallery OK").IsInteractable() && Find("Gallery Entry 0").Find("Pic_iconGlos01").gameObject.activeSelf,
                    "failed storage restores the same visible list, input and cursor");
                Capture("save-failure"); failSave = false;
                Click("Gallery OK"); Need(launched == pending, "same pending confirmation retries successfully");
                ui.ResumeCapsuleList(); Click("Gallery Back"); Click("Gallery Girl 2"); Click("Gallery Entry 0");
                failLaunch = true; Click("Gallery OK"); var writesAfterLaunchFailure = writes;
                Need(ui.SelectedCapsuleEntry != null && ButtonFor("Gallery OK").IsInteractable() &&
                    Find("Gallery Status").GetComponent<Text>().text.Contains("启动失败"), "failed launch retains saved confirmation for an actual retry");
                Capture("launch-failure"); failLaunch = false; Click("Gallery OK");
                Need(writes == writesAfterLaunchFailure, "launch retry does not repeat the completed disk commit");
                ui.ResumeCapsuleList(); Click("Gallery Back"); Click("Gallery Girl 0"); Click("Gallery Entry 0");
                var beforeHideLaunches = launches; hideOnSave = true; Click("Gallery OK"); hideOnSave = false;
                Need(!ui.IsVisible && launches == beforeHideLaunches, "owner hidden during save cannot launch after commit");
                ui.ResumeCapsuleList();
                var oldOwnerRow = ButtonFor("Gallery Entry 0"); var oldOwnerConfirm = ButtonFor("Gallery OK");
                var unknown = new LovePlusCapsuleGalleryProgress(catalog);
                ui.InitializeCapsule(catalog, unknown, entry => launches++, snapshot => writes++);
                oldOwnerRow.onClick.Invoke(); oldOwnerConfirm.onClick.Invoke();
                Click("Gallery Girl 0");
                Need(!ui.CapsuleDirectoryAvailable && ui.DisplayedCapsuleEntries.Count == 0 &&
                    Find("Gallery Status").GetComponent<Text>().text.Contains("不完整"), "legacy unknown bank is reported, not promoted to an empty known directory");
                Capture("unknown-directory");
                Need(unknown.Capture().unlocked.All(value => !value.HasValue), "unknown browsing creates no history");
                var knownUnlock = unknown.Capture(); knownUnlock.unlocked = progress.Capture().unlocked;
                var unknownNew = LovePlusCapsuleGalleryProgress.Restore(catalog, knownUnlock);
                ui.InitializeCapsule(catalog, unknownNew, entry => launches++, snapshot => writes++);
                Click("Gallery Girl 2"); Click("Gallery Entry 0");
                Need(!unknownNew.TryReadNew(ui.SelectedCapsuleEntry, out _) &&
                    !Find("Gallery Entry 0").Find("New").gameObject.activeSelf, "unknown NEW is neither fabricated nor changed by selection");
                var sparse = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
                var originals = catalog.VisibleMetadata(0);
                sparse.ObserveHistoryWrite(originals[3].UnlockHistoryId);
                sparse.ObserveHistoryWrite(originals[7].UnlockHistoryId);
                var sparseLaunches = 0; var sparseWrites = 0;
                ui.InitializeCapsule(catalog, sparse, entry =>
                {
                    Need(entry == originals[7], "updated sparse row returns the real original entry rather than its new visible index");
                    sparseLaunches++;
                }, snapshot => { sparseWrites++; store.SaveCapsuleProgress(catalog, snapshot); });
                Click("Gallery Girl 0"); Click("Gallery Entry 1");
                Need(ui.SelectedCapsuleEntry == originals[7], "two-item sparse list maps actual original index");
                sparse.ObserveHistoryWrite(originals[0].UnlockHistoryId);
                Click("Gallery Entry 1");
                Need(ui.SelectedCapsuleEntry == null && ui.DisplayedCapsuleEntries.Count == 3 && sparseLaunches == 0 && sparseWrites == 0,
                    "directory mutation invalidates the previous visible position without confirming another original entry");
                Click("Gallery Entry 2");
                var staleResizeConfirm = ButtonFor("Gallery OK");
                var selectedBeforeResize = ui.SelectedCapsuleEntry;
                Resize(960); ui.SendMessage("LateUpdate");
                staleResizeConfirm.onClick.Invoke();
                Need(ui.SelectedCapsuleEntry == selectedBeforeResize && sparseWrites == 0 && sparseLaunches == 0,
                    "actual resize retains pending identity and retires the old confirmation callback");
                LovePlusHighDefinitionUi.SetEnabled(!LovePlusHighDefinitionUi.Enabled);
                Need(ui.SelectedCapsuleEntry == selectedBeforeResize && sparseWrites == 0 && sparseLaunches == 0,
                    "live HD toggle does not confirm or replace the pending native identity");
                Capture("updated-sparse-list"); Click("Gallery OK");
                Need(sparseLaunches == 1 && sparseWrites == 1, "updated sparse confirmation dispatches once after real common save");
                ui.ResumeCapsuleList();
                var partialSnapshot = new LovePlusCapsuleGalleryProgress(catalog).Capture();
                for (var girl = 0; girl < 3; girl++)
                {
                    var row = catalog.VisibleMetadata(girl)[7];
                    partialSnapshot.unlocked[girl * 128 + row.Index] = true;
                    partialSnapshot.new_markers[girl * 128 + row.Index] = true;
                    partialSnapshot.unlocked[girl * 128 + catalog.VisibleMetadata(girl)[0].Index] = false;
                }
                partialSnapshot.unlocked[383] = true;
                var partial = LovePlusCapsuleGalleryProgress.Restore(catalog, partialSnapshot);
                var partialStore = new LovePlusJsonSaveStore(Path.Combine(output, "partial-common"));
                partialStore.SaveCapsuleProgress(catalog, partial.Capture());
                var partialWrites = 0; var partialPlays = 0;
                LovePlusCapsuleGalleryCatalog.Entry partialPlayed = null;
                ui.InitializeCapsule(catalog, partial, entry =>
                {
                    Need(partialStore.LoadCapsuleProgress(catalog).TryReadNew(entry, out var fresh) && !fresh,
                        "partial confirmation is on real disk before the playback callback");
                    partialPlayed = entry; partialPlays++;
                }, snapshot => { partialWrites++; partialStore.SaveCapsuleProgress(catalog, snapshot); });
                foreach (var height in new[] { 960, 1600 })
                foreach (var hd in new[] { false, true })
                {
                    Resize(height); LovePlusHighDefinitionUi.SetEnabled(hd); ui.ShowCapsuleGirls();
                    for (var girl = 0; girl < 3; girl++)
                    {
                        Click("Gallery Girl " + girl);
                        var original = catalog.VisibleMetadata(girl)[7];
                        Need(ui.CapsuleDirectoryAvailable && !ui.CapsuleDirectoryComplete && ui.DisplayedCapsuleEntries.Count == 1 &&
                            ui.DisplayedCapsuleEntries[0] == original, "partial bank displays its known original row while all other unknown positions remain absent");
                        Need(Find("Gallery Status").GetComponent<Text>().text.Contains("仅显示已知"), "partial directory is explicitly described");
                        var initial = JsonConvert.SerializeObject(partial.Capture()); var before = partialWrites;
                        Click("Gallery Entry 0"); var stalePartialConfirm = ButtonFor("Gallery OK");
                        Need(ui.SelectedCapsuleEntry == original && partialWrites == before &&
                            Find("Gallery Status").GetComponent<Text>().text.Contains("仅显示已知"), "selection keeps partial-data notice and causes no save");
                        Capture("partial-selected-girl" + girl);
                        Click("Gallery Back"); stalePartialConfirm.onClick.Invoke();
                        Need(ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls &&
                            JsonConvert.SerializeObject(partial.Capture()) == initial && partialWrites == before,
                            "partial cancel and stale callback preserve every bank bit");
                        Click("Gallery Girl " + girl); Click("Gallery Entry 0");
                        if (girl == 0 && height == 960 && !hd)
                        {
                            var tmp = Path.Combine(output, "partial-common/common-capsule-progress.json.tmp"); Directory.CreateDirectory(tmp);
                            var filesBefore = File.ReadAllBytes(Path.Combine(output, "partial-common/common-capsule-progress.json"));
                            var playsBefore = partialPlays; Click("Gallery OK");
                            Need(ui.SelectedCapsuleEntry == original && partialPlays == playsBefore &&
                                JsonConvert.SerializeObject(partial.Capture()) == initial &&
                                File.ReadAllBytes(Path.Combine(output, "partial-common/common-capsule-progress.json")).SequenceEqual(filesBefore),
                                "actual partial IO failure preserves pending/RAM/disk and blocks launch");
                            Capture("partial-save-failed"); Directory.Delete(tmp);
                        }
                        Click("Gallery OK");
                        Need(partialPlayed == original && partialPlayed.Index != 0 &&
                            !partial.Capture().unlocked[girl * 128 + catalog.VisibleMetadata(girl)[1].Index].HasValue,
                            "partial position zero confirms its nonzero original index without filling a neighbouring unknown bit");
                        ui.Hide(); ui.ResumeCapsuleList();
                        Need(ui.SelectedCapsuleEntry == original && !ui.CapsuleDirectoryComplete, "partial return restores the same original identity");
                        Click("Gallery Back");
                    }
                }
                Click("Gallery Girl 0"); Click("Gallery Entry 0");
                var partialPending = ui.SelectedCapsuleEntry; var callsBeforeUpdate = partialWrites;
                partial.ObserveHistoryOccurrence(catalog.VisibleMetadata(0)[2].UnlockHistoryId, false);
                Click("Gallery Entry 0");
                Need(ui.SelectedCapsuleEntry == null && ui.DisplayedCapsuleEntries.Count == 2 && partialWrites == callsBeforeUpdate,
                    "a new known unlock retires the old partial position instead of confirming the wrong row");
                Click("Gallery Entry 1");
                Need(ui.SelectedCapsuleEntry == partialPending && Find("Gallery Status").GetComponent<Text>().text.Contains("仅显示已知"),
                    "remapped known identity keeps the incomplete-directory warning");
                Capture("partial-directory-updated");
                // Existing mode1 keeps its own heading and catalog after binding mode3.
                ui.Back(); ui.AdvanceEntryListTransition(1); ui.Back(); ui.AdvanceGirlExit(1);
                Click("梦境之后的画廊");
                Need(ui.Kind == LovePlusEventGalleryKind.MiniDrama &&
                    Find("Gallery Header").GetComponent<LovePlusTitleBar>().Label.text == "梦境之后",
                    "mode1 identity and live heading survive Capsule navigation");
                File.WriteAllText(Path.Combine(output, "result.json"), JsonConvert.SerializeObject(new {
                    passed = true, checks, captures, writes, launches,
                    scope = "Isolated UI component, explicit native-constructed/unlocked fixture, real common JSON save callback and single-screen heroine and list transitions; no Bootstrap Title binding, scenario playback, original two-screen timing or phone."
                }, Formatting.Indented));
                Debug.Log("LOVEPLUS_CAPSULE_GALLERY_UI_OK: " + checks + " checks, " + captures + " captures");

                void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
                Transform Find(string name) => root.GetComponentsInChildren<Transform>(true).Single(node => node.name == name);
                Button ButtonFor(string parent) => Find(parent).GetComponentInChildren<Button>(true);
                void Click(string parent)
                {
                    ui.AdvanceCategoryMenu(1);
                    var button = ButtonFor(parent); Need(button.IsActive() && button.IsInteractable(), "clickable " + parent);
                    button.onClick.Invoke();
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceGirlExit(1);
                    ui.AdvanceEntryListTransition(1);
                    ui.AdvanceGalleryHeader(1);
                }
                void Resize(int height)
                {
                    camera.targetTexture = null;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                    target = new RenderTexture(720, height, 24); pixels = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target; camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                }
                void Capture(string name)
                {
                    foreach (var node in root.GetComponentsInChildren<Transform>(true)) node.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    foreach (var button in root.GetComponentsInChildren<Button>())
                    {
                        if (button.transform.parent.name.StartsWith("Gallery Entry ", StringComparison.Ordinal)) continue;
                        var corners = new Vector3[4]; ((RectTransform)button.transform).GetWorldCorners(corners);
                        Need(corners.All(corner => { var p = camera.WorldToViewportPoint(corner);
                            return p.x >= -.001f && p.x <= 1.001f && p.y >= -.001f && p.y <= 1.001f; }), "all non-row controls fit the actual viewport");
                    }
                    if (ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleEntries || ui.CurrentPage == LovePlusEventGalleryUi.Page.CapsuleGirls)
                        Need(Find("Gallery Header").GetComponent<LovePlusTitleBar>().Label.text == "青春的第1页",
                            "native04 keeps its own live heading");
                    camera.Render(); RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply();
                    Need(pixels.GetPixels32().Count(pixel => pixel.g > 40) > target.width * target.height / 2, "render is populated");
                    File.WriteAllBytes(Path.Combine(output, name + "-" + target.height + "-hd" + LovePlusHighDefinitionUi.Enabled + ".png"), pixels.EncodeToPNG());
                    captures++;
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd); RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(cameraHost);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
    }
}
