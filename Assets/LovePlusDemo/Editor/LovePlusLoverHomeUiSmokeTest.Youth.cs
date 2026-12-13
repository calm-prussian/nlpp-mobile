using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testYouthBand, youthStarted, youthWrote, youthReturned;
        private static DateTime youthClock;
        private static ScenarioRuntime youthRuntime;
        private static int youthDialogues, youthChoices;
        private static string youthSource, youthSourceHash;
        private static readonly List<object> youthEvents = new List<object>();
        private static object YouthBandReport => new { testYouthBand, youthStarted, youthWrote, youthReturned,
            youthClock, youthDialogues, youthChoices, youthSource, youthSourceHash, youthEvents,
            scope = "Actual Home button from saved six-episode refine/VM sequence, seventh Band choice, formal checkpoint and completed shared save/reload. Confessed/tutorial-ready source fixture; not from-zero confession,24-day graphics or Capsule UI." };

        public static void RunYouthBandFromCommandLine()
        {
            RunFromCommandLine(); testYouthBand = true; youthStarted = youthWrote = youthReturned = false;
            youthRuntime = null; youthDialogues = youthChoices = 0; youthEvents.Clear();
        }
        private static void InitializeYouthBandSource(LovePlusPersistentSession persistent)
        {
            var source = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_YOUTH_BAND_SOURCE") ??
                "build/lover-script-initialization-20261101/youth-cpu/before-first-band");
            youthSource = Path.Combine(source,"autosave.json");
            Require(File.Exists(youthSource),"Complete the six real Youth scripts before the UI source check.");
            using (var sha = SHA256.Create()) youthSourceHash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(youthSource))).Replace("-","").ToLowerInvariant();
            foreach (var file in Directory.GetFiles(source))
            {
                var name = Path.GetFileName(file);
                if (name.StartsWith("autosave.",StringComparison.Ordinal)) name = persistent.SlotName + name.Substring("autosave".Length);
                File.Copy(file,Path.Combine(output,"saves",name),true);
            }
            Require(persistent.TryLoad(),"Youth source did not load.");
            Require(persistent.Progression.LoverMode.GirlId == 1 && persistent.ScenarioState.ReadBitFlag(0x8b001dd3) == 1 &&
                persistent.ScenarioState.ReadBitFlag(0x8b001dd5) == 0 && persistent.ScenarioState.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 0,
                "Source is not the actual pre-Band sequence boundary.");
            Require(persistent.Progression.ProfileGirl == 1, "This pre-Band source lacks its independent accepted-coda Profile; regenerate the explicit CPU fixture, never infer this field in production.");
            youthClock = persistent.StoryMode.LoverCurrentDay.ObservedAt ?? throw new InvalidOperationException("Youth source clock is unavailable.");
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock",Private).SetValue(host,(Func<DateTime>)(() => youthClock));
            Call("RecreateStoryModeSession"); Call("StartOrContinueStory",true,true);
        }
        private static void TickYouthBand(LovePlusPersistentSession persistent, GameObject home)
        {
            var driver = Get<ScenarioRuntimeDriver>("scenarioDriver"); var runtime = driver?.Runtime;
            if (!youthStarted)
            {
                if (home == null || !home.activeInHierarchy) return;
                var button = Get<Button>("loverSleepButton");
                Require(button != null && button.gameObject.activeInHierarchy && button.GetComponentInChildren<Text>().text == "青春之夜",
                    "Actual Home did not expose its youthful refine selection.");
                Capture("youth-natural-home-entry");
                if (ClickYouthThroughGuides(home, button)) youthStarted = true;
                return;
            }
            if (runtime != null && !ReferenceEquals(youthRuntime,runtime))
            {
                youthRuntime = runtime;
                runtime.NativeCommandExecuted += (command,result) =>
                {
                    if (command.Operation.function_id != 764) return;
                    Require(persistent.HasScheduledEventCheckpoint && command.RequireLastArgument() == 2 &&
                        persistent.ScenarioState.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 2 &&
                        persistent.CaptureCommonBandSettings().band == 0,
                        "Actual Band choice bypassed its owner/checkpoint or published early.");
                    youthWrote = true; youthEvents.Add(new { native=764, value=command.RequireLastArgument(), result=result.ReturnValue });
                };
            }
            if (youthWrote && home != null && home.activeInHierarchy && !persistent.HasScheduledEventCheckpoint)
            {
                Require(persistent.ScenarioState.ReadBitFlag(0x8b001dd5) == 1 && persistent.CaptureCommonBandSettings().band == 2,
                    "Completed Youth did not save its actual seen/common state.");
                Require(persistent.TryLoad() && persistent.ScenarioState.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 2 &&
                    persistent.ScenarioState.SharedBandSettings.TryRead(out var band) && band == 2,
                    "Band slot/common state failed disk restoration.");
                Call("RecreateStoryModeSession"); Capture("youth-band-returned-and-reloaded");
                youthReturned = true; Finish(); return;
            }
            if (EditorApplication.timeSinceStartup < nextInput) return; nextInput = EditorApplication.timeSinceStartup + .15;
            if (runtime?.Status == ScenarioRuntimeStatus.Suspended)
            {
                if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                { youthDialogues++; Call("OnScenarioAdvance"); }
                else if (runtime.PendingTicket?.Kind == ScenarioTicketKind.Choice)
                {
                    var choice = UnityEngine.Object.FindObjectsOfType<Button>().SingleOrDefault(value => value.name == "Scenario Choice 1" && value.IsInteractable());
                    if (choice != null && TryClick(choice)) { youthChoices++; Capture("youth-band-choice"); }
                }
            }
        }
    }
}
