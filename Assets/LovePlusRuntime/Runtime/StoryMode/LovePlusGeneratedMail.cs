using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// 289314 / 289c6c / 28a8e8 / 289a20. The corpus, masks, lengths and
    /// 275324 duplicate-token writes are compiled from the original MDC/code.bin
    /// by LovePlusGeneratedMailNative.py, never from walkthrough expectations.
    /// </summary>
    public sealed class LovePlusGeneratedMail
    {
        [Serializable] public sealed class Write { public int offset; public int[] data; }
        [Serializable] public sealed class Row
        {
            public int[] conditions;
            public int phase;
            public uint low, high;
            public string text;
            public Write[] writes;
            public ulong Mask => low | ((ulong)high << 32);
        }
        [Serializable] public sealed class Girl { public Row[] rows, words; }
        [Serializable] public sealed class Data
        {
            public Girl[] girls;
            public string[] duplicate_terms;
            public int[] lengths;
        }
        public sealed class Result
        {
            public string Text;
            // Original five records, each fragment ushort + three word ushorts.
            public int[] Selections;
        }
        private readonly Data data;
        private static LovePlusGeneratedMail cached;
        private const int Stride = 0x394;
        private static readonly Encoding Utf8 = Encoding.UTF8;

        public LovePlusGeneratedMail(Data data) { this.data = data ?? throw new ArgumentNullException(nameof(data)); }
        public static void ResetCacheForTests() { cached = null; }
        public static LovePlusGeneratedMail LoadFromResources()
        {
            if (cached != null) return cached;
            var raw = LovePlus.Content.LovePlusResources.LoadBytes("LovePlusDemo/Runtime/Mail/generated_mail");
            if (raw == null || raw.Length == 0)
                throw new InvalidOperationException("Original generated-mail catalog has not been staged.");
            var start = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF ? 3 : 0;
            var json = Utf8.GetString(raw, start, raw.Length - start);
            cached = new LovePlusGeneratedMail(JsonUtility.FromJson<Data>(json));
            return cached;
        }

        // 28a378: stage, native type, season, time band, lover, realtime,
        // holiday, school period, after-school period, padding.
        public static bool Eligible(Row row, int[] c)
        {
            var indexes = new[] { c[0], c[1], (c[3] == 0 ? 6 : c[3]) - 1,
                c[6] != 0 ? 1 : 0, c[2], c[4] != 0 ? 1 : 0, c[5] == 0 ? 1 : 0 };
            for (var i = 0; i < indexes.Length; i++)
                if (indexes[i] < 0 || indexes[i] > 7 || (row.conditions[i] & (1 << indexes[i])) == 0) return false;
            return !((row.Mask & 4) != 0 && c[7] == 0) &&
                !((row.Mask & 56) != 0 && c[8] == 0) && !((row.Mask & 64) != 0 && c[7] != 0);
        }

        public Result Generate(int girl, ulong include, ulong exclude, int[] context,
            byte[] history, Func<uint, uint> random)
        {
            if (history == null || history.Length != 64 || random == null) throw new ArgumentException("Native mail owner history/RNG missing.");
            var source = data.girls[girl];
            var active = source.rows.Select(row => Eligible(row, context)).ToArray();
            var words = source.words.Select(row => Eligible(row, context)).ToArray();
            // Native 275324 can overwrite a record's phase and later records.
            // Replay its extracted writes in original loader order; do not clamp
            // to 20 tokens (that would make invalid native candidates selectable).
            var memory = new byte[source.rows.Length * Stride + 0x10000];
            for (var i = 0; i < source.rows.Length; i++)
            {
                var row = source.rows[i];
                var p = i * Stride;
                memory[p + 0x391] = (byte)row.phase;
                Array.Copy(BitConverter.GetBytes(row.Mask), 0, memory, p + 8, 8);
                Array.Clear(memory, p + 16, 256);
                var bytes = Utf8.GetBytes(row.text);
                Array.Copy(bytes, 0, memory, p + 16, Math.Min(bytes.Length, 255));
                if (active[i]) foreach (var write in row.writes)
                    for (var b = 0; b < write.data.Length; b++) memory[p + write.offset + b] = (byte)write.data[b];
            }
            var selections = new List<int>();
            var output = new List<byte>();
            var chars = 0;
            ulong continuation = 0;
            var phase = 0;
            while (phase < 3 && selections.Count < 20)
            {
                if (phase == 1 && chars >= data.lengths[girl] && continuation == 0) phase = 2;
                var required = include | continuation;
                var forbidden = exclude | (continuation == 0 ? 2ul : 1ul) | (phase == 2 ? 1ul : 0ul);
                continuation = 0;
                var candidates = new List<int>();
                var current = Utf8.GetString(output.ToArray());
                for (var i = 0; i < source.rows.Length; i++)
                {
                    var p = i * Stride;
                    var mask = BitConverter.ToUInt64(memory, p + 8);
                    if (!active[i] || memory[p + 0x391] != phase || (required & ~mask) != 0 || (mask & forbidden) != 0) continue;
                    var used = false;
                    for (var s = 0; s < selections.Count; s += 4) if (selections[s] == i) used = true;
                    if (used) continue;
                    var template = Utf8.GetString(CString(memory, p + 16));
                    if (data.duplicate_terms.Any(term => current.Contains(term) && template.Contains(term))) continue;
                    if (ResolveWords(template, source.words, words, required, null, out _, out _)) candidates.Add(i);
                }
                if (candidates.Count != 0 && (phase == 1 || random(10) <= candidates.Count))
                {
                    Shuffle(candidates, random);
                    var chosen = -1;
                    var minimum = history.Length;
                    for (var pass = 0; pass < 2 && chosen < 0; pass++)
                        foreach (var candidate in candidates)
                        {
                            if (pass == 0 && Overlaps(memory, candidate * Stride, output.ToArray())) continue;
                            var occurrences = history.Count(value => value == candidate);
                            if (occurrences >= minimum) continue;
                            minimum = occurrences;
                            chosen = candidate;
                            if (minimum == 0) break;
                        }
                    if (chosen < 0) break;
                    if (output.Count != 0) { output.Add(10); chars++; }
                    ResolveWords(Utf8.GetString(CString(memory, chosen * Stride + 16)), source.words,
                        words, required, random, out var rendered, out var selectedWords);
                    var chunk = Utf8.GetBytes(rendered ?? string.Empty).Take(Math.Max(0, 256 - output.Count)).ToArray();
                    output.AddRange(chunk);
                    chars += CharacterOffsets(chunk).Count;
                    history[selections.Count / 4] = (byte)chosen;
                    selections.Add(chosen);
                    selections.AddRange(selectedWords);
                    var mask = BitConverter.ToUInt64(memory, chosen * Stride + 8);
                    if ((mask & 1) == 0) include |= mask;
                    else continuation = mask & ~1ul;
                    if (phase == 1) continue;
                }
                phase++;
            }
            return new Result { Text = Utf8.GetString(output.ToArray()), Selections = selections.ToArray() };
        }

        // 289a20: saved selections, not current conditions or a new RNG draw.
        public string Rebuild(int girl, int[] selections)
        {
            if (selections == null || selections.Length > 20 || selections.Length % 4 != 0)
                throw new FormatException("Invalid native generated-mail selections.");
            var source = data.girls[girl];
            var output = new StringBuilder();
            for (var i = 0; i < selections.Length; i += 4)
            {
                if (selections[i] < 0 || selections[i] >= source.rows.Length) throw new FormatException("Invalid mail fragment.");
                var text = source.rows[selections[i]].text;
                for (var w = 1; text.Contains("[") && w <= 3; w++)
                {
                    var index = selections[i + w];
                    if (index < 0 || index >= source.words.Length) throw new FormatException("Invalid mail word.");
                    if (!ReplaceWord(text, source.words[index], 0, out text)) return string.Empty;
                }
                output.Append(text).Append('\n');
            }
            return Utf8.GetString(Utf8.GetBytes(output.ToString()).Take(255).ToArray());
        }

        private static void Shuffle(List<int> values, Func<uint, uint> random)
        {
            for (var i = 0; i < values.Count; i++)
            {
                var other = (int)random((uint)values.Count);
                var value = values[i]; values[i] = values[other]; values[other] = value;
            }
        }
        private static bool ResolveWords(string template, Row[] words, bool[] enabled, ulong mask,
            Func<uint, uint> random, out string text, out int[] selected)
        {
            text = template;
            selected = new int[3];
            if (!text.Contains("[") || !text.Contains("]")) return true;
            var order = Enumerable.Range(0, words.Length).ToList();
            if (random != null) Shuffle(order, random);
            var count = 0;
            while (text.Contains("["))
            {
                var found = false;
                foreach (var index in order)
                    if (enabled[index] && ReplaceWord(text, words[index], mask, out var replaced))
                    {
                        if (count >= selected.Length) throw new FormatException("Original MDC has more than three substitutions.");
                        text = replaced; selected[count++] = index; found = true; break;
                    }
                if (!found) return false;
            }
            return true;
        }
        private static bool ReplaceWord(string input, Row word, ulong mask, out string output)
        {
            output = input;
            var start = input.IndexOf('[');
            if (start < 0) return true;
            var end = input.IndexOf(']', start);
            if (end < 0) return false;
            foreach (var token in input.Substring(start + 1, end - start - 1).Split(','))
            {
                int.TryParse(token, out var bit);
                bit &= 255;
                if (bit < 44) mask |= 1ul << bit;
            }
            if ((word.Mask & ~mask) != 0) return false;
            var prefix = input.Substring(0, start);
            // Original checks the closing bracket too: one conservative byte.
            if (Utf8.GetByteCount(prefix + word.text + input.Substring(end)) > 255) return false;
            output = prefix + word.text + input.Substring(end + 1);
            return true;
        }
        private static byte[] CString(byte[] memory, int offset)
        {
            var end = offset;
            while (end < memory.Length && memory[end] != 0) end++;
            return memory.Skip(offset).Take(end - offset).ToArray();
        }
        private static bool Contains(byte[] text, byte[] term)
        {
            for (var i = 0; i <= text.Length - term.Length; i++)
            {
                var match = true;
                for (var j = 0; j < term.Length; j++) if (text[i + j] != term[j]) { match = false; break; }
                if (match) return true;
            }
            return false;
        }
        private static List<int> CharacterOffsets(byte[] text)
        {
            var result = new List<int>();
            for (var i = 0; i < text.Length;)
            {
                result.Add(i);
                i += text[i] < 128 ? 1 : i + 1 < text.Length && text[i] * 256 + text[i + 1] < 2048 ? 2 : 3;
            }
            return result;
        }
        private static byte[] Tail(byte[] text)
        {
            var offsets = CharacterOffsets(text);
            return text.Skip(offsets.Count < 2 ? 0 : offsets[offsets.Count - 2]).ToArray();
        }
        private static bool Overlaps(byte[] memory, int record, byte[] output)
        {
            if (output.Length == 0) return false;
            for (var i = 0; i < memory[record + 0x390]; i++)
                if (Contains(output, CString(memory, record + 0x110 + i * 32))) return true;
            return Tail(output).SequenceEqual(Tail(CString(memory, record + 16)));
        }
    }
}
