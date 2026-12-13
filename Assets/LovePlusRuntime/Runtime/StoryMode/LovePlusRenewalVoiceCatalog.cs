using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    // Native563610 builds the selector lists; 56417c shuffles each list;
    // 563410 advances its cursor and filters condition flags. Returned values
    // are original scene tokens, not voice clip IDs or synthetic dialogue.
    public sealed class LovePlusRenewalVoiceCatalog
    {
        // Initialized data at native8a7008; this RNG is process-owned and is
        // advanced by voice shuffles and interaction cues, never wall time.
        public const uint OriginalInitialRandomState = 0x013350b6;
        private sealed class Cell
        {
            public uint[] Scripts;
            public int Cursor;
        }
        private readonly Dictionary<int, Cell> cells = new Dictionary<int, Cell>();
        private readonly Dictionary<ulong, uint> conditions = new Dictionary<ulong, uint>();
        private readonly uint[][] specialOriginal = new uint[3][];
        private uint seed;
        public uint RandomState => seed;

        public LovePlusRenewalVoiceCatalog(uint originalSeed)
        {
            seed = originalSeed;
            for (var girl = 0; girl < 3; girl++)
            for (var category = 0; category < 35; category++)
            {
                var rows = LovePlusRenewalVoiceRows.Girls[girl][category];
                for (var row = 0; row < rows.Length; row += 5)
                    if (rows[row + 4] != 0)
                    {
                        var key = ((ulong)girl << 32) | rows[row];
                        if (!conditions.ContainsKey(key)) conditions.Add(key, rows[row + 4]);
                    }
                for (var region = 0; region < 11; region++)
                for (var context = 0; context < 4; context++)
                for (var reaction = 0; reaction < 28; reaction++)
                {
                    var scripts = new List<uint>();
                    for (var row = 0; row < rows.Length; row += 5)
                        if ((rows[row + 1] & (1u << region)) != 0 &&
                            (rows[row + 2] & (1u << context)) != 0 &&
                            (rows[row + 3] & (1u << reaction)) != 0) scripts.Add(rows[row]);
                    if (scripts.Count > 0) cells.Add(Key(girl, category, region, context, reaction),
                        new Cell { Scripts = scripts.ToArray() });
                }
            }
            for (var girl = 0; girl < 3; girl++)
                specialOriginal[girl] = (uint[])cells[Key(girl, 19, 0, 0, 0)].Scripts.Clone();
            ResetSpecial();
            ShuffleAll();
            ResetSpecial();
        }

        public uint NextRandom()
        {
            seed = unchecked(seed * 0x19660du + 0x3c6ef35fu);
            return seed;
        }

        public ulong Select(int girl, int category, int region, int context, int reaction, uint conditionFlags = 0)
        {
            if (girl < 0 || girl > 2 || category < 0 || category >= 35 || region < 0 || region >= 11 ||
                context < 0 || context >= 4 || reaction < 0 || reaction >= 28)
                throw new ArgumentOutOfRangeException("Original renewal voice selector is outside its native table.");
            if (!cells.TryGetValue(Key(girl, category, region, context, reaction), out var cell)) return 0;
            uint script = 0;
            for (var attempt = 0; attempt < cell.Scripts.Length; attempt++)
            {
                script = cell.Scripts[cell.Cursor];
                cell.Cursor = (cell.Cursor + 1) % cell.Scripts.Length;
                if (!conditions.TryGetValue(((ulong)girl << 32) | script, out var condition) ||
                    (condition >= 1 && condition <= 6 && (conditionFlags & (1u << ((int)condition - 1))) != 0)) break;
            }
            var prefix = girl == 0 ? 0x1400000000000000UL : girl == 1 ? 0x0b00000000000000UL : 0x0100000000000000UL;
            return prefix + ((ulong)script << 16);
        }

        public void ResetSpecial()
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var source = specialOriginal[girl];
                if (source.Length < 11) throw new FormatException("Original renewal milestone voice list is incomplete.");
                var target = new uint[7];
                for (var index = 0; index < 4; index++) target[index] = source[index * 2 + (NextRandom() & 1)];
                Array.Copy(source, 8, target, 4, 3);
                cells[Key(girl, 19, 0, 0, 0)] = new Cell { Scripts = target };
            }
        }

        private void ShuffleAll()
        {
            // Preserve native girl/category/region/context/reaction iteration.
            for (var girl = 0; girl < 3; girl++)
            for (var category = 0; category < 35; category++)
            for (var region = 0; region < 11; region++)
            for (var context = 0; context < 4; context++)
            for (var reaction = 0; reaction < 28; reaction++)
            {
                if (!cells.TryGetValue(Key(girl, category, region, context, reaction), out var cell)) continue;
                var count = (int)(NextRandom() % 90) + 10;
                for (var index = 0; index < count; index++)
                {
                    var a = (int)(NextRandom() % cell.Scripts.Length);
                    var b = (int)(NextRandom() % cell.Scripts.Length);
                    var saved = cell.Scripts[a]; cell.Scripts[a] = cell.Scripts[b]; cell.Scripts[b] = saved;
                }
            }
        }

        private static int Key(int girl, int category, int region, int context, int reaction) =>
            (((girl * 35 + category) * 11 + region) * 4 + context) * 28 + reaction;
    }
}
