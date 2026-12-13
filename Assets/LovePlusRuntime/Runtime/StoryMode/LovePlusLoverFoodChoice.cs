using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodChoice
    {
        //263020 and261334. The process's +78 bit owner tracks previously eaten
        //food; this is independent of recipe skill bytes and UI selection.
        public static int Select(ScenarioGameState game, uint menu, int month, int hunger = -1)
        {
            if (game == null) throw new ArgumentNullException(nameof(game));
            return Select(game.ReadBitFlag, game.NextRandom, menu, month, hunger);
        }

        //Process+78 may be absent or point at a different bank from the owner
        //of the shared global RNG. A null reader is an observed absent Bit.
        public static int Select(Func<uint, uint> readEaten, Func<uint, uint> nextRandom,
            uint menu, int month, int hunger = -1)
        {
            if (nextRandom == null) throw new ArgumentNullException(nameof(nextRandom));
            var all = Foods(menu, 0);
            if (all.Count == 0) return 1;
            var seasonal = Foods(menu, month);
            IReadOnlyList<int> choices = seasonal;
            if (seasonal.Count > 0 && hunger >= 0)
            {
                var small = seasonal.Where(food => Portions[food] == 1).ToArray();
                var large = seasonal.Where(food => Portions[food] == 3).ToArray();
                var medium = seasonal.Where(food => Portions[food] != 1 && Portions[food] != 3).ToArray();
                if (hunger >= 4) choices = large.Length > 0 ? large : medium.Length > 0 ? medium : small;
                else if (hunger < 2) choices = small.Length > 0 ? small : medium.Length > 0 ? medium : large;
                else
                {
                    var preferMedium = small.Length + large.Length == 0 || nextRandom(100) < 70;
                    choices = medium.Length > 0 && preferMedium ? medium : small.Length > 0 ? small : large;
                }
            }
            if (choices.Count > 0) return Pick(readEaten, nextRandom, choices, choices.Count == 1 ? 1 : 3);
            return Pick(readEaten, nextRandom, all, 3); //263020 fallback always permits three draws.
        }
        //2636d0: exact membership, independent of season and process presence.
        public static bool BelongsToMenu(uint food, uint menu) =>
            Foods(menu, 0).Any(candidate => unchecked((uint)candidate) == food);

        private static IReadOnlyList<int> Foods(uint menu, int month) =>
            Menus[LovePlusLoverShopCatalog.Season(month)][menu < 29 ? (int)menu : 1];
        private static int Pick(Func<uint, uint> readEaten, Func<uint, uint> nextRandom,
            IReadOnlyList<int> foods, int attempts)
        {
            var food = 1;
            for (var i = 0; i < attempts; i++)
            {
                food = foods[(int)nextRandom((uint)foods.Count)];
                var flag = unchecked((uint)food + ((uint)(food - 1) < 600 ? 0x0400013cu : 0x040003ebu));
                if (readEaten == null || food > 630 || readEaten(flag) == 0) break;
            }
            return food;
        }
    }
}
