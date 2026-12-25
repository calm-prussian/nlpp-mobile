using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioStatusIndicatorPolicySmokeTest
    {
        [MenuItem("LovePlus/Verify Scenario TYPE FEEL Visibility")]
        public static void RunFromMenu()
        {
            Run();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Scenario TYPE/FEEL visibility passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            Run();
            Debug.Log("LOVEPLUS_SCENARIO_STATUS_INDICATOR_POLICY_OK");
        }

        private static void Run()
        {
            RequireHidden(false, true, 0, -1, "mode without status footer (e.g. L+ Mode)");
            RequireHidden(true, false, 0, -1, "room outside an event presentation");
            RequireHidden(true, true, -1, -1, "event without loaded heroine or scene metadata");
            RequireHidden(true, true, 3, -1, "out-of-range opening heroine");
            RequireHidden(true, true, -1, 3, "out-of-range required heroine");

            RequireGirl(true, true, 0, -1, 0u, "Manaka opening metadata");
            RequireGirl(true, true, 1, -1, 1u, "Rinko opening metadata");
            RequireGirl(true, true, 2, -1, 2u, "Nene opening metadata");
            RequireGirl(true, true, -1, 0, 0u, "fixed scene fallback metadata");
            RequireGirl(true, true, 2, 0, 2u, "opening metadata precedence");

            // Native 0x3ec01c / 0x3ec154 ([ScriptProcess + 0x258]): Lover Date / Travel / Skip
            // scenes pass opening=-1, required=-1 and activate/hide the heroine dynamically via 33-on / 34-off.
            RequireScriptHidden(true, true, activeScriptGirl: -1, scriptHid: false, -1, -1,
                "Lover Date before heroine 33-on arrival");
            RequireScriptGirl(true, true, activeScriptGirl: 0, scriptHid: false, -1, -1, 0u,
                "Lover Date Manaka 33-on active");
            RequireScriptGirl(true, true, activeScriptGirl: 1, scriptHid: false, -1, -1, 1u,
                "Lover Date Rinko 33-on active");
            RequireScriptGirl(true, true, activeScriptGirl: 2, scriptHid: false, -1, -1, 2u,
                "Lover Date Nene 33-on active");
            RequireScriptGirl(true, true, activeScriptGirl: 1, scriptHid: false, 0, 0, 1u,
                "Active 33-on heroine overrides static opening metadata");
            RequireScriptHidden(true, true, activeScriptGirl: -1, scriptHid: true, 0, 0,
                "34-off hides TYPE/FEEL even when static opening metadata existed");
            RequireScriptHidden(false, true, activeScriptGirl: 0, scriptHid: false, 0, 0,
                "L+ Mode (mode 4) hides footer even when 3D heroine is active");

            // Native 0x335d24..0x335d44 TYPE icon indices: 0=feel00 (TYPE-A), 1=feel01 (TYPE-B), 2=feel02 (TYPE-C).
            RequireFooterType(0u, 3, 0, "Manaka raw 3 -> TYPE-A (feel00)");
            RequireFooterType(0u, 2, 1, "Manaka raw 2 -> TYPE-B (feel01)");
            RequireFooterType(0u, 0, 2, "Manaka raw 0 -> TYPE-C (feel02)");
            RequireFooterType(1u, 3, 0, "Rinko raw 3 -> TYPE-A (feel00)");
            RequireFooterType(1u, 1, 1, "Rinko raw 1 -> TYPE-B (feel01)");
            RequireFooterType(1u, 0, 2, "Rinko raw 0 -> TYPE-C (feel02)");
            RequireFooterType(2u, 2, 0, "Nene raw 2 -> TYPE-A (feel00)");
            RequireFooterType(2u, 1, 1, "Nene raw 1 -> TYPE-B (feel01)");
            RequireFooterType(2u, 0, 2, "Nene raw 0 -> TYPE-C (feel02)");
        }

        private static void RequireScriptHidden(
            bool supportsFooter,
            bool isEventPresentation,
            int activeScriptGirl,
            bool scriptHid,
            int openingCharacter,
            int requiredStoryCharacter,
            string context)
        {
            var visible = LovePlusScenarioStatusIndicatorPolicy.TryResolveEventGirl(
                supportsFooter,
                isEventPresentation,
                activeScriptGirl,
                scriptHid,
                openingCharacter,
                requiredStoryCharacter,
                out _);
            Require(!visible, context + " unexpectedly showed TYPE/FEEL");
        }

        private static void RequireScriptGirl(
            bool supportsFooter,
            bool isEventPresentation,
            int activeScriptGirl,
            bool scriptHid,
            int openingCharacter,
            int requiredStoryCharacter,
            uint expectedGirl,
            string context)
        {
            var visible = LovePlusScenarioStatusIndicatorPolicy.TryResolveEventGirl(
                supportsFooter,
                isEventPresentation,
                activeScriptGirl,
                scriptHid,
                openingCharacter,
                requiredStoryCharacter,
                out var actualGirl);
            Require(visible, context + " hid TYPE/FEEL");
            Require(
                actualGirl == expectedGirl,
                $"{context} selected girl {actualGirl}, expected {expectedGirl}");
        }

        private static void RequireFooterType(uint girl, int rawCharacterType, int expectedTypeIndex, string context)
        {
            LovePlusScenarioStatusIndicatorPolicy.ResolveFooterIconIndices(
                girl, rawCharacterType, 255, out var actualType, out var actualFeeling);
            Require(actualType == expectedTypeIndex,
                $"{context}: expected typeIndex {expectedTypeIndex}, got {actualType}");
            Require(actualFeeling == 0,
                $"{context}: expected best feelingIndex 0 at feeling=255, got {actualFeeling}");
        }

        private static void RequireHidden(
            bool isFriendMode,
            bool isEventPresentation,
            int openingCharacter,
            int requiredStoryCharacter,
            string context)
        {
            var visible = LovePlusScenarioStatusIndicatorPolicy.TryResolveEventGirl(
                isFriendMode,
                isEventPresentation,
                openingCharacter,
                requiredStoryCharacter,
                out _);
            Require(!visible, context + " unexpectedly showed TYPE/FEEL");
        }

        private static void RequireGirl(
            bool isFriendMode,
            bool isEventPresentation,
            int openingCharacter,
            int requiredStoryCharacter,
            uint expectedGirl,
            string context)
        {
            var visible = LovePlusScenarioStatusIndicatorPolicy.TryResolveEventGirl(
                isFriendMode,
                isEventPresentation,
                openingCharacter,
                requiredStoryCharacter,
                out var actualGirl);
            Require(visible, context + " hid TYPE/FEEL");
            Require(
                actualGirl == expectedGirl,
                $"{context} selected girl {actualGirl}, expected {expectedGirl}");
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Scenario TYPE/FEEL policy smoke failed: " + detail);
            }
        }
    }
}
