using System;

namespace LovePlus.Scenario
{
    /// <summary>Native3ae754's pending event record. Native33 commits it later;
    /// this owner deliberately does not advance the record index.</summary>
    public sealed partial class LovePlusLoverDateEventRecording
    {
        public const int RecordSize = 0x58;
        public const int RecordCapacity = 8;

        [Serializable]
        public sealed class Snapshot
        {
            public bool known;
            public byte[] records;
            [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
            public uint?[] wind;
            public ushort index;
            public byte pending;
        }

        private byte[] records;
        private uint?[] wind;
        public bool IsKnown { get; private set; }
        public ushort Index { get; private set; }
        public byte Pending { get; private set; }

        private LovePlusLoverDateEventRecording() { }

        // Original3abf3c clears all eight complete records, index and pending.
        // An absent legacy snapshot is not evidence that this reset occurred.
        public static LovePlusLoverDateEventRecording CreateNewDate() => FromSnapshot(new Snapshot
        {
            known = true,
            records = new byte[RecordSize * RecordCapacity]
        });

        public static LovePlusLoverDateEventRecording FromSnapshot(Snapshot snapshot)
        {
            if (snapshot == null || !snapshot.known) return new LovePlusLoverDateEventRecording();
            if (snapshot.records == null || snapshot.records.Length != RecordSize * RecordCapacity ||
                snapshot.wind != null && snapshot.wind.Length != RecordCapacity)
                throw new ArgumentException("Known Date recording requires all eight original records.", nameof(snapshot));
            return new LovePlusLoverDateEventRecording
            {
                IsKnown = true, records = (byte[])snapshot.records.Clone(),
                wind = snapshot.wind == null ? null : (uint?[])snapshot.wind.Clone(),
                Index = snapshot.index, Pending = snapshot.pending
            };
        }

        public Snapshot CaptureSnapshot() => new Snapshot
        {
            known = IsKnown, records = records == null ? null : (byte[])records.Clone(),
            wind = wind == null ? null : (uint?[])wind.Clone(),
            index = Index, pending = Pending
        };

        /// <param name="choiceCursor">Signed byte Date+41e, owned by the choice replay stream.</param>
        /// <param name="contextReplay">Null means original Date+4 context is absent.</param>
        public bool Record(ulong token, sbyte choiceCursor, byte? contextReplay)
        {
            if (!IsKnown) throw new InvalidOperationException("Date event recording owner is unknown.");
            if (contextReplay.GetValueOrDefault() != 0 || Index >= RecordCapacity || token == 0 || IsExcluded(token))
                return false;
            var offset = Index * RecordSize;
            for (var index = 0; index < 8; index++) records[offset + index] = (byte)(token >> (index * 8));
            var cursor = unchecked((ushort)(short)choiceCursor);
            records[offset + 0x14] = (byte)cursor;
            records[offset + 0x15] = (byte)(cursor >> 8);
            Pending = 1;
            return true;
        }

        public static bool IsExcluded(ulong token) => Array.IndexOf(ExcludedTokens, token) >= 0;

        //3ae55c runs only after native33 has prepared its actual visible
        //descriptor. This is not the coordinate owner's unfiltered outfit.
        public bool CommitAppearance(short background, uint weather, uint lighting,
            byte[] visibleDescriptor, byte? contextReplay, uint? sceneWind = null)
        {
            if (!IsKnown) throw new InvalidOperationException("Date event recording owner is unknown.");
            if (contextReplay.GetValueOrDefault() != 0 || Index >= RecordCapacity || Pending == 0) return false;
            if (visibleDescriptor == null || visibleDescriptor.Length != 0x3c)
                throw new ArgumentException("Original visible Fashion descriptor must contain0x3c bytes.", nameof(visibleDescriptor));
            var offset = Index * RecordSize;
            WriteWord(offset + 8, unchecked((ushort)background), 2);
            WriteWord(offset + 12, weather, 4);
            WriteWord(offset + 16, lighting, 4);
            if (sceneWind.HasValue) (wind ??= new uint?[RecordCapacity])[Index] = sceneWind;
            //413158 copies semantic fields only: vtable/header, cloth slot
            //padding and the final two descriptor bytes remain untouched.
            for (var slot = 0; slot < 4; slot++)
                Array.Copy(visibleDescriptor, 12 + slot * 4, records, offset + 0x18 + 12 + slot * 4, 3);
            Array.Copy(visibleDescriptor, 0x1c, records, offset + 0x18 + 0x1c, 0x1e);
            Pending = 0;
            Index++;
            return true;
        }

        private void WriteWord(int offset, uint value, int bytes)
        {
            for (var index = 0; index < bytes; index++) records[offset + index] = (byte)(value >> (index * 8));
        }
    }
}
