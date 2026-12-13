using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverStatisticsState
    {
        //Statistics+10 total, +70 ordinary, +7c invitation, +88 alternate.
        //These are independent of the seasonal+4c DateCountKey.
        public const uint DateResultKnownKey = AvailabilityKey + 1024;
        public const uint DateStartCounterKey = DateResultKnownKey + 1;
        public const uint LatestDateResultKey = DateResultKnownKey + 9;

        private void InitializeDateResultsNewSave()
        {
            for (uint i = 0; i < 8; i++) state.WriteNativeValue(DateStartCounterKey + i, 0);
            state.WriteNativeValue(LatestDateResultKey, 0);
            state.WriteNativeValue(DateResultKnownKey, 31);
        }

        public bool TryReadDateStartCounter(int kind, out short current, out short previous)
        {
            if (kind < 0 || kind > 3) throw new ArgumentOutOfRangeException(nameof(kind));
            current = previous = 0;
            if (!TryReadDateStartCurrent(kind, out var value) ||
                !state.TryReadNativeValue(DateStartCounterKey + (uint)kind * 2 + 1, out var prior)) return false;
            current = value; previous = unchecked((short)prior);
            return true;
        }

        //27e744 reads the signed16 current cell directly; it does not call
        //the bounded increment owner or require the previous cell to exist.
        public bool TryReadRawDateStartCurrent(int kind,out short current)
        {
            if(kind<0 || kind>3)throw new ArgumentOutOfRangeException(nameof(kind));
            current=0;
            if((state.ReadNativeValue(DateResultKnownKey)&(1u<<kind))==0 ||
                !state.TryReadNativeValue(DateStartCounterKey+(uint)kind*2,out var raw))return false;
            if(raw>ushort.MaxValue)throw new FormatException("Invalid original signed16 date-start cell.");
            current=unchecked((short)raw);return true;
        }

        //3b1824..3b18cc, after live DatePlay entry. Missing legacy additive
        //history remains unknown; a new event cannot reconstruct old counts.
        public void RecordDateStartCounters(uint dateType)
        {
            //Validate both affected owners before changing either. A saved
            //current value can establish previous on the actual new increment;
            //a saved previous cannot reconstruct a missing current total.
            var hasTotal = TryReadDateStartCurrent(0, out var total);
            var kind = dateType == 0 ? 1 : dateType == 1 || dateType == 2 ? 2 : dateType == 3 ? 3 : -1;
            short selected = 0;
            var hasSelected = kind >= 0 && TryReadDateStartCurrent(kind, out selected);
            if (hasTotal) WriteDateStartIncrement(0, total);
            if (hasSelected) WriteDateStartIncrement(kind, selected);
        }

        private bool TryReadDateStartCurrent(int kind, out short current)
        {
            current = 0;
            var key = DateStartCounterKey + (uint)kind * 2;
            if ((state.ReadNativeValue(DateResultKnownKey) & (1u << kind)) == 0 ||
                !state.TryReadNativeValue(key, out var value)) return false;
            if (value > short.MaxValue || (state.TryReadNativeValue(key + 1, out var prior) && prior > ushort.MaxValue))
                throw new InvalidOperationException("Invalid original date start counter.");
            current = (short)value;
            return true;
        }

        private void WriteDateStartIncrement(int kind, short current)
        {
            var key = DateStartCounterKey + (uint)kind * 2;
            state.WriteNativeValue(key + 1, unchecked((ushort)current));
            state.WriteNativeValue(key, (uint)Math.Min(short.MaxValue, current + 1));
        }

        public bool TryReadLatestDateResult(out uint result)
        {
            result = 0;
            if ((state.ReadNativeValue(DateResultKnownKey) & 16) == 0) return false;
            if (!state.TryReadNativeValue(LatestDateResultKey, out result)) return false;
            if (result >= 5) throw new InvalidOperationException("Invalid original latest date result.");
            return true;
        }

        //3b08f0..3b0928:499724 always writes+b0;499770 writes+b4 only
        //when host+b0 is nonzero. A result can establish these legacy fields.
        public bool RecordDateResult(uint result, bool realDate)
        {
            if (result >= 5) return false;
            state.WriteNativeValue(LatestDateResultKey, result);
            state.WriteNativeValue(DateResultKnownKey, state.ReadNativeValue(DateResultKnownKey) | 16);
            if (realDate) RecordDateEvaluation(result);
            return true;
        }
    }
}
