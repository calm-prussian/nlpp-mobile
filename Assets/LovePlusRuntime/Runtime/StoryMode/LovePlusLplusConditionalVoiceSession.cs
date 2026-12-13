using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Original1f6170/6384/6634 conditional voice selection. The caller
    /// supplies actual type2 query IDs, current L+ activity/clock and shared RNG.
    /// This owner does not replace condition evaluation or audio/VM completion.</summary>
    public sealed class LovePlusLplusConditionalVoiceSession
    {
        public sealed class Selection
        {
            public ushort RowId { get; }
            public uint SoundId { get; }
            public uint SecondarySoundId { get; }
            public ulong ScriptToken { get; }
            internal Selection(uint[] rows, int offset)
            {
                RowId = (ushort)rows[offset]; SoundId = rows[offset + 4];
                SecondarySoundId = rows[offset + 5];
                ScriptToken = rows[offset + 6] | ((ulong)rows[offset + 7] << 32);
            }
            public bool HasContent => SoundId != uint.MaxValue || SecondarySoundId != uint.MaxValue || ScriptToken != 0;
        }

        [Serializable]
        public sealed class Snapshot
        {
            public short group = -1;
            public short cursor = -1;
        }

        private readonly uint[] rows;
        private short group = -1, cursor = -1;
        public Selection Current { get; private set; }

        public LovePlusLplusConditionalVoiceSession(int girl)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            rows = LovePlusLplusConditionalVoiceRows.Girls[girl];
        }

        public Snapshot CaptureSnapshot() => new Snapshot { group = group, cursor = cursor };
        public void RestoreSnapshot(Snapshot snapshot)
        {
            if (snapshot == null || snapshot.group < -1 || snapshot.group == -1 && snapshot.cursor != -1 ||
                snapshot.group != -1 && snapshot.cursor < 0) throw new ArgumentException("Invalid L+ voice sequence.");
            group = snapshot.group; cursor = snapshot.cursor; Current = null;
        }

        public bool SelectGreeting(IReadOnlyCollection<ushort> eligible, Func<int, int> random)
        {
            Current = null;
            var candidates = Candidates(eligible, 8, 0, -1);
            if (candidates.Count == 0) return false;
            return Publish(candidates[Draw(random, candidates.Count)]);
        }

        public bool SelectSerial(IReadOnlyCollection<ushort> eligible, int dayOfMonth,
            Func<int, int> random, Action<uint> seed) => SelectSequence(eligible, 1, 0, dayOfMonth, random, seed);

        public bool SelectActivity(IReadOnlyCollection<ushort> eligible, sbyte activity, int dayOfMonth,
            Func<int, int> random, Action<uint> seed) => SelectSequence(eligible, 0, activity, dayOfMonth, random, seed);

        private bool SelectSequence(IReadOnlyCollection<ushort> eligible, int kind, sbyte activity, int day,
            Func<int, int> random, Action<uint> seed)
        {
            if (eligible == null) throw new ArgumentNullException(nameof(eligible));
            if (day < 1 || day > 31) throw new ArgumentOutOfRangeException(nameof(day));
            Current = null;
            //1f5f58 returning0 clears its temporary query but preserves the
            //serial state. A nonempty query with no matching candidates resets it.
            if (eligible.Count == 0) return false;
            var candidates = Candidates(eligible, kind, activity, group);
            if (candidates.Count == 0) return ResetSequence();
            if (group == -1)
            {
                group = unchecked((sbyte)rows[candidates[Draw(random, candidates.Count)] * 8 + 1]);
                cursor = 0;
                candidates = Candidates(eligible, kind, activity, group);
                if (candidates.Count == 0) return ResetSequence();
            }
            if (cursor >= candidates.Count) return ResetSequence();
            if (candidates.Count > 1)
            {
                if (seed == null) throw new ArgumentNullException(nameof(seed));
                seed((uint)day);
                for (var index = 0; index < candidates.Count; index++)
                {
                    var swap = index + Draw(random, candidates.Count - index);
                    var previous = candidates[index]; candidates[index] = candidates[swap]; candidates[swap] = previous;
                }
            }
            var selected = candidates[cursor];
            cursor = kind == 1 && cursor + 1 >= candidates.Count ? (short)0 : (short)(cursor + 1);
            return Publish(selected);
        }

        private List<int> Candidates(IReadOnlyCollection<ushort> eligible, int kind, sbyte activity, int selectedGroup)
        {
            if (eligible == null) throw new ArgumentNullException(nameof(eligible));
            var enabled = new HashSet<ushort>(eligible);
            var result = new List<int>();
            for (var offset = 0; offset < rows.Length; offset += 8)
            {
                var rowKind = unchecked((sbyte)rows[offset + 2]);
                if (kind == 8 ? rowKind != 8 : kind == 1 ? rowKind != 1 :
                    rowKind == 1 || rowKind == 8 || !MatchesActivity(rowKind, activity)) continue;
                if (selectedGroup != -1 && unchecked((sbyte)rows[offset + 1]) != selectedGroup) continue;
                if (enabled.Contains((ushort)rows[offset])) result.Add((int)rows[offset]);
            }
            return result;
        }

        private static bool MatchesActivity(int kind, sbyte activity)
        {
            switch (kind)
            {
                case 2: return activity == 2;
                case 3: return activity == 16;
                case 4: return activity == 20;
                case 5: return activity == 14;
                case 6: return activity == 10;
                case 7: return activity >= 11 && activity <= 13;
                default: return true;
            }
        }

        private bool ResetSequence() { group = cursor = -1; return false; }
        private bool Publish(int row)
        {
            var selection = new Selection(rows, row * 8);
            if (!selection.HasContent) return false;
            Current = selection; return true;
        }
        private static int Draw(Func<int, int> random, int count)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var value = random(count);
            if (value < 0 || value >= count) throw new InvalidOperationException("L+ random index is outside its original bound.");
            return value;
        }
    }
}
