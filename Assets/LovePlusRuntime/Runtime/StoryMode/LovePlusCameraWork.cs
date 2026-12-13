using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed class LovePlusCameraLoadout
    {
        public int[][] Choices { get; internal set; }
        public int[] SelectedIndices { get; internal set; }
        public int[] Statistics { get; internal set; }
        public sbyte BodyKind { get; internal set; }
        public sbyte EffectKind { get; internal set; }
    }

    //Player+44 CameraWork, constructor3e12c4. Independent of camera pose/render state.
    public sealed class LovePlusCameraWork
    {
        public const uint KnownKey = 0x4c5d0000;
        private readonly ScenarioGameState state;
        private static readonly int[] Offsets = { 12,14,16,18,20,22,24,25,32,36,40,44,52,56,60,64,72,76,80,84,88,89 };
        private static readonly uint[] Constructor = { 4294967295u,4294967295u,4294967295u,4294967295u,4294967295u,0u,0u,0u,0u,0u,0u,4u,0u,0u,0u,4294967294u,0u,0u,0u,100u,0u,0u };
        private static readonly sbyte[][] Metadata =
        {
            new sbyte[] { 2,0,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,1,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,2,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,3,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,4,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,5,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,6,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,7,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,8,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,9,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,10,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,11,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,12,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,13,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,14,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,15,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,16,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,17,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,-1,-1,0,0,0,0,0,0 },
            new sbyte[] { 2,-1,-1,0,0,0,0,0,0 },
            new sbyte[] { 1,-1,-1,0,4,0,3,0,4 },
            new sbyte[] { 1,-1,-1,0,3,0,3,0,3 },
            new sbyte[] { 1,-1,-1,0,2,0,3,0,2 },
            new sbyte[] { 1,-1,-1,0,1,0,3,0,1 },
            new sbyte[] { 1,-1,-1,0,4,0,2,0,0 },
            new sbyte[] { 1,-1,-1,0,3,0,2,0,0 },
            new sbyte[] { 1,-1,-1,0,2,0,2,0,0 },
            new sbyte[] { 1,-1,-1,0,1,0,1,0,0 },
            new sbyte[] { 3,-1,-1,20,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,18,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,16,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,14,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,12,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,10,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,8,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,6,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,4,0,0,0,0,0 },
            new sbyte[] { 4,-1,-1,0,0,4,0,0,0 },
            new sbyte[] { 4,-1,-1,0,0,3,0,0,0 },
            new sbyte[] { 4,-1,-1,0,0,2,0,0,0 },
            new sbyte[] { 4,-1,-1,0,0,1,0,0,0 },
            new sbyte[] { 0,-1,0,0,0,0,4,4,0 },
            new sbyte[] { 0,-1,0,0,0,0,3,3,0 },
            new sbyte[] { 0,-1,0,0,0,0,2,2,0 },
            new sbyte[] { 0,-1,0,0,0,0,1,1,0 },
            new sbyte[] { 0,-1,0,0,0,0,4,3,0 },
            new sbyte[] { 0,-1,0,0,0,0,3,2,0 },
            new sbyte[] { 0,-1,0,0,0,0,3,1,0 },
            new sbyte[] { 0,-1,0,0,0,0,3,0,0 },
            new sbyte[] { 0,-1,0,0,0,0,3,4,0 },
            new sbyte[] { 0,-1,0,0,0,0,2,3,0 },
            new sbyte[] { 0,-1,0,0,0,0,1,3,0 },
            new sbyte[] { 0,-1,0,0,0,0,0,3,0 },
            new sbyte[] { 0,-1,4,0,0,0,0,0,2 },
            new sbyte[] { 0,-1,4,0,0,0,0,0,2 },
            new sbyte[] { 0,-1,4,0,0,0,0,0,2 },
            new sbyte[] { 0,-1,3,0,0,0,0,0,0 },
            new sbyte[] { 0,-1,3,0,0,0,0,0,0 },
            new sbyte[] { 0,-1,3,0,0,0,0,0,0 },
            new sbyte[] { 0,-1,2,0,0,0,0,0,4 },
            new sbyte[] { 0,-1,2,0,0,0,0,0,3 },
            new sbyte[] { 0,-1,2,0,0,0,0,0,2 },
            new sbyte[] { 3,-1,-1,30,0,0,0,0,0 },
            new sbyte[] { 3,-1,-1,40,0,0,0,0,0 },
        };
        public LovePlusCameraWork(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }
        public bool IsKnown => state.ReadNativeValue(KnownKey) == 1;
        public static void InitializeNewPlayer(ScenarioGameState state)
        {
            if (state.TryReadNativeValue(KnownKey, out _)) throw new InvalidOperationException("CameraWork is already initialized.");
            foreach (var offset in Offsets)
                if (state.TryReadNativeValue(Key(offset), out _))
                    throw new NotSupportedException("CameraWork contains retained partial records.");
            for (var index = 0; index < Offsets.Length; index++)
                state.WriteNativeValue(Key(Offsets[index]), Constructor[index]);
            state.WriteNativeValue(KnownKey, 1);
        }
        public static IEnumerable<uint> PlayerOwnerKeys()
        {
            yield return KnownKey;
            foreach (var offset in Offsets) yield return Key(offset);
        }
        private static uint Key(int offset) => KnownKey + 0x100u + (uint)offset;
        public uint ReadOriginalField(int offset)
        {
            if (!IsKnown) throw new NotSupportedException("This save has no original CameraWork record.");
            if (Array.IndexOf(Offsets, offset) < 0) throw new ArgumentOutOfRangeException(nameof(offset));
            if (!state.TryReadNativeValue(Key(offset), out var value))
                throw new NotSupportedException("This save has no original CameraWork field +" + offset.ToString("x") + ".");
            return value;
        }
        private void Write(int offset, uint value) => state.WriteNativeValue(Key(offset), value);
        public int SelectedMemoryCard => Selected(3);

        private int Selected(int slot) => (ReadOriginalField(0x59) & (1u << slot)) == 0
            ? -1 : unchecked((short)ReadOriginalField(0xc + slot * 2));
        //6cfb04 preserves unused mask bits and tests raw int -1 before narrowing.
        public void ApplyOriginalSelection(int slot, int item)
        {
            var flags = ReadOriginalField(0x59);
            if (slot < 0 || slot >= 5) return;
            Write(0x59, item == -1 ? flags & ~(1u << slot) : flags | (1u << slot));
            Write(0xc + slot * 2, unchecked((uint)(short)item));
        }

        internal void RestoreImported(short[] slots, byte mask)
        {
            if (slots == null || slots.Length < 6) return;
            for (var i = 0; i < 6; i++) Write(0xc + i * 2, unchecked((ushort)slots[i]));
            Write(0x59, mask);
            state.WriteNativeValue(KnownKey, 1);
        }

        // 003e11ac / 003e0e08 exact 0x3c-byte CameraWork layout inside Section 03 (+0x2fc):
        // +0x00 u32 ver=1, +0x04 5xi16 slots (+0c..+14), +0x0e u16 year (+16),
        // +0x10 u8 month (+18), +0x11 u8 day (+19), +0x12 i8 exp (+20, [0..4]),
        // +0x13 u32 totalPhotos (+34, [0..0xfffffffe]), +0x17 u32 counter48 (+48, [0..100]),
        // +0x1b u8 byte58 (+58), +0x1c u8 mask (+59).
        internal void RestoreImportedNative(ReadOnlySpan<byte> subrecord)
        {
            if (subrecord.Length < 0x1d) return;
            for (var i = 0; i < 5; i++)
            {
                var raw = (ushort)(subrecord[4 + i * 2] | (subrecord[5 + i * 2] << 8));
                Write(0xc + i * 2, raw);
            }
            Write(0x16, (uint)(subrecord[0x0e] | (subrecord[0x0f] << 8)));
            Write(0x18, subrecord[0x10]);
            Write(0x19, subrecord[0x11]);
            var exp = (uint)Math.Max(0, Math.Min(4, (int)unchecked((sbyte)subrecord[0x12])));
            Write(0x20, exp); Write(0x24, exp); Write(0x28, 0u); Write(0x2c, 4u);
            var totalPhotos = (uint)(subrecord[0x13] | (subrecord[0x14] << 8) | (subrecord[0x15] << 16) | (subrecord[0x16] << 24));
            if (totalPhotos == uint.MaxValue) totalPhotos = uint.MaxValue - 1u;
            Write(0x34, totalPhotos); Write(0x38, totalPhotos); Write(0x3c, 0u); Write(0x40, uint.MaxValue - 1u);
            var counter48 = Math.Min(100u, (uint)(subrecord[0x17] | (subrecord[0x18] << 8) | (subrecord[0x19] << 16) | (subrecord[0x1a] << 24)));
            Write(0x48, counter48); Write(0x4c, counter48); Write(0x50, 0u); Write(0x54, 100u);
            Write(0x58, subrecord[0x1b]);
            Write(0x59, subrecord[0x1c]);
            state.WriteNativeValue(KnownKey, 1);
        }
        public static int EquipmentKind(int item)
        {
            if (item < 0 || item >= Metadata.Length) throw new ArgumentOutOfRangeException(nameof(item));
            return Metadata[item][0];
        }
        public void EquipOwned(LovePlusLoverSharedStock stock, int item)
        {
            var slot = EquipmentKind(item);
            if (item == 18 || item == 19 || !stock.IsOwned(0, item))
                throw new InvalidOperationException("This camera accessory is not selectable.");
            ApplyOriginalSelection(slot, item);
        }
        //6ca564: descending actual owned inventory, exclude reserved18/19,
        //and select the largest owned recording card during settings initialization.
        public LovePlusCameraLoadout BuildLoadout(LovePlusLoverSharedStock stock)
        {
            ReadOriginalField(0x59);
            //Read all dependencies before the original automatic card selection
            //can modify the current equipment. Missing late inventory/selection
            //records must leave the entire loadout unchanged.
            for (var slot = 0; slot < 5; slot++) Selected(slot);
            var owned = new bool[64];
            for (var item = 63; item >= 0; item--)
                if (item != 18 && item != 19) owned[item] = stock.IsOwned(0, item);
            var choices = new List<int>[5];
            var selected = new[] { -1, -1, -1, -1, -1 };
            for (var slot = 0; slot < 5; slot++) choices[slot] = new List<int>();
            for (var item = 63; item >= 0; item--)
            {
                if (item == 18 || item == 19 || !owned[item]) continue;
                var kind = EquipmentKind(item);
                for (var slot = 0; slot < 5; slot++)
                    if (Selected(slot) == item) selected[kind] = choices[kind].Count;
                var memory = Selected(3);
                if (kind == 3 && (memory == -1 || Metadata[memory][3] < Metadata[item][3]))
                {
                    ApplyOriginalSelection(3, item);
                    selected[kind] = choices[kind].Count;
                }
                choices[kind].Add(item);
            }
            var result = new LovePlusCameraLoadout { Choices = new int[5][], SelectedIndices = selected,
                Statistics = new int[6], BodyKind = -1, EffectKind = 0 };
            for (var slot = 4; slot >= 0; slot--)
            {
                result.Choices[slot] = choices[slot].ToArray();
                if (selected[slot] < 0) continue;
                var item = Metadata[choices[slot][selected[slot]]];
                result.Statistics[0] += item[3];
                result.Statistics[1] += ZoomStatistic(item[4]);
                for (var index = 2; index < 6; index++) result.Statistics[index] += item[index + 3];
                if (item[1] >= 0) result.EffectKind = item[1];
                if (item[2] >= 0) result.BodyKind = item[2];
            }
            if (result.Statistics[0] < 1) result.Statistics[0] = 5;
            return result;
        }
        private static int ZoomStatistic(int kind) => kind switch { 1 => 2, 2 => 3, 3 => 5, 4 => 10, _ => 0 };

        // 6d0620 sums the best value in each equipment category across the original table.
        public static float PerformanceGaugePosition(int statistic, int value)
        {
            if (statistic < 0 || statistic >= 6) throw new ArgumentOutOfRangeException(nameof(statistic));
            var bestBySlot = new int[5];
            foreach (var item in Metadata)
            {
                var contribution = statistic == 1
                    ? ZoomStatistic(item[4])
                    : item[statistic + 3];
                bestBySlot[item[0]] = Math.Max(bestBySlot[item[0]], contribution);
            }
            var maximum = 0;
            foreach (var best in bestBySlot) maximum += best;
            var fraction = maximum == 0 ? 0f : (float)value / maximum;
            // 2e2944 measures sound reduction from the loud end of the gauge.
            fraction = statistic >= 4 ? 1f - fraction : fraction;
            return Math.Max(0f, Math.Min(1f, fraction));
        }

        //3e17b0 is the capture owner descriptor, distinct from settings UI stats.
        public byte[] CaptureOriginalSettings()
        {
            ReadOriginalField(0x59);
            var result = new byte[11];
            result[3] = 5;
            for (var item = 63; item >= 0; item--)
            {
                var enabled = false;
                for (var slot = 0; slot < 5; slot++) enabled |= Selected(slot) == item;
                if (!enabled) continue;
                var metadata = Metadata[item];
                for (var column = 4; column <= 8; column++)
                    result[column] = (byte)Math.Max(0, Math.Min(4,
                        (int)unchecked((sbyte)(result[column] + metadata[column]))));
                if (metadata[0] == 2) result[1] = unchecked((byte)metadata[1]);
                else if (metadata[0] == 3) result[3] = unchecked((byte)metadata[3]);
                else if (metadata[0] == 0 && item >= 53 && item <= 61)
                {
                    result[9] = (byte)(1 + (item - 53) / 3);
                    result[10] = (byte)(3 - (item - 53) % 3);
                }
            }
            return result;
        }
        //3ec174/3e1164: interaction+16 and independent Task88 emotion+c.
        //No result is inferred from photograph count or permanent Lover feeling.
        public void CompletePhotography(int? emotion,bool interrupted)
        {
            var failed=interrupted||!emotion.HasValue||emotion.Value<0;
            var previous=unchecked((int)ReadOriginalField(0x20));
            var delta=failed?-2:emotion.Value>170?1:emotion.Value<101?-1:0;
            var minimum=delta==0?0:unchecked((int)ReadOriginalField(0x28));
            var maximum=delta==0?0:unchecked((int)ReadOriginalField(0x2c));
            Write(0x58,failed?1u:0u);
            if(delta==0)return;
            Write(0x24,unchecked((uint)previous));
            Write(0x20,unchecked((uint)Math.Max(minimum,Math.Min(maximum,unchecked(previous+delta)))));
        }
        public void RequireCanRecordCompletedPhotograph()
        {
            ReadOriginalField(0x34); ReadOriginalField(0x3c); ReadOriginalField(0x40);
        }
        //172e34 calls3e1190 only after the actual asynchronous photograph completes.
        public void RecordCompletedPhotograph()
        {
            var before = ReadOriginalField(0x34);
            var minimum = ReadOriginalField(0x3c);
            var maximum = ReadOriginalField(0x40);
            Write(0x38, before);
            var next = unchecked(before + 1u);
            Write(0x34, Math.Max(minimum, Math.Min(maximum, next)));
        }
    }
}
