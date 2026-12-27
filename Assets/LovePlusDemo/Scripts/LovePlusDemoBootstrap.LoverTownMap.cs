using System;
using System.Linq;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject loverTownMapRoot;
        private LovePlusLoverTownMap loverTownMap;
        private LovePlusFriendMailTextCatalog loverTownMapText;

        private void HideLoverTownMap()
        {
            ClearTownMapSpeech();
            if (loverTownMapRoot != null)
            {
                loverTownMapRoot.SetActive(false);
                if (Application.isPlaying) Destroy(loverTownMapRoot);
                else DestroyImmediate(loverTownMapRoot);
            }
            townMapPresentation = null; townMapView = null; townMapOverlay = null; townMapMarkers.Clear();
            loverTownMapRoot = null;
        }
        private void ShowLoverTownMap()
        {
            HideLoverHome();
            loverTownMap = new LovePlusLoverTownMap(persistentSession.ScenarioState);
            loverTownMapText = LovePlusFriendMailTextCatalog.LoadFromResources();
            ShowLoverTownMapMenu();
        }
        private void ShowLoverTownMapArea(int area, int page)
        {
            HideLoverTownMap();
            loverTownMapRoot = CreateLoverRoomPage("Town Map Places", "地图");
            AddText("Title", loverTownMapRoot.transform, loverTownMapText.Resolve(0x300, area + 2),
                18, Ink, new Vector2(0, 170), new Vector2(230, 40), TextAnchor.MiddleCenter);
            var rows = loverTownMap.OpenArea(area);
            const int size = 4;
            var pages = Math.Max(1, (rows.Count + size - 1) / size);
            page = Math.Max(0, Math.Min(page, pages - 1));
            for (var i = page * size; i < Math.Min(rows.Count, (page + 1) * size); i++)
            {
                var row = rows[i]; var returnPage = page;
                CreateSizedTextButton(loverTownMapRoot.transform,
                    loverTownMapText.Resolve(0x301, row.NameIndex) + (row.IsNew ? "　NEW" : ""),
                    new Vector2(0, 100 - i % size * 48), new Vector2(230, 40), 13,
                    () => ShowLoverTownMapDetail(row, returnPage)).name = "Town Map Place " + row.Spot;
                //The row's cached descriptor has now been requested for display.
                if (loverTownMap.ReadPresentedRow(row))
                    TryPersistBrowsingMutation("town-map-new-viewed");
            }
            var current = page;
            CreateSizedTextButton(loverTownMapRoot.transform, "上一页", new Vector2(-62, -105),
                new Vector2(105, 30), 12, () => ShowLoverTownMapArea(area, current - 1)).interactable = page > 0;
            CreateSizedTextButton(loverTownMapRoot.transform, "下一页", new Vector2(62, -105),
                new Vector2(105, 30), 12, () => ShowLoverTownMapArea(area, current + 1)).interactable = page + 1 < pages;
            AddTownMapReturn("返回地图", () => ShowLoverTownMapViewport(area));
            FitCollectionPage(loverTownMapRoot);
        }
        private void ShowLoverTownMapDetail(LovePlusLoverTownMap.Entry row, int page)
        {
            HideLoverTownMap();
            loverTownMapRoot = CreateLoverRoomPage("Town Map Detail", "地图");
            AddText("Title", loverTownMapRoot.transform, loverTownMapText.Resolve(0x301, row.NameIndex),
                18, Ink, new Vector2(0, 140), new Vector2(235, 70), TextAnchor.MiddleCenter);
            AddText("Area", loverTownMapRoot.transform, loverTownMapText.Resolve(0x300, row.Area + 2),
                14, Ink, new Vector2(0, 70), new Vector2(235, 40), TextAnchor.MiddleCenter);
            var descriptions = LovePlusTownMapInfo.Texts(row.Spot, storyModeSession.LoverCurrentDay?.Date ?? DateTime.Today);
            AddText("History", loverTownMapRoot.transform, TownMapHistoryText(row) +
                "\n\n" + string.Join("\n", descriptions.Select(index => loverTownMapText.Resolve(0x302, index))),
                12, Ink, new Vector2(0, -20), new Vector2(235, 150), TextAnchor.UpperLeft);
            AddTownMapReturn("返回地点", () => ShowLoverTownMapArea(row.Area, page));
            FitCollectionPage(loverTownMapRoot);
        }
        private static string TownMapHistoryText(LovePlusLoverTownMap.Entry row) =>
            !row.HasHistory ? "此存档缺少该地点的历史记录。" : row.IsKnown ? "地点熟悉度：" + row.Level : "尚未了解这个地点。";
        private void AddTownMapReturn(string label, Action action, bool playPress = false)
        {
            var button = LovePlusMyroomBackButton.Create(loverTownMapRoot.transform, uiFont, action, "Town Map Back");
            if (playPress) BindRoomSubmenuPressSound(button);
        }
    }
}
