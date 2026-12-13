using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Exact 12-byte COND row consumed by code.bin conditionEvaluateRow
    /// (0x0066b7d0). Operand is the native comparison/dispatch mode passed as
    /// the final argument to the Friend Mode condition backend.
    /// </summary>
    public sealed class LovePlusFriendConditionPredicate
    {
        internal LovePlusFriendConditionPredicate(
            ushort index,
            short selector,
            short operand,
            uint argument,
            uint auxiliaryArgument)
        {
            Index = index;
            Selector = selector;
            Operand = operand;
            Argument = argument;
            AuxiliaryArgument = auxiliaryArgument;
        }

        public ushort Index { get; }
        public short Selector { get; }
        public short Operand { get; }
        public uint Argument { get; }
        public uint AuxiliaryArgument { get; }
    }

    /// <summary>
    /// Exact 16-byte SINF result row. The first eight bytes are the scenario
    /// route token. Offset +8 is also referenced by selector 18 in the native
    /// condition graph; offset +12 is the native result priority.
    /// </summary>
    public sealed class LovePlusFriendConditionResult
    {
        internal LovePlusFriendConditionResult(
            ushort index,
            ulong token,
            uint nativeIdentity,
            short priority,
            byte evaluated,
            byte nativeFlag)
        {
            Index = index;
            Token = token;
            NativeIdentity = nativeIdentity;
            Priority = priority;
            Evaluated = evaluated;
            NativeFlag = nativeFlag;
        }

        public ushort Index { get; }
        public ulong Token { get; }
        public uint NativeIdentity { get; }
        public short Priority { get; }
        public byte Evaluated { get; }
        public byte NativeFlag { get; }

        internal LovePlusFriendConditionResult WithNativeFlag(byte value) =>
            value == NativeFlag ? this : new LovePlusFriendConditionResult(
                Index, Token, NativeIdentity, Priority, Evaluated, value);
    }

    /// <summary>
    /// Parser and graph evaluator for original img.bin logical resource 5379.
    /// The format is the STAT container used by code.bin 0x0066bc3c:
    /// SINF/INFO/COND/NPOS/NODE/U16B. Query hashes use the game's FNV-1
    /// variant at 0x006d6d18.
    /// </summary>
    public sealed partial class LovePlusFriendConditionDatabase
    {
        public const string ResourcePath =
            "LovePlusDemo/Runtime/FriendMode/condition_database";
        public const int OriginalByteLength = 0xc398c;
        public const int OriginalResultCount = 26206;
        public const int OriginalPredicateCount = 7232;
        public const int OriginalQueryCount = 632;
        public const int OriginalNodeCount = 23926;
        public const int OriginalResultIndexCount = 25352;
        public const string OriginalSha256 =
            "9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996";

        // Only immutable source rows are shared. Every predicate evaluation,
        // candidate list, RNG draw and save owner remains specific to its query.
        // Keying by actual TextAsset lets a content remount use a new document.
        private static TextAsset parsedAsset;
        private static LovePlusFriendConditionDatabase parsedDatabase;
        private readonly LovePlusFriendConditionResult[] results;
        private readonly LovePlusFriendConditionPredicate[] predicates;
        private readonly LovePlusFriendConditionNode[] nodes;
        private readonly ushort[] resultIndices;
        private readonly Dictionary<uint, uint> queryNodeOffsets;

        private LovePlusFriendConditionDatabase(
            LovePlusFriendConditionResult[] results,
            LovePlusFriendConditionPredicate[] predicates,
            LovePlusFriendConditionNode[] nodes,
            ushort[] resultIndices,
            Dictionary<uint, uint> queryNodeOffsets)
        {
            this.results = results;
            this.predicates = predicates;
            this.nodes = nodes;
            this.resultIndices = resultIndices;
            this.queryNodeOffsets = queryNodeOffsets;
        }

        public IReadOnlyList<LovePlusFriendConditionResult> Results =>
            Array.AsReadOnly(results);
        public IReadOnlyList<LovePlusFriendConditionPredicate> Predicates =>
            Array.AsReadOnly(predicates);
        public int QueryCount => queryNodeOffsets.Count;
        public int NodeCount => nodes.Length;

        public static LovePlusFriendConditionDatabase LoadFromResources()
        {
            if (LovePlus.Content.LovePlusResources.IsRomDirect(ResourcePath))
            {
                var romBytes = LovePlus.Content.LovePlusResources.LoadBytes(ResourcePath);
                if (romBytes == null)
                {
                    throw new FileNotFoundException(
                        "Staged original Friend Mode condition database is missing: " +
                        ResourcePath + ".bytes");
                }
                if (parsedDatabase != null && parsedAsset == null) return parsedDatabase;
                parsedDatabase = Parse(romBytes);
                parsedAsset = null;
                return parsedDatabase;
            }
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                throw new FileNotFoundException(
                    "Staged original Friend Mode condition database is missing: " +
                    ResourcePath + ".bytes");
            }
            if (parsedDatabase != null && parsedAsset == asset) return parsedDatabase;
            var database = Parse(asset.bytes);
            parsedAsset = asset;
            parsedDatabase = database;
            return database;
        }

        public static LovePlusFriendConditionDatabase Parse(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            if (bytes.Length != OriginalByteLength || Tag(bytes, 0) != "STAT")
            {
                throw new FormatException(
                    $"Friend condition database has invalid STAT framing/length: {bytes.Length}.");
            }

            var chunks = ReadChunks(bytes);
            var sinf = RequireChunk(chunks, "SINF", OriginalResultCount * 16);
            RequireChunk(chunks, "INFO", 8);
            var cond = RequireChunk(chunks, "COND", OriginalPredicateCount * 12);
            var npos = RequireChunk(chunks, "NPOS", OriginalQueryCount * 8);
            var node = RequireChunk(chunks, "NODE", OriginalNodeCount * 10);
            var u16b = RequireChunk(chunks, "U16B", OriginalResultIndexCount * 2);

            var parsedResults = new LovePlusFriendConditionResult[OriginalResultCount];
            for (var index = 0; index < parsedResults.Length; index++)
            {
                var offset = sinf.Offset + index * 16;
                parsedResults[index] = new LovePlusFriendConditionResult(
                    checked((ushort)index),
                    ReadUInt64(bytes, offset),
                    ReadUInt32(bytes, offset + 8),
                    ReadInt16(bytes, offset + 12),
                    bytes[offset + 14],
                    bytes[offset + 15]);
            }

            var parsedPredicates = new LovePlusFriendConditionPredicate[OriginalPredicateCount];
            for (var index = 0; index < parsedPredicates.Length; index++)
            {
                var offset = cond.Offset + index * 12;
                parsedPredicates[index] = new LovePlusFriendConditionPredicate(
                    checked((ushort)index),
                    ReadInt16(bytes, offset),
                    ReadInt16(bytes, offset + 2),
                    ReadUInt32(bytes, offset + 4),
                    ReadUInt32(bytes, offset + 8));
            }

            var parsedNodes = new LovePlusFriendConditionNode[OriginalNodeCount];
            for (var index = 0; index < parsedNodes.Length; index++)
            {
                var offset = node.Offset + index * 10;
                parsedNodes[index] = new LovePlusFriendConditionNode(
                    ReadUInt16(bytes, offset),
                    ReadUInt16(bytes, offset + 2),
                    ReadUInt16(bytes, offset + 4),
                    ReadUInt16(bytes, offset + 6),
                    ReadUInt16(bytes, offset + 8));
            }

            var parsedResultIndices = new ushort[OriginalResultIndexCount];
            for (var index = 0; index < parsedResultIndices.Length; index++)
            {
                parsedResultIndices[index] = ReadUInt16(bytes, u16b.Offset + index * 2);
            }

            var parsedQueries = new Dictionary<uint, uint>();
            uint previousHash = 0;
            for (var index = 0; index < OriginalQueryCount; index++)
            {
                var offset = npos.Offset + index * 8;
                var hash = ReadUInt32(bytes, offset);
                var nodeOffset = ReadUInt32(bytes, offset + 4);
                if ((index > 0 && hash <= previousHash) || nodeOffset % 10 != 0 ||
                    nodeOffset / 10 >= parsedNodes.Length || !parsedQueries.TryAdd(hash, nodeOffset))
                {
                    throw new FormatException("Friend condition NPOS table is invalid.");
                }
                previousHash = hash;
            }

            ValidateReferences(
                parsedPredicates, parsedNodes, parsedResultIndices, parsedResults.Length);
            return new LovePlusFriendConditionDatabase(
                parsedResults,
                parsedPredicates,
                parsedNodes,
                parsedResultIndices,
                parsedQueries);
        }

        public bool ContainsQuery(string name) =>
            queryNodeOffsets.ContainsKey(NameHash(name));

        public IReadOnlyList<LovePlusFriendConditionResult> Evaluate(
            string name,
            Func<LovePlusFriendConditionPredicate, bool> evaluatePredicate,
            int maximumResults = 300,
            Func<uint, uint> readResultFlag = null)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Condition query name is empty.", nameof(name));
            }
            return Evaluate(NameHash(name), evaluatePredicate, maximumResults, readResultFlag);
        }

        /// <summary>Evaluate the original NPOS hash, including unnamed refine targets.</summary>
        public IReadOnlyList<LovePlusFriendConditionResult> Evaluate(
            uint nameHash,
            Func<LovePlusFriendConditionPredicate, bool> evaluatePredicate,
            int maximumResults = 300,
            Func<uint, uint> readResultFlag = null)
        {
            if (evaluatePredicate == null)
            {
                throw new ArgumentNullException(nameof(evaluatePredicate));
            }
            if (maximumResults < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maximumResults));
            }
            if (!queryNodeOffsets.TryGetValue(nameHash, out var byteOffset))
            {
                return Array.Empty<LovePlusFriendConditionResult>();
            }

            var baseNode = checked((int)(byteOffset / 10));
            var output = new List<LovePlusFriendConditionResult>();
            var emitted = new HashSet<ushort>();
            // 6ec104 evaluates each NPOS root sibling, even when a previous
            // root predicate failed. 66b7d0 itself walks only that root's children.
            var root = 0;
            var rootVisits = new HashSet<int>();
            do
            {
                var absoluteRoot = RequireNode(baseNode, root);
                if (!rootVisits.Add(absoluteRoot))
                    throw new FormatException("Friend condition query contains a root alternate cycle.");
                EvaluateNode(
                    baseNode,
                    root,
                    evaluatePredicate,
                    maximumResults,
                    output,
                    emitted,
                    new HashSet<int>(),
                    readResultFlag);
                root = nodes[absoluteRoot].AlternateRelativeIndex;
            }
            while (root != 0 && output.Count < maximumResults);
            return output
                .OrderByDescending(value => value.Priority)
                .ToArray();
        }

        /// <summary>
        /// Returns the complete result closure without pretending unknown native
        /// predicates are true. Used by audits and route staging, not scheduling.
        /// </summary>
        public IReadOnlyList<LovePlusFriendConditionResult> AllPossibleResults(string name) =>
            Evaluate(name, _ => true);

        public static uint NameHash(string value)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            var hash = 0x811c9dc5u;
            foreach (var valueByte in Encoding.ASCII.GetBytes(value))
            {
                hash = unchecked(hash * 0x01000193u) ^ valueByte;
            }
            return hash;
        }

        private void EvaluateNode(
            int baseNode,
            int relativeIndex,
            Func<LovePlusFriendConditionPredicate, bool> evaluatePredicate,
            int maximumResults,
            ICollection<LovePlusFriendConditionResult> output,
            ISet<ushort> emitted,
            ISet<int> chain,
            Func<uint, uint> readResultFlag)
        {
            var absolute = RequireNode(baseNode, relativeIndex);
            if (!chain.Add(absolute))
            {
                throw new FormatException("Friend condition query contains a node cycle.");
            }
            var currentNode = nodes[absolute];
            if (!evaluatePredicate(predicates[currentNode.PredicateIndex]))
            {
                chain.Remove(absolute);
                return;
            }
            for (var index = 0; index < currentNode.ResultCount; index++)
            {
                var resultIndex = resultIndices[currentNode.ResultOffset + index];
                if (emitted.Add(resultIndex))
                {
                    var result = results[resultIndex];
                    //66b7d0 reads SINF+8 once when the row is first visited,
                    //before 6ec104 sorts/filters the qualified results. Keep
                    //the parsed resource immutable across owners and retries.
                    //A null owner retains raw SINF flags for resource audits.
                    if (readResultFlag != null)
                        result = result.WithNativeFlag(result.NativeIdentity == 0 ? (byte)0 :
                            unchecked((byte)readResultFlag(result.NativeIdentity)));
                    output.Add(result);
                    if (output.Count >= maximumResults)
                    {
                        chain.Remove(absolute);
                        return;
                    }
                }
            }
            var child = currentNode.TrueRelativeIndex;
            var siblingVisits = 0;
            while (child != 0 && output.Count < maximumResults)
            {
                if (++siblingVisits > nodes.Length)
                {
                    throw new FormatException("Friend condition query contains an alternate cycle.");
                }
                EvaluateNode(
                    baseNode,
                    child,
                    evaluatePredicate,
                    maximumResults,
                    output,
                    emitted,
                    chain,
                    readResultFlag);
                child = nodes[RequireNode(baseNode, child)].AlternateRelativeIndex;
            }
            chain.Remove(absolute);
        }

        private int RequireNode(int baseNode, int relativeIndex)
        {
            var absolute = checked(baseNode + relativeIndex);
            if (relativeIndex < 0 || absolute < 0 || absolute >= nodes.Length)
            {
                throw new FormatException("Friend condition node reference is outside NODE.");
            }
            return absolute;
        }

        private static Dictionary<string, LovePlusFriendConditionChunk> ReadChunks(byte[] bytes)
        {
            var chunks = new Dictionary<string, LovePlusFriendConditionChunk>(StringComparer.Ordinal);
            var offset = 8;
            while (offset < bytes.Length)
            {
                if (offset + 8 > bytes.Length)
                {
                    throw new FormatException("Friend condition chunk header is truncated.");
                }
                var tag = Tag(bytes, offset);
                var length = checked((int)ReadUInt32(bytes, offset + 4));
                var payload = checked(offset + 8);
                if (length < 0 || payload + length > bytes.Length ||
                    !chunks.TryAdd(tag, new LovePlusFriendConditionChunk(payload, length)))
                {
                    throw new FormatException("Friend condition chunk table is invalid: " + tag);
                }
                offset = checked(payload + length);
            }
            if (offset != bytes.Length)
            {
                throw new FormatException("Friend condition database has trailing bytes.");
            }
            return chunks;
        }

        private static LovePlusFriendConditionChunk RequireChunk(
            IReadOnlyDictionary<string, LovePlusFriendConditionChunk> chunks,
            string tag,
            int expectedLength)
        {
            if (!chunks.TryGetValue(tag, out var chunk) || chunk.Length != expectedLength)
            {
                throw new FormatException(
                    $"Friend condition {tag} chunk is missing or has the wrong length.");
            }
            return chunk;
        }

        private static void ValidateReferences(
            IReadOnlyList<LovePlusFriendConditionPredicate> predicates,
            IReadOnlyList<LovePlusFriendConditionNode> nodes,
            IReadOnlyList<ushort> resultIndices,
            int resultCount)
        {
            foreach (var node in nodes)
            {
                if (node.PredicateIndex >= predicates.Count ||
                    node.ResultOffset + node.ResultCount > resultIndices.Count)
                {
                    throw new FormatException("Friend condition NODE reference is invalid.");
                }
                for (var index = 0; index < node.ResultCount; index++)
                {
                    if (resultIndices[node.ResultOffset + index] >= resultCount)
                    {
                        throw new FormatException("Friend condition U16B result index is invalid.");
                    }
                }
            }
        }

        private static string Tag(byte[] bytes, int offset) =>
            Encoding.ASCII.GetString(bytes, offset, 4);

        private static short ReadInt16(byte[] bytes, int offset) =>
            unchecked((short)ReadUInt16(bytes, offset));

        private static ushort ReadUInt16(byte[] bytes, int offset) =>
            (ushort)(bytes[offset] | bytes[offset + 1] << 8);

        private static uint ReadUInt32(byte[] bytes, int offset) =>
            (uint)(bytes[offset] | bytes[offset + 1] << 8 |
                   bytes[offset + 2] << 16 | bytes[offset + 3] << 24);

        private static ulong ReadUInt64(byte[] bytes, int offset) =>
            ReadUInt32(bytes, offset) | ((ulong)ReadUInt32(bytes, offset + 4) << 32);

        private readonly struct LovePlusFriendConditionChunk
        {
            public LovePlusFriendConditionChunk(int offset, int length)
            {
                Offset = offset;
                Length = length;
            }

            public int Offset { get; }
            public int Length { get; }
        }

        private readonly struct LovePlusFriendConditionNode
        {
            public LovePlusFriendConditionNode(
                ushort predicateIndex,
                ushort resultCount,
                ushort resultOffset,
                ushort trueRelativeIndex,
                ushort alternateRelativeIndex)
            {
                PredicateIndex = predicateIndex;
                ResultCount = resultCount;
                ResultOffset = resultOffset;
                TrueRelativeIndex = trueRelativeIndex;
                AlternateRelativeIndex = alternateRelativeIndex;
            }

            public ushort PredicateIndex { get; }
            public ushort ResultCount { get; }
            public ushort ResultOffset { get; }
            public ushort TrueRelativeIndex { get; }
            public ushort AlternateRelativeIndex { get; }
        }
    }
}
