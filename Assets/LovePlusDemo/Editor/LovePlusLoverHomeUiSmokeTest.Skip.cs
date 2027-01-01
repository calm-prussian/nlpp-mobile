using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testSkip, testSkipOuting, testSkipShop, testSkipElectronics;
        private static readonly DateTime skipElectronicsClock = new DateTime(2026, 11, 6, 3, 51, 0);
        private static int skipElectronicsSelections;
        private static int skipShopPurchases;
        private static int skipOutingSelections;
        private static int retiredSkipInputChecks;
        private static int skipSlots;
        private static int skipEntryStep, skipNameBindings;
        private static bool skipReloadRequested;
        private static ScenarioRuntime skipObservedRuntime;
        private static LovePlusScriptTextBank skipHandoffBank;
        private static LovePlusLoverDateTextScope lastSkipText;
        private static int skipTextHandoffs;
        private const string SkipCandidate = "QA Home candidate";
        private const string SkipTail = "QA retained tail";
        private static object SkipReport => new { testSkip, testSkipOuting, testSkipShop, testSkipElectronics, skipEntryStep,
            skipNameBindings, skipSlots, skipShopPurchases, skipOutingSelections, skipElectronicsSelections, retiredSkipInputChecks,
            skipTextHandoffs, skipContinuousProof, skipContinuousConfirmations, skipContinuousHudChecks,
            skipContinuousSleepRequested, skipContinuousScriptHudChecks };
        public static void RunSkipFromCommandLine()
        {
            Run(false);
            testSkip = true; testSkipOuting = false; testSkipShop = false; skipShopPurchases = 0; skipOutingSelections = 0; skipSlots = 0;
            testSkipElectronics = false; skipElectronicsSelections = 0;
            skipEntryStep = skipNameBindings = retiredSkipInputChecks = 0;
            skipReloadRequested = false; skipObservedRuntime = null;
            skipHandoffBank = null; lastSkipText = null; skipTextHandoffs = 0;
            skipParityStep = skipParitySlot = 0;
            skipParitySlept = false;
            skipContinuousProof = false;
            skipContinuousConfirmations = 0;
            skipContinuousHudChecks = 0;
            skipContinuousScriptHudChecks = 0;
            skipContinuousCapturedScripts.Clear();
            skipContinuousSleepRequested = false;
            skipContinuousHudBaselines.Clear();
            testSkipRoom = false;
        }

        private static void TickSkipEntry(LovePlusPersistentSession persistent, GameObject home)
        {
            if (Get<bool>("titleLoading")) return;
            var optionsOpen = Get<GameObject>("loverInventoryRoot");
            if (home?.activeInHierarchy != true &&
                !(optionsOpen != null && optionsOpen.activeInHierarchy && optionsOpen.name == "Lover Settings Menu"))
            {
                var select = Get<GameObject>("saveSelectRoot");
                if (!skipReloadRequested && select?.activeInHierarchy == true)
                {
                    var fixtureSlot = -1;
                    for (var i = 0; i < LovePlusJsonSaveStore.StorySlotCount; i++)
                        if ((bool)Call("HasSaveSlotData", i)) { fixtureSlot = i; break; }
                    var inputReady = (bool)typeof(LovePlusDemoBootstrap)
                        .GetProperty("SaveSlotInputReady", Private).GetValue(host);
                    if (fixtureSlot < 0 || !inputReady) return;
                    var currentSlot = Get<int>("selectedSaveSlot");
                    if (currentSlot != fixtureSlot)
                    {
                        var direction = fixtureSlot < currentSlot ? "Previous Slot" : "Next Slot";
                        TryClick(select.GetComponentsInChildren<Button>().Single(button => button.name == direction));
                        return;
                    }
                    if (TryClick(select.GetComponentsInChildren<Button>().Single(b => b.name == "Confirm Selected Slot")) &&
                        Get<Coroutine>("saveSlotLoadCoroutine") != null)
                        skipReloadRequested = true;
                }
                else if (!skipReloadRequested && Get<GameObject>("titleRoot")?.activeInHierarchy == true)
                    Call("ShowSaveSelect");
                else TickActivities(persistent, home);
                return;
            }
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .15;
            if (skipEntryStep == 0)
            {
                if (!CaptureSkipRoomBaseline()) return;
                if (skipContinuousProof && skipContinuousHudBaselines.Count == 0) CaptureSkipHudBaselines();
                if (skipHandoffBank == null && Environment.GetEnvironmentVariable("LOVEPLUS_SKIP_TEXT_HANDOFF") == "1")
                {
                    using var scope = (LovePlusLoverDateTextScope)Call("CreateLoverHomeTextScope");
                    scope.SetNativeSlot(5, SkipCandidate);
                    scope.SetNativeSlot(43, SkipTail);
                    skipHandoffBank = Get<LovePlusScriptTextBank>("loverHomeScriptText");
                }
                if (ClickHomeButton("设置")) skipEntryStep++;
                return;
            }
            if (skipEntryStep == 3) { skipEntryStep = 4; return; } // Cancellation returns to the new options menu.
            if (skipEntryStep == 1 || skipEntryStep == 4)
            {
                var settings = Get<GameObject>("loverInventoryRoot");
                Require(settings != null && settings.activeInHierarchy && settings.name == "Lover Settings Menu", "Home option icon did not open Lover options.");
                if (LovePlusMenuSlide.IsPlaying(settings.transform)) return;
                VerifySkipRoomSettings(false);
                Capture("skip-settings-" + skipEntryStep);
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                    .Single(b => b.name == "Lover Mode Switch");
                if (TryClick(button)) skipEntryStep++;
                return;
            }
            var settingsRoot = Get<GameObject>("loverInventoryRoot");
            if (settingsRoot == null || LovePlusMenuSlide.IsPlaying(settingsRoot.transform)) return;
            var dialog = settingsRoot.GetComponent<LovePlusMyroomSaveDialog>();
            Require(dialog != null && dialog.Stage == LovePlusMyroomSaveDialogStage.Confirmation && Get<LovePlusSkipSession>("skipSession") == null,
                "Skip started before its host-owned confirmation.");
            Capture("skip-confirm-" + skipEntryStep);
            var label = skipEntryStep == 2 ? "Myroom Save No Button" : "Myroom Save Yes Button";
            if (skipEntryStep == 5)
                skipModeEntryDisk = File.ReadAllBytes(Path.Combine(output, "saves", persistent.SlotName + ".json"));
            if (!TryClick(Get<Canvas>("canvas").GetComponentsInChildren<Button>().Single(b => b.name == label))) return;
            if (skipEntryStep == 2)
            {
                Require(Get<LovePlusSkipSession>("skipSession") == null && !dialog.IsVisible,
                    "Cancelling Skip confirmation created a session or retained the modal.");
                skipEntryStep = 3;
            }
            else { skipEntryStep = 6; stage = 90; }
        }

        public static void RunSkipOutingFromCommandLine()
        {
            RunSkipFromCommandLine(); testSkipOuting = true;
        }

        public static void RunSkipShopFromCommandLine()
        {
            RunSkipOutingFromCommandLine(); testSkipShop = true;
        }

        public static void RunSkipElectronicsFromCommandLine()
        {
            RunSkipOutingFromCommandLine(); testSkipElectronics = true;
        }

        private static void TickSkip(LovePlusPersistentSession persistent) => TickSkipParity(persistent);

        private static void VerifySkipTextHandoff()
        {
            Require(ReferenceEquals(Get<LovePlusScriptTextBank>("loverHomeScriptText"), skipHandoffBank) &&
                !skipHandoffBank.IsRetired && skipHandoffBank.TryRead(5, out var candidate) && candidate == SkipCandidate &&
                skipHandoffBank.TryRead(43, out var tail) && tail == SkipTail,
                "The RTM/Skip transition lost retained Home text.");
        }

    }
}
