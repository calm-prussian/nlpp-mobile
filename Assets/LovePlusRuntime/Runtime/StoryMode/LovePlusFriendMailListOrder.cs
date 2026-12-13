using System;

namespace LovePlus.Scenario
{
    /// <summary>Original 26f744 UI index tables, distinct from mailbox slot order.</summary>
    public static class LovePlusFriendMailListOrder
    {
        public static int[][] Build(int[] senders, bool[] protection, float gapFactor)
        {
            if (senders == null || protection == null || senders.Length != protection.Length)
                throw new ArgumentException("Mail list inputs must have matching lengths");
            if (!(gapFactor > 0 && gapFactor < 1)) throw new ArgumentOutOfRangeException(nameof(gapFactor));
            var tables = new[] { new int[senders.Length], new int[senders.Length], new int[senders.Length] };
            for (var i = 0; i < senders.Length; i++)
                for (var mode = 0; mode < tables.Length; mode++) tables[mode][i] = i;
            var gap = senders.Length;
            if (gap <= 1) return tables;
            int swaps;
            do
            {
                gap = (int)(gap * gapFactor);
                if (gap == 9 || gap == 10) gap = 11;
                else if (gap == 0) gap = 1;
                swaps = 0;
                for (var i = 0; i + gap < senders.Length; i++)
                {
                    var other = i + gap;
                    var senderSwap = senders[tables[1][other]] < senders[tables[1][i]];
                    var lockSwap = !protection[tables[2][i]] && protection[tables[2][other]];
                    if (senderSwap) Swap(tables[1], i, other);
                    if (lockSwap) Swap(tables[2], i, other);
                    if (senderSwap || lockSwap) swaps++;
                }
            } while (gap != 1 || swaps != 0);
            return tables;
        }

        private static void Swap(int[] table, int first, int second)
        {
            var value = table[first];
            table[first] = table[second];
            table[second] = value;
        }
    }
}
