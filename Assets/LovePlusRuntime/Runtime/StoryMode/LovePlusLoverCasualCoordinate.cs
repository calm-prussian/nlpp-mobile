using System;

namespace LovePlus.Scenario
{
    /// <summary>419320 contexts2/23 private outfit. Mutates only the supplied
    /// transaction's persistent appearance. The caller retains the returned
    /// Casual descriptor as the runtime Fashion+44 owner for subsequent use.</summary>
    public static class LovePlusLoverCasualCoordinate
    {
        public sealed class Prepared
        {
            public LovePlusCoordinateAppearance Visible;
            public LovePlusCoordinateAppearance Casual;
            public int BodyStyle;
            public LovePlusLoverDateCoordinate.Result Coordinate;
        }

        //425984 plus4221b4's persistent flag refresh. Runtime421de8 cleanup
        //(any active date/exposure and temporary descriptor) belongs to its
        //existing host and must complete before this persistent-owner phase.
        public static void ResetPersistentDailyOwner(LovePlusLoverAppearanceState owner,
            ScenarioGameState state, int days, bool seasonBoundary, bool realTime = true)
        {
            if (owner == null || state == null) throw new ArgumentNullException();
            owner.AdvanceDays(days, realTime, seasonBoundary);
            owner.casual_descriptor_0c = new LovePlusCoordinateAppearance();
            owner.cached_clothing_304 = -1;
            owner.nightwear_body_308 = -1;
            owner.nightwear_leg_30c = -1;
            owner.previous_display_accessory_332 = owner.display_accessory_330;
            owner.display_accessory_330 = -1;
            if ((owner.flags_20c & 0x40) == 0 && (state.ReadBitFlag(0x94001e01) != 0 ||
                state.ReadBitFlag(0x8b001e0c) != 0 || state.ReadBitFlag(0x81001df5) != 0)) owner.flags_20c |= 0x40;
            if (state.ReadU8Flag(0x04000886) != 0) owner.flags_20c |= 0x800;
            if (state.ReadU8Flag(0x04000887) != 0) owner.flags_20c |= 0x1000;
            if (state.ReadU8Flag(0x04000888) != 0) owner.flags_20c |= 0x2000;
        }

        public static Prepared Prepare(uint girl, int context, DateTime clock, int personality, int feeling,
            LovePlusLoverAppearanceState owner, LovePlusLoverFashionRelationship relationship,
            Func<int, bool> owns, Func<int, bool> ownsSpecial, Func<uint, uint> random,
            byte equipment, int charm, LovePlusCoordinateAppearance previousCasual = null, bool specialEvent = false,
            byte activityMode = 0, LovePlusCoordinateAppearance temporary = null, sbyte suntanOverride = -1, byte overrideStrength = 0)
        {
            if (girl >= 3 || (context != 2 && context != 23)) throw new ArgumentOutOfRangeException();
            if (owner == null || relationship == null || owns == null || ownsSpecial == null || random == null)
                throw new ArgumentNullException();
            if (temporary != null && context != 2)
                throw new NotSupportedException("Temporary private coordinate is verified only for context2.");
            if (temporary != null && previousCasual == null && owner.casual_descriptor_0c == null)
                throw new NotSupportedException("Temporary coordinate requires the actual saved +0c source when runtime +44 is absent.");
            owner.EnsureInitializedForFashion(girl, checked((uint)personality));
            var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment,suntanOverride,overrideStrength);
            var selected = ordinary.Appearance;
            if (temporary != null)
            {
                //41ec18 prefers actual+40 clothes and412e6c hair/color.
                //Its final relationship scalar still supplies HairVariant.
                Array.Copy(temporary.Cloth, selected.Cloth, 4);
                Array.Copy(temporary.Variants, selected.Variants, 4);
                selected.Hair = temporary.Hair;
                selected.Color = (uint[])temporary.Color.Clone();
                selected.ColorKind = temporary.ColorKind;
            }
            var initialHair = selected.Hair;
            //419320 constructs missing runtime+44 from actual saved+0c even
            //when a temporary outfit prevents the final persistent publish.
            var runtimeCasual = (previousCasual ?? owner.casual_descriptor_0c)?.Copy();
            //419320 can construct a runtime+44 from the persistent+0c record.
            //41c9c8 reuses clothes when its body is valid, even if hair is not.
            var cachedClothing = runtimeCasual;
            int bodyStyle;
            if (cachedClothing != null && cachedClothing.Cloth[0] >= 0)
            {
                Array.Copy(cachedClothing.Cloth, selected.Cloth, 4);
                Array.Copy(cachedClothing.Variants, selected.Variants, 4);
                bodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style
                    ?? throw new NotSupportedException("The original cached private outfit body is unavailable.");
            }
            else
            {
                var clothing = LovePlusLoverDateClothing.ResolveCasual((int)girl, clock.Month, personality,
                    owner, owns, random,
                    () => LovePlusLoverMeetingCoordinate.ResolveSchoolFallback(girl, clock.Month, personality, equipment, owner));
                Array.Copy(clothing.Selectors, selected.Cloth, 4);
                Array.Copy(clothing.Variants, selected.Variants, 4);
                bodyStyle = clothing.BodyStyle;
                if (temporary != null)
                {
                    //41c9c8 writes only clothes into+44 before the common tail.
                    if (runtimeCasual == null) throw new InvalidOperationException("Actual runtime casual descriptor is unavailable.");
                    Array.Copy(selected.Cloth, runtimeCasual.Cloth, 4);
                    Array.Copy(selected.Variants, runtimeCasual.Variants, 4);
                }
            }
            //An existing runtime+44 restores accessories; a newly created+44
            //still generates them. Persistent descriptor validity is not this test.
            var result = LovePlusLoverDateCoordinate.Complete(girl, context, selected, initialHair, bodyStyle,
                clock.Month, personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, activityMode, -1, owner, owns, ownsSpecial, random, temporary ?? previousCasual, specialEvent: specialEvent);
            var casual = runtimeCasual;
            if (temporary == null)
            {
                casual = result.Appearance.Copy();
                casual.CopyItemsFrom(result.SnapshotItems);
                owner.casual_descriptor_0c = casual.Copy();
            }
            //41aa14 clears Fashion+2a only after saving the casual descriptor.
            if (context == 23) result.Appearance.Items[2] = -1;
            return new Prepared { Visible = result.Appearance, Casual = casual, BodyStyle = bodyStyle, Coordinate = result };
        }
    }
}
