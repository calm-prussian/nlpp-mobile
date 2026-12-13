using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed class LovePlusFriendModeHomeBgmRequest
    {
        public LovePlusFriendModeHomeBgmRequest(
            int calendarYear,
            int calendarMonth,
            int calendarDay,
            LovePlusFriendModeHomeSlot homeSlot,
            int dayKind)
        {
            if (calendarYear < 1 || calendarYear > 9999)
            {
                throw new ArgumentOutOfRangeException(nameof(calendarYear));
            }
            if (calendarMonth < 1 || calendarMonth > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(calendarMonth));
            }
            if (calendarDay < 1 ||
                calendarDay > DateTime.DaysInMonth(calendarYear, calendarMonth))
            {
                throw new ArgumentOutOfRangeException(nameof(calendarDay));
            }
            if ((int)homeSlot < (int)LovePlusFriendModeHomeSlot.Slot0 ||
                (int)homeSlot > (int)LovePlusFriendModeHomeSlot.Completed)
            {
                throw new ArgumentOutOfRangeException(nameof(homeSlot));
            }
            if (dayKind < 0 || dayKind > 6)
            {
                throw new ArgumentOutOfRangeException(nameof(dayKind));
            }

            CalendarYear = calendarYear;
            CalendarMonth = calendarMonth;
            CalendarDay = calendarDay;
            HomeSlot = homeSlot;
            DayKind = dayKind;
        }

        public int CalendarYear { get; }
        public int CalendarMonth { get; }
        public int CalendarDay { get; }
        public LovePlusFriendModeHomeSlot HomeSlot { get; }
        public int DayKind { get; }
    }

    public sealed class LovePlusFriendModeHomeBgmResolution
    {
        internal LovePlusFriendModeHomeBgmResolution(
            uint selector,
            string name,
            int virtualHour,
            int timeIndex,
            int dayKind,
            bool isRestDayOverride)
        {
            Selector = selector;
            Name = name;
            VirtualHour = virtualHour;
            TimeIndex = timeIndex;
            DayKind = dayKind;
            IsRestDayOverride = isRestDayOverride;
        }

        public uint Selector { get; }
        public string Name { get; }
        public int VirtualHour { get; }
        public int TimeIndex { get; }
        public int DayKind { get; }
        public bool IsRestDayOverride { get; }
    }

    /// <summary>
    /// Pure implementation of FriendMode HomeMenu (821fcc + 54 -> 4d92d8 ->
    /// 4dbd34(mode 0, date, calendar.dayKind)): mode-0 monthly daytime/night
    /// tables (7d5f70 / 7d5fd0) and dayKind-0 rest-day tracks (7d6030 / 7d6038).
    /// </summary>
    public static class LovePlusFriendModeHomeBgmResolver
    {
        public const uint RestDayDaytimeSelector = 0x01000211u;
        public const uint RestDayNightSelector = 0x01000219u;

        private static readonly uint[] DaytimeSelectors =
        {
            0x01000205u, 0x01000206u, 0x01000207u, 0x01000208u,
            0x01000209u, 0x0100020au, 0x0100020bu, 0x0100020cu,
            0x0100020du, 0x0100020eu, 0x0100020fu, 0x01000210u
        };

        private static readonly string[] DaytimeNames =
        {
            "BGM_028", "BGM_028B", "BGM_029", "BGM_029B",
            "BGM_030", "BGM_030B", "BGM_031", "BGM_031B",
            "BGM_032", "BGM_032B", "BGM_033", "BGM_033B"
        };

        private static readonly uint[] NightSelectors =
        {
            0x01000213u, 0x01000213u,
            0x01000214u, 0x01000214u,
            0x01000215u, 0x01000215u,
            0x01000216u, 0x01000216u,
            0x01000217u, 0x01000217u,
            0x01000218u, 0x01000218u
        };

        private static readonly uint[] requiredSelectors = BuildRequiredSelectors();

        public static IReadOnlyList<uint> RequiredSelectors => requiredSelectors;

        public static LovePlusFriendModeHomeBgmResolution Resolve(
            LovePlusFriendModeHomeBgmRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var virtualHour =
                LovePlusFriendModeHomeRoomResolver.VirtualHourForSlot(request.HomeSlot);
            var season =
                LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(request.CalendarMonth);
            var timeIndex =
                LovePlusFriendModeHomeRoomResolver.TimeIndexForSeasonalHour(
                    season,
                    virtualHour);
            var isNight = timeIndex == 2;
            if (request.DayKind == 0)
            {
                return new LovePlusFriendModeHomeBgmResolution(
                    isNight ? RestDayNightSelector : RestDayDaytimeSelector,
                    isNight ? "BGM_034C" : "BGM_034",
                    virtualHour,
                    timeIndex,
                    request.DayKind,
                    isRestDayOverride: true);
            }

            var selector = isNight
                ? NightSelectors[request.CalendarMonth - 1]
                : DaytimeSelectors[request.CalendarMonth - 1];
            var name = isNight
                ? $"BGM_{28 + (request.CalendarMonth - 1) / 2:000}C"
                : DaytimeNames[request.CalendarMonth - 1];
            return new LovePlusFriendModeHomeBgmResolution(
                selector,
                name,
                virtualHour,
                timeIndex,
                request.DayKind,
                isRestDayOverride: false);
        }

        private static uint[] BuildRequiredSelectors()
        {
            var result = new List<uint>
            {
                RestDayDaytimeSelector,
                RestDayNightSelector
            };
            result.AddRange(DaytimeSelectors);
            foreach (var selector in NightSelectors)
            {
                if (!result.Contains(selector))
                {
                    result.Add(selector);
                }
            }
            return result.ToArray();
        }
    }
}
