using System;

namespace LovePlus.Scenario
{
    //48c090 constructs separate category0/1/2 owners (64/36/30 items).
    //Category1 ownership is the existing media bank; its date/new records are
    //separate. This is shared inventory, not a Retrospect Player bank.
    public sealed class LovePlusLoverSharedStock
    {
        public const uint KnownKey = 0x4c5a0000;
        private const uint RecordBase = KnownKey + 0x100;
        private const uint EventSecondaryDateBase = KnownKey + 0x400;
        private static readonly int[] Capacities = { 64,36,30 };
        private readonly ScenarioGameState state;
        private readonly LovePlusLoverItemInventory inventory;
        public LovePlusLoverSharedStock(ScenarioGameState state, LovePlusLoverItemInventory inventory)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.inventory = inventory; //Category0/2 exist in Friend mode without a Lover gift bank.
        }
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state.TryReadNativeValue(KnownKey, out _)) throw new InvalidOperationException("Shared stock already initialized.");
            for (var category=0;category<3;category++)
                for (var item=0;item<Capacities[category];item++)
                    if (state.TryReadNativeValue(Key(category,item), out _))
                        throw new InvalidOperationException("Shared stock contains partial records.");
            for (var item = 0; item < Capacities[2]; item++)
                if (state.TryReadNativeValue(EventSecondaryDateKey(item), out _))
                    throw new InvalidOperationException("Shared stock contains partial secondary dates.");
            for (var category=0;category<3;category++)
                for (var item=0;item<Capacities[category];item++) state.WriteNativeValue(Key(category,item),0);
            // Actual48c090 clears the new date bank, including category2's
            // independent second thirty rows. Missing saved rows stay unknown.
            for (var item = 0; item < Capacities[2]; item++)
                state.WriteNativeValue(EventSecondaryDateKey(item), 0);
            state.WriteNativeValue(KnownKey,1);
        }
        public bool IsKnown => state.ReadNativeValue(KnownKey) == 1;
        public static int Capacity(int category)
        {
            if (category < 0 || category >= 3) throw new ArgumentOutOfRangeException(nameof(category));
            return Capacities[category];
        }
        private static uint Key(int category,int item)
        {
            if (item < 0 || item >= Capacity(category)) throw new ArgumentOutOfRangeException(nameof(item));
            return RecordBase + (uint)(category * 0x100 + item);
        }
        public void ValidateAcquisition(int category,int item)
        {
            if (!TryReadRecord(category,item,out _))
                throw new NotSupportedException("Original camera/media/event-item stock is unavailable in this save.");
        }
        public bool TryReadRecord(int category,int item,out uint record)
        {
            var key = Key(category,item); record = 0;
            if (!IsKnown || !state.TryReadNativeValue(key,out var value)) return false;
            if (category == 1)
            {
                if (!TryReadMediaOwned(item,out var owned)) return false;
                value = (value & ~0x1000000u) | (owned ? 0x1000000u : 0u);
            }
            record = value; return true;
        }
        public uint ReadRecord(int category,int item)
        {
            if (!TryReadRecord(category,item,out var record))
                throw new NotSupportedException("Original camera/media/event-item record is unavailable in this save.");
            return record;
        }
        public bool TryIsOwned(int category,int item,out bool owned)
        {
            Key(category,item); owned = false;
            // Category1 has its own persisted ownership bank. Its actual bits
            // remain readable even when date/NEW metadata is missing.
            if (category == 1) return TryReadMediaOwned(item,out owned);
            if (!TryReadRecord(category,item,out var record)) return false;
            owned = (record & 0x1000000u) != 0; return true;
        }
        private bool TryReadMediaOwned(int item,out bool owned)
        {
            owned = false;
            if (inventory?.mediaOwned == null) return false;
            if (inventory.mediaOwned.Length != 36) throw new FormatException("Invalid category1 media ownership bank.");
            owned = inventory.mediaOwned[item]; return true;
        }
        public bool IsOwned(int category,int item) => TryIsOwned(category,item,out var owned) ? owned :
            throw new NotSupportedException("Original camera/media/event-item ownership is unavailable in this save.");
        public bool IsNew(int category, int item) =>
            TryReadRecord(category, item, out var record) && (record & 0x2000000u) != 0;
        public bool HasAnyNew(int category)
        {
            if (!IsKnown || category < 0 || category >= 3) return false;
            for (var item = 0; item < Capacities[category]; item++)
                if (TryIsOwned(category, item, out var owned) && owned && IsNew(category, item)) return true;
            return false;
        }
        public bool HasAnyNew() => HasAnyNew(0) || HasAnyNew(1) || HasAnyNew(2);
        public void MarkViewed(int category, int item)
        {
            ValidateAcquisition(category, item);
            var record = ReadRecord(category, item);
            state.WriteNativeValue(Key(category, item), record & ~0x2000000u);
        }
        public int CountOwned(int category)
        {
            var count=0;
            for (var item=0;item<Capacity(category);item++) if (IsOwned(category,item)) count++;
            return count;
        }
        //48f55c/48eef0/48ecb0 ->490314. A prior nonzero month preserves the
        //existing new bit; acquisition always replaces the compact date.
        public void Acquire(int category,int item,DateTime clock)
        {
            var old=ReadRecord(category,item);
            var marker=(old & 0xff00) == 0 ? 0x2000000u : old & 0x2000000u;
            var record=(uint)(unchecked((byte)(clock.Year-2000)) | clock.Month << 8 | clock.Day << 16);
            state.WriteNativeValue(Key(category,item),record | marker | (category == 1 ? 0u : 0x1000000u));
            if (category == 1) inventory.mediaOwned[item]=true;
            state.WriteBitFlag(category == 0 ? 0x0400069au : 0x04000699u,1);
        }
        // Ownership-only primitive. Category2 completion must instead use
        // ConsumeEventTicket to preserve the original secondary-date write.
        public void Remove(int category,int item)
        {
            var record=ReadRecord(category,item);
            state.WriteNativeValue(Key(category,item),record & ~0x1000000u);
            if (category == 1) inventory.mediaOwned[item]=false;
        }

        private static uint EventSecondaryDateKey(int item)
        {
            Key(2, item);
            return EventSecondaryDateBase + (uint)item;
        }

        public bool TryReadEventSecondaryDate(int item, out uint raw) =>
            state.TryReadNativeValue(EventSecondaryDateKey(item), out raw);

        // Category2 vtable+20=48ecf0, then+1c=48bd38. This writes the
        // second date row to the original1900-01-01 sentinel, NOT today's
        // date, and retains acquisition/NEW. It does not check ownership.
        public void ConsumeEventTicket(int item)
        {
            var record = ReadRecord(2, item);
            state.WriteNativeValue(EventSecondaryDateKey(item), 0x0001019cu);
            state.WriteNativeValue(Key(2, item), record & ~0x1000000u);
        }

        internal void RestoreImportedRecord(int category, int item, uint record)
        {
            state.WriteNativeValue(Key(category, item), record);
            if (category == 1 && inventory?.mediaOwned != null && item >= 0 && item < inventory.mediaOwned.Length)
                inventory.mediaOwned[item] = (record & 0x1000000u) != 0;
            state.WriteNativeValue(KnownKey, 1);
        }

        internal void RestoreImportedEventSecondaryDate(int item, uint raw)
        {
            state.WriteNativeValue(EventSecondaryDateKey(item), raw);
        }
    }
}
