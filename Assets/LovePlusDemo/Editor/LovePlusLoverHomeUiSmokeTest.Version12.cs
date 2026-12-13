using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testVersion12;
        private static int version12Page;
        private static bool version12Waiting;
        private static double version12ReadyAt;
        private static int version12Active;
        private static bool version12LoadedAfterConfession;
        private static readonly string[] Version12Entrances =
        { "Room Bar main_btn00", "Room Bar main_btn01", "Room Icon btn05", "Room Icon btn06",
          "Room Icon btn07", "Room Icon btn11", "Room Icon btn10", "Room Icon btn08" };
        private static readonly string[] Version12Roots =
        { "loverScheduleRoot", "loverNativeMailRoot", "loverWeatherWebRoot", "loverTownMapRoot",
          "todoRoot", "loverInventoryRoot", "loverInventoryRoot", "loverHomeRoot" };

        public static void RunVersion12FromCommandLine()
        {
            LovePlus.Scenario.Editor.LoverSchedulePlanningSmokeTest.RunFromCommandLine();
            foreach (var method in new[] { "EnsureTitleAssets", "EnsureFileSelectAssets" })
                typeof(LovePlusDemoBuilder).GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { Directory.GetCurrentDirectory() });
            AssetDatabase.Refresh();
            testVersion12 = true; version12Page = 0; version12Waiting = false; version12LoadedAfterConfession = false;
            Run(false);
        }

        public static void RunVersion12ContractsFromCommandLine()
        {
            var errors = new List<Exception>();
            Action[] checks = {
                LovePlusWebAnimationSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.LoverSchedulePlanningSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.TitleLoverCoordinateSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.LoverMailComposeSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.LoverHomeSecondarySmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.LoverHomeAvailabilitySmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.LoverHomeYouthCacheSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.HomeSdRulesSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.TownMapNpcSmokeTest.RunFromCommandLine,
                LovePlus.Scenario.Editor.CameraSmokeTest.RunFromCommandLine
            };
            foreach (var check in checks)
                try { check(); } catch (Exception error) { errors.Add(error); Debug.LogException(error); }
            if (errors.Count > 0) throw new AggregateException("V1.2 contract failures", errors);
            Debug.Log("LOVEPLUS_V12_CONTRACTS_OK");
        }

        private static void TickVersion12(LovePlusPersistentSession persistent)
        {
            if (EditorApplication.timeSinceStartup < version12ReadyAt) return;
            var home = Get<GameObject>("loverHomeRoot");
            if (!version12LoadedAfterConfession)
            {
                if (home == null || !home.activeInHierarchy)
                {
                    TickActivities(persistent, home);
                    return;
                }
                Require(persistent.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                    "Confession did not continue into the Lover Home.");
                CaptureVersion12("v12-confession-home");
                version12LoadedAfterConfession = true;
                version12ReadyAt = EditorApplication.timeSinceStartup + .5;
                return;
            }
            if (!version12Waiting)
            {
                Require(home != null && home.activeInHierarchy, "V1.2 Home did not open.");
                if (version12Page == 0)
                {
                    Require(Get<Text>("loverHomeActive").text.Contains(persistent.Progression.PlayerActive.Effective.ToString()), "Home Active owner mismatch.");
                    var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                    Require(sd != null && sd.LoadError == null, "Original Home SD did not load: " + sd?.LoadError);
                    if (!sd.IsReady) return;
                    CaptureVersion12("v12-home");
                }
                version12Active = persistent.Progression.PlayerActive.Current;
                var control = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Single(x => x.name == Version12Entrances[version12Page]);
                if (!ClickVersion12Native(control)) return;
                version12Waiting = true;
                version12ReadyAt = EditorApplication.timeSinceStartup + 1.2;
                return;
            }
            var field = typeof(LovePlusDemoBootstrap).GetField(Version12Roots[version12Page], Private);
            Require(field != null, "Missing page field: " + Version12Roots[version12Page]);
            var root = field.GetValue(host) as GameObject;
            Require(root != null && root.activeInHierarchy, "Native menu failed to open: " + Version12Entrances[version12Page]);
            CaptureVersion12("v12-page-" + version12Page);
            if (version12Page == 0)
            {
                Require(root.GetComponentsInChildren<LovePlusScheduleCarousel>().Length == 4, "Missing original schedule carousels.");
                var transaction = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                Require(transaction != null && !transaction.IsCommitted, "Schedule preview unexpectedly committed.");
                var cancel = root.transform.Find("Cancel").GetComponentInChildren<Button>();
                if (!TryClick(cancel)) return;
                Require(persistent.Progression.PlayerActive.Current == version12Active, "Cancel charged Active.");
            }
            else
            {
                if (version12Page == 7) Get<LovePlusMyroomSaveDialog>("loverSaveDialog").HideImmediately();
                Call("ShowLoverHome");
            }
            version12Page++;
            if (version12Page >= Version12Entrances.Length) { testVersion12 = false; Finish(); return; }
            version12Waiting = false;
            version12ReadyAt = EditorApplication.timeSinceStartup + .4;
        }

        private static bool ClickVersion12Native(LovePlusMyroomButtonAnimator control)
        {
            // Main bars now delegate pointer ownership to their shared item.
            // Sending directly to the animation wrapper bypasses real input.
            Canvas.ForceUpdateCanvases();
            Get<Canvas>("canvas").worldCamera.Render();
            if (LovePlusMyroomUiInput.TryClick(Get<Canvas>("canvas"), control.name))
            { blockedClicks = 0; return true; }
            if (++blockedClicks > 50) throw new InvalidOperationException("Native pointer blocked: " + control.name);
            return false;
        }

        private static void CaptureVersion12(string name) => typeof(LovePlusHomeUiSmokeTest)
            .GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { host, output, name, (Action)(() => { }) });
    }
}
