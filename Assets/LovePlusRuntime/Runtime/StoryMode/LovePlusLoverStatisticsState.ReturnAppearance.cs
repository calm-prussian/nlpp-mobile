using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        public const uint ReturnAppearanceKnownKey = AvailabilityKey + 1040;
        public const uint ReturnCount40Key = ReturnAppearanceKnownKey + 1;
        public const uint ReturnMarkerB9Key = ReturnAppearanceKnownKey + 2;

        private void InitializeReturnAppearanceNewSave()
        {
            //499c04 counter construction and498ffc reset. Existing saves do
            //not establish these independently stored original fields.
            state.WriteNativeValue(ReturnCount40Key, 0);
            state.WriteNativeValue(ReturnMarkerB9Key, 0);
            state.WriteNativeValue(ReturnAppearanceKnownKey, 1);
        }

        public bool TryReadReturnAppearance(out ushort count, out byte marker)
        {
            count = 0; marker = 0;
            if (state.ReadNativeValue(ReturnAppearanceKnownKey) != 1) return false;
            if (!state.TryReadNativeValue(ReturnCount40Key, out var rawCount) ||
                !state.TryReadNativeValue(ReturnMarkerB9Key, out var rawMarker)) return false;
            if (rawCount > ushort.MaxValue || rawMarker > byte.MaxValue)
                throw new FormatException("Invalid original date-return appearance inputs.");
            count = (ushort)rawCount; marker = (byte)rawMarker;
            return true;
        }

        //3b096c..3b09d4. The existing bit short-circuits statistics entirely;
        //it is never cleared by a later date with a lower count or absent marker.
        public void ApplyReturnAppearance(LovePlusLoverAppearanceState appearance)
        {
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            if ((appearance.flags_20c & 0x100) != 0) return;
            if (!TryReadReturnAppearance(out var count, out var marker))
                throw new InvalidOperationException("Original date-return appearance statistics are unavailable.");
            if (count > 100 && marker != 0) appearance.flags_20c |= 0x100;
        }
    }
}
