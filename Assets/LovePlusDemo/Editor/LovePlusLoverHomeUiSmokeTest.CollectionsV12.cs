using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testCollectionsV12, collectionsLoaded, collectionsPrepared, collectionsFavoriteEdited;
        private static int collectionsStep, collectionsFilter, collectionsFilterStep;
        private static double collectionsReadyAt;
        private static LovePlusPhotoAlbum collectionsAlbum;
        private static string collectionsEditedId;

        public static void RunCollectionsV12FromCommandLine()
        {
            Run(false); testCollectionsV12 = true; collectionsLoaded = false;
            collectionsPrepared = false; collectionsFavoriteEdited = false;
            collectionsStep = 0; collectionsFilter = 1; collectionsFilterStep = 0; collectionsReadyAt = 0;
        }
        private static void PrepareCollectionsV12(LovePlusPersistentSession persistent)
        {
            var now = DateTime.Now;
            var inventory = persistent.Progression.LoverMode.Inventory;
            var stock = new LovePlusLoverSharedStock(persistent.ScenarioState, inventory);
            foreach (var item in new[] { 0, 14, 20, 21, 28, 41 }) stock.Acquire(0, item, now);
            stock.Acquire(1, 0, now); stock.Acquire(2, 0, now);
            foreach (var item in new[] { 1, 130, 289 }) inventory.RecordPurchase(item, now.Year, now.Month, now.Day);
            Require((bool)Call("TrySavePersistentSession", "v12-independent-collection-fixture"), "Collection fixture save failed.");
            var root = Get<string>("gallerySaveRoot");
            Require(Path.GetFullPath(root).StartsWith(output + Path.DirectorySeparatorChar, StringComparison.Ordinal), "Album fixture must use isolated test storage.");
            collectionsAlbum = new LovePlusPhotoAlbum(Path.Combine(root, "photographs"));
            Require(collectionsAlbum.Read().Count == 0, "Fixture must not reuse an existing album.");
            for (var image = 0; image < 3; image++)
            {
                var texture = new Texture2D(72, 96, TextureFormat.RGB24, false);
                try
                {
                    var pixels = new Color[72 * 96];
                    for (var y = 0; y < 96; y++) for (var x = 0; x < 72; x++)
                        pixels[y * 72 + x] = new Color((x + image * 11) % 72 / 71f, y / 95f, .25f + image * .25f);
                    texture.SetPixels(pixels); texture.Apply();
                    var date = now.AddDays(image == 0 ? 0 : image == 1 ? -3 : -40);
                    var record = collectionsAlbum.Save(texture.EncodeToPNG(), date, 0, 72, 96,
                        "Explicit synthetic v1.2 album UI fixture; not a gameplay photograph", image == 0 ? 14 : -1, 42);
                    if (image == 0) collectionsEditedId = record.id;
                }
                finally { UnityEngine.Object.Destroy(texture); }
            }
        }
        private static bool ClickCollection(GameObject panel, string key)
        {
            Require(panel != null && panel.activeInHierarchy, "Collection panel absent: " + key);
            var candidates = panel.GetComponentsInChildren<Button>().Where(button => button.name == key || button.transform.parent.name == key).ToArray();
            Require(candidates.Length == 1, "Missing/ambiguous collection control: " + key);
            return TryClick(candidates[0]);
        }
        private static int CollectionPhotoCount(GameObject panel)
            => panel.GetComponentsInChildren<Button>().Count(button => button.name.StartsWith("Album Photo "));
        private static void TickCollectionsV12(LovePlusPersistentSession persistent)
        {
            if (EditorApplication.timeSinceStartup < collectionsReadyAt) return;
            var home = Get<GameObject>("loverHomeRoot");
            if (!collectionsLoaded && (home == null || !home.activeInHierarchy))
            {
                if (Get<bool>("titleLoading")) return;
                collectionsLoaded = true; Call("StartOrContinueStory", true, true);
                collectionsReadyAt = EditorApplication.timeSinceStartup + .7; return;
            }
            var panel = Get<GameObject>("loverInventoryRoot");
            bool Click(string key) => ClickCollection(panel, key);
            void Next() { collectionsStep++; collectionsReadyAt = EditorApplication.timeSinceStartup + .25; Debug.Log("COLLECTIONS_V12_STEP " + collectionsStep); }
            switch (collectionsStep)
            {
                case 0:
                    Require(home?.activeInHierarchy == true, "Collection fixture did not reach Home.");
                    if (!collectionsPrepared) { PrepareCollectionsV12(persistent); collectionsPrepared = true; }
                    if (!ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(value => value.name == "Room Icon btn07"))) return;
                    Next(); break;
                case 1:
                    CaptureVersion12("v12-todo-collections");
                    if (!ClickCollection(Get<GameObject>("todoRoot"), "Inventory Button")) return;
                    Next(); break;
                case 2:
                    Require(panel.GetComponentsInChildren<Button>().Any(value => value.name.StartsWith("Inventory Gift ")), "Seeded inventory is empty.");
                    CaptureVersion12("v12-inventory-owned");
                    if (!Click("Inventory Tab Next")) return; Next(); break;
                case 3: if (!Click("Inventory Tab Next")) return; Next(); break;
                case 4:
                    CaptureVersion12("v12-inventory-camera-parts");
                    if (!Click("Inventory Stock 0 0")) return; Next(); break;
                case 5:
                    Require(!panel.GetComponentsInChildren<Text>().Any(value => value.text.Contains("取得日期")), "Non-original acquisition date reappeared.");
                    CaptureVersion12("v12-inventory-detail");
                    if (!Click("关闭")) return; Next(); break;
                case 6: Call("ShowCameraEquipment"); Next(); break;
                case 7: Next(); break;
                case 8:
                    Require(!panel.GetComponentsInChildren<Button>().Single(value => value.name == "Camera Equipment 3").IsInteractable(), "Card must auto-select.");
                    CaptureVersion12("v12-camera-equipment");
                    if (!Click("Camera Equipment 0")) return; Next(); break;
                case 9: if (!Click("Camera Choice 41")) return; Next(); break;
                case 10: if (!Click("Camera Equipment 1")) return; Next(); break;
                case 11: if (!Click("Camera Choice 20")) return; Next(); break;
                case 12: if (!Click("Camera Equipment Statistics")) return; Next(); break;
                case 13:
                    Require(panel.GetComponentsInChildren<Text>().Count(value => value.name.StartsWith("Camera Statistic ")) == 6, "Camera statistics incomplete.");
                    CaptureVersion12("v12-camera-statistics");
                    if (!Click("返回")) return; Next(); break;
                case 14: if (!Click("Camera Equipment Save")) return; Next(); break;
                case 15:
                    Require(persistent.TryLoad(), "Camera equipment did not reload.");
                    var camera = new LovePlusCameraWork(persistent.ScenarioState);
                    Require(camera.ReadOriginalField(0x0c) == 41 && camera.ReadOriginalField(0x0e) == 20 && camera.ReadOriginalField(0x12) == 28,
                        "Selected body/lens/card did not persist.");
                    if (!Click("Inventory Photo Album")) return; Next(); break;
                case 16:
                    Require(CollectionPhotoCount(panel) == 3, "Album must show three fixture photos.");
                    CaptureVersion12("v12-album-grid");
                    if (!Click("Album Photo 0")) return; Next(); break;
                case 17:
                    Require(Get<Texture2D>("albumFullscreenTexture") != null, "Full-screen photo did not load.");
                    CaptureVersion12("v12-album-fullscreen");
                    if (!Click("关闭")) return; Next(); break;
                case 18:
                    Require(Get<Texture2D>("albumFullscreenTexture") == null, "Full-screen texture leaked after close.");
                    if (!Click("详细信息")) return; Next(); break;
                case 19:
                    panel.GetComponentsInChildren<InputField>().Single().text = "相册UI测试";
                    if (!collectionsFavoriteEdited) { if (!Click("Album Favorite")) return; collectionsFavoriteEdited = true; }
                    CaptureVersion12("v12-album-edit");
                    if (!Click("Album Details Save")) return; Next(); break;
                case 20:
                    var edited = collectionsAlbum.Read().Single(value => value.Record.id == collectionsEditedId).Record;
                    Require(edited.title == "相册UI测试" && edited.favorite, "Photo edit/favorite not persisted.");
                    if (collectionsFilterStep == 0) { if (!Click("Album Search")) return; collectionsFilterStep++; }
                    else if (collectionsFilterStep == 1) { if (!Click("Album Filter " + collectionsFilter)) return; collectionsFilterStep++; }
                    else if (collectionsFilterStep == 2) { CaptureVersion12("v12-album-search-" + collectionsFilter); if (!Click("Album Search Apply")) return; collectionsFilterStep++; }
                    else
                    {
                        Require(CollectionPhotoCount(panel) == new[] { 3, 1, 2, 2, 1 }[collectionsFilter], "Album filter produced wrong rows: " + collectionsFilter);
                        collectionsFilterStep = 0; collectionsFilter++;
                        if (collectionsFilter == 5) { Next(); break; }
                    }
                    collectionsReadyAt = EditorApplication.timeSinceStartup + .25; break;
                case 21: CaptureVersion12("v12-album-favorites"); if (!Click("Album Export All")) return; Next(); break;
                case 22:
                    Require(collectionsAlbum.Read().Count == 3, "Export confirmation changed album.");
                    CaptureVersion12("v12-album-export-confirm");
                    if (!Click("Album Export Cancel")) return; Next(); break;
                case 23: if (!Click("Album Photo 0")) return; Next(); break;
                case 24: if (!Click("关闭")) return; Next(); break;
                case 25: if (!Click("删除照片")) return; Next(); break;
                case 26: CaptureVersion12("v12-album-single-delete-confirm"); if (!Click("Album Delete Cancel")) return; Next(); break;
                case 27:
                    Require(collectionsAlbum.Read().Count == 3, "Cancel deleted a photo.");
                    //Cancel returns to the grid, so reopen the selected photo/actions.
                    if (!Click("Album Photo 0")) return; Next(); break;
                case 28: if (!Click("关闭")) return; Next(); break;
                case 29: if (!Click("删除照片")) return; Next(); break;
                case 30: if (!Click("Album Delete Confirm")) return; Next(); break;
                case 31:
                    Require(collectionsAlbum.Read().Count == 2 && CollectionPhotoCount(panel) == 0, "Single delete or favorite view failed.");
                    if (!Click("Album Delete All")) return; Next(); break;
                case 32: CaptureVersion12("v12-album-all-delete-confirm"); if (!Click("Album Delete Cancel")) return; Next(); break;
                case 33:
                    Require(collectionsAlbum.Read().Count == 2, "Cancel deleted all photos.");
                    if (!Click("Album Delete All")) return; Next(); break;
                case 34: if (!Click("Album Delete Confirm")) return; Next(); break;
                case 35:
                    Require(collectionsAlbum.Read().Count == 0, "Delete all did not clear album.");
                    CaptureVersion12("v12-album-empty");
                    if (!Click("返回物品")) return; Next(); break;
                case 36: if (!Click("返回物品")) return; Next(); break;
                case 37: if (!Click("返回")) return; Next(); break;
                case 38:
                    if (!ClickVersion12Native(home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(value => value.name == "Room Icon btn07"))) return;
                    Next(); break;
                case 39: if (!ClickCollection(Get<GameObject>("todoRoot"), "Camera Button")) return; Next(); break;
                case 40:
                    Require(panel.name == "Camera Equipment", "TODO camera entry did not open equipment.");
                    CaptureVersion12("v12-todo-camera-entry");
                    if (!Click("Camera Equipment Cancel")) return; Next(); break;
                default:
                    Debug.Log("LOVEPLUS_COLLECTIONS_V12_UI_OK: isolated nonempty items, camera save/reload, synthetic album grid/fullscreen/edit/favorite/four filters/delete-confirm/export-confirm; Android export not exercised.");
                    testCollectionsV12 = false; Finish(); break;
            }
        }
    }
}
