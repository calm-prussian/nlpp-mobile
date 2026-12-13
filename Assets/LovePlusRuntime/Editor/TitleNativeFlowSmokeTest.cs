using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TitleNativeFlowSmokeTest
    {
        [MenuItem("LovePlus/Verify Native Title Flow")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Native Title flow passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                TitleGirlSelectionSmokeTest.RunAll();
                Debug.Log("LOVEPLUS_TITLE_NATIVE_FLOW_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunAll()
        {
            Require(
                LovePlusTitleNativeFlow.SelectBackgroundVariant(
                    new DateTime(2026, 6, 22)) == 9,
                "June selects native fallback variant 9");
            Require(
                LovePlusTitleNativeFlow.SelectBackgroundVariant(
                    new DateTime(2026, 8, 21)) == 7,
                "non-June selects native fallback variant 7");
            Require(
                LovePlusTitleNativeFlow.SelectBackgroundVariant(
                    new DateTime(2026, 8, 21), 12) == 12,
                "a recovered special-date match overrides the month fallback");
            Require(
                LovePlusTitleNativeFlow.SelectBackgroundVariant(
                    new DateTime(2026, 8, 22), 7) == 7,
                "a resolved special date is passed to the presentation");

            Require(LovePlusTitleBackgroundRules.Select(new DateTime(2026, 6, 22), -1, query => true) == 0,
                "no active lover uses BG00 even on a special date");
            Require(LovePlusTitleBackgroundRules.Select(new DateTime(2026, 10, 27), 0, query => query == 193) == 10,
                "Halloween query selects animated bats");
            Require(LovePlusTitleBackgroundRules.Select(new DateTime(2026, 6, 22), 0, query => query == 1) == 9,
                "another heroine birthday does not select the birthday background");
            Require(LovePlusTitleBackgroundRules.Select(new DateTime(2026, 6, 22), 0, query => query == 74 || query == 193) == 12,
                "player birthday has priority over Halloween");

            var flow = new LovePlusTitleNativeFlow();
            flow.Enter(new DateTime(2026, 8, 21), hasValidTitleGirl: true);
            Require(
                flow.Phase == LovePlusTitlePhase.Intro &&
                flow.GirlPhase == LovePlusTitleGirlPhase.Loading,
                "Title and TitleGirl begin independently");
            flow.Advance(0.5f, true);
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Loading,
                "ready models remain hidden throughout the logo entrance");
            flow.Advance(LovePlusTitleNativeFlow.IntroSeconds - 0.5f, true);
            Require(
                flow.Phase == LovePlusTitlePhase.TouchStart &&
                flow.GirlPhase == LovePlusTitleGirlPhase.Entering,
                "2D Title can reach Touch Start while TitleGirl enters");
            Require(flow.OpenMenu(), "Touch Start opens the six-item menu");
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Absent,
                "opening the menu removes the first-stage portrait");
            flow.FocusSelection(0);
            Require(
                flow.Phase == LovePlusTitlePhase.Menu &&
                flow.SelectedMenuIndex == 0,
                "an in-place overlay can focus settings without exiting Title");
            var dispatch = flow.Select(4);
            Require(
                dispatch.Selection == 4 && dispatch.ProcessId == 0x09 &&
                !dispatch.IsConditionalBridge,
                "selection 4 dispatches CommunicationHome process 0x09");
            Require(
                LovePlusTitleNativeFlow.Dispatches.Count == 6 &&
                LovePlusTitleNativeFlow.Dispatches[0].ProcessId == 0x1e &&
                LovePlusTitleNativeFlow.Dispatches[1].ProcessId == 0x30 &&
                LovePlusTitleNativeFlow.Dispatches[2].ProcessId == 0x16 &&
                LovePlusTitleNativeFlow.Dispatches[3].ProcessId == 0x29 &&
                LovePlusTitleNativeFlow.Dispatches[5].ProcessId == 0x89 &&
                LovePlusTitleNativeFlow.Dispatches[5].IsConditionalBridge,
                "all code.bin menu process IDs are preserved");
            flow.Enter(DateTime.Now, true);
            flow.Advance(LovePlusTitleNativeFlow.IntroSeconds, false);
            Require(flow.Phase == LovePlusTitlePhase.TouchStart &&
                    flow.GirlPhase == LovePlusTitleGirlPhase.Loading,
                "slow character loading does not block Touch Start");
            flow.Advance(0.1f, true);
            flow.Advance(30f, true);
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Entering,
                "elapsed UI time cannot complete an original motion or script");
            flow.SetGirlPlaybackPhase(LovePlusTitleGirlPhase.Looping);
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Looping,
                "a late ready character enters and loops on Touch Start");
            flow.Hide();
            flow.Enter(DateTime.Now, true);
            flow.Advance(LovePlusTitleNativeFlow.IntroSeconds, false);
            flow.OpenMenu();
            flow.Advance(2f, true);
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Absent,
                "a late load cannot put the portrait over the menu");
            flow.Enter(DateTime.Now, false);
            flow.Advance(10f, true);
            Require(flow.GirlPhase == LovePlusTitleGirlPhase.Absent,
                "no valid save character stays absent even with resources ready");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Native Title flow smoke failed: " + label);
            }
        }
    }
}
