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
            RequireHidden(false, true, 0, -1, "non-FriendMode heroine event");
            RequireHidden(true, false, 0, -1, "FriendMode room outside an event");
            RequireHidden(true, true, -1, -1, "FriendMode event without heroine metadata");
            RequireHidden(true, true, 3, -1, "out-of-range opening heroine");
            RequireHidden(true, true, -1, 3, "out-of-range required heroine");

            RequireGirl(true, true, 0, -1, 0u, "Manaka opening metadata");
            RequireGirl(true, true, 1, -1, 1u, "Rinko opening metadata");
            RequireGirl(true, true, 2, -1, 2u, "Nene opening metadata");
            RequireGirl(true, true, -1, 0, 0u, "fixed scene fallback metadata");
            RequireGirl(true, true, 2, 0, 2u, "opening metadata precedence");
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
