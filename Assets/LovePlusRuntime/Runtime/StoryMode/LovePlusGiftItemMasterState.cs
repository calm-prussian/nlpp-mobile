using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>43dd44 always constructs a new private48e9c4/48c090 Master,
    /// after any associated Player/Relationship load and outside Fashion.</summary>
    public static class LovePlusGiftItemMasterState
    {
        public static LovePlusLoverItemInventory InitializeNewOwner(ScenarioGameState state,
            bool replacingCopiedRecords = false)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var birthday = LovePlusLoverReceivedGiftState.AvailabilityKey + 1;
            var meeting = LovePlusLoverReceivedGiftState.AvailabilityKey + 2;
            if (replacingCopiedRecords)
            {
                //The associated state is already a private clone. Its Player,
                //flags and RNG survive; its copied Master is not the freshly
                //allocated original owner. Derive exactly the modeled Master
                //keys from the same constructors instead of erasing a range.
                var empty = new ScenarioGameState(); InitializeState(empty);
                var keys = empty.SnapshotNativeValues().Keys.ToHashSet();
                keys.Add(birthday); keys.Add(meeting); //Context+48 stays null.
                var snapshot = state.CaptureSnapshot();
                snapshot.native_values = snapshot.native_values.Where(value => !keys.Contains(value.id)).ToArray();
                state.RestoreSnapshot(snapshot, restoreRandomState: false);
            }
            else if (state.TryReadNativeValue(birthday, out _) || state.TryReadNativeValue(meeting, out _))
                throw new InvalidOperationException("A new private Master cannot borrow an existing Conversation record.");
            InitializeState(state);
            return LovePlusLoverItemInventory.CreateNew();
        }

        private static void InitializeState(ScenarioGameState state)
        {
            LovePlusLoverSharedStock.InitializeNewPlayer(state);
            LovePlusLoverCouponInventory.InitializeNewPlayer(state);
            LovePlusLoverPledgeState.InitializeNewPlayer(state);
            new LovePlusLoverReceivedGiftState(state).InitializeNewItemMaster();
            //Master+40 and+44 are102 and17 zero halfwords. Coupon's own
            //constructor establishes its known17 zero counters separately.
            for (var index = 0; index < LovePlusOriginalAbilityEffectResolver.ModifierCount; index++)
                LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, index, 0);
        }
    }
}
