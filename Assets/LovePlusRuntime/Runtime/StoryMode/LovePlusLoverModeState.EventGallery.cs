using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverModeState
    {
        //43dbdc constructs a private Relationship, then43e050 resets/enters it.
        //Memory and MiniDrama index0 keep mode1. Other MiniDrama entries enter
        //mode2 without mode3 Capsule's selected-descriptor overwrite.
        internal static LovePlusLoverModeState CreateEventGalleryProjection(int girl,
            LovePlusNativePersonalityState personality, bool friend)
        {
            if (girl < 0 || girl >= 3 || personality?.girl != girl) throw new ArgumentException();
            if (friend) return new LovePlusLoverModeState { NativeMode = 1 };
            var ordinary = new LovePlusRelationshipState((uint)girl,
                characterType: personality.kind, nativePersonality: personality);
            var result = new LovePlusLoverModeState
            {
                Availability = LovePlusLoverStateAvailability.Available,
                NativeMode = 2, GirlId = girl,
                shared = LovePlusLoverTransitionSource.FromFriend(ordinary),
                Feeling = 0, PreviousFeeling = 128,
                Friendship = 0, PreviousFriendship = 0,
                Appearance = LovePlusLoverAppearanceState.CreateNew(),
                FashionRelationship = LovePlusLoverFashionRelationship.CreateNew(),
                DailyRelationship = LovePlusLoverRelationshipDaily.CreateNew(),
                counters = new byte[CounterCount], DaysSinceCounterReset = 0
                //Inventory/Wallet/Appointments/clock dates are separate owners.
                //There is no confession or fabricated gameplay history here.
            };
            result.SyncPersonality(personality.Copy());
            result.SetCallingName(0);
            return result;
        }

        internal static LovePlusLoverModeState CreateTravelGalleryProjection(int girl, LovePlusNativePersonalityState personality)
        {
            var result = CreateEventGalleryProjection(girl, personality, friend: false);
            // The travel host binds gift and food commands even during replay.
            result.Inventory = LovePlusLoverItemInventory.CreateNew();
            result.Wallet = LovePlusLoverWallet.CreateNew();
            return result;
        }
    }
}
