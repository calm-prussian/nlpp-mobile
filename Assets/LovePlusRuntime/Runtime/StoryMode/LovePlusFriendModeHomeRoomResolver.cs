using System;

namespace LovePlus.Scenario
{
    public enum LovePlusFriendModeHomeSlot
    {
        Slot0 = 0,
        Slot1 = 1,
        Slot2 = 2,
        Slot3 = 3,
        Completed = 4
    }

    public sealed class LovePlusFriendModeHomeRoomRequest
    {
        public LovePlusFriendModeHomeRoomRequest(
            int roomStyle,
            int calendarMonth,
            LovePlusFriendModeHomeSlot homeSlot)
        {
            if (roomStyle < 0 || roomStyle > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(roomStyle));
            }
            if (calendarMonth < 1 || calendarMonth > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(calendarMonth));
            }
            if ((int)homeSlot < (int)LovePlusFriendModeHomeSlot.Slot0 ||
                (int)homeSlot > (int)LovePlusFriendModeHomeSlot.Completed)
            {
                throw new ArgumentOutOfRangeException(nameof(homeSlot));
            }

            RoomStyle = roomStyle;
            CalendarMonth = calendarMonth;
            HomeSlot = homeSlot;
        }

        public int RoomStyle { get; }
        public int CalendarMonth { get; }
        public LovePlusFriendModeHomeSlot HomeSlot { get; }
    }

    public sealed class LovePlusFriendModeHomeRoomResolution
    {
        internal LovePlusFriendModeHomeRoomResolution(
            int roomStyle,
            int seasonIndex,
            int virtualHour,
            int timeIndex,
            int backgroundId,
            string resourcePath)
        {
            RoomStyle = roomStyle;
            SeasonIndex = seasonIndex;
            VirtualHour = virtualHour;
            TimeIndex = timeIndex;
            BackgroundId = backgroundId;
            ResourcePath = resourcePath;
        }

        public int RoomStyle { get; }
        public int SeasonIndex { get; }
        public int VirtualHour { get; }
        public int TimeIndex { get; }
        public int BackgroundId { get; }
        public string ResourcePath { get; }
    }

    /// <summary>
    /// Pure implementation of the original FriendMode Home selector-489 room
    /// background calculation. It owns no Unity objects and performs no I/O.
    /// </summary>
    public static class LovePlusFriendModeHomeRoomResolver
    {
        public const int FirstBackgroundId = 11016;
        public const int LastBackgroundId = 11063;
        public const string ResourceDirectory =
            "LovePlusDemo/Backgrounds/Recovered/Package_00000";

        private static readonly int[] DayStartHours = { 6, 5, 6, 7 };
        private static readonly int[] EveningStartHours = { 17, 18, 17, 16 };
        private static readonly int[] NightStartHours = { 18, 19, 18, 17 };

        public static LovePlusFriendModeHomeRoomResolution Resolve(
            LovePlusFriendModeHomeRoomRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var seasonIndex = SeasonIndexForMonth(request.CalendarMonth);
            var virtualHour = VirtualHourForSlot(request.HomeSlot);
            return Resolve(request.RoomStyle, seasonIndex, virtualHour,
                TimeIndexForSeasonalHour(seasonIndex, virtualHour));
        }

        public static LovePlusFriendModeHomeRoomResolution ResolveRealtime(int roomStyle, DateTime clock, bool lightsOff)
        {
            if (roomStyle < 0 || roomStyle > 2)
                throw new ArgumentOutOfRangeException(nameof(roomStyle));
            var season = SeasonIndexForMonth(clock.Month);
            return Resolve(roomStyle, season, clock.Hour,
                lightsOff ? 3 : TimeIndexForSeasonalHour(season, clock.Hour));
        }

        private static LovePlusFriendModeHomeRoomResolution Resolve(int roomStyle, int seasonIndex, int virtualHour, int timeIndex)
        {
            var backgroundId =
                FirstBackgroundId +
                roomStyle * 16 +
                seasonIndex * 4 +
                timeIndex;
            var resourcePath =
                $"{ResourceDirectory}/bg_{roomStyle:0000}_{seasonIndex}{timeIndex}";
            return new LovePlusFriendModeHomeRoomResolution(
                roomStyle,
                seasonIndex,
                virtualHour,
                timeIndex,
                backgroundId,
                resourcePath);
        }

        public static int SeasonIndexForMonth(int month)
        {
            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month));
            }
            if (month >= 3 && month <= 5)
            {
                return 0;
            }
            if (month >= 6 && month <= 8)
            {
                return 1;
            }
            if (month >= 9 && month <= 11)
            {
                return 2;
            }
            return 3;
        }

        public static int VirtualHourForSlot(LovePlusFriendModeHomeSlot slot)
        {
            switch (slot)
            {
                case LovePlusFriendModeHomeSlot.Slot0:
                    return 8;
                case LovePlusFriendModeHomeSlot.Slot1:
                    return 12;
                case LovePlusFriendModeHomeSlot.Slot2:
                    return 15;
                case LovePlusFriendModeHomeSlot.Slot3:
                    return 18;
                case LovePlusFriendModeHomeSlot.Completed:
                    return 21;
                default:
                    throw new ArgumentOutOfRangeException(nameof(slot));
            }
        }

        public static int TimeIndexForSeasonalHour(int seasonIndex, int hour)
        {
            if (seasonIndex < 0 || seasonIndex > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(seasonIndex));
            }
            if (hour < 0 || hour > 23)
            {
                throw new ArgumentOutOfRangeException(nameof(hour));
            }
            if (hour < DayStartHours[seasonIndex])
            {
                return 2;
            }
            if (hour < EveningStartHours[seasonIndex])
            {
                return 0;
            }
            if (hour < NightStartHours[seasonIndex])
            {
                return 1;
            }
            return 2;
        }
    }
}
