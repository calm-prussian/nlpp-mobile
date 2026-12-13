using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original section owner's version1, 200-byte payload at+10.
    /// This owner is independent of each task's transient keyword/controller.
    /// Unknown legacy fields retain a per-bit observation mask.</summary>
    public sealed partial class LovePlusLplusSharedState
    {
        public const int NativeStart = 0x10, NativeLength = 200;
        public const string Schema = "loveplus-lplus-shared-v1";
        [Serializable]
        public sealed class Snapshot
        {
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public string schema = Schema;
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public int native_version = 1;
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public byte[] payload;
            [Newtonsoft.Json.JsonProperty(Required = Newtonsoft.Json.Required.Always)] public byte[] observed_bits;
            //Explicit application-version migration, never a claim that these
            //were the original player's unavailable historical field values.
            public bool native_defaults_upgrade;
        }
        private readonly byte[] data;
        private readonly byte[] observed;
        private bool nativeDefaultsUpgrade;
        public bool HasUnknownFields => Array.Exists(observed, value => value != 255);
        public bool WasUpgradedForNewFeatures => nativeDefaultsUpgrade;
        private LovePlusLplusSharedState(byte[] data, byte[] observed)
        { this.data = data; this.observed = observed; }

        //1fc050 then1fa9d4: every payload byte initialized. Preserve the two
        //nonzero words; these are not level growth or guessed flags.
        public static LovePlusLplusSharedState NativeConstructor()
        {
            var values = new byte[NativeLength];
            values[0x33 - NativeStart] = 1;
            values[0x3a - NativeStart] = 0x1e;
            var known = new byte[NativeLength];
            Array.Fill(known, (byte)255);
            return new LovePlusLplusSharedState(values, known);
        }
        public static LovePlusLplusSharedState UpgradedNativeConstructor()
        {
            var result = NativeConstructor(); result.nativeDefaultsUpgrade = true; return result;
        }
        public static LovePlusLplusSharedState Restore(Snapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.schema != Schema || snapshot.native_version != 1 ||
                snapshot.payload == null || snapshot.payload.Length != NativeLength ||
                snapshot.observed_bits == null || snapshot.observed_bits.Length != NativeLength)
                throw new InvalidOperationException("Invalid L+ shared payload schema/version/length.");
            return new LovePlusLplusSharedState((byte[])snapshot.payload.Clone(), (byte[])snapshot.observed_bits.Clone())
            { nativeDefaultsUpgrade = snapshot.native_defaults_upgrade };
        }
        public Snapshot CaptureSnapshot() => new Snapshot
        { payload = (byte[])data.Clone(), observed_bits = (byte[])observed.Clone(), native_defaults_upgrade = nativeDefaultsUpgrade };
        public LovePlusLplusSharedState Copy() => Restore(CaptureSnapshot());
        public LovePlusLplusSharedState UpgradeMissingFeaturesWithNativeDefaults()
        {
            if (!HasUnknownFields) return Copy();
            var result = NativeConstructor();
            for (var i = 0; i < NativeLength; i++)
                result.data[i] = (byte)((result.data[i] & ~observed[i]) | (data[i] & observed[i]));
            result.nativeDefaultsUpgrade = true;
            return result;
        }
        public static LovePlusLplusSharedState FromNativePayload(byte[] payload)
        {
            if (payload == null || payload.Length != NativeLength) throw new ArgumentException("Original L+ shared payload must be200 bytes.");
            var known = new byte[NativeLength]; Array.Fill(known, (byte)255);
            return new LovePlusLplusSharedState((byte[])payload.Clone(), known);
        }
        public byte[] ToNativePayload()
        {
            for (var i = 0; i < NativeLength; i++)
                if (observed[i] != 255) throw Missing(i + NativeStart);
            return (byte[])data.Clone();
        }

        public uint Flags { get => ReadU32(0x30); set => WriteU32(0x30, value); }
        public uint NotificationFlags { get => ReadU32(0x34); set => WriteU32(0x34, value); }
        public uint PackedState { get => ReadU32(0x38); set => WriteU32(0x38, value); }
        public int Level => checked((int)(ReadBits(0x38, 0xf0000000) >> 28));
        public byte ReadU8(int offset) => checked((byte)ReadBits(offset, 255, 1));
        public ushort ReadU16(int offset) => checked((ushort)ReadBits(offset, 65535, 2));
        public uint ReadU32(int offset) => ReadBits(offset, uint.MaxValue);
        public long ReadI64(int offset)
            => unchecked((long)(ReadU32(offset) | (ulong)ReadU32(offset + 4) << 32));
        public void WriteU8(int offset, byte value) => ObserveBits(offset, 255, value, 1);
        public void WriteU16(int offset, ushort value) => ObserveBits(offset, 65535, value, 2);
        public void WriteU32(int offset, uint value) => ObserveBits(offset, uint.MaxValue, value);
        public void WriteI64(int offset, long value)
        { WriteU32(offset, unchecked((uint)value)); WriteU32(offset + 4, unchecked((uint)(value >> 32))); }
        public uint ReadBits(int offset, uint mask, int width = 4)
        {
            Check(offset, width);
            uint value = 0;
            for (var i = 0; i < width; i++)
            {
                var part = (byte)(mask >> (i * 8));
                if ((observed[offset - NativeStart + i] & part) != part) throw Missing(offset + i);
                value |= (uint)data[offset - NativeStart + i] << (i * 8);
            }
            return value & mask;
        }
        public void ObserveBits(int offset, uint mask, uint value, int width = 4)
        {
            Check(offset, width);
            for (var i = 0; i < width; i++)
            {
                var index = offset - NativeStart + i; var part = (byte)(mask >> (i * 8));
                data[index] = (byte)((data[index] & ~part) | ((byte)(value >> (i * 8)) & part));
                observed[index] |= part;
            }
        }
        private static void Check(int offset, int width)
        { if (width < 1 || width > 4 || offset < NativeStart || offset + width > NativeStart + NativeLength) throw new ArgumentOutOfRangeException(nameof(offset)); }
        private static NotSupportedException Missing(int offset) => new("L+ shared field has no original observation at+" + offset.ToString("x") + ".");

        public static LovePlusLplusSharedState MigrateKnownLegacy(IReadOnlyDictionary<uint, uint> values)
        {
            if (values == null) return null;
            var stateKnown = values.TryGetValue(0xe06c0000, out var exists) && exists == 1;
            var settingsKnown = values.TryGetValue(0xe06c0009, out var settingsExists) && settingsExists != 0;
            if (!stateKnown && !settingsKnown) return null;
            var result = new LovePlusLplusSharedState(new byte[NativeLength], new byte[NativeLength]);
            if (stateKnown && values.TryGetValue(0xe06c0003, out var level))
            {
                if (level > 15) throw new InvalidOperationException("Invalid known legacy L+ level.");
                result.ObserveBits(0x38, 0xf0000000, level << 28);
            }
            if (settingsKnown && values.TryGetValue(0xe06c0008, out var settingsFlags))
                result.ObserveBits(0x30, 0x200000, settingsFlags);
            if (stateKnown && values.TryGetValue(0xe06c0006, out var features))
                result.ObserveBits(0x58, 0x7f, features, 1);
            if (stateKnown && values.TryGetValue(0xe06c0007, out var seenFeatures))
                result.ObserveBits(0x59, 0x7f, seenFeatures, 1);
            if (stateKnown && values.TryGetValue(0xe06c0004, out var low) && values.TryGetValue(0xe06c0005, out var high))
            {
                //The old two words store DateTime ticks, not original ms.
                var ticks = unchecked((long)(low | (ulong)high << 32));
                if (ticks == 0) result.WriteI64(0x40, 0);
                else if (ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
                    result.WriteI64(0x40, (ticks - new DateTime(2000, 1, 1).Ticks) / TimeSpan.TicksPerMillisecond);
            }
            //Guide/greeting compatibility keys remain with their adapters.
            //Notification bit7 is not established by the old seven-feature UI.
            return result;
        }
    }
}
