using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Independent public Gallery+24 history; not an unlock or NEW bank.</summary>
    public sealed partial class LovePlusCapsuleHistory
    {
        public const string Schema = "loveplus-capsule-history-v1";
        public const int GirlCount = 3;
        public const int EntriesPerGirl = 42;
        public const int SemanticLength = 42;
        private static readonly DateTime Epoch = new DateTime(2000, 1, 1);
        private static readonly int[] SemanticOffsets = Enumerable.Range(0x0c, 0x2e)
            .Where(value => value != 0x0f && value != 0x13 && value != 0x17 && value != 0x1b).ToArray();

        [Serializable]
        public sealed class Record
        {
            // Nullable bytes preserve a partial native descriptor across a real
            // Reset. The 42 semantic bytes exclude vtable, header and padding.
            public byte?[] appearance;
            public long? clock;
            public byte? used;
        }

        [Serializable]
        public sealed class Snapshot
        {
            public string schema;
            public byte? loaded_mark;
            public Record[] records;
        }

        private Record[] records;
        private byte? loadedMark;

        private LovePlusCapsuleHistory(Record[] records, byte? loadedMark)
        {
            this.records = records;
            this.loadedMark = loadedMark;
        }

        public static LovePlusCapsuleHistory CreateUnknown() =>
            new LovePlusCapsuleHistory(new Record[GirlCount * EntriesPerGirl], null);

        //41309c followed by412d60, as constructed by43f20c for replay.
        public static LovePlusCoordinateAppearance CreateNativeDefaultAppearance(int girl)
        {
            if (girl < 0 || girl >= GirlCount) throw new ArgumentOutOfRangeException(nameof(girl));
            var encoded = Encode(new LovePlusCoordinateAppearance());
            for (var field = 0; field < ResetIndices.Length; field++)
                encoded[ResetIndices[field]] = ResetBytes[girl][field];
            return Decode(encoded);
        }

        //43be20/43bb48 construct appearance and clock but never write used.
        //Call only for an actual new public owner, never a missing old JSON field.
        public static LovePlusCapsuleHistory CreateNativeConstructed()
        {
            var result = CreateUnknown();
            result.loadedMark = 0;
            var appearance = Encode(new LovePlusCoordinateAppearance());
            for (var index = 0; index < result.records.Length; index++)
                result.records[index] = new Record { appearance = (byte?[])appearance.Clone(), clock = 0 };
            return result;
        }

        //43b864 calls412d60, sets clock/used to0 and preserves +2770.
        public void Reset()
        {
            for (var girl = 0; girl < GirlCount; girl++)
                for (var index = 0; index < EntriesPerGirl; index++)
                {
                    var row = GetOrCreate(girl, index);
                    if (row.appearance == null) row.appearance = new byte?[SemanticLength];
                    for (var field = 0; field < ResetIndices.Length; field++)
                        row.appearance[ResetIndices[field]] = ResetBytes[girl][field];
                    row.clock = 0;
                    row.used = 0;
                }
        }

        //43b8c8 clears mark before its empty header;42a05c does not enter it.
        public void ReadEmptyHistoryBlock() { loadedMark = 0; Reset(); }
        public void ReadEmptyExtraGalleryBlock() => Reset();

        public bool TryWriteAppearance(int girl, int index, LovePlusCoordinateAppearance appearance)
        {
            if (!InBounds(girl, index)) return false;
            if (appearance == null) throw new ArgumentNullException(nameof(appearance));
            var encoded = Encode(appearance);
            if (Short(encoded, 0) == -1 || Short(encoded, 32) == -1) return false;
            var row = GetOrCreate(girl, index);
            row.appearance = encoded;
            row.used = 1;
            return true;
        }

        public bool TryWriteClock(int girl, int index, long rawClock)
        {
            if (!InBounds(girl, index) || !IsValidClock(rawClock)) return false;
            GetOrCreate(girl, index).clock = rawClock;
            return true;
        }

        public bool HasObservedUsage(int girl, int index) =>
            InBounds(girl, index) && records[girl * EntriesPerGirl + index]?.used.HasValue == true;

        public bool TryReadAppearance(int girl, int index, out LovePlusCoordinateAppearance appearance)
        {
            appearance = null;
            if (!InBounds(girl, index)) return false;
            var row = RequireUsed(girl, index);
            if (row.used == 0) return false;
            if (Short(row.appearance, 0) == -1 || Short(row.appearance, 32) == -1) return false;
            appearance = Decode(row.appearance);
            return true;
        }

        public bool TryReadClock(int girl, int index, out long rawClock)
        {
            rawClock = 0;
            if (!InBounds(girl, index)) return false;
            var row = RequireUsed(girl, index);
            if (row.used == 0) return false;
            if (!row.clock.HasValue) throw Unknown("clock", girl, index);
            if (!IsValidClock(row.clock.Value)) return false;
            rawClock = row.clock.Value;
            return true;
        }

        //732f08 adds the SDK epoch as signed64, passes the LOW signed32
        //day quotient to601f84, and retains a signed remainder. Very large
        //positive raw clocks can therefore alias a valid1900..2189 date.
        public static bool IsValidClock(long rawClock) => TryDecodeClock(rawClock, out _);

        public static bool TryDecodeClock(long rawClock, out DateTime clock)
        {
            clock = default;
            var sdk = unchecked(rawClock + 63082281600000L);
            var days = unchecked((int)(sdk / 86400000L) - 730119);
            var remainder = sdk % 86400000L;
            if (days < -36524 || days > 69396 || remainder < 0) return false;
            clock = Epoch.AddTicks(((long)days * 86400000L + remainder) * TimeSpan.TicksPerMillisecond);
            return true;
        }

        public static DateTime DecodeClock(long rawClock) => TryDecodeClock(rawClock, out var clock)
            ? clock : throw new ArgumentOutOfRangeException(nameof(rawClock));

        public static long EncodeClock(DateTime clock) => (clock.Ticks - Epoch.Ticks) / TimeSpan.TicksPerMillisecond;

        //157b1c: only a nonzero source load mark enables copying. Appearance
        //and clock independently overwrite; no chronological conflict resolution.
        //Unknown portable inputs fail before publishing any destination writes.
        public bool MergeLoadedSource(LovePlusCapsuleHistory source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (!source.loadedMark.HasValue) throw new InvalidOperationException("Unknown Capsule history source load mark.");
            if (source.loadedMark == 0) return false;
            var working = Restore(Capture());
            for (var girl = 0; girl < GirlCount; girl++)
                for (var index = 0; index < EntriesPerGirl; index++)
                {
                    if (source.TryReadAppearance(girl, index, out var appearance))
                        working.TryWriteAppearance(girl, index, appearance);
                    if (source.TryReadClock(girl, index, out var clock))
                        working.TryWriteClock(girl, index, clock);
                }
            records = working.records;
            return true; //destination loadedMark deliberately remains unchanged.
        }

        public Snapshot Capture() => new Snapshot
        {
            schema = Schema, loaded_mark = loadedMark, records = records.Select(Copy).ToArray()
        };

        public static LovePlusCapsuleHistory Restore(Snapshot snapshot)
        {
            if (snapshot == null) return null;
            if (snapshot.schema != Schema || (snapshot.records != null && snapshot.records.Length != GirlCount * EntriesPerGirl) ||
                (snapshot.records != null && snapshot.records.Any(row => row?.appearance != null && row.appearance.Length != SemanticLength)))
                throw new FormatException("Invalid Capsule history saved shape.");
            return new LovePlusCapsuleHistory(snapshot.records?.Select(Copy).ToArray() ?? new Record[GirlCount * EntriesPerGirl], snapshot.loaded_mark);
        }

        private static Record Copy(Record row) => row == null ? null : new Record
        {
            appearance = row.appearance == null ? null : (byte?[])row.appearance.Clone(), clock = row.clock, used = row.used
        };

        private Record GetOrCreate(int girl, int index)
        {
            var offset = girl * EntriesPerGirl + index;
            return records[offset] ?? (records[offset] = new Record());
        }

        private Record RequireUsed(int girl, int index)
        {
            var row = records[girl * EntriesPerGirl + index];
            if (row?.used == null) throw Unknown("used", girl, index);
            return row;
        }

        private static bool InBounds(int girl, int index) => girl >= 0 && girl < GirlCount && index >= 0 && index < EntriesPerGirl;
        private static InvalidOperationException Unknown(string field, int girl, int index) =>
            new InvalidOperationException($"Unknown Capsule history {field} at {girl}:{index}.");

        internal static LovePlusCoordinateAppearance NormalizeNativeAppearance(LovePlusCoordinateAppearance value) => Decode(Encode(value));

        private static byte?[] Encode(LovePlusCoordinateAppearance value)
        {
            var native = value.ToNativeDescriptor();
            return SemanticOffsets.Select(offset => (byte?)native[offset]).ToArray();
        }

        private static int Short(byte?[] bytes, int index) => unchecked((short)(Byte(bytes, index) | Byte(bytes, index + 1) << 8));
        private static int Word(byte?[] bytes, int index) => Byte(bytes, index) | Byte(bytes, index + 1) << 8;
        private static byte Byte(byte?[] bytes, int index)
        {
            if (bytes?.Length != SemanticLength || !bytes[index].HasValue)
                throw new InvalidOperationException("Unknown Capsule history appearance field " + index + ".");
            return bytes[index].Value;
        }

        private static LovePlusCoordinateAppearance Decode(byte?[] bytes)
        {
            //The actual copy consumes every semantic field. Do not infer the
            //rest of the descriptor just because body/hair passed their guards.
            for (var field = 0; field < SemanticLength; field++) Byte(bytes, field);
            var value = new LovePlusCoordinateAppearance();
            for (var slot = 0; slot < 4; slot++)
            { value.Cloth[slot] = Short(bytes, slot * 3); value.Variants[slot] = Byte(bytes, slot * 3 + 2); }
            for (var slot = 0; slot < 3; slot++) value.GeneratedItems[slot] = Short(bytes, 12 + slot * 2);
            for (var slot = 0; slot < 7; slot++) value.Items[slot] = Short(bytes, 18 + slot * 2);
            value.Hair = Short(bytes, 32); value.HairVariant = (uint)Word(bytes, 34);
            for (var slot = 0; slot < 3; slot++) value.Color[slot] = Byte(bytes, 36 + slot);
            value.SuntanMode = Byte(bytes, 39); value.SuntanStrength = Byte(bytes, 40); value.ColorKind = Byte(bytes, 41);
            return value;
        }
    }
}
