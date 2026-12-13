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
    }
}
