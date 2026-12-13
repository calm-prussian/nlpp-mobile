using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Live native144's40def8 four STAT descriptors,6f0908 collector
    /// and729998(mode1) picker. The caller supplies current predicate owners,
    /// records the chosen token and executes its actual script separately.</summary>
    public sealed class LovePlusLoverDateEventResolver
    {
        private readonly LovePlusFriendConditionDatabase database;
        private readonly Func<uint, uint> readResultFlag;
        private static readonly string[] Girls = { "tkn", "kby", "ang" };
        private static readonly string[] Templates =
        {
            "condition_008{0}_date_talk_00", "condition_009{0}_date_event_00",
            "condition_085{0}_date_talk_append_00", "condition_085{0}_date_talk_append_01"
        };

        public sealed class Candidate
        {
            internal Candidate(LovePlusFriendConditionResult result, uint hash, int queryIndex)
            { Result = result; QueryHash = hash; QueryIndex = queryIndex; }
            public LovePlusFriendConditionResult Result { get; }
            public uint QueryHash { get; }
            public int QueryIndex { get; }
            public ulong Token => Result.Token;
            public byte NativeFlag => Result.NativeFlag == 0 ? (byte)0 : (byte)1;
        }

        public LovePlusLoverDateEventResolver(LovePlusFriendConditionDatabase database,
            Func<uint, uint> readResultFlag = null)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
            this.readResultFlag = readResultFlag;
        }

        public static IReadOnlyList<string> QueryNames(uint girl)
        {
            if (girl >= 3) return Array.Empty<string>();
            return Array.AsReadOnly(Templates.Select(template => string.Format(template, Girls[girl])).ToArray());
        }

        public IReadOnlyList<Candidate> Collect(uint girl, Func<LovePlusFriendConditionPredicate, bool> evaluate)
        {
            if (girl >= 3) return Array.Empty<Candidate>();
            if (evaluate == null) throw new ArgumentNullException(nameof(evaluate));
            var names = QueryNames(girl);
            foreach (var name in names)
                if (!database.ContainsQuery(name)) throw new InvalidOperationException("Missing original date query: " + name);
            return MergeQualifiedQueries(names.Select(LovePlusFriendConditionDatabase.NameHash).ToArray(),
                hash => database.Evaluate(hash, evaluate, LovePlusFriendConditionDatabase.OriginalResultCount, readResultFlag));
        }

        /// <summary>Original collector boundary after each STAT graph has run.
        /// The provider is invoked lazily in descriptor order, including queries
        /// that yield no rows. It must not prefilter predicates or their RNG.
        /// Set filterByHighestPriority=false to match collectors that clear
        /// [collector+0x19] (e.g. travel collector 0x5a662c at 0x5a6674).</summary>
        public static IReadOnlyList<Candidate> MergeQualifiedQueries(IReadOnlyList<uint> hashes,
            Func<uint, IReadOnlyList<LovePlusFriendConditionResult>> qualifiedRows,
            bool filterByHighestPriority = true)
        {
            if (hashes == null || qualifiedRows == null) throw new ArgumentNullException();
            var matches = new List<Candidate>();
            var priority = -100;
            for (var queryIndex = 0; queryIndex < hashes.Count; queryIndex++)
            {
                var hash = hashes[queryIndex];
                var rows = qualifiedRows(hash) ?? throw new InvalidOperationException("Missing STAT query result owner.");
                var local = new List<Candidate>();
                var localPriority = priority;
                foreach (var result in rows.OrderBy(value => value.Index))
                {
                    var bank = result.Token >> 56;
                    if ((result.Token & 0xE0FC00C000F0FC00ul) != 0 || bank == 0 || bank > 26 || result.Priority < localPriority)
                        continue;
                    if (filterByHighestPriority && result.Priority > localPriority)
                    {
                        localPriority = result.Priority;
                        local.Clear();
                    }
                    local.Add(new Candidate(result, hash, queryIndex));
                    if (local.Count == 150) break;
                }
                if (filterByHighestPriority && local.Count != 0 && localPriority > priority)
                {
                    priority = localPriority;
                    matches.Clear();
                }
                foreach (var candidate in local)
                {
                    matches.Add(candidate);
                    if (matches.Count == 300) return matches.AsReadOnly();
                }
            }
            return matches.AsReadOnly();
        }

        public Candidate Resolve(uint girl, Func<LovePlusFriendConditionPredicate, bool> evaluate,
            Func<int, int> randomIndex) => Pick(Collect(girl, evaluate), randomIndex);

        //729998 mode1 uses NativeFlag only. It neither consults nor excludes
        //recent tokens, unlike40cb94's SleepHome picker.
        public static Candidate Pick(IReadOnlyList<Candidate> candidates, Func<int, int> randomIndex)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (candidates.Count == 0) return null;
            if (candidates.Count == 1) return candidates[0];
            var filtered = candidates.Where(candidate => candidate.NativeFlag == 0).ToArray();
            if (filtered.Length == 1) return filtered[0];
            IReadOnlyList<Candidate> pool = filtered.Length == 0 ? candidates : filtered;
            if (randomIndex == null) throw new ArgumentNullException(nameof(randomIndex));
            var selected = randomIndex(pool.Count);
            if (selected < 0 || selected >= pool.Count) throw new ArgumentOutOfRangeException(nameof(randomIndex));
            return pool[selected];
        }
    }
}
