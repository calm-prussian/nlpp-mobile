using System;
using System.IO;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusNativeWeatherHistory
    {
        // Original history owner +c points to 192 records of 0x30 bytes.
        // Retain the complete records: weather does not own the other fields.
        public byte[] records;
        public ushort previous = ushort.MaxValue;
        public ushort current = ushort.MaxValue;
        public ushort next;
        public ushort sequence;
        public byte mode;
        [field: NonSerialized] public event Action<ushort> ClockSelected;

        public uint Weather => CanRead ? Read32(current, 0x24) : 0x7fffffffu;
        public uint Wind => CanRead ? Read32(current, 0x28) : 0u;
        //728430 reads the script token from the same ScriptProcess+4c record.
        //It does not require the record's used byte, unlike the recording writer.
        public ulong ScriptToken
        {
            get
            {
                if (!CanRead) return 0;
                Validate();
                return Read32(current, 0x10) | (ulong)Read32(current, 0x14) << 32;
            }
        }
        private bool CanRead => records != null && mode == 0 && current != ushort.MaxValue;

        // 0x3a49cc advances BEFORE 0x7283f0/0x728474 read the weather/wind.
        public bool AdvanceReplay()
        {
            if (!CanRead) return false;
            previous = current;
            current = Read16(current, 0x20);
            if (current == ushort.MaxValue) return false;
            ValidateIndex(current);
            ClockSelected?.Invoke(Read16(current, 0x1c));
            return true;
        }

        // 0x3a457c scans the free-record ring; a full ring changes nothing.
        public ushort AllocateNext()
        {
            if (records == null || mode == 0 || current == ushort.MaxValue) return ushort.MaxValue;
            Validate();
            for (var offset = 0; offset < 192; offset++)
            {
                var index = (next + offset) % 192;
                if (records[index * 48 + 0xc] != 0) continue;
                Write16(current, 0x20, (ushort)index);
                previous = current;
                current = (ushort)index;
                next = (ushort)((index + 1) % 192);
                sequence = unchecked((ushort)(sequence + 1));
                Write16(current, 0x1e, sequence);
                Write16(current, 0x20, ushort.MaxValue);
                records[current * 48 + 0xc] = 1;
                return current;
            }
            return ushort.MaxValue;
        }

        public void Write(uint weather, uint wind)
        {
            if (records == null || mode == 0 || current == ushort.MaxValue) return;
            ValidateIndex(current);
            if (records[current * 48 + 0xc] == 0) return;
            Write32(current, 0x24, weather);
            Write32(current, 0x28, wind);
        }

        //3a4274: token fields only; preserve clock, weather, links and padding.
        public void WriteScriptToken(ulong token)
        {
            if (records == null || mode == 0 || current == ushort.MaxValue) return;
            Validate();
            if (records[current * 48 + 0xc] == 0) return;
            Write32(current, 0x10, (uint)token);
            Write32(current, 0x14, (uint)(token >> 32));
        }

        public void Validate()
        {
            if (records != null && records.Length != 192 * 48)
                throw new InvalidDataException("Native weather history requires 192 original 0x30-byte records.");
            ValidateIndex(previous);
            ValidateIndex(current);
            if (next >= 192) throw new InvalidDataException("Native history free-record cursor is out of range.");
            if (records == null) return;
            for (var index = 0; index < 192; index++) ValidateIndex(Read16((ushort)index, 0x20));
        }

        public LovePlusNativeWeatherHistory Copy()
        {
            Validate();
            var copy = (LovePlusNativeWeatherHistory)MemberwiseClone();
            copy.records = records == null ? null : (byte[])records.Clone();
            copy.ClockSelected = null;
            return copy;
        }

        private static void ValidateIndex(ushort value)
        {
            if (value >= 192 && value != ushort.MaxValue)
                throw new InvalidDataException("Native history record index is out of range.");
        }
        private ushort Read16(ushort index, int offset) => (ushort)(records[index * 48 + offset] |
            records[index * 48 + offset + 1] << 8);
        private uint Read32(ushort index, int offset) => (uint)(Read16(index, offset) | Read16(index, offset + 2) << 16);
        private void Write16(ushort index, int offset, ushort value)
        {
            records[index * 48 + offset] = (byte)value;
            records[index * 48 + offset + 1] = (byte)(value >> 8);
        }
        private void Write32(ushort index, int offset, uint value)
        {
            Write16(index, offset, (ushort)value);
            Write16(index, offset + 2, (ushort)(value >> 16));
        }
    }
}
