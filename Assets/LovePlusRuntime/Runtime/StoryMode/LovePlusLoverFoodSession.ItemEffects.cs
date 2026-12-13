using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodSession
    {
        //260d5c applies the already selected item. Inventory consumption is the
        //caller's separate responsibility, not a side effect of native886.
        public static void ApplyFoodItem(ScenarioGameState state, uint item)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (unchecked(item - 388) <= 14)
            {
                var genre = item < 393 ? item - 388 : item < 398 ? item - 393 : item - 398;
                var increment = item < 393 ? 10 : item < 398 ? 2 : -10;
                LovePlusLoverFoodRecord.AddSkillByGenre(state, genre, increment);
                return;
            }
            var flag = unchecked(item + 0x03ffffa9u);
            if (!LovePlusFriendByteFlagTable.Contains(flag)) return;
            var incrementBonus = unchecked(3 - unchecked((int)item - 403) / 5);
            var value = unchecked((int)state.ReadU8Flag(flag) + incrementBonus);
            state.WriteU8Flag(flag, (uint)Math.Max(0, Math.Min(255, value)));
        }
    }
}
