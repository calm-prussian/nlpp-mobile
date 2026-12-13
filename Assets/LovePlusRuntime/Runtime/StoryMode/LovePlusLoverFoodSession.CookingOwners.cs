using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverFoodSession
    {
        private Func<uint> cookingGirl;
        private LovePlusLoverItemInventory cookingInventory;
        private bool cookingOwnersBound, debugCookingOverride;

        // ScriptProcess+74 relationship getter7291c0 and+84 ItemMaster.
        // The caller may explicitly bind null for a genuinely absent ItemMaster;
        // an unbound session does not silently treat unknown inventory as empty.
        public void BindCookingOwners(Func<uint> currentGirl, LovePlusLoverItemInventory inventory,
            bool debugOverride = false)
        {
            cookingGirl = currentGirl ?? throw new ArgumentNullException(nameof(currentGirl));
            cookingInventory = inventory; debugCookingOverride = debugOverride; cookingOwnersBound = true;
        }
        public static int CookingRating(ScenarioGameState state, uint girl, int genre, bool debugOverride)
        {
            if (debugOverride) return 5;
            var rating = LovePlusLoverFoodRecord.Rating(state, genre);
            return rating == 0 && girl == 0 && genre == 4 ? 2 : rating;
        }

        internal static void ConfigureDateCookingRating(NativeCommandRegistry commands,
            LovePlusLoverModeState lover, byte scriptReplay, LovePlusLoverDateScriptState date)
        {
            commands.Register(1102, c =>
            {
                if (c.Arguments.Count != 1) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                //3fdb80: ScriptProcess+298 selects the archived byte when a Date exists.
                //The supported Date archive has version17.
                if (scriptReplay == 1 && date != null) return ScenarioCommandResult.Completed(date.CachedCookingRating);
                var girl = lover?.NativeMode == 2 ? (uint)lover.GirlId : uint.MaxValue;
                var rating = (byte)CookingRating(c.GameState, girl, unchecked((int)c.RequireLastArgument()), debugOverride: false);
                date?.StoreCookingRating(rating);
                return ScenarioCommandResult.Completed(rating);
            }, replace: true);
        }

    }
}
