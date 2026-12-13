using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        //The date/slot select a calendar input, never a script token or result.
        //Use a new output directory so earlier route evidence stays immutable.
        public static void RunCalendarSourcesFromCommandLine()
        {
            var date = DateTime.ParseExact(Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_DATE"),
                "yyyy-MM-dd", CultureInfo.InvariantCulture).AddHours(9);
            var slot = int.Parse(Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_SLOT"), CultureInfo.InvariantCulture);
            var subtype = byte.TryParse(Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_SUBTYPE"), out var requested) ? requested : (byte)9;
            var categoryText = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_CATEGORY");
            var category = string.IsNullOrEmpty(categoryText) ? (byte)29 : byte.Parse(categoryText, CultureInfo.InvariantCulture);
            var continuation = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_CONTINUE");
            var girlText = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_GIRL");
            var requestedGirl = string.IsNullOrEmpty(girlText) ? (int?)null : int.Parse(girlText, CultureInfo.InvariantCulture);
            var schoolEvent = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_SCHOOL_EVENT") == "1";
            var feelingText = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_FEELING");
            var feeling = string.IsNullOrEmpty(feelingText) ? (byte?)null : byte.Parse(feelingText, CultureInfo.InvariantCulture);
            var obentoText = Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_OBENTO_MAIN");
            var obentoMain = string.IsNullOrEmpty(obentoText) ? (uint?)null : uint.Parse(obentoText, CultureInfo.InvariantCulture);
            Need(!requestedGirl.HasValue || requestedGirl is >= 0 and <= 2, "The calendar source girl must be 0..2.");
            var continuedGirl = requestedGirl.HasValue && !string.IsNullOrEmpty(continuation);
            var sportsObento = category == 32 && subtype == 39;
            Need(!schoolEvent || continuedGirl && category == 30 && subtype == 37,
                "School event selection requires the actual optional school candidate and a continued matching-girl save.");
            Need(!feeling.HasValue || continuedGirl, "Feeling fixtures require a continued matching-girl save.");
            Need(!obentoMain.HasValue || obentoMain is >= 6 and <= 18 && continuedGirl && !schoolEvent &&
                (category == 30 && subtype == 37 || sportsObento),
                "Advanced obento QA requires a continued matching-girl save and the actual fixed lunchbox event.");
            var fixtureFeeling = feeling ?? (obentoMain.HasValue ? (byte?)255 : null);
            var root = Path.GetFullPath(Environment.GetEnvironmentVariable("LOVEPLUS_CALENDAR_SOURCE_OUTPUT") ??
                throw new InvalidOperationException("A new calendar source output is required."));
            Need(slot >= 0 && slot < 4 && !Directory.Exists(root), "Use a valid slot and a new calendar source directory.");
            for (var girl = 0; girl < 3; girl++)
            {
                if (requestedGirl.HasValue && requestedGirl.Value != girl) continue;
                var directory = Path.Combine(root, "girl-" + girl);
                var previous = string.IsNullOrEmpty(continuation) ? null : Path.Combine(continuation, "girl-" + girl, "save01.json");
                if (previous == null) Generate(directory, girl, sourceClock: date);
                else ContinueCalendar(directory, previous, girl, date, fixtureFeeling, schoolEvent ? slot : (int?)null);
                var source = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
                Need(source.TryLoad(), "Calendar source did not reload.");
                if (obentoMain.HasValue && sportsObento)
                    Need(source.ScenarioState.ReadBitFlag(0x90000c8b) != 0,
                        "The original school event must produce the sports lunchbox route before calendar selection.");
                if (obentoMain.HasValue)
                {
                    var acquiredKey = 0x040001eeu + obentoMain.Value;
                    Need(source.ScenarioState.ReadU8Flag(acquiredKey) == 1 &&
                        !LovePlusFriendTimeFlags.IsEnabled(source.ScenarioState, 0x04000007u,
                            source.StoryMode.LoverCurrentDay.ElapsedDays, 12, 0),
                        "The actual continuation must retain its acquired recipe and have elapsed its cooldown.");
                }
                var day = LovePlusLoverDiaryDay.Restore(source.StoryMode.LoverDiary.FindArchivedDay(date));
                Need(day != null && day.TryGetArchiveOwners(out _, out _, out _), "Actual calendar daily archive is unavailable.");
                day.TryGetArchiveOwners(out var summaries, out var archive, out var indices);
                var current = source.StoryMode.LoverDiary.CaptureCurrentSnapshot().archive_summaries;
                var index = indices.Single(i => LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(i)) &&
                    LovePlusLoverScheduleDirectory.SlotAt(LovePlusLoverDeferredDiarySelection.Resolve(summaries.Get(i), current, i).SceneClock) == slot);
                var entry = summaries.Get(index);
                Need(day.Slot(slot).category == category && entry.subtype == subtype, "The requested day/slot did not produce its fixed calendar event.");
                if (obentoMain.HasValue)
                    Need(entry.context.feeling.HasValue && entry.context.shared.character_type.HasValue &&
                        LovePlusGirlFeelingRules.Level(entry.context.shared.character_type.Value, entry.context.feeling.Value) >= 4,
                        "The actual pending summary did not capture sufficient Feeling.");
                var rows = indices.Select(i => new { index = i, summaries.Get(i).subtype, summaries.Get(i).flags,
                    summaries.Get(i).clock, token = archive.CaptureSnapshot().events[summaries.Get(i).root.Value].token.ToString("x16") }).ToArray();
                File.WriteAllText(Path.Combine(directory, "actual-entries.json"), JsonConvert.SerializeObject(rows, Formatting.Indented));
                var receiptPath = Path.Combine(directory, "receipt.json");
                var receipt = JObject.Parse(File.ReadAllText(receiptPath));
                receipt["index"] = index;
                receipt["token"] = archive.CaptureSnapshot().events[entry.root.Value].token.ToString("x16");
                receipt["calendarSlot"] = slot;
                receipt["calendarCategory"] = category;
                receipt["calendarSubtype"] = subtype;
                receipt["continuedSource"] = previous;
                receipt["continuedSourceSha256"] = previous == null ? null : Hash(File.ReadAllBytes(previous));
                receipt["scope"] = "Explicit post-guide relationship fixture; actual fixed calendar/refine selection, confirmed plan, offline settlement and formal reload. Date/slot are inputs, no selected token, qualification, grade or completion injection; not from-zero cultivation or device proof.";
                if (schoolEvent) receipt["schoolEventSelected"] = true;
                if (fixtureFeeling.HasValue)
                {
                    receipt["feelingFixture"] = fixtureFeeling.Value;
                    receipt["scope"] = "Explicit Feeling before normal plan selection and settlement. No event token, qualification flag or completion is injected.";
                }
                if (obentoMain.HasValue)
                {
                    receipt["obentoMain"] = obentoMain.Value;
                    receipt["obentoFeelingFixture"] = fixtureFeeling.Value;
                    receipt["obentoCapturedFeeling"] = entry.context.feeling.Value;
                    receipt["scope"] = $"Actual completed Date acquisition, normal clock/calendar/refine/confirmed plan and offline settlement. Feeling starts at an explicit {fixtureFeeling.Value} before plan and settlement; the pending summary is captured by the normal path. No recipe history, cooldown, result, token or completion is injected.";
                }
                File.WriteAllText(receiptPath, receipt.ToString(Formatting.Indented));
                Debug.Log("LOVEPLUS_CALENDAR_SOURCE girl=" + girl + " date=" + date.ToString("yyyy-MM-dd") + " slot=" + slot +
                    " actual=" + JsonConvert.SerializeObject(rows));
            }
        }

        private static void ContinueCalendar(string directory, string previous, int girl, DateTime date, byte? feeling, int? schoolEventSlot)
        {
            Directory.CreateDirectory(directory);
            File.Copy(previous, Path.Combine(directory, "save01.json"));
            var common = Path.Combine(Path.GetDirectoryName(previous), "common-band-settings.json");
            if (File.Exists(common)) File.Copy(common, Path.Combine(directory, Path.GetFileName(common)));
            var source = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(source.TryLoad() && source.CanSave && !source.HasScheduledEventCheckpoint &&
                source.Progression.LoverMode.GirlId == girl, "Calendar continuation requires the actual completed save and matching girl.");
            var host = new LovePlusStoryModeSession(source.Progression, source.ScenarioState, source.StoryMode,
                LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
            var resolver = new LovePlusLoverScheduleEventResolver(LovePlusLoverSleepEventResolver.LoadFromResources());
            Need(host.LoverCurrentDay.ObservedAt <= date, "Calendar continuation cannot move the original clock backwards.");
            host.ObserveLoverClock(date, (p, state, current, slot, clock, recent) =>
                resolver.ResolveAction(p, state, current, slot, clock, date, source.StoryMode.Profile, recent));
            if (feeling.HasValue) source.Progression.LoverMode.ApplyClockFeeling(feeling.Value);
            ConfirmAndSettle(source, host, directory, girl, date, date.AddDays(1), schoolEventSlot: schoolEventSlot);
        }
    }
}
