using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Read-only Home browser projection; never applies the displayed effects.</summary>
    public static partial class LovePlusTownMapPresentationRules
    {
        public static int Lighting(DateTime date) => LightingHours[date.Month - 1][date.Hour];

        public static int ProgressPercent(ScenarioGameState state, int spot)
        {
            var indices = LovePlusFriendSpotHistoryTable.SpotIndices;
            if (spot < 0 || spot >= indices.Length || indices[spot] < 0) return 0;
            var record = LovePlusFriendSpotHistory.ReadRecord(state, indices[spot]);
            return (record & 1) == 0 ? 0 : Progress[(record >> 8) & 255];
        }

        public static int[] HomeAttributes(int spot)
        {
            var source = EffectSources.FirstOrDefault(row => row[0] == spot);
            if (source == null) throw new ArgumentOutOfRangeException(nameof(spot));
            var up = 4; var down = 4;
            for (var index = 0; index < 4; index++)
            {
                if (source[index + 1] > 0) up = index;
                if (source[index + 1] < 0) down = index;
            }
            //4d5b6c supplies three UP arrows and one DOWN arrow in Home/outing mode.
            return new[] { up, down, 3, -1 };
        }
    }
}
