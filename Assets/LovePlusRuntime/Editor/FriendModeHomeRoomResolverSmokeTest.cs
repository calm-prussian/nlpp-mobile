using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeHomeRoomResolverSmokeTest
    {
        [MenuItem("LovePlus/Verify Friend Mode Home Room")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Friend Mode Home room resolver passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_HOME_ROOM_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll()
        {
            TestFixedOriginalExamples();
            TestCompleteHomeMatrix();
            TestSeasonalThresholds();
            TestOriginalCalendarAndSaveMigration();
            TestResourceClosure();
            TestInvalidInputs();
        }

        private static void TestFixedOriginalExamples()
        {
            RequireResolution(
                roomStyle: 0,
                month: 4,
                slot: LovePlusFriendModeHomeSlot.Slot0,
                season: 0,
                hour: 8,
                time: 0,
                backgroundId: 11016,
                resourceName: "bg_0000_00");
            RequireResolution(
                roomStyle: 1,
                month: 7,
                slot: LovePlusFriendModeHomeSlot.Slot3,
                season: 1,
                hour: 18,
                time: 1,
                backgroundId: 11037,
                resourceName: "bg_0001_11");
            RequireResolution(
                roomStyle: 2,
                month: 12,
                slot: LovePlusFriendModeHomeSlot.Completed,
                season: 3,
                hour: 21,
                time: 2,
                backgroundId: 11062,
                resourceName: "bg_0002_32");
        }

        private static void TestCompleteHomeMatrix()
        {
            var count = 0;
            for (var style = 0; style <= 2; style++)
            {
                for (var month = 1; month <= 12; month++)
                {
                    for (var slotIndex = 0; slotIndex <= 4; slotIndex++)
                    {
                        var slot = (LovePlusFriendModeHomeSlot)slotIndex;
                        var result = LovePlusFriendModeHomeRoomResolver.Resolve(
                            new LovePlusFriendModeHomeRoomRequest(style, month, slot));
                        var expectedTime =
                            slotIndex <= 2
                                ? 0
                                : slotIndex == 3 &&
                                  result.SeasonIndex == 1
                                    ? 1
                                    : 2;
                        Require(
                            result.BackgroundId >=
                                LovePlusFriendModeHomeRoomResolver.FirstBackgroundId &&
                            result.BackgroundId <=
                                LovePlusFriendModeHomeRoomResolver.LastBackgroundId &&
                            result.TimeIndex == expectedTime,
                            $"matrix style={style}, month={month}, slot={slot}");
                        count++;
                    }
                }
            }
            Require(count == 180, "complete 3 x 12 x 5 matrix");
        }

        private static void TestSeasonalThresholds()
        {
            var dayStart = new[] { 6, 5, 6, 7 };
            var eveningStart = new[] { 17, 18, 17, 16 };
            var nightStart = new[] { 18, 19, 18, 17 };
            for (var season = 0; season <= 3; season++)
            {
                Require(
                    LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                        season, 0) == 2 &&
                    LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                        season, dayStart[season] - 1) == 2 &&
                    LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                        season, dayStart[season]) == 0 &&
                    LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                        season, eveningStart[season]) == 1 &&
                    LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                        season, nightStart[season]) == 2,
                    "seasonal time thresholds " + season);
            }
        }

        private static void TestOriginalCalendarAndSaveMigration()
        {
            var localStart = new DateTime(2026, 9, 14);
            var calendar = new LovePlusCalendarState(
                originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(localStart));
            Require(
                calendar.OriginalDate.Year == 2026 &&
                calendar.OriginalDate.Month == 9 &&
                calendar.OriginalDate.Day == 14 &&
                calendar.OriginalDate.SeasonIndex == 2 &&
                LovePlusOriginalCalendarDateSeed.TryDeviceLocalStartDate(
                    calendar.OriginalDate.SeedId,
                    out var recoveredStart) &&
                recoveredStart == localStart,
                "new game captures an auditable device-local date seed");
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                calendar.AdvanceDayPart();
            }
            Require(
                calendar.Day == 1 &&
                calendar.DayPart == 0 &&
                calendar.OriginalDate.Year == 2026 &&
                calendar.OriginalDate.Month == 9 &&
                calendar.OriginalDate.Day == 15,
                "four slots advance original date exactly once");

            var leapDate = new LovePlusOriginalCalendarDate(
                2012, 2, 28, "calendar-smoke");
            Require(
                leapDate.AddDays(1).Day == 29 &&
                leapDate.AddDays(2).Month == 3 &&
                new LovePlusOriginalCalendarDate(
                    2012, 12, 31, "calendar-smoke").AddDays(1).Year == 2013,
                "Gregorian leap-day and year rollover");

            var progression = new LovePlusProgressionState(
                day: 14,
                originalDate: leapDate);
            var current = LovePlusSaveCodec.Capture(
                progression,
                new ScenarioGameState(),
                revision: 1,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var restored = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(current)));
            Require(
                current.schema == LovePlusSaveDocument.Schema &&
                current.format_version == 3 &&
                restored.Progression.Calendar.OriginalDate.Year == 2012 &&
                restored.Progression.Calendar.OriginalDate.Month == 2 &&
                restored.Progression.Calendar.OriginalDate.Day == 28 &&
                restored.Progression.Calendar.OriginalDate.SeedId == "calendar-smoke",
                "save v3 preserves explicit original date");

            var previous = LovePlusSaveCodec.Capture(
                new LovePlusProgressionState(day: 14),
                new ScenarioGameState(),
                revision: 2,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:01:00Z"));
            previous.schema = LovePlusSaveDocument.PreviousSchema;
            previous.format_version = 2;
            ClearOriginalDate(previous.progression.calendar);
            var migrated = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(previous)));
            var expected = LovePlusOriginalCalendarDateSeed.ForGameDay(14);
            Require(
                migrated.Progression.Calendar.OriginalDate.HasSameDate(expected) &&
                migrated.Progression.Calendar.OriginalDate.SeedId ==
                    expected.SeedId,
                "save v2 migrates with an auditable provisional epoch");

            var invalidCurrent = LovePlusSaveCodec.Capture(
                new LovePlusProgressionState(),
                new ScenarioGameState(),
                revision: 3,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:02:00Z"));
            ClearOriginalDate(invalidCurrent.progression.calendar);
            RequireThrows<FormatException>(
                () => LovePlusSaveCodec.Restore(invalidCurrent),
                "save v3 rejects a missing original date");
        }

        private static void TestResourceClosure()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var sourceRoot = Path.Combine(
                repository,
                "resource",
                "backgrounds",
                "source_jpeg",
                "Package_00000");
            var sourceAvailable = Directory.Exists(sourceRoot);
            var count = 0;
            for (var style = 0; style <= 2; style++)
            {
                for (var season = 0; season <= 3; season++)
                {
                    for (var time = 0; time <= 3; time++)
                    {
                        var name = $"bg_{style:0000}_{season}{time}";
                        if (sourceAvailable)
                        {
                            Require(
                                File.Exists(Path.Combine(sourceRoot, name + ".jpg")),
                                "source resource " + name);
                        }
                        Require(
                            LovePlus.Content.LovePlusResources.Load<Sprite>(
                                $"{LovePlusFriendModeHomeRoomResolver.ResourceDirectory}/{name}") !=
                            null,
                            "staged resource " + name);
                        count++;
                    }
                }
            }
            Require(count == 48, "all selector-489 resources staged");
            if (!sourceAvailable)
            {
                Debug.LogWarning(
                    "LOVEPLUS_FRIEND_MODE_HOME_SOURCE_SKIPPED: ignored source_jpeg is unavailable");
            }
        }

        private static void TestInvalidInputs()
        {
            RequireThrows<ArgumentOutOfRangeException>(
                () => new LovePlusFriendModeHomeRoomRequest(
                    -1, 4, LovePlusFriendModeHomeSlot.Slot0),
                "invalid room style");
            RequireThrows<ArgumentOutOfRangeException>(
                () => new LovePlusFriendModeHomeRoomRequest(
                    0, 13, LovePlusFriendModeHomeSlot.Slot0),
                "invalid month");
            RequireThrows<ArgumentOutOfRangeException>(
                () => LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(
                    (LovePlusFriendModeHomeSlot)5),
                "invalid Home slot");
        }

        private static void RequireResolution(
            int roomStyle,
            int month,
            LovePlusFriendModeHomeSlot slot,
            int season,
            int hour,
            int time,
            int backgroundId,
            string resourceName)
        {
            var result = LovePlusFriendModeHomeRoomResolver.Resolve(
                new LovePlusFriendModeHomeRoomRequest(roomStyle, month, slot));
            Require(
                result.RoomStyle == roomStyle &&
                result.SeasonIndex == season &&
                result.VirtualHour == hour &&
                result.TimeIndex == time &&
                result.BackgroundId == backgroundId &&
                result.ResourcePath.EndsWith(
                    "/" + resourceName,
                    StringComparison.Ordinal),
                "fixed original example " + resourceName);
        }

        private static void ClearOriginalDate(LovePlusCalendarSnapshot snapshot)
        {
            snapshot.original_date_schema = 0;
            snapshot.original_year = 0;
            snapshot.original_month = 0;
            snapshot.original_day = 0;
            snapshot.original_date_seed = null;
        }

        private static void RequireThrows<T>(Action action, string label)
            where T : Exception
        {
            try
            {
                action();
            }
            catch (T)
            {
                return;
            }
            throw new InvalidOperationException(
                "Friend Mode Home room smoke failed: expected " +
                typeof(T).Name + " for " + label);
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Friend Mode Home room smoke failed: " + label);
            }
        }
    }
}
