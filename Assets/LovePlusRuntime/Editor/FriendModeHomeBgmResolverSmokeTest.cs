using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeHomeBgmResolverSmokeTest
    {
        [MenuItem("LovePlus/Verify Friend Mode Home BGM")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Friend Mode Home BGM resolver passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_HOME_BGM_OK");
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
            RequireResolution(
                year: 2012,
                month: 1,
                day: 1,
                slot: LovePlusFriendModeHomeSlot.Slot0,
                dayKind: 0,
                selector: 0x01000211u,
                name: "BGM_034",
                restDay: true);
            RequireResolution(
                year: 2012,
                month: 1,
                day: 1,
                slot: LovePlusFriendModeHomeSlot.Completed,
                dayKind: 0,
                selector: 0x01000219u,
                name: "BGM_034C",
                restDay: true);
            RequireResolution(
                year: 2012,
                month: 1,
                day: 2,
                slot: LovePlusFriendModeHomeSlot.Slot0,
                dayKind: 1,
                selector: 0x01000205u,
                name: "BGM_028",
                restDay: false);
            RequireResolution(
                year: 2012,
                month: 4,
                day: 8,
                slot: LovePlusFriendModeHomeSlot.Slot0,
                dayKind: 1,
                selector: 0x01000208u,
                name: "BGM_029B",
                restDay: false);
            RequireResolution(
                year: 2012,
                month: 4,
                day: 8,
                slot: LovePlusFriendModeHomeSlot.Completed,
                dayKind: 1,
                selector: 0x01000214u,
                name: "BGM_029C",
                restDay: false);
            RequireResolution(
                year: 2012,
                month: 7,
                day: 8,
                slot: LovePlusFriendModeHomeSlot.Slot3,
                dayKind: 6,
                selector: 0x0100020bu,
                name: "BGM_031",
                restDay: false);
            RequireResolution(
                year: 2012,
                month: 7,
                day: 8,
                slot: LovePlusFriendModeHomeSlot.Completed,
                dayKind: 6,
                selector: 0x01000216u,
                name: "BGM_031C",
                restDay: false);
            RequireResolution(
                year: 2026,
                month: 11,
                day: 19,
                slot: LovePlusFriendModeHomeSlot.Completed,
                dayKind: 1,
                selector: 0x01000218u,
                name: "BGM_033C",
                restDay: false);
            RequireResolution(
                year: 2026,
                month: 9,
                day: 20,
                slot: LovePlusFriendModeHomeSlot.Slot2,
                dayKind: 0,
                selector: 0x01000211u,
                name: "BGM_034",
                restDay: true);

            RequireSchoolHoliday(new DateTime(2012, 3, 18), expected: true);
            RequireSchoolHoliday(new DateTime(2012, 4, 6), expected: true);
            RequireSchoolHoliday(new DateTime(2012, 4, 7), expected: false);
            RequireSchoolHoliday(new DateTime(2012, 7, 22), expected: true);
            RequireSchoolHoliday(new DateTime(2012, 8, 31), expected: true);
            RequireSchoolHoliday(new DateTime(2012, 9, 1), expected: false);
            RequireSchoolHoliday(new DateTime(2012, 11, 23), expected: true);
            RequireSchoolHoliday(new DateTime(2012, 12, 24), expected: true);
            RequireSchoolHoliday(new DateTime(2009, 9, 22), expected: true);

            Require(
                LovePlusFriendModeHomeBgmResolver.RequiredSelectors.Count == 20 &&
                LovePlusFriendModeHomeBgmResolver.RequiredSelectors.Distinct().Count() == 20,
                "portable FriendMode Home BGM closure contains two rest-day selectors, " +
                "twelve month selectors and six night selectors");
        }

        private static void RequireResolution(
            int year,
            int month,
            int day,
            LovePlusFriendModeHomeSlot slot,
            int dayKind,
            uint selector,
            string name,
            bool restDay)
        {
            var resolution = LovePlusFriendModeHomeBgmResolver.Resolve(
                new LovePlusFriendModeHomeBgmRequest(year, month, day, slot, dayKind));
            Require(
                resolution.Selector == selector &&
                resolution.Name == name &&
                resolution.DayKind == dayKind &&
                resolution.IsRestDayOverride == restDay,
                $"{year:0000}-{month:00}-{day:00} {slot} dayKind={dayKind} resolves {name}");
        }

        private static void RequireSchoolHoliday(DateTime date, bool expected)
        {
            Require(
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date) == expected,
                $"{date:yyyy-MM-dd} school-holiday predicate is {expected}");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Friend Mode Home BGM smoke failed: " + label);
            }
        }
    }
}
