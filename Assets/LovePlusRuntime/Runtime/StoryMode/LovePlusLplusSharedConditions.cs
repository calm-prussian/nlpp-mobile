using System;

namespace LovePlus.Scenario
{
    /// <summary>Original1fb380 shared/context predicates. Masked reads preserve
    /// partially observed legacy fields; Context timestamps remain task-local.</summary>
    public sealed class LovePlusLplusSharedConditions
    {
        public readonly LovePlusLplusSharedState Shared;
        private readonly Func<DateTime> clock;
        private readonly Func<uint> keywordMode;
        private readonly Func<long> interactionStart;
        private readonly Func<byte> responseCount;
        public LovePlusLplusSharedConditions(LovePlusLplusSharedState shared, Func<DateTime> clock,
            Func<uint> keywordMode, Func<long> interactionStart, Func<byte> responseCount)
        {
            Shared = shared ?? throw new ArgumentNullException(nameof(shared));
            this.clock = clock ?? throw new ArgumentNullException(nameof(clock));
            this.keywordMode = keywordMode;
            this.interactionStart = interactionStart;
            this.responseCount = responseCount;
        }
        public bool TryEvaluate(short selector, uint argument, uint auxiliary, short operand, out bool result)
        {
            uint value;
            switch (selector)
            {
                case 124:
                    value = Shared.ReadBits(0x38, 0x01e00000) >> 21;
                    result = argument == 4 ? value <= 2 : value >= (argument == 0 ? 1u : argument == 1 ? 2u : argument == 2 ? 3u : argument == 3 ? 9u : 0u);
                    return true;
                case 125:
                    value = Shared.ReadBits(0x38, 255);
                    result = argument switch
                    {
                        0 => (value & 3) == 0,
                        1 => (value & 3) == 1 && (((value >> 4) & 3) < 2 ? ((value >> 6) & 3) : ((value >> 4) & 3)) <= 1,
                        2 => (value & 15) == 1,
                        3 => (value & 3) == 1 && ((value >> 2) & 3) == 1,
                        4 => (value & 3) == 1 && ((value >> 2) & 3) == 2,
                        _ => false
                    };
                    return true;
                case 126: case 127:
                    value = Shared.ReadBits(0x38, selector == 126 ? 48u : 192u) >> (selector == 126 ? 4 : 6);
                    result = value == (argument <= 3 ? argument : 0);
                    return true;
                case 128:
                    var mask = argument switch { 0 => 0x3000u, 1 => 0x5000u, 2 => 0x9000u, 3 => 0x30u, 4 => 0x50u, _ => 0u };
                    result = mask != 0 && Shared.ReadBits(0x30, mask) == mask;
                    return true;
                case 129:
                    value = Shared.ReadBits(0x38, 0xe000) >> 13;
                    result = argument == 0 ? value < auxiliary : argument == 1 && value == auxiliary;
                    return true;
                case 130:
                    value = Math.Min(23u, argument);
                    result = clock().Hour % 12 == value % 12;
                    return true;
                case 131:
                    if ((keywordMode ?? throw Missing("keyword mode"))() != 0 || Shared.ReadBits(0x30, 0x400000) != 0)
                    { result = false; return true; }
                    value = Math.Min(23u, argument);
                    if ((Shared.ReadBits(0x38, 0x1f0000) >> 16) == value)
                    { result = false; return true; }
                    var hour = clock().Hour; var minute = clock().Minute;
                    result = hour == value && minute <= 5;
                    return true;
                case 132:
                    value = argument == 1 ? 15u : argument == 2 ? 30u : argument == 3 ? 45u : 0u;
                    result = unchecked((uint)clock().Minute - value) < 15;
                    return true;
                case 135:
                    mask = argument switch { 0 => 0x08000000u, 1 => 0x10000000u, 2 => 0x20000000u, 3 => 0x40000000u, 6 => 0x80000000u, _ => 0u };
                    result = mask != 0 && Shared.ReadBits(0x30, mask) != 0;
                    return true;
                case 136:
                    result = EvaluateEntryHistory(argument, auxiliary);
                    return true;
                case 137:
                    value = (argument & 255) < 96 ? Shared.ReadU8(0x6f + (int)(argument & 255)) : 0u;
                    result = value < auxiliary;
                    return true;
                case 138: case 139:
                    mask = selector == 138 ? 48u : 192u;
                    result = (Shared.ReadBits(0x38, mask) >> (selector == 138 ? 4 : 6)) == 2;
                    return true;
                case 140:
                    var start = (interactionStart ?? throw Missing("Context+48"))();
                    if (start == 0) { result = false; return true; }
                    var elapsed = unchecked((LovePlusLplusSharedState.NativeMilliseconds(clock()) - start) * 1000000L);
                    var expected = unchecked((long)argument * 60000000000L);
                    result = Compare(elapsed, expected, operand);
                    return true;
                case 141:
                    result = Compare((responseCount ?? throw Missing("Context+5d"))(), auxiliary, operand);
                    return true;
                case 142:
                    result = clock().Hour == Math.Min(23u, argument);
                    return true;
                case 144:
                    result = Shared.Level >= argument;
                    return true;
                case 145:
                    result = Compare(Shared.ReadU8(0xd0), argument, operand);
                    return true;
                default: result = false; return false;
            }
        }
        private bool EvaluateEntryHistory(uint kind, uint argument)
        {
            if (argument == 0) return false;
            switch (kind)
            {
                case 0: return Shared.ReadU8(0x5a) >= argument;
                case 1:
                    uint sum = 0;
                    for (var i = 0; i < 14; i++) sum = (sum + Shared.ReadU8(0x5a + i)) & 65535;
                    return sum >= argument;
                case 2:
                    //1fb2cc subtracts the current clock from the stored clock.
                    var delta = unchecked((Shared.ReadI64(0x48) - LovePlusLplusSharedState.NativeMilliseconds(clock())) * 1000000L);
                    return delta / 3600000000000L >= argument;
                case 3:
                    var n = argument & 255;
                    if (n <= 1) return true;
                    if (n > 5) throw Missing("entry time-band history index outside native five bytes");
                    var first = Shared.ReadU8(0x6a);
                    for (var i = 1; i < n; i++) if (Shared.ReadU8(0x6a + i) != first) return false;
                    return true;
                default: return false;
            }
        }
        private static bool Compare(long value, long expected, short operand) => operand switch
        { 0 => value == expected, 1 => value != expected, 2 => value >= expected, 3 => value <= expected, 4 => value > expected, 5 => value < expected, _ => false };
        private static NotSupportedException Missing(string field) => new("L+ condition requires actual " + field + ".");
    }
}
