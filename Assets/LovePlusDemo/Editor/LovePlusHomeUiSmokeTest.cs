using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusHomeUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            LovePlusLoadingFlowSmokeTest.RunHomeUiFromCommandLine();
        }

        internal static void VerifyTitle(LovePlusDemoBootstrap bootstrap, string output)
        {
            var root = Get<GameObject>(bootstrap, "titleRoot");
            Require(!root.GetComponentsInChildren<Text>(true).Any(text =>
                text.name == "Title Game Version" || text.text.Contains("存档 rev.")),
                "Main menu still contains the debug save/version text.");
            Require(root.GetComponentsInChildren<RectTransform>(true).Any(rect =>
                rect.name == "Native Title copyright"), "Original copyright/footer was removed.");
            Capture(bootstrap, output, "main-menu", () => { });
        }

        internal static void VerifySaveSelect(LovePlusDemoBootstrap bootstrap, string output, int saveCase)
        {
            var root = Get<GameObject>(bootstrap, "saveSelectForegroundRoot").transform;
            var paper = (RectTransform)root.Find("Upper Information Paper");
            var instruction = (RectTransform)root.Find("Original Instruction");
            var information = Get<Text>(bootstrap, "saveSlotInformationText");
            Require(Bounds(instruction).yMin > Bounds(paper).yMax,
                "File-select prompt still occupies the information paper.");
            Action check = () =>
            {
                Require(Bounds(paper).Contains(Bounds(information.rectTransform).min) &&
                    Bounds(paper).Contains(Bounds(information.rectTransform).max),
                    "Save information extends beyond the paper.");
                Require(information.preferredHeight <= information.rectTransform.rect.height + 0.1f,
                    $"Save information clips: preferred={information.preferredHeight}, available={information.rectTransform.rect.height}");
                information.cachedTextGenerator.Populate(information.text,
                    information.GetGenerationSettings(information.rectTransform.rect.size));
                Require(information.cachedTextGenerator.lineCount == (saveCase == 3 ? 1 : 8),
                    "Save information wrapped or dropped a row.");
            };
            if (saveCase == 0)
            {
                // Match the reported long Latin name as well as the default fixture.
                check();
                var previous = information.text;
                try
                {
                    information.text = "数据更新：2026/10/15\n名　　字：Richard Richard\n" +
                        "读　　音：Richard Richard\nH　　N：Richard\n生　　日：1/1\n" +
                        "血　　型：A型\n出　　身：东京都\n经过日数：28日";
                    Capture(bootstrap, output, "file-select", check);
                }
                finally { information.text = previous; }
            }
            else check();
        }

        internal static void VerifyRoom(LovePlusDemoBootstrap bootstrap, string output)
        {
            Require(!LovePlusNavigationInput.AllowsKeyboardBack(RuntimePlatform.Android),
                "Android system Back must not navigate away from gameplay.");
            Require(LovePlusNavigationInput.AllowsKeyboardBack(RuntimePlatform.OSXEditor) &&
                LovePlusNavigationInput.AllowsKeyboardBack(RuntimePlatform.WindowsEditor),
                "Editor Escape navigation must remain available.");
            var topBar = Get<GameObject>(bootstrap, "roomTopBar").transform;
            Require(topBar.Find("Mode") == null, "Duplicate FRIEND label remains below the badge.");
            var friend = topBar.Find("Mode Friend Icon").GetComponent<LovePlusHudBadgeGraphic>();
            Require(friend != null && friend.GetComponentsInChildren<Text>().Single().text == "FRIEND",
                "Friend badge must contain its own single crisp label.");
            var season = topBar.Find("Season Badge").GetComponent<LovePlusHudBadgeGraphic>();
            var previous = season.SeasonIndex;
            try
            {
                for (uint index = 0; index < 4; index++)
                {
                    season.SetSeason(index);
                    Require(season.transform.Find("Season Text").GetComponent<Text>().text == "春夏秋冬"[(int)index].ToString(),
                        "Season glyph does not match the selected season.");
                    var expectedColor = ReadSeasonColor(index);
                    Capture(bootstrap, output, "room-season-" + index, () =>
                    {
                        foreach (var badge in new[] { season, friend })
                        {
                            var mesh = badge.canvasRenderer.GetMesh();
                            Require(mesh != null && mesh.vertexCount > 100,
                                "Badge did not render resolution-independent geometry.");
                            Require(!badge.raycastTarget, "Decorative badge blocks room input.");
                            if (badge == season) Require(mesh.colors32.Contains(expectedColor),
                                "Season redraw changed the original seasonal palette.");
                        }
                    });
                }
            }
            finally { season.SetSeason((uint)previous); }
            Debug.Log("LOVEPLUS_HOME_UI_OK: clean menu; eight save rows; four vector seasons; single FRIEND; 16:9 and tall portrait");
        }

        private static Rect Bounds(RectTransform rect) => new Rect(
            rect.anchoredPosition + rect.rect.min, rect.rect.size);

        private static Color32 ReadSeasonColor(uint index)
        {
            var names = new[] { "spring", "summer", "autumn", "winter" };
            var texture = new Texture2D(2, 2);
            try
            {
                texture.LoadImage(File.ReadAllBytes("Assets/LovePlusContent/LovePlusDemo/UI/ScenarioHud/ClockInfo/" +
                    "main_left_seazon_" + names[index] + ".png"));
                return texture.GetPixels32().Where(pixel => pixel.a == 255)
                    .GroupBy(pixel => pixel).OrderByDescending(group => group.Count()).First().Key;
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        private static void Capture(LovePlusDemoBootstrap bootstrap, string output, string name, Action verify)
        {
            foreach (var height in new[] { 1280, 1592 })
                LovePlusScenarioCapture.Capture(bootstrap, output, name + "-" + height,
                    720, height, verify: verify);
        }

        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
