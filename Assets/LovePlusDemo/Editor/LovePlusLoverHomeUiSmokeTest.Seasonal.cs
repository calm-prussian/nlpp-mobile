using System;
using System.Collections.Generic;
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
        private static bool rtcSeasonal, rtcSeasonalPlanCancelled, rtcSeasonalReloaded, rtcSeasonalSelectionObserved;
        private static int rtcSeasonalPlanPhase, rtcCharacterType;
        private static int rtcSeasonalActive;
        private static string rtcSeasonalPlanBaseline;
        private static readonly List<string> rtcSeasonalSelectionTrace = new List<string>();

        public static void RunSeasonalFromCommandLine()
        {
            RunHomeRtc(false);
            rtcSeasonal = true;
            rtcClock = new DateTime(2026, 2, 14, 8, 30, 0);
            rtcCharacterType = int.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_SEASONAL_UI_CHARACTER_TYPE"), out var type) ? type : 0;
            Require(rtcCharacterType >= 0 && rtcCharacterType <= 3, "Invalid seasonal personality fixture.");
            rtcSeasonalPlanPhase = 0; rtcSeasonalPlanCancelled = rtcSeasonalReloaded = rtcSeasonalSelectionObserved = false;
            rtcSeasonalSelectionTrace.Clear();
        }

        private static void ObserveEarlySeasonalSelection(ScenarioRuntime runtime)
        {
            //The production trace subscribes before VM.Start. Reuse those
            //actual records for commands that precede this Editor observer.
            var expected = 39u + (uint)rtcGirl * 3 + Math.Min(2u, runtime.GameState.ReadU8Flag(0x040001f3));
            foreach (var line in Get<List<string>>("debugInstructionEvents").Where(value => value.Contains(" fn1009 ")))
            {
                Require(line.Contains("(0x2,0x" + rtcGirl.ToString("x") + ")") && line.Contains("ret=0x" + expected.ToString("x") + "</color>"),
                    "Actual early native1009 trace differs: " + line);
                var record = (rtcCancelled ? "retry:" : "initial:") + line;
                if (!rtcSeasonalSelectionTrace.Contains(record)) rtcSeasonalSelectionTrace.Add(record);
                rtcSeasonalSelectionObserved = true;
            }
        }

        private static bool TryEnterSeasonalSchedule(LovePlusPersistentSession live, GameObject home,
            LovePlusStoryModeSession scheduler, ScenarioRuntime runtime)
        {
            if (rtcSeasonalPlanPhase == 4) return scheduler.IsExecutingLoverAction;
            if (runtime?.Status == ScenarioRuntimeStatus.Faulted)
                throw new InvalidOperationException("Seasonal prelude VM failed.", runtime.Error);
            if (rtcSeasonalPlanPhase == 0 || rtcSeasonalPlanPhase == 2)
            {
                if (home == null || !home.activeInHierarchy)
                {
                    if (!rtcSeasonalReloaded && !Get<bool>("titleLoading") && Get<GameObject>("titleRoot").activeInHierarchy)
                    {
                        rtcSeasonalReloaded = true; Call("StartOrContinueStory", true, true);
                    }
                    if (rtcFixedBirthday != 0)
                    {
                        DriveFixedBirthdayPrelude(scheduler, runtime);
                        return false;
                    }
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue)
                    {
                        Require(scheduler.IsExecutingLoverHomeInterrupt && scheduler.CurrentExecutingEvent?.Token == 0x1000460064000000UL,
                            "Unexpected seasonal prelude; do not auto-complete another event.");
                        Call("OnScenarioAdvance");
                    }
                    return false;
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd != null && sd.LoadError == null, "Seasonal Home SD failed.");
                if (!sd.IsReady) return false;
                NormalizeRoomSubpageViewport();
                rtcSeasonalPlanBaseline = JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot());
                rtcSeasonalActive = live.Progression.PlayerActive.Current;
                if (ClickHomeButton("日程")) rtcSeasonalPlanPhase++;
                return false;
            }
            var panel = Get<GameObject>("loverScheduleRoot");
            Require(panel != null && panel.activeInHierarchy, "Seasonal schedule directory did not open: " + Get<Text>("loverHomeStatus")?.text);
            var planning = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
            if (rtcFixedBirthday != 0)
            {
                ObserveFixedBirthdayDirectory(planning);
                Require(panel.transform.Find("Lover Plan Action " + FixedBirthdaySlot + "/Cost Badge/Action cost").GetComponent<Text>().text == "0",
                    "Fixed birthday row should display zero cost.");
            }
            else
            {
                Require(planning.Candidates[0].Count == 1 && planning.Selection(0).Category == 29 &&
                    planning.Candidates[0][0].Event?.Subtype == 6 && (planning.Candidates[0][0].Event.Token & 65535) == 1,
                    "Actual seasonal morning calendar/refine did not select its fixed original event.");
                var bank = rtcGirl == 0 ? 0x14UL : rtcGirl == 1 ? 0x0bUL : 0x01UL;
                var effectiveType = rtcWhiteDay ? live.Progression.LoverMode.CharacterType.Value : rtcCharacterType;
                if (rtcWhiteDay) rtcWhiteDayEffectiveType = effectiveType;
                var personality = LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)rtcGirl, effectiveType);
                var expected = bank << 56 | 37UL << 40 | ((rtcWhiteDay ? 0x6e01UL : 0x6401UL) + (ulong)personality) << 16 | 1UL;
                Require(planning.Candidates[0][0].Event.Token == expected, "Seasonal resolver did not use the actual girl-specific personality mapping.");
                Require(panel.transform.Find("Lover Plan Action 0/Cost Badge/Action cost").GetComponent<Text>().text == "0",
                    "Special-day row should display zero cost.");
            }
            if (rtcSeasonalPlanPhase == 1)
            {
                Capture(rtcWhiteDay ? "white-day-actual-schedule-cancel" : "valentine-actual-schedule-cancel");
                var cancel = panel.transform.Find("Cancel").GetComponentInChildren<Button>();
                var expectedHomeState = rtcFixedBirthday != 0 ? ScenarioGameState.FromSnapshot(live.ScenarioState.CaptureSnapshot()) : null;
                if (rtcFixedBirthday != 0) rtcFixedPlanPreview = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
                if (!TryClick(cancel)) return false;
                Require(rtcSeasonalPlanBaseline == JsonConvert.SerializeObject(live.StoryMode.LoverCurrentDay.Plan.CaptureSnapshot()) &&
                    rtcSeasonalActive == live.Progression.PlayerActive.Current, "Calendar preview cancellation published its plan or cost.");
                if (rtcFixedBirthday != 0)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(output, "fixed-plan-cancel-before.json"), rtcFixedPlanPreview);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(output, "fixed-plan-cancel-after.json"),
                        JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()));
                    System.IO.File.WriteAllText(System.IO.Path.Combine(output, "fixed-plan-private-preview.json"),
                        JsonConvert.SerializeObject(planning.State.CaptureSnapshot()));
                    VerifyFixedBirthdayPlanCancelled(live, expectedHomeState);
                }
                rtcSeasonalPlanCancelled = true; rtcSeasonalPlanPhase = 2; return false;
            }
            Capture(rtcWhiteDay ? "white-day-actual-schedule-confirm" : "valentine-actual-schedule-confirm");
            if (TryClick(Get<Button>("loverPlanConfirm"))) rtcSeasonalPlanPhase = 4;
            return false;
        }
    }
}
