using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>The ten-entry owner populated by original 5a66fc/5a68d8.
    /// Candidates must already be qualified by the original travel condition
    /// backend, with its two captured selector-291 conditions. This owner only
    /// applies the original time windows; it does not fabricate eligibility.</summary>
    public sealed class LovePlusLoverTravelQueue
    {
        public readonly struct TimeCondition
        {
            public TimeCondition(ushort selector, ushort operand, uint argument)
            { Selector = selector; Operand = operand; Argument = argument; }
            public ushort Selector { get; }
            public ushort Operand { get; }
            public uint Argument { get; }
        }

        public sealed class Candidate
        {
            public Candidate(ulong token, IReadOnlyList<TimeCondition> conditions)
            {
                if (conditions == null || conditions.Count > 2)
                    throw new ArgumentException("Travel collector captures at most two time conditions.", nameof(conditions));
                Token = token;
                var copy = new TimeCondition[conditions.Count];
                for (var i = 0; i < copy.Length; i++) copy[i] = conditions[i];
                Conditions = Array.AsReadOnly(copy);
            }
            public ulong Token { get; }
            public IReadOnlyList<TimeCondition> Conditions { get; }
        }

        public readonly struct Entry
        {
            internal Entry(ulong token, uint due, uint begin, uint end, byte day)
            { Token = token; DueSeconds = due; BeginSeconds = begin; EndSeconds = end; Day = day; }
            public ulong Token { get; }
            public uint DueSeconds { get; }
            public uint BeginSeconds { get; }
            public uint EndSeconds { get; }
            public byte Day { get; }
        }

        private readonly List<Entry> entries = new List<Entry>(10);
        public IReadOnlyList<Entry> Entries => entries.AsReadOnly();
        public ulong FirstToken => entries.Count == 0 ? 0 : entries[0].Token;
        public void Clear() => entries.Clear();

        public void AppendQualifiedDay(byte day, bool earlierDay, uint currentSeconds,
            IReadOnlyList<Candidate> qualified)
        {
            if (day < 1 || day > 2) throw new ArgumentOutOfRangeException(nameof(day));
            if (currentSeconds >= 86400) throw new ArgumentOutOfRangeException(nameof(currentSeconds));
            if (qualified == null) throw new ArgumentNullException(nameof(qualified));
            foreach (var candidate in qualified)
            {
                if (candidate == null) throw new ArgumentException("Missing qualified travel candidate.", nameof(qualified));
                var hasBegin = false;
                uint begin = 0, end = 0;
                foreach (var condition in candidate.Conditions)
                {
                    if (condition.Selector != 291) continue;
                    var seconds = DecodeTime(condition.Argument);
                    switch (condition.Operand)
                    {
                        case 2: hasBegin = true; begin = seconds; break;
                        case 3: end = seconds; break;
                        case 4: hasBegin = true; begin = unchecked(seconds + 1); break;
                        case 5: end = seconds == 0 ? 0 : seconds - 1; break;
                    }
                }
                if (!hasBegin || (earlierDay ? end != 0 : end != 0 && currentSeconds > end)) continue;
                if (entries.Count == 10) break;
                entries.Add(new Entry(candidate.Token, earlierDay ? 0 : begin, begin, end, day));
            }
        }

        // 730670/730718 do not remove expired entries. The task refills from
        // current qualification when IsFirstValid returns false.
        public uint RemainingSeconds(DateTime clock)
        {
            var now = Seconds(clock);
            return entries.Count != 0 && now <= entries[0].DueSeconds ? entries[0].DueSeconds - now : 0;
        }
        public bool IsFirstValid(DateTime clock) => entries.Count == 0 ||
            entries[0].EndSeconds == 0 || Seconds(clock) <= entries[0].EndSeconds;
        private static uint Seconds(DateTime clock) => (uint)(clock.Hour * 3600 + clock.Minute * 60 + clock.Second);
        private static uint DecodeTime(uint hhmm)
        {
            var hour = hhmm / 100;
            var minute = hhmm % 100;
            return hour < 24 && minute < 60 ? (hour * 60 + minute) * 60 : uint.MaxValue;
        }
    }
}
