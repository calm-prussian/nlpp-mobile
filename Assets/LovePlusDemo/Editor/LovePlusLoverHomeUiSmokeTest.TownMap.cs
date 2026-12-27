using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testTownMap;
        private static bool testTownMapPartialHistory;
        private static int townMapStage;
        private static bool townMapLoadedAfterConfession;
        private static double townMapReadyAt;
        private static ScenarioGameState townMapExpected;
        private static string townMapProgression;
        private static readonly HashSet<int> townMapDisplayed = new HashSet<int>();

        public static void RunMapV12FromCommandLine() => RunTownMapFromCommandLine();
        public static void RunTownMapFromCommandLine()
        {
            Run(false); testTownMap = true; townMapStage = 0; townMapDisplayed.Clear();
            townMapLoadedAfterConfession = false; townMapReadyAt = 0;
        }
        public static void RunTownMapPartialHistoryFromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverTownMapSmokeTest.RunFromCommandLine();
            RunTownMapFromCommandLine(); testTownMapPartialHistory = true;
        }
        private static void TickTownMapV12(LovePlusPersistentSession persistent)
        {
            if (UnityEditor.EditorApplication.timeSinceStartup < townMapReadyAt) return;
            if (stage >= 130) { TickTownMap(persistent); return; }
            var home = Get<GameObject>("loverHomeRoot");
            if (home == null || !home.activeInHierarchy)
            {
                if (AdvanceHomeEntryScenario()) return;
                if (!townMapLoadedAfterConfession && !Get<bool>("titleLoading") && Get<GameObject>("titleRoot").activeInHierarchy)
                {
                    townMapLoadedAfterConfession = true;
                    Call("StartOrContinueStory", true, true);
                }
                return;
            }
            var control = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>().Single(value => value.name == "Room Icon btn06");
            if (!ClickVersion12Native(control)) return;
            stage = 130;
            townMapReadyAt = UnityEditor.EditorApplication.timeSinceStartup + 1.2;
        }
        private static bool AdvanceHomeEntryScenario()
        {
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (runtime == null) return false;
            Require(runtime.Status != ScenarioRuntimeStatus.Faulted, "Home entry scenario fault: " + runtime.Error);
            if (runtime.Status == ScenarioRuntimeStatus.Completed || runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                Call("OnScenarioAdvance");
            else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            {
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                    .FirstOrDefault(candidate => candidate.name == "Scenario Choice 1" && candidate.IsInteractable());
                if (button != null) TryClick(button);
            }
            return true;
        }
        private static void InitializeTownMapFixture(LovePlusPersistentSession persistent)
        {
            foreach (var spot in new[] { 1, 7 })
            {
                var index = LovePlusFriendSpotHistoryTable.SpotIndices[spot];
                persistent.ScenarioState.WriteNativeValue(0xa5f60100u + (uint)index,
                    LovePlusFriendSpotHistory.ReadRecord(persistent.ScenarioState, index) | 8u);
            }
            if (testTownMapPartialHistory)
            {
                var snapshot = persistent.ScenarioState.CaptureSnapshot();
                var missing = 0xa5f60100u + (uint)LovePlusFriendSpotHistoryTable.SpotIndices[7];
                snapshot.native_values = snapshot.native_values.Where(row => row.id != missing).ToArray();
                persistent.ScenarioState.RestoreSnapshot(snapshot);
            }
        }
        internal static void VerifyTownMapRender(GameObject panel)
        {
            var map = panel.GetComponentInChildren<LovePlusTownMapPresentation>();
            Require(map != null && map.IsReady, "Original3D map did not initialize.");
            var camera = (Camera)typeof(LovePlusTownMapPresentation).GetField("cameraOwner", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(map);
            var scene = (GameObject)typeof(LovePlusTownMapPresentation).GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(map);
            Require(scene.GetComponentsInChildren<MeshFilter>().Sum(value => value.sharedMesh.vertexCount) > 100,
                "Map is not displaying original geometry.");
            camera.Render();
            var target = camera.targetTexture; var old = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target; image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); image.Apply();
                Require(image.GetPixels32().Distinct().Take(16).Count() >= 16, "Map render is empty or a flat placeholder.");
            }
            finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(image); }
        }
        private static void TickTownMap(LovePlusPersistentSession persistent)
        {
            if (Get<LovePlusScreenTransition>("townMapTransition")?.IsRunning == true) return;
            var panel = Get<GameObject>("loverTownMapRoot");
            if (panel != null && LovePlusMenuSlide.IsPlaying(panel.transform)) return;
            if (townMapStage >= 15)
            {
                if (Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true) return;
                Capture("town-map-home-return");
                Debug.Log("LOVEPLUS_TOWN_MAP_GRAPHICS_OK: original mesh render, actual double-click, 4 filters, place list and anchored information, voice UI; only visible NEW flags persisted.");
                if (testTownMapPartialHistory) Debug.Log("LOVEPLUS_TOWN_MAP_PARTIAL_GRAPHICS_OK: missing spot7 remains absent across browsing, save/reload and Home return.");
                Finish(); return;
            }
            var map = panel?.GetComponent<LovePlusTownMapView>();
            if (map != null && typeof(LovePlusTownMapView).GetField("filterChange", Private).GetValue(map) != null) return;
            Require(panel != null && panel.activeInHierarchy, "Town map is not visible.");
            foreach (var button in panel.GetComponentsInChildren<Button>())
                foreach (var prefix in new[] { "Town Map Marker ", "Town Map Place " })
                    if (button.name.StartsWith(prefix) && int.TryParse(button.name.Substring(prefix.Length), out var spot)) townMapDisplayed.Add(spot);
            bool ClickNamed(string name)
            {
                var button = panel.GetComponentsInChildren<Button>().SingleOrDefault(value => value.name == name);
                Require(button != null && button.IsInteractable(), "Missing map button: " + name);
                return TryClick(button);
            }
            switch (townMapStage)
            {
                case 0:
                    townMapExpected = ScenarioGameState.FromSnapshot(persistent.ScenarioState.CaptureSnapshot());
                    townMapProgression = JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                        persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode).progression);
                    Capture("town-map-menu");
                    if (!ClickNamed("Town Map Browse")) return;
                    break;
                case 1:
                    VerifyTownMapRender(panel); VerifyTownMapLabels(panel); Capture("town-map-original-overview");
                    if (!ClickNamed("Town Map Area 0") || !ClickNamed("Town Map Area 0")) return;
                    break;
                case 2:
                    Require(panel.name == "Town Map Region", "Double-click did not enter region.");
                    VerifyTownMapRender(panel); VerifyTownMapLabels(panel); Capture("town-map-original-region");
                    if (!ClickNamed("Town Map Filter")) return; //ALL=>NPC
                    break;
                case 3:
                    Require(Get<int>("townMapFilter") == 1, "NPC filter order differs.");
                    if (!ClickNamed("Town Map Filter")) return; //NPC=>OFF
                    break;
                case 4:
                    Require(Get<int>("townMapFilter") == 2 && !panel.GetComponentsInChildren<Button>().Any(value => value.name.StartsWith("Town Map NPC ")),
                        "OFF did not remove speech bubbles.");
                    Require(panel.GetComponentsInChildren<Button>().Any(value => value.name.StartsWith("Town Map Marker ")),
                        "OFF incorrectly removed locations.");
                    VerifyTownMapLabels(panel); Capture("town-map-filter-off");
                    if (!ClickNamed("Town Map Filter")) return;
                    break;
                case 5:
                    Require(Get<int>("townMapFilter") == 3 && panel.GetComponentsInChildren<Button>().Count(value => value.name.StartsWith("Town Map NPC ")) <= 1,
                        "AUTO must show at most one speech bubble.");
                    VerifyTownMapLabels(panel);
                    if (!ClickNamed("Town Map Filter")) return;
                    break;
                case 6:
                    if (!ClickNamed("Town Map List")) return;
                    break;
                case 7:
                    Capture("town-map-place-list");
                    if (!ClickNamed("Town Map Place List Overlay")) return;
                    break;
                case 8:
                    if (!ClickNamed("Town Map List")) return;
                    break;
                case 9:
                    if (!ClickNamed("Town Map Place Row 0")) return;
                    break;
                case 10:
                    var mapView = panel.GetComponent<LovePlusTownMapView>();
                    Require(!mapView.HasPlaceList && mapView.HasInformation, "List selection did not open its information card.");
                    Require(panel.GetComponentsInChildren<Text>().Any(value => value.name == "Information Title" &&
                        !string.IsNullOrWhiteSpace(value.text)), "Place information has no title.");
                    Capture("town-map-information");
                    if (!ClickNamed("Town Map Back")) return;
                    break;
                case 11:
                    if (!ClickNamed("Town Map Back")) return;
                    break;
                case 12:
                    if (!ClickNamed("Town Map Voice")) return;
                    break;
                case 13:
                    Require(panel.GetComponentInChildren<InputField>() != null, "City voice UI missing message field.");
                    Capture("town-map-city-voice");
                    if (!ClickNamed("Town Voice Back")) return;
                    break;
                case 14:
                    foreach (var spot in townMapDisplayed)
                        if (LovePlusFriendSpotHistory.TryReadRecord(townMapExpected, LovePlusFriendSpotHistoryTable.SpotIndices[spot], out _))
                            LovePlusFriendSpotHistory.ClearNewMarker(townMapExpected, spot);
                    Require(JsonConvert.SerializeObject(townMapExpected.CaptureSnapshot()) == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()),
                        "Map browsing changed state beyond displayed NEW flags.");
                    Require(townMapProgression == JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(persistent.Progression,
                        persistent.ScenarioState, 1, DateTimeOffset.UtcNow, persistent.StoryMode).progression), "Map changed progression or appointments.");
                    Require(persistent.TryLoad(), "Map save did not reload.");
                    Require(JsonConvert.SerializeObject(townMapExpected.CaptureSnapshot()) == JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()), "Map flags lost on reload.");
                    if (!ClickNamed("Town Map Back")) return;
                    break;
            }
            townMapStage++;
        }
    }
}
