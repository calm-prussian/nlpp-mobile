using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // ItemHome category5, 263778/261fa8/2622dc. Shares the actual meal879
    // bit/U8 banks; reading the list never fabricates an item or a date.
    public static class LovePlusFoodCollection
    {
        public sealed class Entry
        {
            public int Index { get; }
            public ushort Food { get; }
            public byte Month { get; }
            public byte Day { get; }
            internal Entry(int index, int food, byte month, byte day)
            { Index = index; Food = (ushort)food; Month = month; Day = day; }
        }
        public static IReadOnlyList<Entry> Read(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var result = new List<Entry>();
            for (var food = 1; food <= 630; food++)
            {
                var ordinary = food <= 600;
                if (state.ReadBitFlag((uint)food + (ordinary ? 0x0400013cu : 0x040003ebu)) == 0) continue;
                result.Add(new Entry(result.Count, food,
                    ReadByte(state, (uint)food + (ordinary ? 0x04000248u : 0x040005f0u)),
                    ReadByte(state, (uint)food + (ordinary ? 0x040004a0u : 0x0400060eu))));
            }
            return result.AsReadOnly();
        }
        private static byte ReadByte(ScenarioGameState state, uint flag) =>
            LovePlusFriendByteFlagTable.Contains(flag) ? (byte)state.ReadU8Flag(flag) : (byte)0;

        public static bool Open(ScenarioGameState state, int index, out Entry entry)
        {
            var entries = Read(state);
            if (index < 0 || index >= entries.Count) { entry = null; return false; }
            entry = entries[index];
            //6cadd8 stores the dense list index.6cabf0 passes that same index
            //to2622dc, even when it differs from Food-1. Preserve original ABI.
            state.WriteBitFlag(ViewedFlag(index), 0);
            return true;
        }
        public static uint ViewedFlag(int index) => unchecked((uint)index +
            (index < 600 ? 0x040003a6u : 0x0400040au));
    }
}
