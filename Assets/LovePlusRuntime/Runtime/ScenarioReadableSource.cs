using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class ScenarioReadableSourceLocation
    {
        public string identity;
        public int objectIndex;
        public int sourceOffset;
        public int lineNumber;
        public string line;
        public string asm;
        public string context;
    }

    public sealed class ScenarioReadableSource
    {
        private static readonly Regex ObjectPattern = new Regex(
            @"^\s*object\s+(\d+)\s*\{", RegexOptions.CultureInvariant);
        private static readonly Regex AsmOffsetPattern = new Regex(
            @"(?:ASM：|ASM:|\|)\s*([0-9a-fA-F]{4,8})\s+[A-Z_]",
            RegexOptions.CultureInvariant);

        private readonly string[] lines;
        private readonly Dictionary<long, ScenarioReadableSourceLocation> locations =
            new Dictionary<long, ScenarioReadableSourceLocation>();

        private ScenarioReadableSource(string identity, string text)
        {
            Identity = string.IsNullOrWhiteSpace(identity) ? "readable-script" : identity;
            lines = (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n')
                .Split('\n');
            Parse();
        }

        public string Identity { get; }

        public static ScenarioReadableSource FromText(string identity, string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw new ArgumentException("Readable scenario source is empty.", nameof(text));
            }
            return new ScenarioReadableSource(identity, text);
        }

        public bool TryResolve(
            int objectIndex,
            IEnumerable<int> sourceOffsets,
            out ScenarioReadableSourceLocation location)
        {
            foreach (var offset in sourceOffsets ?? Enumerable.Empty<int>())
            {
                if (locations.TryGetValue(Key(objectIndex, offset), out location))
                {
                    return true;
                }
            }
            location = null;
            return false;
        }

        private void Parse()
        {
            var objectIndex = -1;
            var statementLine = -1;
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                var objectMatch = ObjectPattern.Match(line);
                if (objectMatch.Success)
                {
                    objectIndex = int.Parse(objectMatch.Groups[1].Value);
                    statementLine = -1;
                    continue;
                }

                var trimmed = line.Trim();
                if (IsStatement(trimmed))
                {
                    statementLine = index;
                }
                if (objectIndex < 0 || statementLine < 0 ||
                    trimmed.IndexOf("ASM", StringComparison.Ordinal) < 0)
                {
                    continue;
                }

                foreach (Match match in AsmOffsetPattern.Matches(line))
                {
                    var offset = Convert.ToInt32(match.Groups[1].Value, 16);
                    locations[Key(objectIndex, offset)] = new ScenarioReadableSourceLocation
                    {
                        identity = Identity,
                        objectIndex = objectIndex,
                        sourceOffset = offset,
                        lineNumber = statementLine + 1,
                        line = lines[statementLine].Trim(),
                        asm = trimmed,
                        context = Context(statementLine)
                    };
                }
            }
        }

        private string Context(int center)
        {
            var first = Math.Max(0, center - 2);
            var last = Math.Min(lines.Length - 1, center + 2);
            var result = new List<string>();
            for (var index = first; index <= last; index++)
            {
                result.Add((index == center ? "> " : "  ") +
                    (index + 1).ToString("0000") + "  " + lines[index].TrimEnd());
            }
            return string.Join("\n", result);
        }

        private static bool IsStatement(string line)
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("//") ||
                line == "{" || line == "}" || line.EndsWith("{") ||
                line.StartsWith("scenario ") || line.StartsWith("object ") ||
                line.StartsWith("label "))
            {
                return false;
            }
            var comment = line.IndexOf("//", StringComparison.Ordinal);
            var code = (comment < 0 ? line : line.Substring(0, comment)).TrimEnd();
            var firstQuote = code.IndexOf('"');
            return code.EndsWith(";") ||
                code.Contains(": jump ") ||
                (firstQuote >= 0 && code.IndexOf('"', firstQuote + 1) > firstQuote);
        }

        private static long Key(int objectIndex, int sourceOffset) =>
            ((long)objectIndex << 32) | unchecked((uint)sourceOffset);
    }
}
