using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Local six-slot description builder4d3954, original TRB0302 indices.</summary>
    public static partial class LovePlusTownMapInfo
    {
        public static IReadOnlyList<int> Texts(int spot, DateTime date)
        {
            var row = Base.FirstOrDefault(value => value[0] == spot);
            if (row == null) throw new ArgumentOutOfRangeException(nameof(spot));
            var output = new List<int> { row[1] };
            var week = Week(date);
            if (spot == 301) AddProgramme(output, Exhibition, Programme[week][0], false);
            else if (spot == 101) AddProgramme(output, Museum, Programme[week][1], false);
            else if (spot == 3)
            {
                var programme = Programme[week][2];
                var changing = Programme[Week(date.AddDays(7))][2] != programme || Programme[Week(date.AddDays(14))][2] != programme;
                AddProgramme(output, Aquarium, programme, changing);
            }
            if (spot == 104) output.Add(Cafe[week % 7]);
            return output.AsReadOnly();
        }
        private static int Week(DateTime date)
            => ((date.DayOfYear - 1 + (int)new DateTime(date.Year, 1, 1).DayOfWeek) / 7) % 52 + 1;
        private static void AddProgramme(List<int> result, int[][] table, int programme, bool changing)
        {
            var row = table.FirstOrDefault(value => value[0] == programme);
            if (row != null) result.Add(row[changing ? 2 : 1]);
        }
    }
}
