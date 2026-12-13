using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        private void PrepareTravelSpecialFashion(DateTime clock)
        {
            if (HomeOutfit?.Casual == null || HomeOutfit.Coordinate.Temporary != null)
                throw new InvalidOperationException("Travel context26 requires its live casual owner and absent temporary owner.");
            var lover = Progression.LoverMode;
            var appearance = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var value) ? value :
                throw new InvalidOperationException("Original secondary item ownership is unavailable.");
            var prepared = LovePlusLoverTravelSpecialCoordinate.Prepare((uint)lover.GirlId, clock,
                lover.CharacterType.Value, lover.Feeling.Value, appearance, relationship, owns,
                lover.Inventory.ReadDateAccessoryOwnership, State.NextRandom, 1,
                unchecked((short)new LovePlusPlayerAbilityState(State).Get(3)), HomeOutfit.Casual,
                State.ReadU8Flag(0x0400083b) != 0);
            prepared.Coordinate.ChangeFlags = HomeOutfit.Coordinate.ChangeFlags;
            prepared.Coordinate.AccessoryToCheck = HomeOutfit.Coordinate.AccessoryToCheck;
            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                { Owner = appearance, Relationship = relationship });
            HomeOutfit = prepared;
        }
    }
}
