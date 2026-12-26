using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusNativeNameVoice
    {
        public static bool IsReserved(uint selector) => unchecked(selector + 0x10000u) <= 0x12;

        // Original247690. A missing pronunciation is intentional silence,
        // never a request to substitute an ordinary numbered voice.
        public static uint? Lookup(ushort code, int girl)
        {
            var extra = girl == 0 ? 30000 : girl == 1 ? 40000 : 50000;
            var count = girl == 0 ? 136 : girl == 1 ? 150 : 154;
            if (girl < 0 || girl > 2 || code >= 5188 && (code < extra || code >= extra + count)) return null;
            foreach (var row in Ranges)
            {
                if (code < row[0] || code > row[1]) continue;
                var mapped = (int)code;
                var before = 0;
                if (girl == 1 && row == Ranges[0])
                {
                    for (var i = 0; i < RinkoAliases.Length; i += 2)
                        if (RinkoAliases[i] == code) { mapped = RinkoAliases[i + 1]; break; }
                    foreach (var excluded in RinkoExcluded)
                    {
                        if (excluded == mapped) return null;
                        if (excluded < mapped) before++;
                    }
                }
                return unchecked((uint)(mapped + row[girl + 2] - row[0] - before));
            }
            return null;
        }

        // Each callback reads its actual process owner and updates the original
        // text slot. Null introduction code means a proven absent+c8 owner,
        // not an unknown owner or a missing pronunciation in an existing one.
        public static uint? Resolve(uint selector, Func<int, ushort> current, Func<ushort?> proposed,
            Func<int, ushort?> introduction = null)
        {
            if (!IsReserved(selector)) return selector;
            var offset = unchecked(selector + 0x10000u);
            var girl = (int)(selector & 3);
            ushort code = 0xb77;
            if (offset < 3)
                code = (current ?? throw new NotSupportedException("Current calling-name owner is unavailable."))(girl);
            else if (offset >= 8 && offset <= 10)
                code = (proposed ?? throw new NotSupportedException("Calling-name proposal owner is unavailable."))() ?? code;
            else if (offset >= 16)
                code = (introduction ?? throw new NotSupportedException(
                    "Reserved voice requires the original ScriptProcess+c8 introduction owner."))(girl) ?? code;
            return Lookup(code, girl);
        }

        // Original 00248e14: reverses a raw EVS voice ID into (readingCode, girl).
        // Returns 0xc3ea when unmapped.
        public static ushort ReverseLookupEvsVoice(uint rawVoiceId, out int girl)
        {
            girl = -1;
            uint code = 0xc3ea;
            if (rawVoiceId < 0x144du || rawVoiceId - 0x15167u < 0x7cu)
            {
                girl = 0;
            }
            else if (rawVoiceId - 0x6e70u <= 0x1443u || rawVoiceId - 0x150ebu <= 0x7bu)
            {
                girl = 1;
            }
            else if (rawVoiceId - 0xdc5fu <= 0x145fu || rawVoiceId - 0x1506fu <= 0x7bu)
            {
                girl = 2;
            }
            else
            {
                return (ushort)code;
            }

            for (var rowIndex = 0; rowIndex < Ranges.Length; rowIndex++)
            {
                var row = Ranges[rowIndex];
                var start = (uint)row[0];
                var end = (uint)row[1];
                var baseVoice = row[girl + 2];
                var topVoice = (int)(end - start) + baseVoice;
                if ((int)rawVoiceId >= baseVoice && (int)rawVoiceId <= topVoice)
                {
                    code = (start + (uint)((int)rawVoiceId - baseVoice)) & 0xffffu;
                    if (rowIndex == 0 && girl == 1)
                    {
                        for (var i = 0; i < RinkoExcluded.Length; i++)
                            if (RinkoExcluded[i] <= (int)code) code = (code + 1u) & 0xffffu;
                    }
                    break;
                }
            }

            if (code == 0xc3eau) girl = 2;
            return (ushort)code;
        }

        // Original 003db548: normalizes an EVSDB raw voice ID into Player+3c custom_28
        // (and savedata5+0x29).
        public static int MapLegacyEvsVoiceToOverrideCode(int rawVoiceId)
        {
            if (rawVoiceId < 0) return -1;
            var u = unchecked((uint)rawVoiceId);
            if (u - 0x126bu < 0x88u) return rawVoiceId + 0x62c5;      // 30000..30135 (Manaka)
            if (u - 0x80c4u < 0x96u) return rawVoiceId + 0x1b7c;      // 40000..40149 (Rinko)
            if (u - 0xeecbu < 0x9au) return rawVoiceId - 0x2b7b;      // 50000..50153 (Nene)
            var reading = ReverseLookupEvsVoice(u, out var girl);
            if (reading >= 0xc3ea) return -1;
            int result = reading;
            if (result < 10000 && girl >= 0 && girl < 3) result += girl * 10000;
            return result;
        }

        // Original 00728588 + 00248130: resolves Player+3c custom_28 for a specific heroine.
        // Returns -1 when absent or belonging to another heroine.
        public static int ResolveLegacyOverrideForGirl(int custom28, uint girl)
        {
            if (girl > 2u || custom28 < 0) return -1;
            if (custom28 < 30000)
            {
                if (custom28 / 10000 != (int)girl) return -1;
                var code = (ushort)(custom28 % 10000);
                return Lookup(code, (int)girl).HasValue ? code : -1;
            }
            if (girl == 0 && (uint)(custom28 - 30000) <= 0x87u) return custom28;
            if (girl == 1 && (uint)(custom28 - 40000) <= 0x95u) return custom28;
            if (girl == 2 && (uint)(custom28 - 50000) <= 0x99u) return custom28;
            return -1;
        }
    }
}
