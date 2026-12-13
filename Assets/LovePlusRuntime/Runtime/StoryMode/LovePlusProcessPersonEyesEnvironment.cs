using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusRenewalEnvironment
    {
        //3645f0 uses the complete362644 SpotParam root table, with these
        //literal category overrides. Audio's nine schedule consumers are
        //only a subset and cannot stand in for this lookup.
        public static int ProcessPersonEyesRoot(int background)
        {
            if (background >= 36 && background <= 45 || background >= 221 && background <= 224 ||
                background >= 483 && background <= 485) return 6;
            if (background >= 168 && background <= 169 || background >= 219 && background <= 220 ||
                background == 489) return 5;
            var index = background >= 0 && background < 467 ? background :
                background >= 5000 && background <= 5170 ? background - 4533 : -1;
            return index < 0 ? -1 : PersonEyesSpotRoots[index];
        }

        /// <summary>3645f0 baseline using the actual global Map download
        /// observation, full SpotMood and independent weekly programme tables.
        /// The optional programme provider admits original-oracle service
        /// inputs; production uses the original recovered weekly tables.</summary>
        public static int ResolveProcessPersonEyes(int background, DateTime clock,
            Func<int, bool> calendarQuery, bool schoolHoliday,
            Func<int, LovePlusSpotScheduleContext> readGlobalMap,
            Func<DateTime, int, int> programme = null)
        {
            if (readGlobalMap == null) throw new ArgumentNullException(nameof(readGlobalMap));
            // These backgrounds return zero for every Map root and category.
            // An older save can lack the download data without affecting this result.
            if (background >= 483 && background <= 485 || background == 489) return 0;
            var root = ProcessPersonEyesRoot(background);
            LovePlusSpotScheduleContext context = null;
            if (root != -1)
            {
                context = readGlobalMap(root) ?? throw new NotSupportedException("The global Map observation is unavailable.");
                if (context.CurrentSpotRoot == root) return 0;
            }
            var mood = FindSpotMood(background, clock, calendarQuery, schoolHoliday, programme);
            if (mood == null) return 2;
            context ??= readGlobalMap(root) ?? throw new NotSupportedException("The global Map grade observation is unavailable.");
            var eyes = mood[8];
            return context.SpotRootCategory < 3 ? Math.Max(0, eyes - 1) :
                context.SpotRootCategory > 3 ? Math.Min(4, eyes + 1) : eyes;
        }

        //361f9c reads the same matching row as3645f0, using its separate
        //special-spot byte and the current downloaded root from362928.
        internal static bool ResolveProcessSpotMood(int background, DateTime clock,
            Func<int, bool> calendarQuery, Func<int> readCurrentSpotRoot)
        {
            if (background >= 483 && background <= 485) return true;
            var root = ProcessPersonEyesRoot(background);
            if (root != -1)
            {
                if (readCurrentSpotRoot == null)
                    throw new NotSupportedException("The global Map's current Spot root is unavailable.");
                if (readCurrentSpotRoot() == root) return true;
            }
            if (background == 489) return false;
            var mood = FindSpotMood(background, clock, calendarQuery,
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock));
            return mood != null && mood[9] != 0;
        }

        private static readonly int[] SpotMoodCalendarQueries = { 115, 121, 127, 117, 112, 128, 3 };

        private static int[] FindSpotMood(int background, DateTime clock, Func<int, bool> calendarQuery,
            bool schoolHoliday, Func<DateTime, int, int> programme = null)
        {
            programme ??= LovePlusLoverSpotProgrammes.Category;
            var cinema = programme(clock, 2);
            var show = programme(clock, 0);
            var gallery = programme(clock, 1);
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour);
            var timeBit = band == 1 || band == 2 ? 2 : band == 3 ? 4 : band == 4 ? 8 : 16;
            var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(clock.Month);
            int[] match = null;
            foreach (var row in Mood)
            {
                //SpotMood stores the same compact467..637 indices as
                //SpotParam;362ea4 expands them to logical5000..5170.
                var logical = row[0] < 467 ? row[0] : row[0] < 638 ? row[0] + 4533 : -1;
                if (logical != background || (row[5] & timeBit) == 0) continue;
                var admitted = true;
                for (var index = 0; index < 6; index++)
                {
                    var flag = index < 5 ? (row[4] & (8 << index)) != 0 : (row[5] & 1) != 0;
                    if (flag && cinema != index) admitted = false;
                    flag = index < 3 ? (row[5] & (32 << index)) != 0 : (row[6] & (1 << (index - 3))) != 0;
                    if (flag && show != index) admitted = false;
                }
                for (var index = 0; index < 7; index++)
                {
                    var flag = index < 5 ? (row[6] & (8 << index)) != 0 : (row[7] & (1 << (index - 5))) != 0;
                    if (flag && gallery != index) admitted = false;
                }
                if (!admitted) continue;
                var months = row[1] | row[2] << 8;
                var matches = (months & (1 << (clock.Month - 1))) != 0 ||
                    (months & (1 << (season + 12))) != 0 ||
                    (row[3] & 128) != 0 && clock.DayOfWeek == DayOfWeek.Sunday ||
                    (row[4] & 1) != 0 && schoolHoliday;
                if ((row[4] & 6) != 0)
                {
                    //362ea4 adds0x48190800 SDK milliseconds: fourteen days.
                    var same = cinema == programme(clock.AddDays(14), 2);
                    matches |= (row[4] & 2) != 0 && same || (row[4] & 4) != 0 && !same;
                }
                for (var bit = 0; bit < SpotMoodCalendarQueries.Length; bit++)
                    if ((row[3] & (1 << bit)) != 0)
                        matches |= (calendarQuery ?? throw new NotSupportedException("The original Calendar query owner is unavailable."))(SpotMoodCalendarQueries[bit]);
                if (matches) match = row; //Original last matching row wins.
            }
            return match;
        }
    }
}
