using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverTravelSpecialCoordinate
    {
        /// <summary>419320 context26 on TripHome's existing Fashion+44.
        /// TripHome has no DatePlay temporary+40; retains private clothes while
        /// updating their accessory snapshot.</summary>
        public static LovePlusLoverTravelCoordinate.Prepared Prepare(uint girl, DateTime clock,
            int personality, int feeling, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relationship, Func<int, bool> owns,
            Func<int, bool> ownsSpecial, Func<uint, uint> random, byte equipment,
            int charm, LovePlusCoordinateAppearance previousCasual, bool specialEvent)
        {
            if (girl >= 3 || owner == null || relationship == null || previousCasual == null)
                throw new ArgumentException("Original TripHome context26 owners are required.");
            owner.EnsureInitializedForFashion(girl, checked((uint)personality));
            var selected = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment).Appearance;
            var initialHair = selected.Hair;
            var clothes = LovePlusLoverDateClothing.ResolveTravelSpecial((int)girl, clock.Month, personality,
                owner, owns, random,
                () => LovePlusLoverMeetingCoordinate.ResolveSchoolFallback(girl, clock.Month, personality, equipment, owner));
            Array.Copy(clothes.Selectors, selected.Cloth, 4);
            for (var i = 0; i < 4; ++i) selected.Variants[i] = clothes.Variants[i];
            var result = LovePlusLoverDateCoordinate.Complete(girl, 26, selected, initialHair,
                clothes.BodyStyle, clock.Month, personality,
                LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling), charm, 0, -1,
                owner, owns, ownsSpecial, random, previousCasual, specialEvent: specialEvent);
            if (!result.Appearance.Items.Contains(729))
            {
                var slot = Array.FindIndex(result.Appearance.Items, 4, 3, value => value == -1);
                result.Appearance.Items[slot < 0 ? 4 : slot] = 729;
            }
            var casual = previousCasual.Copy();
            casual.CopyItemsFrom(result.SnapshotItems);
            owner.casual_descriptor_0c = casual.Copy();
            result.Appearance.Items[2] = -1;
            result.Temporary = null;
            return new LovePlusLoverTravelCoordinate.Prepared
            {
                Context = 26, Visible = result.Appearance, Casual = casual,
                BodyStyle = clothes.BodyStyle, Coordinate = result
            };
        }
    }
}
