using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodRecord
    {
        public static uint RecipeQuery(ScenarioGameState state, uint native, int arity, uint first, uint second,
            Func<uint, uint> nextRandom = null)
        {
            if (arity != (native == 919 ? 2 : 1)) return (uint)arity;
            if (native == 915) return RecipeMetadata[first < RecipeMetadata.Length ? first : 0];
            if (native == 917)
            {
                var flag = unchecked(0x0400020a + first);
                return LovePlusFriendByteFlagTable.Contains(flag) ? state.ReadU8Flag(flag) : 0;
            }
            if (native != 919) throw new ArgumentOutOfRangeException(nameof(native));
            var all = new List<uint>();
            for (var recipe = 1u; recipe <= 106; recipe++)
                if (state.ReadBitFlag(0x0400004e + recipe) != 0) all.Add(recipe);
            var matching = all.Where(recipe => unchecked((uint)Genres[recipe]) == first).ToArray();
            var choices = matching.Length > 0 ? matching : all.ToArray();
            if (choices.Length == 0) return 1;
            return choices[(nextRandom ?? state.NextRandom)((uint)choices.Length)] + (second == 0 ? 106u : 0u);
        }

        public static void ConfigureRecipeCountQuery(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            commands.Register(917, LovePlusFoodProgressionCommands.Execute, replace: true);
        }

        public static void ConfigureRecipeQueries(NativeCommandRegistry commands)
        {
            ConfigureRecipeCountQuery(commands);
            foreach (var native in new uint[] { 915 })
                commands.Register(native, LovePlusFoodProgressionCommands.Execute, replace: true);
            commands.Register(919, LovePlusFoodProgressionCommands.Execute, replace: true);
        }
    }
}
