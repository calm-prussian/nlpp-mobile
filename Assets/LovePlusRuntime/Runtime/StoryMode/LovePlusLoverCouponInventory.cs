using System;

namespace LovePlus.Scenario
{
    //ItemMaster+1c category4, 48f3e8/48f2e4:71 ownership/new bits and71 dates.
    //Shared inventory, independent from the Player or Retrospect banks.
    public sealed partial class LovePlusLoverCouponInventory
    {
        public const uint KnownKey = 0x4c590000;
        private const uint ValuesKey = KnownKey + 0x10;
        private readonly ScenarioGameState state;
        public LovePlusLoverCouponInventory(ScenarioGameState state)
        { this.state = state ?? throw new ArgumentNullException(nameof(state)); }
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state.TryReadNativeValue(KnownKey,out _)) throw new InvalidOperationException("Coupon inventory already exists.");
            for (uint item = 0; item < 71; item++)
                if (state.TryReadNativeValue(ValuesKey + item,out _)) throw new InvalidOperationException("Coupon inventory contains partial records.");
            for (uint item = 0; item < 17; item++)
                if (state.TryReadNativeValue(KnownKey + 0x80 + item,out _)) throw new InvalidOperationException("Coupon effects contain partial records.");
            for (uint item = 0; item < 71; item++) state.WriteNativeValue(ValuesKey + item, 0);
            for (uint item = 0; item < 17; item++) state.WriteNativeValue(KnownKey + 0x80 + item, 0x10000);
            state.WriteNativeValue(KnownKey, 1);
        }
        public bool IsKnown => state.ReadNativeValue(KnownKey) == 1 || HasLegacyImportedCouponBank();
        private bool HasLegacyImportedCouponBank()
        {
            if (state.TryReadNativeValue(KnownKey, out _)) return false;
            for (uint item = 0; item < 17; item++)
                if (!state.TryReadNativeValue(KnownKey + 0x80u + item, out var effect) || (effect & 0x10000u) == 0)
                    return false;
            return true;
        }
        private bool TryReadCouponValue(int item, out uint value)
        {
            if (state.ReadNativeValue(KnownKey) == 1)
                return state.TryReadNativeValue(ValuesKey + (uint)item, out value);
            if (!HasLegacyImportedCouponBank())
            {
                value = 0;
                return false;
            }
            if (!state.TryReadNativeValue(ValuesKey + (uint)item, out value))
                value = 0;
            return true;
        }
        public bool HasDiscount(int category, DateTime clock)
        {
            var item = LovePlusLoverFoodMenuCatalog.CouponItem(category);
            //72e1f0 short-circuits before touching ownership for non-coupon maps.
            if (item < 48 || item > 64) return false;
            var value = ReadRequired(item);
            if ((value & 0x01000000) == 0) return false;
            var year = 2000 + (int)(value & 255);
            var month = (int)(value >> 8 & 255);
            var day = (int)(value >> 16 & 255);
            if (month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
            return unchecked((uint)(clock.Date - new DateTime(year, month, day)).Days) < 30;
        }
        //48f3a8 acquisition updates the date even for an already-owned item;
        //the new marker is only set when the old acquired month was zero.
        public void Acquire(int item, DateTime clock)
        {
            if (item < 0 || item >= 71) throw new ArgumentOutOfRangeException(nameof(item));
            var old = ReadRequired(item);
            var isNew = (old & 0xff00) == 0 ? 0x02000000u : old & 0x02000000u;
            var value = (uint)(unchecked((byte)(clock.Year - 2000)) | clock.Month << 8 | clock.Day << 16);
            state.WriteNativeValue(ValuesKey + (uint)item, value | isNew | 0x01000000u);
            state.WriteBitFlag(0x04000699, 1);
        }
        public bool IsOwned(int item)
        {
            if (item < 0 || item >= 71) throw new ArgumentOutOfRangeException(nameof(item));
            return (ReadRequired(item) & 0x01000000u) != 0;
        }
        public bool IsNew(int item)
        {
            if (item < 0 || item >= 71) return false;
            return TryReadCouponValue(item, out var value) && (value & 0x02000000u) != 0;
        }
        public void MarkViewed(int item)
        {
            if (item < 0 || item >= 71 || !IsKnown) return;
            var value = ReadRequired(item);
            if ((value & 0x02000000u) != 0)
                state.WriteNativeValue(ValuesKey + (uint)item, value & ~0x02000000u);
        }
        public bool HasAnyNew()
        {
            if (!IsKnown) return false;
            for (var item = 0; item < 71; item++)
                if (IsOwned(item) && IsNew(item)) return true;
            return false;
        }
        public bool TryReadAcquiredDate(int item, out DateTime date)
        {
            date = default;
            if (item < 0 || item >= 71 || !TryReadCouponValue(item, out var value)) return false;
            var year = 2000 + (int)(value & 255);
            var month = (int)(value >> 8 & 255);
            var day = (int)(value >> 16 & 255);
            if (month < 1 || month > 12 || day < 1 || day > DateTime.DaysInMonth(year, month)) return false;
            date = new DateTime(year, month, day);
            return true;
        }
        private uint ReadRequired(int item)
        {
            if (!TryReadCouponValue(item, out var value))
                throw new NotSupportedException("Original category4 coupon record is unavailable in this save.");
            return value;
        }
    }
}
