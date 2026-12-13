using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusEventGalleryUiSmokeTest
    {
        [MenuItem("LovePlus/Verify Event Gallery UI and Renders")]
        public static void RunFromMenu()
        {
            RunFromCommandLine();
            EditorUtility.DisplayDialog("LovePlus", "Event gallery navigation and renders passed.", "OK");
        }

        // Requires graphics; captures the original 3:4 screen and a tall phone.
        public static void RunFromCommandLine()
        {
            LovePlus.Scenario.Editor.EventGalleryProgressSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.EventGalleryReplayContextSmokeTest.RunFromCommandLine();
            RunVisualFromCommandLine();
        }

        public static void RunVisualFromCommandLine()
        {
            var root = new GameObject("Event Gallery Test Canvas", typeof(RectTransform), typeof(Canvas));
            var cameraHost = new GameObject("Event Gallery Test Camera");
                var output = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_EVENT_GALLERY_UI_OUTPUT") ??
                    "Builds/Validation/event-gallery");
            var previousTarget = RenderTexture.active;
            var previousHd = LovePlusHighDefinitionUi.Enabled;
            RenderTexture target = null;
            Texture2D capture = null;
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
                var catalog = LovePlusEventGalleryCatalog.LoadResource();
                var progress = new LovePlusEventGalleryProgress(catalog);
                var ui = root.AddComponent<LovePlusEventGalleryUi>();
                var persisted = 0;
                var exits = 0;
                var listSounds = new List<uint>();
                LovePlusEventGalleryEntry played = null;
                ui.Initialize(catalog, progress,
                    LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    entry => played = entry, () => persisted++, () => exits++, allContentAvailable: false,
                    listSound: listSounds.Add);

                Resize(960);
                ui.ShowHome();
                CheckCategoryEntrance();
                Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home, "home opens");
                Require(ButtonFor("插画画廊").interactable, "illustration gallery opens its own categories");
                Require(!root.GetComponentsInChildren<Transform>(true).Any(node => node.name == "画廊选项"),
                    "removed gallery options are absent");
                CheckCategoryConfirm();
                Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Events, "event gallery button opens categories");
                foreach (var kind in new[] { LovePlusEventGalleryKind.Memory, LovePlusEventGalleryKind.MiniDrama })
                {
                    Click(kind == LovePlusEventGalleryKind.Memory ? "回忆画廊" : "梦境之后的画廊");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls && ui.Kind == kind,
                        "both categories lead to the heroine menu");
                    RequireNativeHeader(kind);
                    for (var girl = 0; girl < 3; girl++)
                    {
                        CheckGirlPress(girl, kind == LovePlusEventGalleryKind.Memory && girl == 0);
                        CheckGirlConfirmation(girl, kind == LovePlusEventGalleryKind.Memory && girl == 0);
                        Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries && ui.Girl == girl,
                            "each heroine opens her own gallery");
                        Require(!root.GetComponentsInChildren<Text>().Any(label => label.text.Contains("尚未解锁")),
                            "empty galleries do not overlay an unlock message");
                        Require(!root.GetComponentsInChildren<Button>().Any(button =>
                                button.transform.parent.name.StartsWith("Gallery Entry ", StringComparison.Ordinal)),
                            "locked entries provide no clickable rows");
                        var soundsBeforeEmpty = listSounds.Count;
                        ui.SelectEntry(0);
                        ui.ConfirmSelection();
                        Require(ui.SelectedEntry == null && played == null && persisted == 0,
                            "an empty or locked gallery cannot select, play or write progress");
                        Require(listSounds.Count == soundsBeforeEmpty, "an empty gallery cannot emit row feedback");
                        Require(!Find("Gallery OK").gameObject.activeSelf, "OK stays hidden without a selection");
                        CheckEntryListBack();
                        Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls, "entries Back returns to heroines");
                    }
                    CheckGirlBack();
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Events, "heroine Back returns to categories");
                }
                Click("Gallery Back");
                Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home, "category Back returns home");
                Click("Gallery Back");
                Require(!ui.IsVisible && exits == 1, "home Back closes gallery exactly once");

                var memories = catalog.Entries(LovePlusEventGalleryKind.Memory, 0).Take(16).ToArray();
                var dramas = catalog.Entries(LovePlusEventGalleryKind.MiniDrama, 1).Take(8).ToArray();
                foreach (var entry in memories.Concat(dramas)) progress.ObserveHistoryId(entry.UnlockHistoryId);
                foreach (var height in new[] { 960, 1600 })
                {
                    Resize(height);
                    ui.ShowHome(); ui.AdvanceCategoryMenu(1); Render("home");
                    Click("事件画廊"); Render("categories");
                    Click("回忆画廊"); Render("memory-heroines");
                    Click("Gallery Girl 0"); Render("memory-list");
                    var scroll = root.GetComponentInChildren<ScrollRect>();
                    Require(scroll.content.rect.height > scroll.viewport.rect.height,
                        "overflowing memories produce a scrollable list");
                    Require(root.GetComponentsInChildren<Text>().Count(label => label.name == "Event Title") == memories.Length,
                        "only the exact unlocked memories are displayed");
                    Require(!Find("Gallery OK").gameObject.activeSelf, "entering a list resets confirmation");
                    var animation = scroll.GetComponent<LovePlusGalleryNewAnimation>();
                    var markerMaterial = animation.Material;
                    Require(markerMaterial.GetVector("_BlackRgb").x == 0, "NEW starts at the authored black endpoint");
                    var overflow = scroll.content.rect.height - scroll.viewport.rect.height;
                    scroll.verticalNormalizedPosition = 1 - 25 / overflow;
                    Render("memory-new-frame0");
                    var frame0 = capture.GetPixels32();
                    animation.Advance(.5f);
                    Require(Mathf.Abs(markerMaterial.GetVector("_BlackRgb").x - 116f / 255f) < .0001f,
                        "NEW reaches the authored RGB peak on frame 30");
                    Render("memory-new-frame30");
                    CheckNewPixels(frame0, scroll.viewport);
                    animation.Advance(10f / 60f);
                    Require(Mathf.Abs(markerMaterial.GetVector("_BlackRgb").x - 72.5f / 255f) < .0001f,
                        "NEW uses the authored Hermite fade back on frame 40");
                    animation.Advance(10f / 60f);
                    Require(markerMaterial.GetVector("_BlackRgb").x < .0001f, "NEW loops at frame 50");
                    scroll.verticalNormalizedPosition = 0;
                    Canvas.ForceUpdateCanvases();
                    Require(Mathf.Abs(scroll.verticalNormalizedPosition) < .01f, "list reaches its final rows");
                    Render("memory-scrolled");
                    var row = Find("Gallery Entry 15");
                    var expectedNew = progress.IsNew(memories[15]);
                    Require(row.Find("New").gameObject.activeSelf == expectedNew, "row NEW matches persistent progress");
                    Require(row.Find("New").GetComponent<RawImage>().material == markerMaterial,
                        "rows use their current list's animated material");
                    CheckCursor(15, selected: false);
                    var before = persisted;
                    var soundsBefore = listSounds.Count;
                    var oldRowClick = ButtonFor("Gallery Entry 15").onClick;
                    Click("Gallery Entry 15");
                    Require(listSounds.Skip(soundsBefore).SequenceEqual(new[] { 0x01000319u }),
                        "a new row emits the original select sound");
                    Require(ui.SelectedEntry == memories[15], "selection keeps original entry identity");
                    Require(!progress.IsNew(memories[15]) && !row.Find("New").gameObject.activeSelf,
                        "selection immediately clears this row's NEW");
                    Require(persisted == before + (expectedNew ? 1 : 0), "NEW dismissal persists only on change");
                    CheckCursor(15, selected: true);
                    Require(Find("Gallery OK").gameObject.activeSelf, "selection reveals OK");
                    Require(progress.IsNew(memories[0]), "selection preserves other NEW markers");
                    Click("Gallery Entry 15");
                    Require(persisted == before + (expectedNew ? 1 : 0), "reselection does not rewrite progress");
                    Require(listSounds.Count == soundsBefore + 1, "the retained footer workflow does not reselect the same row");
                    Click("Gallery Entry 14");
                    CheckCursor(14, selected: true);
                    CheckCursor(15, selected: false);
                    scroll.verticalNormalizedPosition = 1;
                    Canvas.ForceUpdateCanvases();
                    CheckCursor(14, selected: true);
                    CheckCursor(0, selected: false);
                    scroll.verticalNormalizedPosition = 0;
                    Canvas.ForceUpdateCanvases();
                    Click("Gallery Entry 15");
                    Render("memory-selected");
                    played = null;
                    CheckEntryListConfirm(height == 960);
                    Require(listSounds.Skip(soundsBefore).SequenceEqual(new[] { 0x01000319u, 0x01000319u, 0x01000319u, 0x0100031au }),
                        "each change of row plays select and the accepted footer plays one confirm");
                    Require(played == memories[15] && played.Token == catalog.RequireEntry(played.Id).Token,
                        "OK plays the exact selected original script entry");
                    animation.Advance(.5f);
                    ui.Hide();
                    animation.Advance(.1f);
                    Require(Mathf.Abs(markerMaterial.GetVector("_BlackRgb").x - 116f / 255f) < .0001f,
                        "a hidden page stops advancing its animation");
                    ui.ResumeList();
                    oldRowClick.Invoke();
                    Require(listSounds.Count == soundsBefore + 4, "returning and invoking a retired row both stay silent");
                    Require(markerMaterial == null, "rebuilding the list releases the previous material");
                    Require(ui.SelectedEntry == memories[15] && Mathf.Abs(root.GetComponentInChildren<ScrollRect>()
                        .verticalNormalizedPosition) < .01f, "returning from playback restores selection and scroll");
                    CheckCursor(15, selected: true);
                    Render("memory-resumed");
                    Click("Gallery Back"); Click("Gallery Back");
                    Click("梦境之后的画廊"); Render("minidrama-heroines");
                    Click("Gallery Girl 1"); Render("minidrama-list");
                    var miniDramaSoundsBefore = listSounds.Count;
                    Click("Gallery Entry 0");
                    Click("Gallery OK");
                    Require(listSounds.Skip(miniDramaSoundsBefore).SequenceEqual(new[] { 0x01000319u, 0x0100031au }),
                        "the old MiniDrama list shares both original sounds");
                    Require(played == dramas[0] && played.Kind == LovePlusEventGalleryKind.MiniDrama && played.Girl == 1,
                        "mini drama confirmation preserves category and heroine");
                    Render("minidrama-selected");
                    Click("Gallery Back"); Click("Gallery Girl 2"); Render("empty-list");
                }
                foreach (var height in new[] { 960, 1600 })
                {
                    Resize(height);
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    ui.ShowHome(); Click("事件画廊"); Render("hd-categories");
                    Click("梦境之后的画廊"); RequireNativeHeader(LovePlusEventGalleryKind.MiniDrama);
                    Render("hd-after-dream-heroines");
                    Click("Gallery Girl 1"); RequireNativeHeader(LovePlusEventGalleryKind.MiniDrama);
                    Render("hd-after-dream-list");
                    LovePlusHighDefinitionUi.SetEnabled(false);
                }
                var debugProgress = new LovePlusEventGalleryProgress(catalog);
                var debugWrites = 0;
                ui.Initialize(catalog, debugProgress,
                    LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"),
                    entry => played = entry, () => debugWrites++, () => { }, allContentAvailable: true);
                foreach (var kind in new[] { LovePlusEventGalleryKind.Memory, LovePlusEventGalleryKind.MiniDrama })
                {
                    ui.SelectKind(kind);
                    for (var girl = 0; girl < 3; girl++)
                    {
                        ui.SelectGirl(girl);
                        ui.AdvanceEntryListTransition(1);
                        Require(ui.DisplayedEntries.Count == (kind == LovePlusEventGalleryKind.Memory ? 81 : 20),
                            "debug gallery includes every original entry for each heroine");
                        RequireNativeHeader(kind);
                        var last = ui.DisplayedEntries.Last();
                        ui.SelectEntry(ui.DisplayedEntries.Count - 1);
                        played = null;
                        ui.ConfirmSelection();
                        ui.AdvanceEntryListTransition(1);
                        Require(played == last && !debugProgress.IsUnlocked(last) && debugWrites == 0,
                            "debug playback works without unlocking or persisting entries");
                        var hidden = ui.DisplayedEntries.FirstOrDefault(entry => entry.Hidden);
                        if (hidden != null)
                        {
                            ui.SelectEntry(ui.DisplayedEntries.ToList().IndexOf(hidden));
                            ui.ConfirmSelection();
                            ui.AdvanceEntryListTransition(1);
                            Require(played == hidden, "debug gallery can dispatch normally hidden original entries");
                        }
                    }
                }
                ui.SelectKind(LovePlusEventGalleryKind.Memory);
                ui.SelectGirl(2);
                ui.AdvanceEntryListTransition(1);
                Render("debug-all-memory");
                Require(catalog.AllEntries.All(entry => !debugProgress.IsUnlocked(entry)) && debugWrites == 0,
                    "debug browsing and playback leave all real unlock records untouched");
                foreach (var height in new[] { 960, 1600 })
                {
                    Resize(height);
                    CheckLongTitleMotion();
                }
                Debug.Log("LOVEPLUS_EVENT_GALLERY_UI_OK: " + output);

                void CheckLongTitleMotion()
                {
                    ui.SelectKind(LovePlusEventGalleryKind.Memory);
                    ui.SelectGirl(0);
                    ui.AdvanceEntryListTransition(1);
                    var scroll = root.GetComponentInChildren<ScrollRect>();
                    ui.SelectEntry(0);
                    var shortTitle = (RectTransform)Find("Gallery Entry 0").Find("Title Clip/Event Title");
                    ui.AdvanceEntryListTitle(1);
                    Require(shortTitle.anchoredPosition == Vector2.zero, "short titles stay at rest");

                    const int longIndex = 7;
                    var overflow = scroll.content.rect.height - scroll.viewport.rect.height;
                    scroll.verticalNormalizedPosition = 1 - 130 / overflow;
                    Canvas.ForceUpdateCanvases();
                    var longRow = Find("Gallery Entry " + longIndex);
                    var clip = (RectTransform)longRow.Find("Title Clip");
                    var label = clip.Find("Event Title").GetComponent<Text>();
                    var title = label.rectTransform;
                    var oldButton = ButtonFor(longRow.name);
                    var fullTitle = ui.DisplayedEntries[longIndex].Title;
                    var preview = fullTitle.Substring(0, 13) + "…";
                    Require(label.text == preview, "unselected original long title has thirteen characters and an ellipsis");
                    var boundaryEntry = ui.DisplayedEntries.Single(entry => entry.Id == "memory:0:44");
                    var boundaryIndex = ui.DisplayedEntries.ToList().IndexOf(boundaryEntry);
                    var boundaryLabel = Find("Gallery Entry " + boundaryIndex).Find("Title Clip/Event Title").GetComponent<Text>();
                    Require(boundaryEntry.Title.Length == 14 && boundaryLabel.text == boundaryEntry.Title,
                        "fourteen-character titles keep their original text");
                    Render("long-title-preview");
                    var previewPixels = capture.GetPixels32();
                    label.text = preview.Substring(0, preview.Length - 1);
                    Render("long-title-preview-control");
                    var prefixPixels = capture.GetPixels32();
                    label.text = preview;
                    var previewCorners = new Vector3[4];
                    clip.GetWorldCorners(previewCorners);
                    var min = camera.WorldToScreenPoint(previewCorners[0]);
                    var max = camera.WorldToScreenPoint(previewCorners[2]);
                    var dots = 0;
                    for (var y = Mathf.CeilToInt(min.y); y < Mathf.FloorToInt(max.y); y++)
                    for (var x = Mathf.CeilToInt(Mathf.Lerp(min.x, max.x, .67f)); x < Mathf.FloorToInt(max.x); x++)
                    {
                        var pixel = y * target.width + x;
                        if (previewPixels[pixel].g + 20 < prefixPixels[pixel].g) dots++;
                    }
                    Require(dots > 4, "the ellipsis draws visible ink near the right edge of the phone title clip");

                    ui.SelectEntry(longIndex);
                    Require(label.text == fullTitle && title.localScale == Vector3.one, "selection restores the full title");
                    var origin = title.anchoredPosition.x;
                    var unit = clip.rect.width / 176;
                    var limit = label.text.Length * 13;
                    Require(limit >= 176, "long-title regression uses an actual original gallery entry");
                    void Step(int frames)
                    {
                        for (var i = 0; i < frames; i++) ui.AdvanceEntryListTitle(1 / 60f);
                    }
                    void CheckOffset(int offset)
                    {
                        Require(Mathf.Abs(title.anchoredPosition.x - (origin - offset * unit)) < .01f,
                            "original title offset differs at " + offset);
                    }

                    Render("long-title-initial");
                    var before = capture.GetPixels32();
                    Step(44);
                    CheckOffset(44);
                    Render("long-title-scrolling");
                    var after = capture.GetPixels32();
                    var corners = new Vector3[4];
                    clip.GetWorldCorners(corners);
                    var points = corners.Select(camera.WorldToViewportPoint).ToArray();
                    var x0 = Mathf.FloorToInt(points.Min(point => point.x) * target.width) - 1;
                    var x1 = Mathf.CeilToInt(points.Max(point => point.x) * target.width) + 1;
                    var y0 = Mathf.FloorToInt(points.Min(point => point.y) * target.height) - 1;
                    var y1 = Mathf.CeilToInt(points.Max(point => point.y) * target.height) + 1;
                    var inside = 0;
                    for (var i = 0; i < before.Length; i++)
                    {
                        if (before[i].Equals(after[i])) continue;
                        var x = i % target.width;
                        var y = i / target.width;
                        Require(x >= x0 && x <= x1 && y >= y0 && y <= y1,
                            "title motion drew outside its original clip");
                        inside++;
                    }
                    Require(inside > 20, "long title has visible motion within the row");
                    Step(limit - 44);
                    CheckOffset(limit);
                    Step(1);
                    CheckOffset(-176);
                    Step(1);
                    CheckOffset(-175);

                    ui.SelectEntry(0);
                    Require(label.text == preview && title.anchoredPosition == Vector2.zero,
                        "selecting another row restores the title preview");
                    ui.SelectEntry(longIndex);
                    CheckOffset(0);
                    scroll.verticalNormalizedPosition = 1 - 162 / overflow;
                    Canvas.ForceUpdateCanvases();
                    Step(1);
                    CheckOffset(1);
                    ui.Back();
                    Step(1);
                    CheckOffset(2);
                    ui.Hide();
                    oldButton.onClick.Invoke();
                    Step(1);
                    Require(!ui.IsVisible && title.anchoredPosition == Vector2.zero && label.text == preview,
                        "hiding the list restores the preview and retires its old input");
                    Debug.Log("LOVEPLUS_GALLERY_LONG_TITLE_OK: " + target.height + " changed pixels=" + inside);
                }

                // Native432b4c/3197a8 bind mode0 to01 and mode1 to02. The
                // portable name MiniDrama/minidrama is retained for saved IDs.
                void RequireNativeHeader(LovePlusEventGalleryKind kind)
                {
                    var bar = Find("Gallery Header").GetComponent<LovePlusTitleBar>();
                    var expected = kind == LovePlusEventGalleryKind.Memory ? "告白前的回忆" : "梦境之后";
                    Require(bar != null && bar.Label != null && bar.TitleImage == null && bar.Label.text == expected,
                        "gallery uses live headings for its actual native mode, independent of the historical enum name");
                    Require(bar.Label.fontSize == 12 && ((Color32)bar.Label.color).Equals(new Color32(50, 52, 52, 255)) &&
                        bar.Label.rectTransform.anchoredPosition == Vector2.zero && bar.Label.alignByGeometry,
                        "gallery headings use 12-point dark gray text centered on the white face");
                }

                Transform Find(string name) => root.GetComponentsInChildren<Transform>(true)
                    .Single(node => node.name == name);

                Button ButtonFor(string parent) => Find(parent).GetComponentInChildren<Button>(true);

                void Click(string parent)
                {
                    ui.AdvanceCategoryMenu(1);
                    var button = ButtonFor(parent);
                    Require(button != null && button.IsActive() && button.IsInteractable(), "clickable " + parent);
                    button.onClick.Invoke();
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceGirlExit(1);
                    ui.AdvanceEntryListTransition(1);
                    ui.AdvanceGalleryHeader(1);
                }

                void CheckCategoryEntrance()
                {
                    var beforeSounds = listSounds.Count;
                    var button = ButtonFor("事件画廊");
                    var visual = (RectTransform)Find("事件画廊").Find("Nul_Btn_Set");
                    Require(!button.IsInteractable() && visual.localScale.x == 0 && ui.CategoryTransitionActive,
                        "category opens with the authored collapsed pose");
                    button.onClick.Invoke();
                    ui.AdvanceCategoryMenu(6 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home && !button.IsInteractable() &&
                        visual.localScale.x > 0 && visual.localScale.x < 1, "category entrance advances before accepting input");
                    ui.AdvanceCategoryMenu(7 / 60f);
                    Require(button.IsInteractable() && visual.localScale.x == 1, "category enters its ready pose");
                    Require(listSounds.Count == beforeSounds, "category entrance and rejected input stay silent");
                }

                void CheckCategoryConfirm()
                {
                    var beforeSounds = listSounds.Count;
                    var button = ButtonFor("事件画廊");
                    var other = ButtonFor("插画画廊");
                    var back = ButtonFor("Gallery Back");
                    var visual = (RectTransform)Find("事件画廊").Find("Nul_Btn_Set");
                    var otherVisual = (RectTransform)Find("插画画廊").Find("Nul_Btn_Set");
                    var glow = visual.Find("common_flameON_R").gameObject;
                    var touch = new PointerEventData(null) { pointerId = 22, button = PointerEventData.InputButton.Left };
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerDownHandler);
                    Require(visual.anchoredPosition == new Vector2(2, -2) && glow.activeSelf,
                        "the category press applies its original offset and glow");
                    Render("category-pressed");
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerExitHandler);
                    Require(visual.anchoredPosition == Vector2.zero && !glow.activeSelf, "drag out clears the press");
                    Require(listSounds.Count == beforeSounds, "press and drag out do not confirm a category");
                    button.onClick.Invoke();
                    other.onClick.Invoke();
                    back.onClick.Invoke();
                    ui.AdvanceCategoryMenu(6 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Home && !button.IsInteractable() &&
                        !other.IsInteractable() && !back.IsInteractable() && visual.localScale.x < 1 &&
                        visual.localScale.x == otherVisual.localScale.x,
                        "confirm collapses every category without an early or duplicate navigation");
                    Render("category-closing");
                    ui.AdvanceCategoryMenu(7 / 60f);
                    button.onClick.Invoke();
                    back.onClick.Invoke();
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Events, "retired controls cannot leave the target category");
                    Require(listSounds.Skip(beforeSounds).SequenceEqual(new[] { 0x0100031au }),
                        "accepted category confirms once, repeated and retired controls stay silent");
                    ui.AdvanceCategoryMenu(1);
                    ui.AdvanceGalleryHeader(1);
                }

                void CheckGirlConfirmation(int girl, bool capture)
                {
                    var beforeSounds = listSounds.Count;
                    var selected = ButtonFor("Gallery Girl " + girl);
                    var other = ButtonFor("Gallery Girl " + ((girl + 1) % 3));
                    var back = ButtonFor("Gallery Back");
                    var row = (RectTransform)selected.transform.parent;
                    var header = (RectTransform)Find("Gallery Header");
                    ui.AdvanceGalleryHeader(1);
                    var rest = header.anchoredPosition;
                    selected.onClick.Invoke();
                    Require(!selected.IsInteractable() && !other.IsInteractable() && !back.IsInteractable() &&
                        header.gameObject.activeSelf && header.anchoredPosition == rest,
                        "confirmation locks input and starts the plate exit from rest");
                    ui.AdvanceGalleryHeader(1 / 60f);
                    Require(header.gameObject.activeSelf &&
                        Mathf.Abs(header.anchoredPosition.y - rest.y - 50 * Mathf.Sin(Mathf.PI / 4)) < .01f,
                        "title plate is still active at its first upward step");
                    ui.AdvanceGalleryHeader(1 / 60f);
                    Require(!header.gameObject.activeSelf && ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls,
                        "the plate retires independently before the heroine exit completes");
                    other.onClick.Invoke();
                    back.onClick.Invoke();
                    ui.Back();
                    ui.AdvanceGirlExit(2 / 60f);
                    if (capture) Render("heroine-confirm-slide");
                    ui.AdvanceGirlExit(3 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls &&
                        Mathf.Abs(row.anchoredPosition.x - 300 * Mathf.Sin(Mathf.PI / 4)) < .01f,
                        "confirmation moves the outer pane right along the original curve");
                    ui.AdvanceGirlExit(44 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls && row.anchoredPosition.x == 300,
                        "finished slide cannot bypass the selected clip");
                    ui.AdvanceGirlExit(2 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries && ui.Girl == girl,
                        "selected clip completion opens exactly the first chosen list");
                    selected.onClick.Invoke();
                    back.onClick.Invoke();
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries && ui.Girl == girl,
                        "retired girl and back callbacks cannot navigate the new page");
                    Require(listSounds.Skip(beforeSounds).SequenceEqual(new[] { 0x0100031au }),
                        "accepted heroine confirms once, repeated and retired controls stay silent");
                    var panel = (RectTransform)Find("Gallery List Motion");
                    var list = root.GetComponentInChildren<ScrollRect>();
                    var incoming = (RectTransform)Find("Gallery Header");
                    Require(incoming.gameObject.activeSelf && incoming.anchoredPosition == rest + Vector2.up * 50,
                        "the successor title starts above the list");
                    ui.AdvanceGalleryHeader(1 / 60f);
                    Require(Mathf.Abs(incoming.anchoredPosition.y - rest.y -
                        50 * (1 - Mathf.Sin(Mathf.PI / 4))) < .01f, "title entrance follows its own sine curve");
                    ui.AdvanceGalleryHeader(1 / 60f);
                    Require(incoming.anchoredPosition == rest && ui.EntryListTransitionActive,
                        "the plate arrives before the independently gated list");
                    Require(ui.EntryListTransitionActive && panel.anchoredPosition.x == 300 &&
                        !list.enabled && !ButtonFor("Gallery Back").IsInteractable(), "list starts offscreen with inputs disabled");
                    ui.Back();
                    ui.AdvanceEntryListTransition(5 / 60f);
                    Require(ui.EntryListTransitionActive && Mathf.Abs(panel.anchoredPosition.x -
                        300 * (1 - Mathf.Sin(Mathf.PI / 4))) < .01f, "list enters from the right on the original curve");
                    if (capture) Render("entries-enter");
                    ui.AdvanceEntryListTransition(6 / 60f);
                    Require(!ui.EntryListTransitionActive && panel.anchoredPosition == Vector2.zero &&
                        list.enabled && ButtonFor("Gallery Back").IsInteractable(), "arrival enables the whole list");
                }

                void CheckEntryListConfirm(bool capture)
                {
                    var panel = (RectTransform)Find("Gallery List Motion");
                    var ok = ButtonFor("Gallery OK");
                    ok.onClick.Invoke();
                    ok.onClick.Invoke();
                    ui.Back();
                    ui.AdvanceEntryListTransition(2 / 60f);
                    Require(ui.EntryListTransitionActive && played == null && !ok.IsInteractable() &&
                        panel.anchoredPosition.x > 0, "confirm moves right and locks other inputs before playback");
                    CheckCursor(15, selected: false);
                    if (capture) Render("entries-confirm");
                    ui.AdvanceEntryListTransition(7 / 60f);
                    Require(played == null, "the ninth step does not launch");
                    ui.AdvanceEntryListTransition(2 / 60f);
                    Require(!ui.EntryListTransitionActive, "confirmation completes at the slide boundary");
                }

                void CheckCursor(int index, bool selected)
                {
                    var row = Find("Gallery Entry " + index);
                    var plate = row.Find("Pic_iconPlt01").GetComponent<Image>();
                    var gloss = row.Find("Pic_iconGlos01").GetComponent<Image>();
                    var shadow = row.Find("Pic_iconSdw01").GetComponent<Image>();
                    Require(plate.gameObject.activeSelf && plate.sprite.texture.name == "Gal_iconPlt" &&
                        gloss.gameObject.activeSelf == selected && gloss.sprite.texture.name == "Gal_iconPlt2",
                        "the cursor toggles only the original gloss over the base plate");
                    Require(!shadow.gameObject.activeSelf && shadow.color.a == 0 &&
                        shadow.sprite.texture.name == (selected ? "Gal_iconSdw" : "Gal_iconPlt2"),
                        "the original material pattern swaps without enabling the hidden shadow");
                    Require(!plate.raycastTarget && !gloss.raycastTarget && !shadow.raycastTarget,
                        "cursor pictures leave input with the original row button");
                }

                void CheckEntryListBack()
                {
                    var oldBack = ButtonFor("Gallery Back");
                    var panel = (RectTransform)Find("Gallery List Motion");
                    ui.Back();
                    ui.AdvanceEntryListTransition(5 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Entries &&
                        Mathf.Abs(panel.anchoredPosition.x + 300 * Mathf.Sin(Mathf.PI / 4)) < .01f,
                        "Back waits in the list as it exits left");
                    ui.AdvanceEntryListTransition(6 / 60f);
                    oldBack.onClick.Invoke();
                    Require(!ui.EntryListTransitionActive, "retired Back cannot start another list transition");
                }

                void CheckGirlBack()
                {
                    var selected = ButtonFor("Gallery Girl 0");
                    var row = (RectTransform)selected.transform.parent;
                    ui.Back();
                    selected.onClick.Invoke();
                    ui.AdvanceGirlExit(5 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls &&
                        Mathf.Abs(row.anchoredPosition.x + 300 * Mathf.Sin(Mathf.PI / 4)) < .01f,
                        "platform Back moves the pane left and blocks selection");
                    ui.AdvanceGirlExit(6 / 60f);
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Events, "Back only waits for the slide");
                }

                void CheckGirlPress(int girl, bool capturePressed)
                {
                    var node = Find("Gallery Girl " + girl);
                    var visual = (RectTransform)node.Find("Nul_M_Sel_Btn");
                    var line = visual.Find("Tel_Btn01_Line_0").gameObject;
                    var button = ButtonFor(node.name);
                    var animation = button.GetComponent<LovePlusGalleryButtonVisual>();
                    var touch = new PointerEventData(null) { pointerId = 17, button = PointerEventData.InputButton.Left };
                    var other = new PointerEventData(null) { pointerId = 18, button = PointerEventData.InputButton.Left };
                    var hitPosition = ((RectTransform)button.transform).anchoredPosition;
                    Require(visual.anchoredPosition == Vector2.zero && !line.activeSelf, "girl starts at rest");
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerDownHandler);
                    Require(visual.anchoredPosition == new Vector2(2, -2) && line.activeSelf,
                        "girl press plays authored translation and line visibility");
                    if (capturePressed) Render("heroine-pressed");
                    animation.Advance(.5f);
                    ExecuteEvents.Execute(button.gameObject, other, ExecuteEvents.pointerUpHandler);
                    Require(visual.anchoredPosition == new Vector2(2, -2) && line.activeSelf,
                        "hold pose survives the press act and a different pointer");
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerExitHandler);
                    Require(visual.anchoredPosition == Vector2.zero && !line.activeSelf, "drag exit clears the press pose");
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerDownHandler);
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerUpHandler);
                    Require(visual.anchoredPosition == Vector2.zero && !line.activeSelf, "release clears the press pose");
                    button.interactable = false;
                    ExecuteEvents.Execute(button.gameObject, touch, ExecuteEvents.pointerDownHandler);
                    button.interactable = true;
                    Require(visual.anchoredPosition == Vector2.zero && !line.activeSelf,
                        "disabled girl button ignores the press");
                    Require(ui.CurrentPage == LovePlusEventGalleryUi.Page.Girls &&
                        ((RectTransform)button.transform).anchoredPosition == hitPosition,
                        "press feedback leaves navigation and the hit region untouched");
                }

                void Resize(int height)
                {
                    camera.targetTexture = null;
                    if (RenderTexture.active == target) RenderTexture.active = previousTarget;
                    if (target != null) UnityEngine.Object.DestroyImmediate(target);
                    if (capture != null) UnityEngine.Object.DestroyImmediate(capture);
                    target = new RenderTexture(720, height, 24);
                    capture = new Texture2D(720, height, TextureFormat.RGB24, false);
                    camera.targetTexture = target;
                    camera.orthographicSize = height / 6f;
                    ((RectTransform)root.transform).sizeDelta = new Vector2(240, height / 3f);
                }

                void CheckNewPixels(Color32[] frame0, RectTransform viewport)
                {
                    var corners = new Vector3[4];
                    viewport.GetWorldCorners(corners);
                    var bottomLeft = camera.WorldToScreenPoint(corners[0]);
                    var topRight = camera.WorldToScreenPoint(corners[2]);
                    var frame30 = capture.GetPixels32();
                    var changed = 0;
                    for (var i = 0; i < frame0.Length; i++)
                    {
                        var before = frame0[i];
                        var after = frame30[i];
                        if (Mathf.Abs(before.r - after.r) + Mathf.Abs(before.g - after.g) +
                            Mathf.Abs(before.b - after.b) < 5) continue;
                        var x = i % target.width;
                        var y = i / target.width;
                        Require(x >= bottomLeft.x - 1 && x <= topRight.x + 1 &&
                            y >= bottomLeft.y - 1 && y <= topRight.y + 1,
                            "the NEW shader respects list clipping");
                        changed++;
                    }
                    Require(changed > 50, "the authored color track changes visible NEW pixels");
                    Debug.Log("LOVEPLUS_GALLERY_NEW_PIXELS_OK: height=" + target.height + " changed=" + changed);
                }

                void Render(string name)
                {
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases();
                    foreach (var button in root.GetComponentsInChildren<Button>())
                    {
                        if (button.IsInteractable() &&
                            !button.transform.parent.name.StartsWith("Gallery Entry ", StringComparison.Ordinal))
                        {
                            var corners = new Vector3[4];
                            ((RectTransform)button.transform).GetWorldCorners(corners);
                            foreach (var corner in corners)
                            {
                                var point = camera.WorldToViewportPoint(corner);
                                Require(point.x >= -.001f && point.x <= 1.001f && point.y >= -.001f && point.y <= 1.001f,
                                    "menu and footer touch target fits the screen: " + button.transform.parent.name);
                            }
                        }
                    }
                    var list = root.GetComponentInChildren<ScrollRect>();
                    if (list != null)
                    {
                        var frame = (RectTransform)Find("List Frame");
                        var corners = new Vector3[4];
                        list.viewport.GetWorldCorners(corners);
                        Require(corners.All(corner => frame.rect.Contains(frame.InverseTransformPoint(corner))),
                            "the entire list viewport stays inside the redrawn panel");
                        if (target.height == 1600)
                            Require(list.viewport.rect.height >= 10 * 32, "tall phones show at least ten full rows");
                        foreach (var label in root.GetComponentsInChildren<Text>().Where(label => label.name == "Event Title"))
                        {
                            var vertices = label.cachedTextGenerator.verts.Take(label.cachedTextGenerator.vertexCount - 4).ToArray();
                            if (vertices.Length == 0) continue;
                            var centerY = (vertices.Min(vertex => vertex.position.y) + vertices.Max(vertex => vertex.position.y)) / 2;
                            Require(Mathf.Abs(centerY / label.pixelsPerUnit) < 1,
                                "visible title glyphs are vertically centered: " + label.text);
                        }
                    }
                    foreach (var image in root.GetComponentsInChildren<RawImage>())
                    {
                        Require(image.texture != null && AssetDatabase.GetAssetPath(image.texture)
                            .StartsWith("Assets/LovePlusContent/LovePlusDemo/UI/Gallery/", StringComparison.Ordinal),
                            "gallery visual uses a staged original resource");
                    }
                    camera.Render();
                    RenderTexture.active = target;
                    capture.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    capture.Apply();
                    Require(capture.GetPixels32().Count(pixel => pixel.g > 40) > target.width * target.height / 2,
                        "gallery canvas renders over the camera background");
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
            if (!condition) throw new InvalidOperationException("Event gallery UI smoke failed: " + message);
        }
    }
}
