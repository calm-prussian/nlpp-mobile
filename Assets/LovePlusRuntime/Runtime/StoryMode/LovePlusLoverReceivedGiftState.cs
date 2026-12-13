using System;

namespace LovePlus.Scenario
{
    /// <summary>Original category3 receipt/status/effect owners and Conversation+e.
    /// New-save constructors establish empty history; missing legacy data stays unknown.</summary>
    public sealed class LovePlusLoverReceivedGiftState
    {
        public const uint AvailabilityKey = 0x4c520000;
        private const uint BirthdayKey = AvailabilityKey + 1;
        private const uint FirstMeetingKey = AvailabilityKey + 2;
        private const uint RecordKey = AvailabilityKey + 16;
        private const uint StatusKey = AvailabilityKey + 80;
        private const uint FirstReceiptKey = AvailabilityKey + 144;
        private readonly ScenarioGameState state;
        public LovePlusLoverReceivedGiftState(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public bool IsAvailable => state.ReadNativeValue(AvailabilityKey) == 1;
        public void InitializeNewSave()
        {
            RequireEmpty(BirthdayKey); RequireEmpty(FirstMeetingKey);
            InitializeNewItemMaster();
            state.WriteNativeValue(BirthdayKey, 255); //4911f4 Conversation constructor.
            state.WriteNativeValue(FirstMeetingKey, 0);
        }

        //48c090's category3 belongs to ItemMaster, independently of the
        //Conversation record. Gallery creates this empty bank while leaving
        //Context+48 / Process+94 absent; do not manufacture its birthday fields.
        public void InitializeNewItemMaster()
        {
            RequireEmpty(AvailabilityKey);
            for (uint i = 0; i < 60; i++)
            { RequireEmpty(RecordKey + i); RequireEmpty(StatusKey + i); RequireEmpty(FirstReceiptKey + i); }
            for (uint i = 0; i < 60; i++)
            {
                state.WriteNativeValue(RecordKey + i, 0); state.WriteNativeValue(StatusKey + i, 0);
                state.WriteNativeValue(FirstReceiptKey + i, 0);
                if (i < 48) LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, 23 + (int)i, 0);
            }
            state.WriteNativeValue(AvailabilityKey, 1);
        }
        private void RequireEmpty(uint key)
        {
            if (state.TryReadNativeValue(key, out _))
                throw new InvalidOperationException("Received gift owner or partial records already exist.");
        }
        private void Require(int item)
        {
            if (!IsAvailable) throw new NotSupportedException("Original received-gift history is unavailable in this save.");
            if (item < 0 || item >= 60) throw new ArgumentOutOfRangeException(nameof(item));
        }
        public byte FirstBirthdayGift
        {
            get { return (byte)ReadRequired(BirthdayKey); }
        }
        public bool AlternateFirstMeeting => ReadRequired(FirstMeetingKey) != 0;
        public bool TryReadFirstBirthdayGift(out byte item)
        {
            item = 0;
            if (!TryReadValue(BirthdayKey, out var value)) return false;
            item = (byte)value; return true;
        }
        public bool TryReadAlternateFirstMeeting(out bool alternate)
        {
            alternate = false;
            if (!TryReadValue(FirstMeetingKey, out var value)) return false;
            alternate = value != 0; return true;
        }
        //4a33d8 shared-owner construction:726b58 friendship level1 gates
        //25ba88 ->4914d8. This is not a girl-id comparison.
        public void BindSharedLoverOwner(LovePlusLoverModeState lover)
        {
            if (!IsAvailable || lover == null || !lover.IsActive || !lover.Friendship.HasValue) return;
            if (LovePlusLoverFeelingTick.FriendshipLevel((uint)lover.Friendship.Value) == 1)
                state.WriteNativeValue(FirstMeetingKey, state.ReadBitFlag(0x8b000000) != 0 || state.ReadBitFlag(0x8b000003) != 0 ? 1u : 0u);
        }
        public uint ReadReceipt(int item) { Require(item); return ReadRequired(RecordKey + (uint)item); }
        public byte ReadStatus(int item) { Require(item); return (byte)ReadRequired(StatusKey + (uint)item); }
        public bool TryReadReceipt(int item, out uint receipt)
        {
            if (item < 0 || item >= 60) throw new ArgumentOutOfRangeException(nameof(item));
            return TryReadValue(RecordKey + (uint)item, out receipt);
        }
        public bool TryReadStatus(int item, out byte status)
        {
            if (item < 0 || item >= 60) throw new ArgumentOutOfRangeException(nameof(item));
            status = 0;
            if (!TryReadValue(StatusKey + (uint)item, out var value)) return false;
            status = (byte)value; return true;
        }
        public bool IsFirstReceiptMarked(int item) { Require(item); return ReadRequired(FirstReceiptKey + (uint)item) != 0; }
        public ushort ReadEffectCounter(int item)
        {
            Require(item);
            if (item >= 48) return 0;
            ReadRequired(LovePlusOriginalAbilityEffectResolver.ModifierStateKey(item + 23));
            return (ushort)LovePlusOriginalAbilityEffectResolver.GetModifierCount(state, item + 23);
        }
        //48f27c writes the byte unconditionally; dispatcher894 calls4914ec only for17.
        public void SetStatus(int item, byte status, bool recordFirstBirthday = true)
        {
            Require(item); state.WriteNativeValue(StatusKey + (uint)item, status);
            if (recordFirstBirthday && status == 17 && TryReadFirstBirthdayGift(out var first) && first == 255)
                state.WriteNativeValue(BirthdayKey, (byte)item);
        }
        //48f23c +48bf54, called by352. The raw year byte is(year+48)&255.
        public void Receive(LovePlusLoverItemInventory inventory, int item, LovePlusLoverDateStageRules.Clock clock)
        {
            Require(item);
            if (inventory == null) throw new ArgumentNullException(nameof(inventory));
            inventory.ReadDateAccessoryOwnership(item); //Validate the distinct original ownership bank before writes.
            var key = RecordKey + (uint)item;
            if (state.TryReadNativeValue(key, out var previous) && ((previous >> 8) & 255) == 0)
            {
                state.WriteNativeValue(FirstReceiptKey + (uint)item, 1);
                inventory.MarkReceivedNew(item);
            }
            inventory.specialAccessoryOwned[item] = true;
            state.WriteNativeValue(key, unchecked((byte)(clock.year + 48)) | ((uint)clock.month << 8) | ((uint)clock.day << 16));
            state.WriteBitFlag(0x04000699, 1);
            Use(item);
        }
        //Category3 virtual+20: table7b7380 entries0..47 target generic effect
        //counter23..70; table7b7470 and remaining rows use kind6 (no mutation).
        public void Use(int item)
        {
            Require(item);
            if (item < 48) LovePlusOriginalAbilityEffectResolver.SetModifierCount(state, item + 23,
                item >= 8 && item <= 11 ? 15 : item >= 15 && item <= 17 ? 60 : 30);
        }
        //48ef60 scans descending and compares strictly, with original global
        //sentinel bytes0,1,1 =>1001. Equal dates therefore keep the larger item.
        public int LatestGift()
        {
            if (!TryReadLatestGift(out var item))
                throw new NotSupportedException("Original latest received-gift history is unavailable in this save.");
            return item;
        }
        public bool TryReadLatestGift(out int result)
        {
            result = -1; uint latest = 1001;
            for (var item = 59; item >= 0; item--)
            {
                if (!TryReadReceipt(item, out var record)) { result = -1; return false; }
                var month = (record >> 8) & 255;
                var date = (record & 255) * 10000 + month * 1000 + ((record >> 16) & 255);
                if (month != 0 && date > latest) { latest = date; result = item; }
            }
            return true;
        }
        private bool TryReadValue(uint key, out uint value)
        {
            value = 0;
            return IsAvailable && state.TryReadNativeValue(key, out value);
        }
        private uint ReadRequired(uint key)
        {
            if (!TryReadValue(key, out var value))
                throw new NotSupportedException("Original received-gift field is unavailable in this save.");
            return value;
        }
    }
}
