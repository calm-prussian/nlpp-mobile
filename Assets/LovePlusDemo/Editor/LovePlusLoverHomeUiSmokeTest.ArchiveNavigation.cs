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
        private static bool archiveReplayHomeEntry, archiveReplayNavigationComplete;
        private static int archiveReplayNavigationPhase;
        private static string archiveReplaySavedArchive;
        private static DateTime archiveReplayEmptyDate;

        private static void InitializeArchiveReplayHome(LovePlusPersistentSession live)
        {
            var clock = live.StoryMode.LoverCurrentDay.ObservedAt.Value;
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => clock));
            archiveReplaySavedArchive = ArchiveReplayDayOwners(live);
            SetArchiveReplayHd(false);
            archiveReplayPhase = -1;
            archiveReplayNavigationPhase = -1;
            Call("ShowSaveSelect");
            archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5;
        }

        private static string ArchiveReplayDayOwners(LovePlusPersistentSession live)
        {
            var day = live.StoryMode.LoverDiary.FindDay(archiveReplayDate);
            Require(day != null, "Normal navigation lost the actual recorded day.");
            return JsonConvert.SerializeObject(new
            { day.archive_summaries, day.typed_archive, day.archive_summary_indices });
        }

        private static GameObject ArchiveReplayCalendarPage(string name)
        {
            var page = Get<GameObject>("loverCalendarRoot");
            Require(page != null && page.activeInHierarchy && page.name == name,
                "Navigation expected " + name + ", found " + page?.name + ".");
            Require(Get<GameObject>("loverHomeRoot")?.activeInHierarchy != true,
                "Home is still visible behind its calendar page.");
            return page;
        }

        private static bool ClickArchiveReplayCalendarDate(GameObject page, DateTime date)
        {
            var month = Get<LovePlusLoverCalendarMonth>("loverCalendarMonth");
            Require(month.Month.Year == date.Year && month.Month.Month == date.Month,
                "Expected recorded day and empty day in the displayed month.");
            return ClickPanelButton(page, "Date " + date.ToString("yyyy-MM-dd"));
        }

        private static GameObject ArchiveReplayDayDiary(DateTime date)
        {
            var page = ArchiveReplayCalendarPage("Lover Calendar");
            Require(Get<LovePlusLoverCalendarMonth>("loverCalendarMonth").SelectedDate == date,
                "Diary displayed a different day from the selected date.");
            var diary = page.transform.Find("Calendar and diary/Diary");
            Require(diary != null && diary.gameObject.activeInHierarchy, "The selected day's Diary is absent.");
            return diary.gameObject;
        }

        private static void VerifyDiaryReplayButtonFits(DateTime date, ushort? summaryId = null)
        {
            var diary = ArchiveReplayDayDiary(date);
            Require(diary.transform.Find("回放记录") == null, "Calendar still contains the non-native replay-list button.");
            var button = diary.GetComponentsInChildren<Button>().Single(value => value.name == "Recorded event " + (summaryId ?? archiveReplaySummaryId)).GetComponent<RectTransform>();
            var corners = new Vector3[4];
            button.GetWorldCorners(corners);
            var camera = Get<Canvas>("canvas").worldCamera;
            Require(camera.pixelRect.Contains(RectTransformUtility.WorldToScreenPoint(camera, corners[0])) &&
                camera.pixelRect.Contains(RectTransformUtility.WorldToScreenPoint(camera, corners[2])),
                "The Diary replay button is clipped at " + camera.pixelRect.size + ".");
        }

        private static void TickArchiveReplayNavigation(LovePlusPersistentSession live)
        {
            Require(ArchiveReplayDayOwners(live) == archiveReplaySavedArchive,
                "Home/calendar navigation changed the recorded day owners.");
            var home = Get<GameObject>("loverHomeRoot");
            if (archiveReplayNavigationPhase == -1)
            {
                var select = Get<GameObject>("saveSelectRoot");
                Require(select != null && select.activeInHierarchy, "Formal FileSelect is absent.");
                var confirm = select.GetComponentsInChildren<Button>()
                    .Single(button => button.name == "Confirm Selected Slot");
                if (!TryClick(confirm)) return;
                archiveReplayNavigationPhase = 0;
            }
            else if (archiveReplayNavigationPhase == 0 || archiveReplayNavigationPhase == 12)
            {
                if (home == null || !home.activeInHierarchy)
                {
                    var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
                    Require(runtime?.Status != ScenarioRuntimeStatus.Faulted,
                        "Normal Home entry failed: " + runtime?.Error);
                    if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue ||
                        runtime?.Status == ScenarioRuntimeStatus.Completed)
                    {
                        Call("OnScenarioAdvance");
                        archiveReplayReadyAt = EditorApplication.timeSinceStartup + .15;
                    }
                    return;
                }
                var sd = Get<LovePlusHomeSdPresenter>("loverHomeSd");
                Require(sd != null && sd.LoadError == null, "Home SD failed: " + sd?.LoadError);
                if (!sd.IsReady) return;
                Require(live.CanSave && !live.HasScheduledEventCheckpoint,
                    "Home navigation retained an unfinished original activity.");
                if (archiveReplayNavigationPhase == 12)
                {
                    Capture("archive-navigation-home-return-hd");
                    var before = ArchiveReplaySnapshot(live);
                    Require(live.TryLoad(), "Home return did not survive formal disk reload.");
                    Require(ArchiveReplaySnapshot(live) == before, "Disk reload changed the returned Home state.");
                    Require(ArchiveReplayDayOwners(live) == archiveReplaySavedArchive,
                        "Final disk reload lost the original archive.");
                    CompleteAdvancedArchiveReplay(live);
                    archiveReplayNavigationComplete = true;
                    Finish();
                    return;
                }
                //Home legitimately observes its clock, chooses interruptions
                //and saves. Preserve that transition separately; the strict
                //read-only replay baseline starts before the calendar click.
                File.WriteAllText(Path.Combine(output, "home-initialization-after.json"), ArchiveReplaySnapshot(live));
                archiveReplayBaseline = ArchiveReplaySnapshot(live);
                archiveReplayCopySha = ArchiveReplayHash(File.ReadAllBytes(archiveReplayCopy));
                File.WriteAllText(Path.Combine(output, "source-baseline-before-navigation.json"), archiveReplayBaseline);
                Capture("archive-navigation-home-original");
                var calendar = home.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                    .Single(candidate => candidate.name == "Room Icon btn04");
                Require(calendar.Interactable, "Normal Home calendar is disabled.");
                if (!ClickVersion12Native(calendar)) return;
                archiveReplayNavigationPhase = 1;
            }
            else if (archiveReplayNavigationPhase == 1)
            {
                AssertArchiveReplaySource(live);
                var page = ArchiveReplayCalendarPage("Lover Calendar");
                Capture("archive-navigation-calendar-original");
                var first = new DateTime(archiveReplayDate.Year, archiveReplayDate.Month, 1);
                archiveReplayEmptyDate = Enumerable.Range(0, DateTime.DaysInMonth(first.Year, first.Month))
                    .Select(offset => first.AddDays(offset)).Where(date => live.StoryMode.LoverDiary.FindDay(date) == null)
                    .OrderBy(date => Math.Abs((date - archiveReplayDate).TotalDays)).First();
                var empty = archiveReplayEmptyDate;
                if (!ClickArchiveReplayCalendarDate(page, empty)) return;
                archiveReplayNavigationPhase = 3;
            }
            else if (archiveReplayNavigationPhase == 3)
            {
                var diary = ArchiveReplayDayDiary(archiveReplayEmptyDate);
                Require(diary.GetComponentsInChildren<Button>().Length == 0 && diary.transform.Find("回放记录") == null,
                    "Empty day borrowed a replay badge or retained the extra replay-list entry.");
                Capture("archive-navigation-empty-day-original");
                var page = Get<GameObject>("loverCalendarRoot");
                var notice = page.AddComponent<LovePlusMyroomSaveDialog>();
                notice.Initialize(page.transform, Get<Font>("uiFont"), () => false, null, null);
                notice.ShowMessage("可查看游戏中的时间，或与手机系统时间同步。\n\n更改时间前，请仔细阅读注意事项。");
                Capture("actual-dialog-long-notice");
                notice.HideImmediately();
                notice.ShowDecision("切换到跳过模式吗？", null);
                Capture("actual-dialog-confirmation");
                page.SetActive(false);
                Require(!notice.IsVisible, "Disabled Calendar left its detached modal shade active.");
                page.SetActive(true);
                UnityEngine.Object.Destroy(notice);
                archiveReplayNavigationPhase = 8;
            }
            else if (archiveReplayNavigationPhase == 10)
            {
                ArchiveReplayDayDiary(archiveReplayDate);
                var page = ArchiveReplayCalendarPage("Lover Calendar");
                Capture("archive-navigation-calendar-return-hd");
                AssertArchiveReplaySource(live);
                if (!TryClick(page.transform.Find("Back Button").GetComponent<Button>())) return;
                archiveReplayNavigationPhase = 12;
            }
            else if (archiveReplayNavigationPhase == 8)
            {
                var page = ArchiveReplayCalendarPage("Lover Calendar");
                Require(Get<LovePlusLoverCalendarMonth>("loverCalendarMonth").SelectedDate == archiveReplayEmptyDate,
                    "Diary return reset the calendar selection.");
                if (!ClickArchiveReplayCalendarDate(page, archiveReplayDate)) return;
                archiveReplayNavigationPhase = 7;
            }
            else if (archiveReplayNavigationPhase == 7)
            {
                ArchiveReplayDayDiary(archiveReplayDate);
                AssertArchiveReplaySource(live);
                archiveReplayPhase = 0;
            }
            archiveReplayReadyAt = EditorApplication.timeSinceStartup + .5;
        }
    }
}
