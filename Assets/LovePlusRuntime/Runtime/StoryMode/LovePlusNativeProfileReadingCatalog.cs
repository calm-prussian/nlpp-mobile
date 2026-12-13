using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario
{
    public sealed class LovePlusReadingCandidate
    {
        public LovePlusReadingCandidate(int nativeReadingCode, string reading)
        {
            NativeReadingCode = nativeReadingCode;
            Reading = reading ?? throw new ArgumentNullException(nameof(reading));
        }

        /// <summary>
        /// Native 0x7200 pronunciation id.  The original profile save keeps
        /// this id separately from the displayed kana string so later voice
        /// calls can address the same pronunciation.
        /// </summary>
        public int NativeReadingCode { get; }
        public string Reading { get; }
    }

    /// <summary>
    /// Exact port of the profile Call01 candidate path used by
    /// FUN_0033e468 -> FUN_00247b3c/FUN_00247e04/FUN_00248f44.
    /// </summary>
    internal sealed partial class LovePlusNativeProfileReadingCatalog
    {
        private const int MaximumNativeCandidates = 64;
        private static readonly (int First, int Last)[] ReadingCodeRanges =
        {
            (0, 957),
            (968, 1365),
            (1438, 2938),
            (2955, 3180),
            (4718, 4875),
            (4876, 4969),
            (5064, 5125)
        };

        private static readonly HashSet<int> ProfileExcludedCodes = new HashSet<int>
        {
            584, 598, 611, 619, 633, 645, 658, 693, 732, 750, 776, 797,
            842, 857, 869, 877, 894, 904, 911, 920, 929, 935, 942
        };

        private static readonly int[] SmallKanaCategories =
        {
            0, 1, 2, 3, 4, 17, 35, 37, 39, 45
        };

        private readonly byte[] index;
        private readonly byte[] resident;
        private readonly Dictionary<int, int> groupOffsets = new Dictionary<int, int>();
        private readonly Dictionary<int, string[]> tableCache = new Dictionary<int, string[]>();
        private readonly Dictionary<string, int> kanaIndices =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> smallKanaIndices =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> codeByReading =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly string[] readings;

        private LovePlusNativeProfileReadingCatalog(byte[] index, byte[] resident)
        {
            this.index = index ?? throw new ArgumentNullException(nameof(index));
            this.resident = resident ?? throw new ArgumentNullException(nameof(resident));
            ParseGroups();

            var kana = ResolveTable(0x7000);
            for (var value = 0; value < kana.Length; value++)
            {
                if (!string.IsNullOrEmpty(kana[value]))
                {
                    kanaIndices[kana[value]] = value;
                }
            }
            var smallKana = ResolveTable(0x7003);
            for (var value = 0; value < Math.Min(10, smallKana.Length); value++)
            {
                if (!string.IsNullOrEmpty(smallKana[value]))
                {
                    smallKanaIndices[smallKana[value]] = value;
                }
            }

            readings = ResolveTable(0x7200);
            foreach (var range in ReadingCodeRanges)
            {
                var last = Math.Min(range.Last, readings.Length - 1);
                for (var code = range.First; code <= last; code++)
                {
                    if (!codeByReading.ContainsKey(readings[code]))
                    {
                        codeByReading.Add(readings[code], code);
                    }
                }
            }
        }

        public static LovePlusNativeProfileReadingCatalog LoadFromResources()
        {
            var index = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Profile/textresource_index_jpn");
            var resident = LovePlus.Content.LovePlusResources.LoadBytes(
                "LovePlusDemo/Runtime/Profile/textresource_resident_jpn");
            if (index == null || resident == null)
            {
                throw new InvalidOperationException(
                    "Native profile TextResource index/resident assets are missing. " +
                    "Run LovePlus > Demo > Rebuild Playable Demo.");
            }
            return new LovePlusNativeProfileReadingCatalog(index, resident);
        }

        public IReadOnlyList<LovePlusReadingCandidate> Find(string query)
        {
            if (string.IsNullOrEmpty(query))
            {
                return Array.Empty<LovePlusReadingCandidate>();
            }

            var codes = new List<int>();
            AddUnique(codes, FindExactCode(query));
            AddBroadCodes(query, codes);

            var alternate = SwapFirstZu(query);
            if (!string.Equals(alternate, query, StringComparison.Ordinal))
            {
                AddUnique(codes, FindExactCode(alternate));
                AddBroadCodes(alternate, codes);
            }

            return codes
                .Take(MaximumNativeCandidates)
                .Select(code => new LovePlusReadingCandidate(code, readings[code]))
                .ToArray();
        }

        private void ParseGroups()
        {
            var firstGroup = checked((int)ReadUInt32(index, 0));
            if (firstGroup <= 0 || firstGroup > index.Length || firstGroup % 8 != 0)
            {
                throw new FormatException("Profile TextResource group header is invalid.");
            }
            for (var offset = 0; offset < firstGroup; offset += 8)
            {
                var groupOffset = checked((int)ReadUInt32(index, offset));
                var groupType = checked((int)ReadUInt32(index, offset + 4));
                groupOffsets[groupType & 0xff] = groupOffset;
            }
        }

        private string[] ResolveTable(int category)
        {
            if (tableCache.TryGetValue(category, out var cached))
            {
                return cached;
            }
            var high = category >> 8;
            var low = category & 0xff;
            if (!groupOffsets.TryGetValue(high, out var group))
            {
                return Array.Empty<string>();
            }
            RequireMagic(index, group, "DB  ");
            var tableCount = checked((int)ReadUInt32(index, group + 4));
            if (low >= tableCount)
            {
                return Array.Empty<string>();
            }
            var relative = checked((int)ReadUInt32(index, group + 12 + low * 4));
            var table = checked(group + relative);
            RequireMagic(index, table, "SHRT");
            var residentBase = checked((int)ReadUInt32(index, table + 4));
            var count = checked((int)ReadUInt32(index, table + 8));
            var result = new string[count];
            for (var item = 0; item < count; item++)
            {
                var entry = checked(table + 12 + item * 4);
                var logicalOffset = ReadUInt16(index, entry);
                var byteLength = ReadUInt16(index, entry + 2);
                var start = checked(residentBase + logicalOffset * 4);
                RequireRange(resident, start, byteLength, "resident string");
                result[item] = Encoding.UTF8.GetString(resident, start, byteLength);
            }
            tableCache[category] = result;
            return result;
        }

        private int? FindExactCode(string query)
        {
            var elements = TextElements(query);
            if (elements.Length == 0)
            {
                return null;
            }
            var category = Category(elements[0]);
            if (category < 0)
            {
                return null;
            }
            foreach (var tableBase in new[] { 0x7100, 0x712e, 0x715c })
            {
                if (ResolveTable(tableBase + category).Contains(
                        query, StringComparer.Ordinal))
                {
                    return AllowedCode(query);
                }
            }
            return null;
        }

        private void AddBroadCodes(string query, List<int> result)
        {
            var elements = TextElements(query);
            for (var position = 0; position < elements.Length; position++)
            {
                var category = Category(elements[position]);
                if (category < 0)
                {
                    continue;
                }
                var tableId = 0x715c + category;
                var values = ResolveTable(tableId);
                if (values.Length == 0)
                {
                    continue;
                }
                if (position + 1 < elements.Length)
                {
                    var pair = elements[position] + elements[position + 1];
                    foreach (var value in values)
                    {
                        if (value.StartsWith(pair, StringComparison.Ordinal))
                        {
                            AddUnique(result, AllowedCode(value));
                            break;
                        }
                    }
                }
                AddUnique(result, AllowedCode(values[0]));
                if (tableId == 0x7165 && values.Length > 1 &&
                    values[1].StartsWith(elements[position], StringComparison.Ordinal))
                {
                    AddUnique(result, AllowedCode(values[1]));
                }
            }
        }

        private int Category(string value)
        {
            if (smallKanaIndices.TryGetValue(value, out var small))
            {
                return SmallKanaCategories[small];
            }
            if (!kanaIndices.TryGetValue(value, out var index))
            {
                return -1;
            }
            if (index < 46) return index;
            if (index == 46) return 1;
            if (index == 47) return 3;
            if (index == 48) return 4;
            if (index >= 52 && index <= 66) return index - 47;
            if (index >= 67 && index <= 71) return index - 42;
            if (index >= 72 && index <= 76) return index - 47;
            return -1;
        }

        private int? AllowedCode(string reading)
        {
            if (!codeByReading.TryGetValue(reading, out var code) ||
                ProfileExcludedCodes.Contains(code))
            {
                return null;
            }
            return code;
        }

        private static void AddUnique(List<int> result, int? code)
        {
            if (code.HasValue && !result.Contains(code.Value) &&
                result.Count < MaximumNativeCandidates)
            {
                result.Add(code.Value);
            }
        }

        private static string SwapFirstZu(string value)
        {
            var index = value.IndexOf("ず", StringComparison.Ordinal);
            if (index >= 0)
            {
                return value.Substring(0, index) + "づ" + value.Substring(index + 1);
            }
            index = value.IndexOf("づ", StringComparison.Ordinal);
            return index < 0
                ? value
                : value.Substring(0, index) + "ず" + value.Substring(index + 1);
        }

        private static string[] TextElements(string value)
        {
            var result = new List<string>();
            var enumerator = StringInfo.GetTextElementEnumerator(value ?? string.Empty);
            while (enumerator.MoveNext())
            {
                result.Add(enumerator.GetTextElement());
            }
            return result.ToArray();
        }

        private static ushort ReadUInt16(byte[] source, int offset)
        {
            RequireRange(source, offset, 2, "u16");
            return (ushort)(source[offset] | source[offset + 1] << 8);
        }

        private static uint ReadUInt32(byte[] source, int offset)
        {
            RequireRange(source, offset, 4, "u32");
            return (uint)(source[offset] |
                source[offset + 1] << 8 |
                source[offset + 2] << 16 |
                source[offset + 3] << 24);
        }

        private static void RequireMagic(byte[] source, int offset, string expected)
        {
            RequireRange(source, offset, expected.Length, expected);
            if (!string.Equals(
                    Encoding.ASCII.GetString(source, offset, expected.Length),
                    expected,
                    StringComparison.Ordinal))
            {
                throw new FormatException($"Expected {expected} at 0x{offset:x}.");
            }
        }

        private static void RequireRange(
            byte[] source,
            int offset,
            int length,
            string label)
        {
            if (offset < 0 || length < 0 || offset > source.Length - length)
            {
                throw new FormatException($"{label} is outside the resource.");
            }
        }
    }
}
