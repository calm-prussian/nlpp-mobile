using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusDreamGalleryUiSmokeTest
    {
        [MenuItem("LovePlus/Verify Dream Gallery UI and Renders")]
        public static void RunFromCommandLine()
        {
            LovePlus.Scenario.Editor.DreamGalleryProgressSmokeTest.RunFromCommandLine();
            var root = new GameObject("Dream Gallery Test Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Dream Gallery Test Camera");
            var previousTarget = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            RenderTexture target = null;
            Texture2D capture = null;
            var output = Path.GetFullPath("Builds/Validation/dream-gallery");
            Directory.CreateDirectory(output);
            try
            {
                LovePlusHighDefinitionUi.SetEnabled(false);
                var camera = cameraHost.AddComponent<Camera>();
                camera.transform.position = new Vector3(0, 0, -10);
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.magenta;
                camera.cullingMask = 1 << 30;
                var canvas = root.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.worldCamera = camera;
                var events = LovePlusEventGalleryCatalog.LoadResource();
                var dreams = LovePlusDreamGalleryCatalog.LoadResource();
                var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular");
                var ui = root.AddComponent<LovePlusEventGalleryUi>();

                foreach (var height in new[] { 960, 1600 })
                {
                    Resize(height);
                    var progress = new LovePlusDreamGalleryProgress(dreams);
                    ui.Initialize(events, new LovePlusEventGalleryProgress(events), font,
                        _ => { }, () => { }, () => { }, allContentAvailable: false);
                    ui.InitializeDream(dreams, progress);
                    ui.ShowHome();
                    Click("插画画廊");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Illustrations, "illustration submenu opens");
                    Require(ButtonFor("特别画廊").IsInteractable(), "special gallery is available");
                    Render("illustrations");
                    Click("梦境画廊");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGirls, "dream heroine menu opens");
                    Render("heroines");
                    for (var girl = 0; girl < 3; girl++)
                    {
                        Click("Gallery Girl " + girl);
                        Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid && ui.DreamGirl == girl,
                            "each heroine opens her own dream grid");
                        Require(ui.DreamPageCount == 3, "twenty dreams occupy three pages");
                        for (var page = 0; page < 3; page++)
                        {
                            VerifyGrid(girl, page, false);
                            Click("Dream Cell 0");
                            Click("Dream Cell 0");
                            Require(progress.CaptureSnapshot().unlocked.Length == 0 &&
                                    progress.CaptureSnapshot().read.Length == 0,
                                "locked cell selection does not modify progress");
                            Render("locked-girl" + girl + "-page" + page);
                            Click("Gallery Next Page");
                        }
                        Require(ui.DreamPageIndex == 0 && ui.SelectedDreamEntry == null, "next page wraps and clears selection");
                        Click("Gallery Previous Page");
                        Require(ui.DreamPageIndex == 2, "previous page wraps to the last page");
                        Click("Gallery Back");
                        Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGirls, "grid Back returns to heroines");
                    }
                    Click("Gallery Back");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Illustrations, "heroine Back returns to illustration categories");
                    Click("Gallery Back");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home, "illustration Back returns to gallery home");

                    var unlocked = dreams.Entries(0)[10];
                    progress.ObserveHistoryId(unlocked.UnlockHistoryId);
                    Click("插画画廊"); Click("梦境画廊"); Click("Gallery Girl 0");
                    Click("Gallery Next Page");
                    var before = progress.CaptureSnapshot();
                    Click("Dream Cell 1");
                    Require(ui.SelectedDreamEntry == unlocked && progress.IsNew(unlocked),
                        "highlight retains NEW during browsing");
                    Require(Find("Dream Cell 1").Find("New") != null,
                        "an unlocked selection shows NEW");
                    Click("Gallery OK");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid && progress.IsNew(unlocked) &&
                        Find("Gallery Status").GetComponent<Text>().text == "梦境播放器尚未准备好。",
                        "missing playback callback reports an explicit error without clearing NEW");
                    Render("unlocked-missing-player");
                    LovePlusDreamGalleryEntry played = null;
                    var playRequests = 0;
                    ui.InitializeDream(dreams, progress, entry =>
                    {
                        played = entry;
                        playRequests++;
                        ui.Hide();
                    });
                    Click("Dream Cell 1");
                    Require(playRequests == 0 && progress.IsNew(unlocked),
                        "selection alone neither invokes playback nor clears NEW");
                    Click("Gallery OK");
                    Require(playRequests == 1 && played == unlocked && progress.IsNew(unlocked),
                        "OK requests the exact selected entry; progress remains owned by successful host startup");
                    ui.ResumeDreamGrid();
                    Require(ui.DreamPageIndex == 1 && ui.SelectedDreamEntry == unlocked &&
                            Find("Dream Cell 1").Find("Selection").gameObject.activeSelf &&
                            Find("Dream Cell 1").Find("New") != null,
                        "resuming the grid restores page and highlight while retaining NEW");
                    Render("unlocked-resumed");
                    Click("Dream Cell 1");
                    Require(progress.CaptureSnapshot().unlocked.SequenceEqual(before.unlocked) &&
                            progress.CaptureSnapshot().read.SequenceEqual(before.read),
                        "repeated selection leaves unlocks and NEW records unchanged");

                    var debugProgress = new LovePlusDreamGalleryProgress(dreams);
                    ui.Initialize(events, new LovePlusEventGalleryProgress(events), font,
                        _ => { }, () => { }, () => { }, allContentAvailable: true);
                    ui.InitializeDream(dreams, debugProgress, entry =>
                    {
                        played = entry;
                        playRequests++;
                    });
                    ui.ShowDreamGirls();
                    var selected = 0;
                    for (var girl = 0; girl < 3; girl++)
                    {
                        Click("Gallery Girl " + girl);
                        for (var page = 0; page < 3; page++)
                        {
                            VerifyGrid(girl, page, true);
                            for (var cell = 0; cell < (page == 2 ? 2 : 9); cell++)
                            {
                                var beforePlayRequests = playRequests;
                                Click("Dream Cell " + cell);
                                Click("Dream Cell " + cell);
                                Require(playRequests == beforePlayRequests, "repeated highlighting never starts playback");
                                var expected = dreams.Entries(girl)[page * 9 + cell];
                                Require(ui.SelectedDreamEntry == expected && !debugProgress.IsUnlocked(expected),
                                    "debug selection preserves original dream identity without unlocking it");
                                Click("Gallery OK");
                                Require(playRequests == beforePlayRequests + 1 && played == expected && ui.SelectedDreamEntry == expected &&
                                    ui.DreamPageIndex == page && ui.DreamGirl == girl,
                                    "OK dispatches the exact original dream entry and retains navigation state");
                                selected++;
                            }
                            Render("debug-girl" + girl + "-page" + page);
                            var selectedEntry = ui.SelectedDreamEntry;
                            ui.Hide(); ui.ResumeDreamGrid();
                            Require(ui.DreamPageIndex == page && ui.SelectedDreamEntry == selectedEntry,
                                "debug grid preserves page and selection on return");
                            Click("Gallery Next Page");
                        }
                        Click("Gallery Back");
                    }
                    Require(selected == 60 && debugProgress.CaptureSnapshot().unlocked.Length == 0 &&
                            debugProgress.CaptureSnapshot().read.Length == 0,
                        "all sixty debug dreams leave persistent unlocks and read markers unchanged");
                    CheckRetiredDreamInputs();

                    void CheckRetiredDreamInputs()
                    {
                        ui.ShowDreamGirls();
                        var oldGirl = ButtonFor("Gallery Girl 0").onClick;
                        var oldGirlBack = ButtonFor("Gallery Back").onClick;
                        Click("Gallery Girl 0");
                        Click("Dream Cell 0");
                        var retired = new[]
                        {
                            ButtonFor("Dream Cell 1").onClick,
                            ButtonFor("Gallery Next Page").onClick,
                            ButtonFor("Gallery Previous Page").onClick,
                            ButtonFor("Gallery OK").onClick,
                            ButtonFor("Gallery Back").onClick,
                            oldGirl, oldGirlBack
                        };
                        Click("Gallery Back");
                        Click("Gallery Girl 1");
                        Click("Dream Cell 0");
                        var grid = Find("Dream Grid");
                        var selectedEntry = ui.SelectedDreamEntry;
                        var requests = playRequests;
                        foreach (var callback in retired)
                        {
                            callback.Invoke();
                            Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid &&
                                    ui.DreamGirl == 1 && ui.DreamPageIndex == 0 &&
                                    ui.SelectedDreamEntry == selectedEntry &&
                                    ReferenceEquals(Find("Dream Grid"), grid) && playRequests == requests &&
                                    debugProgress.CaptureSnapshot().unlocked.Length == 0 &&
                                    debugProgress.CaptureSnapshot().read.Length == 0,
                                "retired dream controls cannot change the successor heroine's grid or progress");
                        }
                        var hiddenConfirm = ButtonFor("Gallery OK").onClick;
                        ui.Hide();
                        hiddenConfirm.Invoke();
                        Require(!ui.IsVisible && playRequests == requests,
                            "hidden dream confirmation cannot request playback");
                        ui.ResumeDreamGrid();
                        hiddenConfirm.Invoke();
                        Require(playRequests == requests && ui.SelectedDreamEntry == selectedEntry,
                            "retired dream confirmation stays invalid after resume");
                        Render("retired-inputs");
                    }
                }
                Debug.Log("LOVEPLUS_DREAM_GALLERY_UI_OK: " + output);

                Transform Find(string name) => root.GetComponentsInChildren<Transform>(true).Single(node => node.name == name);
                Button ButtonFor(string name) => Find(name).GetComponentInChildren<Button>(true);
                void Click(string name)
                {
                    ui.AdvanceCategoryMenu(1);
                    var button = ButtonFor(name);
                    Require(button != null && button.IsActive() && button.IsInteractable(), "clickable " + name);
                    button.onClick.Invoke();
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceGalleryHeader(1);
                }
                void VerifyGrid(int girl, int page, bool debug)
                {
                    Require(ui.DreamPageIndex == page, "expected page is visible");
                    Require(!Find("Gallery OK").gameObject.activeSelf, "new page starts without confirmation");
                    var cells = root.GetComponentsInChildren<Transform>().Where(node => node.name.StartsWith("Dream Cell ", StringComparison.Ordinal)).ToArray();
                    Require(cells.Length == (page == 2 ? 2 : 9), "last page omits its seven nonexistent entries");
                    for (var cell = 0; cell < cells.Length; cell++)
                    {
                        var frame = Find("Dream Cell " + cell);
                        var expected = debug ? dreams.Entries(girl)[page * 9 + cell].ResourcePath :
                            "LovePlusDemo/UI/Gallery/Dream/" + new[] { "Manaka", "Rinko", "Nene" }[girl] +
                            "/Tm_Blind_Dream01_" + (cell % 3 * 3 + cell / 3 + 1).ToString("00");
                        if (debug) expected = expected.Replace("/Gallery/", "/Gallery/Thumbnails/");
                        Require(frame.Find("Dream Thumbnail").GetComponent<RawImage>().texture == LovePlus.Content.LovePlusResources.Load<Texture2D>(expected),
                            "full-resolution crop identity matches entry; locked puzzle pieces preserve native order");
                    }
                    Require(Find("Gallery Next Page").Find("Arrow").GetComponent<LovePlusGalleryArrowGraphic>().PointsRight &&
                        !Find("Gallery Previous Page").Find("Arrow").GetComponent<LovePlusGalleryArrowGraphic>().PointsRight,
                        "vector arrows point in the corresponding page direction");
                }
                void Resize(int height)
                {
                    camera.targetTexture = null;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                    target = new RenderTexture(720, height, 24);
                    capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                }
                void Render(string name)
                {
                    if (ui.CurrentPage == LovePlusEventGalleryUi.Page.DreamGrid)
                        Require(Find("Gallery OK").gameObject.activeSelf == (ui.SelectedDreamEntry != null),
                            "confirmation appears only after a visible dream selection");
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    foreach (var button in root.GetComponentsInChildren<Button>())
                    {
                        var corners = new Vector3[4];
                        ((RectTransform)button.transform).GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            var point = camera.WorldToViewportPoint(corner);
                            Require(point.x >= -.001f && point.x <= 1.001f && point.y >= -.001f && point.y <= 1.001f,
                                "touch target fits the screen: " + button.transform.parent.name);
                        }
                    }
                    foreach (var image in root.GetComponentsInChildren<RawImage>())
                        Require(image.texture != null && AssetDatabase.GetAssetPath(image.texture)
                            .StartsWith("Assets/LovePlusContent/LovePlusDemo/UI/Gallery/", StringComparison.Ordinal),
                            "gallery visual uses an original staged asset");
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    Require(capture.GetPixels32().Count(pixel => pixel.g > 40) > target.width * target.height / 2,
                        "gallery renders over the camera background");
                    File.WriteAllBytes(Path.Combine(output, name + "-720x" + target.height + ".png"), capture.EncodeToPNG());
                }
            }
            finally
            {
                LovePlusHighDefinitionUi.SetEnabled(previousHd);
                RenderTexture.active = previousTarget;
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraHost);
                if (target != null) UnityEngine.Object.DestroyImmediate(target);
                if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Dream gallery UI smoke failed: " + message);
        }
    }
}
