using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverMeetingCoordinate
    {
        public static Prepared PrepareLook(uint girl, int context, DateTime clock, int background,
            int personality, int feeling, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relationship, Func<int, bool> owns,
            Func<int, bool> ownsSpecial, Func<uint, uint> random, byte equipment, int charm,
            ref int lookKind, LovePlusCoordinateAppearance previousCasual = null, bool specialEvent = false,
            LovePlusCoordinateAppearance temporary = null)
        {
            if (girl >= 3 || context < 16 || context > 18) throw new ArgumentOutOfRangeException();
            if (owner == null || relationship == null || owns == null || ownsSpecial == null || random == null)
                throw new ArgumentNullException();
            owner.EnsureInitializedForFashion(girl, (uint)personality);
            if (!owner.style_263.HasValue || owner.clothing_owned_1f4?.Length != 6 || owner.clothing_seen_298?.Length != 4)
                throw new NotSupportedException("Original look ownership/style is unavailable.");
            if (lookKind == -1) lookKind = SelectLookKind(girl, owner, owns, random);
            if (lookKind < 0 || lookKind > 4) throw new NotSupportedException("Original look kind is outside the recovered range.");
            var casual = (previousCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance()).Copy();
            var selected = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment).Appearance;
            //419320 creates Fashion+44 from the saved descriptor before41ec18.
            //When active, Fashion+40 supplies clothes/hair/color instead.
            if (temporary != null)
            {
                Array.Copy(temporary.Cloth, selected.Cloth, 4);
                Array.Copy(temporary.Variants, selected.Variants, 4);
                selected.Hair = temporary.Hair;
                selected.Color = (uint[])temporary.Color.Clone();
                selected.ColorKind = temporary.ColorKind;
            }
            else
            {
                Array.Copy(casual.Cloth, selected.Cloth, 4);
                Array.Copy(casual.Variants, selected.Variants, 4);
            }
            var initialHair = selected.Hair;
            var body = LookBodies[((int)girl * 3 + context - 16) * 12 + clock.Month - 1][lookKind];
            var bodyStyle = SetBody(girl, body, selected, owner, LookSetters);
            var result = LovePlusLoverDateCoordinate.Complete(girl, context, selected, initialHair, bodyStyle,
                clock.Month, personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, 0, background, owner, owns, ownsSpecial, random, temporary, specialEvent: specialEvent);
            //The common tail constructs +44 from the saved private descriptor,
            //retaining its clothes while updating the accessory snapshot when +40 is absent.
            if (temporary == null)
            {
                casual.CopyItemsFrom(result.SnapshotItems); owner.casual_descriptor_0c = casual.Copy();
            }
            result.Temporary = temporary?.Copy();
            return new Prepared { Context = context, BodyStyle = bodyStyle, Visible = result.Appearance,
                Casual = casual, Coordinate = result };
        }

        private static int SelectLookKind(uint girl, LovePlusLoverAppearanceState owner,
            Func<int, bool> owns, Func<uint, uint> random)
        {
            var ordinal = 0; var ownedCount = 0; var last = -1;
            var pool = LookPools[girl];
            for (var index = 0; index < pool.Length; index += 2)
            {
                var item = pool[index];
                if (item < 0) continue;
                ordinal++;
                if (!owns(item)) continue;
                if (!LookOwnedBit(owner, pool[index + 1])) return ordinal;
                ownedCount++; last = ordinal;
            }
            var fallback = LookFallbacks[girl];
            var fallbackOwned = fallback[0] >= 0 && owns(fallback[0]);
            if (fallbackOwned && !LookOwnedBit(owner, fallback[1])) return 4;
            switch (owner.style_263.Value)
            {
                case 0: return fallbackOwned ? 4 : 3;
                case 1:
                    if (ownedCount > 1)
                    {
                        var draw = random((uint)ownedCount);
                        if (draw >= ownedCount) throw new InvalidOperationException("Invalid original look random draw.");
                        return (int)draw + 1;
                    }
                    return last == -1 ? 0 : last;
                case 2: return 3;
                default: return last;
            }
        }

        private static bool LookOwnedBit(LovePlusLoverAppearanceState owner, int index) =>
            index >= 0 && index < 192 && (owner.clothing_owned_1f4[index / 32] & 1) != 0;
    }
}
