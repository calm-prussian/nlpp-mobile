using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool testHeaderVisual, headerReloaded;
        private static int headerVisualStep;
        private static double headerVisualAt;
        private static readonly DateTime HeaderClock = new DateTime(2026, 10, 28, 11, 57, 0);
        private static bool testAllowance, allowanceRolledBack, allowanceReloaded;
        private static int allowanceNotices;
        private static int allowanceTitleContinuedFor;
        private static byte[] allowancePendingSave;

        public static void RunAllowanceFromCommandLine()
        {
            allowanceNotices = 0;
            allowanceTitleContinuedFor = -1;
            allowanceRolledBack = allowanceReloaded = false;
            allowancePendingSave = null;
            Run(false, allowance: true);
        }

        private static void TickAllowance(LovePlusPersistentSession live, GameObject home)
        {
            if (EditorApplication.timeSinceStartup < nextInput) return;
            nextInput = EditorApplication.timeSinceStartup + .15;
            var wallet = live.Progression.LoverMode.Wallet;
            var counters = new LovePlusPlayerEventCounterState(live.ScenarioState);
            var path = Path.Combine(output, "saves", live.SlotName + ".json");
            var temporary = Path.ChangeExtension(path, ".tmp");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            Require(runtime?.Status != ScenarioRuntimeStatus.Faulted, "Allowance VM failed: " + runtime?.Error);
            var ticket = Get<ScenarioAsyncTicket>("loverAllowanceNoticeTicket");
            if (ticket != null && ReferenceEquals(runtime?.PendingTicket, ticket))
            {
                Require(wallet.balance == 230 && wallet.earned == 180 && wallet.work_count_2c == 0 &&
                    wallet.work_previous_2d == 80 && counters.ReadWord(0x04000837) == 0,
                    "Allowance payout or counters differ before notice.");
                var canvas = Get<Canvas>("canvas");
                var notice = canvas.GetComponentsInChildren<Text>().Single(t => t.name == "Myroom Save Message");
                Require(notice.text.Contains("180") && notice.text.Contains("230") && !notice.text.Contains("%s"),
                    "Actual popup did not display both amounts.");
                var pending = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(path)));
                Require(pending.Progression.LoverMode.Wallet.balance == 50 &&
                    new LovePlusPlayerEventCounterState(pending.ScenarioState).ReadWord(0x04000837) == 11,
                    "Notice published its payout before END.");
                Capture("allowance-notice-" + allowanceNotices);
                if (allowanceNotices == 0)
                {
                    allowancePendingSave = File.ReadAllBytes(path);
                    Directory.CreateDirectory(temporary);
                }
                if (TryClick(canvas.GetComponentsInChildren<Button>().Single(b => b.name == "Myroom Save Yes Button")))
                {
                    Require(live.ScenarioState.ReadGlobal(0) == 1, "Acknowledgement did not publish the original popup result.");
                    allowanceNotices++;
                }
                return;
            }
            var summary = Get<GameObject>("summaryRoot");
            if (!allowanceRolledBack && allowanceNotices == 1 && summary.activeInHierarchy)
            {
                Require(wallet.balance == 50 && wallet.work_count_2c == 80 && counters.ReadWord(0x04000837) == 11 &&
                    allowancePendingSave.SequenceEqual(File.ReadAllBytes(path)),
                    "Failed allowance settlement changed the saved or live wallet.");
                Directory.Delete(temporary);
                Capture("allowance-save-failed");
                if (ClickPanelButton(summary, "进入下一场景")) allowanceRolledBack = true;
                return;
            }
            if (allowanceNotices == 2 && home?.activeInHierarchy == true)
            {
                if (!allowanceReloaded)
                {
                    Require(allowanceRolledBack && live.TryLoad(), "Allowance did not survive retry and disk load.");
                    allowanceReloaded = true;
                    Call("StartOrContinueStory", true, true);
                    return;
                }
                wallet = live.Progression.LoverMode.Wallet;
                Require(wallet.balance == 230 && wallet.earned == 180 && wallet.work_previous_2d == 80 &&
                    new LovePlusPlayerEventCounterState(live.ScenarioState).ReadWord(0x04000837) == 0 &&
                    live.StoryMode.PendingFollowupEvent?.Token != 0x1000460064000000UL,
                    "Completed allowance was duplicated, lost or still pending.");
                Capture("allowance-home-reloaded");
                Finish();
                return;
            }
            if (allowanceNotices < 2 && allowanceTitleContinuedFor != allowanceNotices &&
                !Get<bool>("titleLoading") && Get<GameObject>("titleRoot").activeInHierarchy)
            {
                allowanceTitleContinuedFor = allowanceNotices;
                Call("StartOrContinueStory", true, true);
                return;
            }
            if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue ||
                runtime?.Status == ScenarioRuntimeStatus.Completed)
                Call("OnScenarioAdvance");
        }

        public static void RunHeaderVisualFromCommandLine()
        {
            testHeaderVisual = true;
            headerReloaded = false;
            headerVisualStep = 0;
            headerVisualAt = 0;
            Run(false);
        }

        private static void InitializeHeaderVisual(LovePlusStoryModeSession scheduler, ScenarioGameState state)
        {
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => HeaderClock));
            scheduler.InitializeLoverHome(enterHome: false, observedTime: HeaderClock);
            if (testHeaderVisual)
            {
                // Distinct fixture values make every schedule axis visible in the capture.
                var abilities = new LovePlusPlayerAbilityState(state);
                var values = new[] { 30, 75, 144, 251 };
                for (var index = 0; index < values.Length; index++)
                    abilities.Set(index, values[index]);
            }
        }

        private static void TickHeaderVisual(LovePlusPersistentSession persistent)
        {
            if (EditorApplication.timeSinceStartup < headerVisualAt) return;
            var home = Get<GameObject>("loverHomeRoot");
            if (headerVisualStep <= 4 && (home == null || !home.activeInHierarchy))
            {
                //A genuine Home interrupt (for example the first allowance)
                //may precede the menu. Complete its real dialogue instead of
                //leaving this UI check waiting on a hidden Home until timeout.
                var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                Require(runtime?.Status != ScenarioRuntimeStatus.Faulted,
                    "Home entry interrupt failed: " + runtime?.Error);
                var allowanceNotice = Get<ScenarioAsyncTicket>("loverAllowanceNoticeTicket");
                if (allowanceNotice != null && ReferenceEquals(runtime?.PendingTicket, allowanceNotice))
                {
                    TryClick(Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                        .Single(button => button.name == "Myroom Save Yes Button"));
                    return;
                }
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue ||
                    runtime?.Status == ScenarioRuntimeStatus.Completed)
                {
                    Call("OnScenarioAdvance");
                    headerVisualAt = EditorApplication.timeSinceStartup + .15;
                    return;
                }
                if (Get<bool>("titleLoading")) return;
                if (!headerReloaded && Get<GameObject>("titleRoot").activeInHierarchy)
                {
                    headerReloaded = true;
                    Call("StartOrContinueStory", true, true);
                }
                return;
            }
            var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
            Require(sd != null && sd.LoadError == null, "Original SD failed: " + sd?.LoadError);
            if (!sd.IsReady) return;
            var sdTarget = (RenderTexture)typeof(LovePlusHomeSdPresenter).GetField("target", Private).GetValue(sd);
            var sdRect = ((RectTransform)sd.transform).rect;
            Require(sdTarget != null && sdTarget.antiAliasing >= 2 && sdTarget.width >= 512,
                $"Home SD RenderTexture must use MSAA and high resolution: {sdTarget?.width}x{sdTarget?.height} msaa={sdTarget?.antiAliasing}");
            if (sdRect.width > 1f && sdRect.height > 1f)
            {
                var rtAspect = (float)sdTarget.width / sdTarget.height;
                var uiAspect = sdRect.width / sdRect.height;
                Require(Mathf.Abs(rtAspect - uiAspect) / uiAspect < .08f,
                    $"Home SD RenderTexture aspect drifted from UI rect: rt={rtAspect:F3} ui={uiAspect:F3}");
            }
            if (headerVisualStep == 0 || headerVisualStep == 2)
            {
                LovePlusHighDefinitionUi.SetEnabled(headerVisualStep == 2);
                headerVisualStep++;
                headerVisualAt = EditorApplication.timeSinceStartup + 2;
                return;
            }
            if (headerVisualStep == 1 || headerVisualStep == 3)
            {
                var date = Get<Text>("loverHomeDate");
                var timeText = home.transform.Find("Original Top Bar/Scenario Time").GetComponent<Text>();
                Require(date.text == "28日（<color=#E86F78>三</color>）" && timeText.text == "AM 11:57",
                    "Live Home clock mismatch: " + date.text + " | " + timeText.text);
                Require(home.transform.Find("Original Top Bar/Scene Caption").GetComponent<Text>().text == "自　宅",
                    "Live Home lost the location caption.");
                var panel = Get<LovePlusHomeActionPanel>("loverHomeActionPanel");
                Require(!string.IsNullOrEmpty(panel.Message.text), "Live Home current-action card has no message.");
                CaptureVersion12("header-live-" + (headerVisualStep == 3 ? "hd" : "original"));
                headerVisualStep++;
                return;
            }
            if (headerVisualStep == 4)
            {
                var button = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Single(x => x.name == "Room Bar main_btn00");
                if (!ClickVersion12Native(button)) return;
                headerVisualStep++;
                headerVisualAt = EditorApplication.timeSinceStartup + 1;
                return;
            }
            if (headerVisualStep == 5 || headerVisualStep == 6)
            {
                var schedule = Get<GameObject>("loverScheduleRoot");
                Require(schedule != null && schedule.activeInHierarchy, "Resized Home schedule button is not clickable.");
                Require(schedule.GetComponentsInChildren<LovePlusScheduleUpIndicator>().Length > 0,
                    "Editable RTM schedule with ordinary study actions did not show a forecast.");
                var planner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
                var categories = Enumerable.Range(0, 4).Select(slot => planner.Selection(slot).Category).ToArray();
                Require(categories.Skip(1).SequenceEqual(new byte[] { 7, 12, 3 }), "Changed schedule fixture.");
                // Reference outputs from the original 6d20bc RTM branch with
                // the real 1ff9b4 sources for these four selected categories.
                int[] projected;
                if (headerVisualStep == 5)
                {
                    Require(categories[0] == 7, "Expected the fixture's initial science class.");
                    projected = new[] { 108, 196, 144, 255 };
                }
                else
                {
                    Require(categories[0] == 8 || categories[0] == 9, "Expected a different ordinary morning class.");
                    projected = categories[0] == 8 ? new[] { 108, 189, 156, 255 } : new[] { 108, 171, 153, 255 };
                }
                var previous = LovePlusHighDefinitionUi.Enabled;
                var firstRow = (RectTransform)schedule.transform.Find("Lover Plan Action 0");
                var secondRow = (RectTransform)schedule.transform.Find("Lover Plan Action 1");
                if (headerVisualStep == 5)
                    Require(Enumerable.Range(0, 4).All(slot =>
                            !schedule.transform.Find("Lover Plan Action " + slot + "/Cost Badge").gameObject.activeSelf),
                        "Opening the schedule displayed numeric costs before an arrow click.");
                Require(Mathf.Abs(firstRow.anchoredPosition.y - secondRow.anchoredPosition.y -
                    63f * firstRow.localScale.y) < .01f, "Schedule rows lost the 3px inter-row gap.");
                try
                {
                    foreach (var hd in new[] { false, true })
                    {
                        LovePlusHighDefinitionUi.SetEnabled(hd);
                        var flask = schedule.transform.Find("Lover Plan Action 1/Candidate 2").GetComponent<Image>();
                        var original = flask.sprite?.texture;
                        Require(original != null && original.width == 64, "The science icon lost its original frame.");
                        var replacement = hd ? LovePlusResources.Load<Texture2D>(
                            "LovePlusDemo/HighDefinition/UI/Schedule/Animated/" + original.name) : null;
                        Require(replacement != null ? flask.mainTexture == replacement :
                            flask.mainTexture.width == (hd ? 256 : 64),
                            "The science icon must sample the matching external or embedded texture.");
                        var plate = firstRow.Find("Time Plate").GetComponent<Image>();
                        Require(plate.sprite != null && plate.sprite.texture.width == 224 &&
                            plate.mainTexture.width == (hd ? 896 : 224),
                            "The schedule plate must preserve its original geometry and 4x redraw.");
                        foreach (var height in new[] { 1280, 1592 })
                            LovePlusScenarioCapture.Capture(host, output,
                                (headerVisualStep == 5 ? "schedule-abilities-" : "schedule-changed-") +
                                    (hd ? "hd-" : "original-") + height, 720, height,
                                verify: () => AssertLoverScheduleAbilities(schedule, persistent, projected,
                                    showCost: headerVisualStep == 6));
                    }
                }
                finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
                if (headerVisualStep == 5)
                {
                    var before = Newtonsoft.Json.JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot());
                    var draft = Newtonsoft.Json.JsonConvert.SerializeObject(planner.State.CaptureSnapshot());
                    var next = schedule.transform.Find("Lover Plan Action 0/Next").GetComponent<LovePlusScheduleArrowButton>();
                    var pane = next.transform.Find("Pic_I_Arrow_R");
                    var arrow = pane.Find("Arrow").GetComponent<Image>();
                    var idle = arrow.sprite;
                    try
                    {
                        next.OnPointerDown(null);
                        Require(Mathf.Abs(pane.localScale.x - .75234f) < .001f &&
                            arrow.transform.localScale.x == -1f,
                            $"The pressed arrow must shrink and retain the right-facing mirror. " +
                            $"Pose={pane.localScale}, art={arrow.transform.localScale}.");
                        Require(arrow.sprite != idle, "Pointer down did not select the original pressed sprite.");
                        foreach (var hd in new[] { false, true })
                        {
                            LovePlusHighDefinitionUi.SetEnabled(hd);
                            Require(arrow.mainTexture.width == (hd ? 116 : 29),
                                "The original and 4x pressed arrow textures must share the same pose.");
                            LovePlusScenarioCapture.Capture(host, output,
                                hd ? "schedule-arrow-pressed-hd" : "schedule-arrow-pressed-original", 720, 1592);
                        }
                    }
                    finally
                    {
                        next.OnPointerExit(null);
                        LovePlusHighDefinitionUi.SetEnabled(previous);
                    }
                    Require(pane.localScale == Vector3.one && arrow.sprite == idle,
                        "The arrow pose and artwork did not reset after pointer exit.");
                    if (!TryClickOutingArrow(next)) return;
                    Require(before == Newtonsoft.Json.JsonConvert.SerializeObject(persistent.ScenarioState.CaptureSnapshot()) &&
                        draft == Newtonsoft.Json.JsonConvert.SerializeObject(planner.State.CaptureSnapshot()),
                        "Changing the forecast altered an ability or random state.");
                    var night = schedule.transform.Find("Lover Plan Action 3");
                    var nightBadge = night.Find("Cost Badge").gameObject;
                    var nightCost = nightBadge.transform.Find("Action cost").GetComponent<Text>();
                    var candidates = planner.Candidates[3];
                    Require(candidates.Any(candidate => candidate.Category == 2), "Night fixture must include Outing.");
                    var current = Enumerable.Range(0, candidates.Count)
                        .First(index => candidates[index].Category == planner.Selection(3).Category);
                    foreach (var direction in new[] { 1, -1 })
                    {
                        var arrowName = direction == 1 ? "Next" : "Previous";
                        var nightArrow = night.Find(arrowName).GetComponent<LovePlusScheduleArrowButton>();
                        for (var tap = 0; tap < candidates.Count * 2; tap++)
                        {
                            Require(TryClickOutingArrow(nightArrow), "Night stopped accepting arrow clicks.");
                            current = (current + direction + candidates.Count) % candidates.Count;
                            var action = planner.Selection(3);
                            Require(Get<GameObject>("loverScheduleRoot") == schedule &&
                                action.Category == candidates[current].Category, "Night did not wrap through its original candidates.");
                            Require(nightBadge.activeSelf, "A Night arrow click did not show a cost badge.");
                            if (action.Category == 2 && !LovePlusLoverOutingMap.Cost(action).HasValue)
                                Require(nightCost.text == "0", "An outing without a destination must preview zero cost.");
                        }
                    }
                    headerVisualStep++;
                    headerVisualAt = EditorApplication.timeSinceStartup + .3;
                    return;
                }
                headerVisualStep++;
                headerVisualAt = EditorApplication.timeSinceStartup + 3.2;
                return;
            }
            if (headerVisualStep == 7)
            {
                var schedule = Get<GameObject>("loverScheduleRoot");
                var badges = Enumerable.Range(0, 4)
                    .Select(slot => schedule.transform.Find("Lover Plan Action " + slot + "/Cost Badge")).ToArray();
                Require(badges.All(badge => !badge.gameObject.activeSelf), "Numeric cost badges did not expire.");
                var back = schedule.transform.Find("Lover Plan Action 0/Previous").GetComponent<LovePlusScheduleArrowButton>();
                if (!TryClickOutingArrow(back)) return;
                Require(badges[0].gameObject.activeSelf && badges.Skip(1).All(badge => !badge.gameObject.activeSelf),
                    "Changing one slot should only restart its cost badge.");
                headerVisualStep++;
            }
            if (headerVisualStep == 8)
            {
                var schedule = Get<GameObject>("loverScheduleRoot");
                var cancel = schedule.transform.Find("Cancel").GetComponentInChildren<Button>();
                if (!TryClick(cancel)) return;
                headerVisualStep++;
                headerVisualAt = EditorApplication.timeSinceStartup + 1;
                return;
            }
            if (headerVisualStep == 9)
            {
                Require(home.activeInHierarchy, "Schedule cancel did not return Home.");
                Require(Get<LovePlusHomeActionPanel>("loverHomeActionPanel").Message.text.Length > 0,
                    "Return lost the current-action panel.");
                CaptureVersion12("header-live-return");
                // Isolated save fixture: add an evening appointment so the real
                // plan directory yields one fixed DATE candidate for that slot.
                var appointments = persistent.Progression.LoverMode.Appointments;
                appointments.BeginDraft(0);
                appointments.SelectDate(HeaderClock.Date.AddHours(15));
                appointments.SelectSpot(LovePlusLoverAppointmentCatalog.Entries[0].Spot);
                appointments.CommitDraft(false);
                headerVisualStep++;
            }
            if (headerVisualStep == 10)
            {
                var button = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Single(x => x.name == "Room Bar main_btn00");
                if (!ClickVersion12Native(button)) return;
                headerVisualStep++;
                headerVisualAt = EditorApplication.timeSinceStartup + 1;
                return;
            }
            var datePage = Get<GameObject>("loverScheduleRoot");
            var datePlanner = Get<LovePlusLoverSchedulePlanningSession>("loverPlanningSession");
            Require(datePage != null && datePage.activeInHierarchy && datePlanner.Candidates[2].Count == 1 &&
                datePlanner.Selection(2).Category == 24, "Expected a DATE row in the real schedule page.");
            Require(datePage.transform.Find("Lover Plan Action 2").GetComponentsInChildren<LovePlusScheduleArrowButton>(true).Length == 0,
                "The single-candidate DATE row still has arrow controls.");
            LovePlusScenarioCapture.Capture(host, output, "schedule-date-no-arrows", 720, 1592);
            Finish();
        }

        private static void AssertLoverScheduleAbilities(GameObject page, LovePlusPersistentSession persistent,
            int[] projected, bool showCost)
        {
            var panel = page.transform.Find("Ability Meters");
            Require(panel != null && panel.gameObject.activeInHierarchy, "The Lover schedule is missing the shared abilities.");
            var abilities = new LovePlusPlayerAbilityState(persistent.ScenarioState);
            for (var index = 0; index < LovePlusPlayerAbilityState.AbilityCount; index++)
            {
                var meter = panel.Find("Ability " + index);
                var track = meter.Find("Track Border/Track");
                var fill = (RectTransform)track.Find("Current");
                var current = abilities.Get(index);
                var currentFill = LovePlusAbilityDisplay.GetBarFill(current);
                Require(Mathf.Approximately(fill.anchorMax.x, currentFill),
                    "The Lover schedule is not showing the current save's ability for axis " + index);
                var predicted = (RectTransform)track.Find("Projected");
                var predictedFill = LovePlusAbilityDisplay.GetHeartCount(projected[index]) > LovePlusAbilityDisplay.GetHeartCount(current)
                    ? 1f : LovePlusAbilityDisplay.GetBarFill(projected[index]);
                Require(predicted.gameObject.activeSelf == (predictedFill > currentFill) &&
                    (!predicted.gameObject.activeSelf || Mathf.Approximately(predicted.anchorMax.x, predictedFill)) &&
                    meter.Find("Up Indicator").gameObject.activeSelf == (projected[index] != current),
                    "The Lover forecast did not display the original RTM result for axis " + index);
            }
            var row = (RectTransform)page.transform.Find("Lover Plan Action 0");
            var badge = (RectTransform)row.Find("Cost Badge");
            Require(((RectTransform)row.Find("Candidate 2")).rect.height < row.rect.height &&
                ((RectTransform)row.Find("Candidate 1")).rect.height < ((RectTransform)row.Find("Candidate 2")).rect.height &&
                badge.gameObject.activeSelf == showCost && badge.rect.width == 24f &&
                (!showCost || badge.Find("Action cost").GetComponent<Text>().text == "-2"),
                "The selected icon and Active cost badge did not follow the schedule row.");
            var active = persistent.Progression.PlayerActive;
            var readout = page.transform.Find("Active preview");
            Require(readout.Find("AP Projected").GetComponent<Text>().text == (active.Effective - 8).ToString() &&
                readout.Find("AP Maximum").GetComponent<Text>().text == "/" + active.Maximum &&
                readout.Find("AP Label").GetComponent<Text>().fontSize == 12,
                "The shared Active readout did not display the actual plan's total.");
            Require(panel.Find("Ability Panel/Blurred Room").GetComponent<RawImage>().texture is RenderTexture,
                "The glass panel did not sample the room background.");

            float Edge(Transform part, bool top)
            {
                var corners = new Vector3[4];
                ((RectTransform)part).GetWorldCorners(corners);
                return page.transform.InverseTransformPoint(corners[top ? 1 : 0]).y;
            }
            var confirm = page.transform.Find("Confirm");
            var cancel = page.transform.Find("Cancel");
            Require(confirm.GetComponent<LovePlusTexturedButton>() != null &&
                cancel.GetComponent<LovePlusTexturedButton>() != null &&
                ((RectTransform)confirm).anchoredPosition == Vector2.zero &&
                ((RectTransform)cancel).anchoredPosition == Vector2.zero,
                "The schedule footer did not use the shared textured buttons.");
            Require(Edge(panel, false) > Edge(page.transform.Find("Lover Plan Action 0"), true) &&
                Edge(page.transform.Find("Lover Plan Action 3"), false) > Edge(page.transform.Find("Active preview"), true) &&
                Mathf.Abs(Edge(readout, false) - Edge(confirm, true) - 6f) < .1f,
                "The Lover schedule layout overlaps the ability panel, rows, Active preview or footer.");
        }
    }
}
