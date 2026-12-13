using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverModeState
    {
        //43e050 uses the same private Lover after269004/268e74. It does not
        //perform a confession, create a new playthrough or replace Appearance.
        internal static LovePlusLoverModeState CreateCapsuleProjection(int girl,
            LovePlusLoverModeState source, LovePlusNativePersonalityState personality,
            uint friendshipLevel, LovePlusCoordinateAppearance selected)
        {
            if (girl < 0 || girl >= 3 || personality?.girl != girl || selected == null) throw new ArgumentException();
            if (source != null && (!source.HasNativeRecord || source.NativeMode != 2 && source.NativeMode != 3))
                throw new NotSupportedException("Associated Capsule Relationship has no known original Lover record.");
            var appearance = source == null ? LovePlusLoverAppearanceState.CreateNew() : source.Appearance?.Copy() ??
                throw new NotSupportedException("Associated Capsule Appearance history is unavailable.");
            var fashion = ResetCapsuleFashion(source == null ? LovePlusLoverFashionRelationship.CreateNew() : source.FashionRelationship);
            var daily = source == null ? LovePlusLoverRelationshipDaily.CreateNew() : source.DailyRelationship?.Copy() ??
                throw new NotSupportedException("Associated Capsule daily Relationship bounds are unavailable.");
            daily.ResetCounters(); daily.last_level_440 = 2;
            selected.ToNativeDescriptor();
            var frozen = LovePlusCapsuleHistory.NormalizeNativeAppearance(selected);
            var hair = frozen.Hair == -1 ? null : LovePlusLoverDateAccessories.GetOriginalHairBySelector((uint)girl, frozen.Hair);
            //417fd0/417664 return family0/style-1 for selectorFFFF; unmatched
            //non-FFFF lookups return-1. No preference/candidate transaction runs.
            appearance.hair_210 = unchecked((sbyte)(frozen.Hair == -1 ? 0 : hair != null && hair.family >= 0 && hair.family < 3 ? hair.family : -1));
            appearance.hair_212 = unchecked((sbyte)(hair != null && hair.style >= -1 && hair.style < 24 ? hair.style : -1));
            appearance.casual_descriptor_0c = frozen;
            appearance.SetClothingSelection(frozen.ColorKind, (uint)girl, false);
            appearance.AcceptProposedClothing(unchecked((byte)frozen.Color[0]), unchecked((byte)frozen.Color[1]), unchecked((byte)frozen.Color[2]));
            var ordinary = new LovePlusRelationshipState((uint)girl, characterType: personality.kind, nativePersonality: personality);
            var result = new LovePlusLoverModeState
            {
                Availability = LovePlusLoverStateAvailability.Available, NativeMode = 2, GirlId = girl,
                shared = LovePlusLoverTransitionSource.FromFriend(ordinary),
                Feeling = 0, PreviousFeeling = 128,
                Friendship = LovePlusLoverFriendshipLevelRules.ValueForLevel(friendshipLevel, 0, 0x183b2), PreviousFriendship = 0,
                Appearance = appearance, FashionRelationship = fashion, DailyRelationship = daily,
                //record+54 is retained, distinct from Lover+3cc and Root+644.
                counters = source == null ? new byte[CounterCount] : source.counters == null ? null : (byte[])source.counters.Clone(),
                DaysSinceCounterReset = source == null ? (ushort?)0 : source.DaysSinceCounterReset
                //No relationship dates are manufactured from opaque444/448.
                //Inventory/Wallet/Appointments/Sleep are separate unbound
                //contexts. This projection cannot manufacture their owners.
            };
            result.SyncPersonality(personality.Copy());
            return result;
        }

        private static LovePlusLoverFashionRelationship ResetCapsuleFashion(LovePlusLoverFashionRelationship source)
        {
            if (source == null || !source.growth_upper_82.HasValue ||
                source.growth_upper_82 > 0 && !source.growth_lower_80.HasValue)
                throw new NotSupportedException("Associated Capsule hair growth bounds are unavailable.");
            return new LovePlusLoverFashionRelationship
            {
                value_70 = source.upper_76 > 0 ? (short)Math.Max(0, (int)source.lower_74) : source.upper_76,
                previous_72 = source.value_70, lower_74 = source.lower_74, upper_76 = source.upper_76,
                growth_value_7c = source.growth_upper_82 <= 0 ? source.growth_upper_82 : (short?)Math.Max(0, (int)source.growth_lower_80.Value),
                growth_previous_7e = source.growth_value_7c,
                growth_lower_80 = source.growth_lower_80, growth_upper_82 = source.growth_upper_82,
                flags_84 = new sbyte[20]
            };
        }
    }
}
