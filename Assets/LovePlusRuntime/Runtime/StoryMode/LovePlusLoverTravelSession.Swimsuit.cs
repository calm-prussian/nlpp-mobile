using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        //41fb88's +50 cache belongs to this live TripHome Fashion owner.
        //It is independent from both archived departure outfit descriptors.
        private readonly LovePlusLoverSwimsuit.Cache travelSwimsuit = new LovePlusLoverSwimsuit.Cache();
        private LovePlusCoordinateAppearance recordedSwimsuit;

        private void PrepareTravelSwimsuit(DateTime clock, int background)
        {
            var lover = Progression.LoverMode;
            Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var value) ? value :
                throw new InvalidOperationException("Original secondary item ownership is unavailable.");
            var prepared = LovePlusLoverSwimsuit.Prepare((uint)lover.GirlId, clock, background,
                lover.CharacterType.Value, lover.Feeling.Value,
                unchecked((short)new LovePlusPlayerAbilityState(State).Get(3)),
                lover.Appearance, lover.FashionRelationship, owns, lover.Inventory.ReadDateAccessoryOwnership,
                State.NextRandom, travelSwimsuit, State, HomeOutfit.Coordinate.Temporary, HomeOutfit.Casual,
                HomeOutfit.Coordinate.ChangeFlags, HomeOutfit.Coordinate.AccessoryToCheck);
            lover.ApplyPreparedDateAppearance(prepared);
            HomeOutfit = new LovePlusLoverTravelCoordinate.Prepared
            {
                Context = 4,
                Visible = prepared.Coordinate.Appearance,
                Casual = prepared.Casual,
                BodyStyle = prepared.Clothing.BodyStyle,
                Coordinate = prepared.Coordinate
            };
        }
    }
}
