using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed class LovePlusFriendMailDictionaryEntry
    {
        internal LovePlusFriendMailDictionaryEntry(
            int girlSelector,
            int index,
            ushort[] metadata,
            string text)
        {
            GirlSelector = girlSelector;
            Index = index;
            Metadata = Array.AsReadOnly(metadata);
            Text = text;
        }

        public int GirlSelector { get; }
        public int Index { get; }
        public IReadOnlyList<ushort> Metadata { get; }
        public string Text { get; }
    }

    /// <summary>
    /// Strict reader for the original maildic_m/r/n.mdc files. Each entry has
    /// eight little-endian ushort metadata fields followed by a byte-sized,
    /// NUL-terminated UTF-8 payload. This class deliberately does not interpret
    /// the metadata or condition.mlp until their native consumers are proven.
    /// </summary>
    public sealed class LovePlusFriendMailCatalog
    {
        private static readonly string[] ResourceNames =
        {
            "maildic_m", "maildic_r", "maildic_n"
        };

        private static readonly int[] OriginalEntryCounts = { 599, 589, 634 };
        private readonly IReadOnlyList<LovePlusFriendMailDictionaryEntry>[] entries;

        private LovePlusFriendMailCatalog(
            IReadOnlyList<LovePlusFriendMailDictionaryEntry>[] entries)
        {
            this.entries = entries;
        }

        public IReadOnlyList<LovePlusFriendMailDictionaryEntry> EntriesForGirl(
            int girlSelector)
        {
            ValidateGirl(girlSelector);
            return entries[girlSelector];
        }

        public LovePlusFriendMailDictionaryEntry Entry(int girlSelector, int index)
        {
            var source = EntriesForGirl(girlSelector);
            if (index < 0 || index >= source.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return source[index];
        }

        public static LovePlusFriendMailCatalog LoadFromResources()
        {
            var result = new IReadOnlyList<LovePlusFriendMailDictionaryEntry>[
                LovePlusProgressionState.GirlCount];
            for (var girl = 0; girl < result.Length; girl++)
            {
                var raw = LovePlus.Content.LovePlusResources.LoadBytes(
                    $"LovePlusDemo/Runtime/Mail/{ResourceNames[girl]}");
                if (raw == null)
                {
                    throw new FileNotFoundException(
                        $"Staged original mail dictionary is missing: {ResourceNames[girl]}.bytes");
                }
                result[girl] = Parse(girl, raw, OriginalEntryCounts[girl]);
            }
            return new LovePlusFriendMailCatalog(result);
        }

        public static IReadOnlyList<LovePlusFriendMailDictionaryEntry> Parse(
            int girlSelector,
            byte[] data,
            int? expectedCount = null)
        {
            ValidateGirl(girlSelector);
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }
            if (data.Length < 2)
            {
                throw new FormatException("MDC mail dictionary header is truncated.");
            }

            var count = ReadUInt16(data, 0);
            if (expectedCount.HasValue && count != expectedCount.Value)
            {
                throw new FormatException(
                    $"MDC mail dictionary count is {count}, expected {expectedCount.Value}.");
            }

            var utf8 = new UTF8Encoding(false, true);
            var result = new List<LovePlusFriendMailDictionaryEntry>(count);
            var cursor = 2;
            for (var index = 0; index < count; index++)
            {
                if (cursor + 17 > data.Length)
                {
                    throw new FormatException($"MDC entry {index} header is truncated.");
                }
                var metadata = new ushort[8];
                for (var field = 0; field < metadata.Length; field++)
                {
                    metadata[field] = ReadUInt16(data, cursor + field * 2);
                }
                cursor += 16;
                var byteCount = data[cursor++];
                if (byteCount == 0 || cursor + byteCount > data.Length ||
                    data[cursor + byteCount - 1] != 0)
                {
                    throw new FormatException(
                        $"MDC entry {index} has an invalid UTF-8 payload length.");
                }
                string text;
                try
                {
                    text = utf8.GetString(data, cursor, byteCount - 1);
                }
                catch (DecoderFallbackException exception)
                {
                    throw new FormatException(
                        $"MDC entry {index} contains invalid UTF-8.", exception);
                }
                cursor += byteCount;
                result.Add(new LovePlusFriendMailDictionaryEntry(
                    girlSelector, index, metadata, text));
            }
            if (cursor != data.Length)
            {
                throw new FormatException(
                    $"MDC mail dictionary has {data.Length - cursor} trailing bytes.");
            }
            return result.AsReadOnly();
        }

        private static ushort ReadUInt16(byte[] data, int offset) =>
            (ushort)(data[offset] | data[offset + 1] << 8);

        private static void ValidateGirl(int girlSelector)
        {
            if (girlSelector < 0 || girlSelector >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }
        }
    }
}
