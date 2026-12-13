using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Lover SleepHome's 40cac8 -> 6f0818 -> 6f0bc8 -> 40cb94 policy.
    /// Evaluates original refine and STAT predicates before selecting across all
    /// event types. Callers must supply real owners for every evaluated predicate.
    /// </summary>
    public sealed class LovePlusLoverSleepEventResolver
    {
        public const string ResourcePath = "LovePlusDemo/Runtime/LoverMode/sleep_refine";
        public const string OriginalSha256 = "5cf513ee41215d88c6e00b0890adbe7ea008683d282e1af78c638e71843ef7c5";
        public const ulong PreSleepDreamToken = 0x1000320064000000ul;
        private readonly LovePlusFriendConditionDatabase database;
        private readonly byte[] bytes;
        private readonly Dictionary<string, int> sections = new Dictionary<string, int>();
        private readonly LovePlusFriendConditionPredicate[] predicates;
        private readonly int root;

        public sealed class Candidate
        {
            internal Candidate(LovePlusFriendConditionResult result, byte subtype, uint queryHash)
            {
                Result = result;
                Subtype = subtype;
                QueryHash = queryHash;
            }
            public LovePlusFriendConditionResult Result { get; }
            public byte Subtype { get; }
            public uint QueryHash { get; }
        }

        public sealed class Selection
        {
            internal Selection(Candidate candidate, byte request)
            {
                Candidate = candidate;
                EventSubtype = request;
                Token = candidate.Result.Token;
                // EventState 3b39b4 normalizes only after the typed picker.
                if (request == 3)
                {
                    if (candidate.Subtype == 21) Token = 0;
                    else EventSubtype = candidate.Subtype;
                }
                else if (candidate.Subtype == 3) Token = PreSleepDreamToken;
            }
            public Candidate Candidate { get; }
            public byte EventSubtype { get; }
            public ulong Token { get; }
            public bool IsDream => EventSubtype == 3 && Token != 0;
        }

        public LovePlusLoverSleepEventResolver(LovePlusFriendConditionDatabase database, byte[] refineBytes)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
            if (refineBytes == null) throw new ArgumentNullException(nameof(refineBytes));
            using (var sha = SHA256.Create())
            {
                if (refineBytes.Length != 16860 ||
                    BitConverter.ToString(sha.ComputeHash(refineBytes)).Replace("-", "").ToLowerInvariant() != OriginalSha256)
                    throw new FormatException("Unsupported original Lover refine resource.");
            }
            bytes = (byte[])refineBytes.Clone();
            for (var offset = 0; offset < bytes.Length - 8;)
            {
                var tag = Encoding.ASCII.GetString(bytes, offset, 4);
                var length = checked((int)U32(offset + 4));
                sections.Add(tag, offset + 8);
                offset = checked(offset + 8 + length);
            }
            root = -1;
            for (var index = 0; index < 13; index++)
            {
                var offset = sections["NPOS"] + index * 8;
                if (U32(offset) == 0xd6bf31ee) root = checked((int)(U32(offset + 4) / 10));
            }
            if (root != 365) throw new FormatException("Original Lover refine root differs.");
            predicates = new LovePlusFriendConditionPredicate[415];
            for (var index = 0; index < predicates.Length; index++)
            {
                var offset = sections["COND"] + index * 12;
                predicates[index] = new LovePlusFriendConditionPredicate((ushort)index,
                    unchecked((short)U16(offset)), unchecked((short)U16(offset + 2)), U32(offset + 4), U32(offset + 8));
            }
        }

        private static readonly object ResourceCacheLock = new object();
        private static string cachedResourceRoot;
        private static LovePlusLoverSleepEventResolver cachedResourceResolver;

        public static LovePlusLoverSleepEventResolver LoadFromResources()
        {
            var root = LovePlus.Content.LovePlusResources.MountedRoot ?? string.Empty;
            lock (ResourceCacheLock)
            {
                if (cachedResourceResolver != null && string.Equals(cachedResourceRoot, root, StringComparison.Ordinal))
                    return cachedResourceResolver;
            }
            var raw = LovePlus.Content.LovePlusResources.LoadBytes(ResourcePath);
            if (raw == null) throw new FileNotFoundException("Missing staged original Lover sleep refine: " + ResourcePath);
            var resolver = new LovePlusLoverSleepEventResolver(LovePlusFriendConditionDatabase.LoadFromResources(), raw);
            lock (ResourceCacheLock)
            {
                cachedResourceRoot = root;
                cachedResourceResolver = resolver;
            }
            return resolver;
        }

        public IReadOnlyList<Candidate> Collect(Func<LovePlusFriendConditionPredicate, bool> evaluate,
            Func<uint, uint> readResultFlag = null)
        {
            return CollectAtRoot(root, evaluate, readResultFlag);
        }

        // The same native 6f2d70/6f0bc8 collector also serves RTM fixed icons
        // and added commands. Do not select the sleep root for those requests.
        public IReadOnlyList<Candidate> CollectRefine(string query,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, Func<uint, uint> readResultFlag = null)
        {
            var hash = LovePlusFriendConditionDatabase.NameHash(query);
            for (var index = 0; index < 13; index++)
            {
                var offset = sections["NPOS"] + index * 8;
                if (U32(offset) == hash) return CollectAtRoot(checked((int)(U32(offset + 4) / 10)), evaluate, readResultFlag);
            }
            throw new ArgumentException("Unknown original refine query: " + query, nameof(query));
        }

        private IReadOnlyList<Candidate> CollectAtRoot(int baseRoot,
            Func<LovePlusFriendConditionPredicate, bool> evaluate, Func<uint, uint> readResultFlag)
        {
            if (evaluate == null) throw new ArgumentNullException(nameof(evaluate));
            var selectedRows = new SortedSet<ushort>();
            var relative = 0;
            do
            {
                Visit(baseRoot, relative, evaluate, selectedRows);
                relative = U16(sections["NODE"] + (baseRoot + relative) * 10 + 8);
            } while (relative != 0);
            var matches = new List<Candidate>();
            var priority = -100;
            var descriptorCount = 0;
            foreach (var row in selectedRows)
            {
                var offset = sections["RBIN"] + row * 6;
                var subtype = checked((byte)U16(offset));
                var count = U16(offset + 2);
                var start = U16(offset + 4);
                for (var index = 0; index < count; index++)
                {
                    if (descriptorCount++ == 64) return matches.AsReadOnly();
                    var hash = U32(sections["U32B"] + (start + index) * 4);
                    var local = new List<Candidate>();
                    var localPriority = priority;
                    foreach (var result in database.Evaluate(hash, evaluate, readResultFlag: readResultFlag).OrderBy(value => value.Index))
                    {
                        var bank = result.Token >> 56;
                        if ((result.Token & 0xE0FC00C000F0FC00ul) != 0 || bank == 0 || bank > 26 || result.Priority < localPriority)
                            continue;
                        if (result.Priority > localPriority)
                        {
                            localPriority = result.Priority;
                            local.Clear();
                        }
                        local.Add(new Candidate(result, subtype, hash));
                        if (local.Count == 150) break;
                    }
                    if (local.Count > 0 && localPriority > priority)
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
            }
            return matches.AsReadOnly();
        }

        public Selection Resolve(Func<LovePlusFriendConditionPredicate, bool> evaluate,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex, byte requestedSubtype = 3,
            Func<uint, uint> readResultFlag = null)
        {
            if (requestedSubtype != 3 && requestedSubtype != 0x23)
                throw new ArgumentOutOfRangeException(nameof(requestedSubtype));
            var candidates = Collect(evaluate, readResultFlag);
            var selected = Pick(candidates, recentTokens, randomIndex);
            return selected == null ? null : new Selection(selected, requestedSubtype);
        }

        public static Candidate Pick(IReadOnlyList<Candidate> candidates,
            IReadOnlyList<ulong> recentTokens, Func<int, int> randomIndex)
        {
            if (candidates == null) throw new ArgumentNullException(nameof(candidates));
            if (candidates.Count == 0) return null;
            if (candidates.Count == 1) return candidates[0];
            var recent = new HashSet<ulong>();
            if (recentTokens != null)
                for (var index = 0; index < Math.Min(16, recentTokens.Count) && recentTokens[index] != 0; index++)
                    recent.Add(recentTokens[index]);
            var filtered = candidates.Where(value => value.Result.NativeFlag == 0 && !recent.Contains(value.Result.Token)).ToArray();
            if (filtered.Length == 1) return filtered[0];
            IReadOnlyList<Candidate> pool = filtered.Length == 0 ? candidates : filtered;
            if (randomIndex == null) throw new ArgumentNullException(nameof(randomIndex));
            var choice = randomIndex(pool.Count);
            if (choice < 0 || choice >= pool.Count) throw new ArgumentOutOfRangeException(nameof(randomIndex));
            return pool[choice];
        }

        private void Visit(int baseRoot, int relative, Func<LovePlusFriendConditionPredicate, bool> evaluate, SortedSet<ushort> output)
        {
            var offset = sections["NODE"] + (baseRoot + relative) * 10;
            if (!evaluate(predicates[U16(offset)])) return;
            var count = U16(offset + 2);
            var start = U16(offset + 4);
            for (var index = 0; index < count; index++) output.Add(U16(sections["U16B"] + (start + index) * 2));
            var child = U16(offset + 6);
            while (child != 0)
            {
                Visit(baseRoot, child, evaluate, output);
                child = U16(sections["NODE"] + (baseRoot + child) * 10 + 8);
            }
        }

        private ushort U16(int offset) => (ushort)(bytes[offset] | bytes[offset + 1] << 8);
        private uint U32(int offset) => (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
    }
}
