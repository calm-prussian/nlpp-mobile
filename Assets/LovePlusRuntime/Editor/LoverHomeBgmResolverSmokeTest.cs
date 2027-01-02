using System;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeBgmResolverSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_LOVER_HOME_BGM_OK");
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
            for (var month = 1; month <= 12; month++)
            {
                var date = new DateTime(2026, month, 8);
                var holiday = LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date);
                for (var hour = 0; hour < 24; hour++)
                {
                    var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(month);
                    var night = LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(season, hour) == 2;
                    var expected = night ? 0x0100029du + (uint)((month - 1) / 2) : 0x0100028fu + (uint)(month - 1);
                    if (holiday) expected = night ? 0x010002a3u : 0x0100029bu;
                    Require(date.AddHours(hour), expected);
                }
            }

            Require(new DateTime(2026, 1, 1, 0, 0, 0), 0x01000231u);
            Require(new DateTime(2026, 1, 7, 23, 0, 0), 0x01000231u);
            Require(new DateTime(2026, 4, 1, 12, 0, 0), 0x0100029bu);
            Require(new DateTime(2026, 4, 1, 0, 0, 0), 0x010002a3u);
            Require(new DateTime(2026, 10, 28, 5, 59, 0), 0x010002a1u);
            Require(new DateTime(2026, 10, 28, 6, 0, 0), 0x01000298u);
            Require(new DateTime(2026, 10, 28, 17, 59, 0), 0x01000298u);
            Require(new DateTime(2026, 10, 28, 18, 0, 0), 0x010002a1u);
            // 0x004dbd34 -> 0x003ca580 -> 0x003ca430(0x6f): Sunday matches Today::Rtm::IsSchoolHoliday,
            // while 2026-12-22 Tuesday before native winter vacation remains an ordinary December weekday.
            Require(new DateTime(2026, 10, 18, 12, 0, 0), 0x0100029bu);
            Require(new DateTime(2026, 12, 22, 12, 0, 0), 0x0100029au);
        }

        private static void Require(DateTime observedAt, uint expected)
        {
            var actual = LovePlusLoverHomeBgmResolver.ResolveSelector(observedAt);
            if (actual != expected)
            {
                throw new InvalidOperationException(
                    $"RTM Home music at {observedAt:O}: expected 0x{expected:x8}, got 0x{actual:x8}");
            }
        }
    }
}
