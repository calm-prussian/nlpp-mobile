using System;

namespace LovePlus.Scenario
{
    /// <summary>4d0e50's actual22c4b4/259254 post-update owners.</summary>
    public static class LovePlusLoverClockPostRepair
    {
        //7b93b0, selected by26c1a8 and narrowed through signed16.
        private static readonly int[] FriendshipThresholds =
        { -6, 1, 100, 250, 750, 1200, 2500, 3500, 5000, 7500, 9999, 13000,
            14500, 16250, 18250, 20500, 23000, 25750, 28750, 32000, 35500, 39250, 43250, 47500 };
        public static void Apply(ScenarioGameState state, LovePlusLoverModeState lover)
        {
            if (state == null || lover?.Inventory == null || lover.Appearance == null || !lover.Friendship.HasValue ||
                !lover.CharacterType.HasValue) throw new NotSupportedException("Original clock post-update owners are unavailable.");
            var inventory = lover.Inventory; inventory.Validate();
            if (state.ReadU8Flag(0x0400081f) == 0)
            {
                for (var item = 0; item < 513; ++item)
                {
                    if (!inventory.owned[item]) continue;
                    if (!inventory.TryReadSecondaryOwned(item, out var secondary))
                        throw new NotSupportedException("Original given-item ownership bank is unavailable.");
                    if (!secondary || inventory.status[item] == 1) continue;
                    //48f7c4 ->48bd38, leaves secondary ownership and status intact.
                    inventory.owned[item] = false;
                    if (inventory.selected2 == item) inventory.selected2 = -1;
                    if (inventory.selected3 == item) inventory.selected3 = -1;
                    if (inventory.selected5 == item) inventory.selected5 = -1;
                    if (inventory.selected7 == item) inventory.selected7 = -1;
                }
                state.WriteU8Flag(0x0400081f, 1);
            }
            var special = new LovePlusLoverSpecialItemState(state); var minimum = 0;
            for (uint index = 0; index < 22; ++index)
            {
                if (!special.TryOwns(index + 144, out var owns))
                    throw new NotSupportedException("Original friendship-unlock bank is unavailable.");
                if (owns) minimum = index == 0 ? 0 : unchecked((short)FriendshipThresholds[index + 1]);
            }
            if (lover.Friendship.Value < minimum) lover.AddFriendshipDelta(minimum - lover.Friendship.Value);
            var appearance = lover.Appearance;
            if (!appearance.style_263.HasValue || !appearance.nightwear_palette_268.HasValue)
                throw new NotSupportedException("Original clock clothing preference is unavailable.");
            if (appearance.style_263 > 2)
            {
                appearance.style_score_265 = appearance.style_score_266 = appearance.style_score_267 = 0;
                appearance.style_263 = LovePlusLoverClothingSelection.InitialStyle((uint)lover.GirlId, (uint)lover.CharacterType.Value);
            }
            if (appearance.nightwear_palette_268 > 4) appearance.nightwear_palette_268 = 0;
            LovePlusLoverCompletionFlags.ApplyObservedCompletionFlags(state);
        }
    }
}
