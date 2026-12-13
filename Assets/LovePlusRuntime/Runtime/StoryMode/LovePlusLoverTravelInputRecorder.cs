using System;
using System.Collections.Generic;
namespace LovePlus.Scenario
{
    /// <summary>5a017c/5a01cc: the Trip script recorder has 36 bytes. A word
    /// writes low byte first and may be truncated at the final remaining byte.</summary>
    public sealed class LovePlusLoverTravelInputRecorder
    {
        private readonly List<byte> values = new List<byte>(36);
        private byte readCursor;
        public int Count => values.Count;
        public int ReadCursor => readCursor;
        public void RecordByte(byte value) { if (values.Count < 36) values.Add(value); }
        public void RecordBoolean(bool value) => RecordByte(value ? (byte)1 : (byte)0);
        public void RecordWord(ushort value)
        { RecordByte((byte)value); RecordByte((byte)(value >> 8)); }
        public byte[] Capture() => values.ToArray();
        public byte ReadByte() => readCursor < values.Count ? values[readCursor++] : (byte)0;
        public bool HasByteInRange(byte min, byte max)
        {
            for (var i = readCursor; i < values.Count; i++)
                if (values[i] >= min && values[i] <= max) return true;
            return false;
        }
        public ushort ReadWord() => (ushort)(ReadByte() | ReadByte() << 8);
        public static LovePlusLoverTravelInputRecorder FromRecordedBytes(byte[] bytes)
        {
            if (bytes == null || bytes.Length > 36)
                throw new ArgumentException("Original Trip input archive requires zero to36 known bytes.", nameof(bytes));
            var result = new LovePlusLoverTravelInputRecorder();
            result.values.AddRange(bytes);
            return result;
        }
        public void Clear() { values.Clear(); readCursor = 0; }
    }
}
