using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        //The existing TripHome Fashion+44 survives script stages and all ordinary
        //coordinate changes. Context0/1/2 never create a DatePlay temporary+40.
        private void PrepareTravelOrdinaryFashion(int context, DateTime clock)
        {
            if ((uint)context > 2) throw new ArgumentOutOfRangeException(nameof(context));
            if (HomeOutfit?.Casual == null || HomeOutfit.Coordinate.Temporary != null)
                throw new InvalidOperationException("Travel ordinary fashion requires its live casual owner and absent temporary owner.");
            var lover = Progression.LoverMode;
            var appearance = lover.Appearance.Copy();
            var relationship = lover.FashionRelationship.Copy();
            Func<int, bool> owns = id => lover.Inventory.TryReadSecondaryOwned(id, out var value) ? value :
                throw new InvalidOperationException("Original secondary item ownership is unavailable.");
            var charm = unchecked((short)new LovePlusPlayerAbilityState(State).Get(3));
            var special = State.ReadU8Flag(0x0400083b) != 0;
            LovePlusCoordinateAppearance visible, casual;
            LovePlusLoverDateCoordinate.Result coordinate;
            int bodyStyle;
            if (context == 2)
            {
                var prepared = LovePlusLoverCasualCoordinate.Prepare((uint)lover.GirlId, context, clock,
                    lover.CharacterType.Value, lover.Feeling.Value, appearance, relationship, owns,
                    lover.Inventory.ReadDateAccessoryOwnership, State.NextRandom, 1, charm, HomeOutfit.Casual, special);
                visible = prepared.Visible;
                casual = prepared.Casual;
                coordinate = prepared.Coordinate;
                bodyStyle = prepared.BodyStyle;
            }
            else
            {
                var prepared = LovePlusLoverMeetingCoordinate.Prepare((uint)lover.GirlId, context, clock,
                    Process.CurrentBackground, lover.CharacterType.Value, lover.Feeling.Value, appearance,
                    relationship, owns, lover.Inventory.ReadDateAccessoryOwnership, State.NextRandom, 1, charm,
                    State, LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock), HomeOutfit.Casual, special);
                visible = prepared.Visible;
                casual = prepared.Casual;
                coordinate = prepared.Coordinate;
                bodyStyle = prepared.BodyStyle;
            }
            coordinate.Temporary = null;
            //Outside the date/swim-exposure producer, these existing runtime
            //Fashion fields are retained by419320 rather than reset on each43.
            coordinate.ChangeFlags = HomeOutfit.Coordinate.ChangeFlags;
            coordinate.AccessoryToCheck = HomeOutfit.Coordinate.AccessoryToCheck;
            lover.ApplyPreparedDateAppearance(new LovePlusLoverDateCoordinate.PreparedOutfit
                { Owner = appearance, Relationship = relationship });
            HomeOutfit = new LovePlusLoverTravelCoordinate.Prepared
            {
                Context = context, Visible = visible, Casual = casual,
                BodyStyle = bodyStyle, Coordinate = coordinate
            };
        }
    }
}
