using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusFashionPresentationController
    {
        //43dd44 ->423c28: a fresh owner, no temporary/casual Fashion snapshots,
        //equipment1/coat0/outer1 and activity1. No environment or live states
        //are read, no events are published and no coordinate/RNG is rerun.
        public LovePlusCoordinateAppearance CaptureCapsuleAssociatedFashion(uint girl,
            LovePlusLoverAppearanceState appearance, LovePlusLoverFashionRelationship relationship)
        {
            if (girl >= 3 || (appearance == null) != (relationship == null)) throw new ArgumentException();
            if (database == null) throw new InvalidOperationException("Capsule Fashion database is unavailable.");
            var state = new CharacterState();
            LovePlusCoordinateAppearance initial;
            if (appearance != null)
                initial = LovePlusLoverOrdinaryAppearance.Rebuild(girl, appearance, relationship, 1).Appearance;
            else
            {
                //At423c28's41ec18 the new owner's bit pointer+98 is still
                //null (43d6c0 binds it later), so2530fc returns0. This is an
                //observed constructor input, not missing saved flags filled0.
                var defaults = LovePlusNativeFriendPrelude.Resolve(girl, 1, 0);
                initial = new LovePlusCoordinateAppearance { Hair = checked((int)defaults.Hair), Color = defaults.HairColor };
                initial.Cloth[0] = checked((int)defaults.Body);
                initial.Cloth[2] = defaults.Leg; initial.Variants[2] = defaults.LegVariant;
            }
            RestoreCoordinateAppearance(state, girl, initial);
            state.ActivityMode.Set(1);
            PrepareEquipmentOwner(girl, state);
            var raw = CaptureCoordinateDescriptor(state);
            return appearance == null
                ? LovePlusVisibleFashion.PrepareFriend(girl, raw, 0x8b, 1, state.CoatEquip, state.OuterEquip, database, filterBackground: false)
                : LovePlusVisibleFashion.PrepareLover(girl, raw, 0x8b, 1, state.CoatEquip, state.OuterEquip, database, appearance, filterBackground: false);
        }
    }
}
