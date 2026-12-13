using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public sealed class LovePlusFriendDebugConditionPath
    {
        public LovePlusFriendConditionResult Result { get; }
        public IReadOnlyList<ushort> Predicates { get; }
        internal LovePlusFriendDebugConditionPath(LovePlusFriendConditionResult result, ushort[] predicates)
        { Result = result; Predicates = Array.AsReadOnly(predicates); }
    }

    public sealed partial class LovePlusFriendConditionDatabase
    {
        /// <summary>Enumerate AND paths and all root/sibling alternatives without executing predicates or a picker.</summary>
        public IReadOnlyList<LovePlusFriendDebugConditionPath> DebugPaths(string query)
        {
            var output = new List<LovePlusFriendDebugConditionPath>();
            if (!queryNodeOffsets.TryGetValue(NameHash(query), out var offset)) return output;
            var baseNode = checked((int)(offset / 10));
            var chain = new List<ushort>();
            var ancestors = new HashSet<int>();
            void Visit(int relative)
            {
                var index = RequireNode(baseNode, relative);
                if (!ancestors.Add(index)) throw new FormatException("Debug condition path cycle");
                var node = nodes[index];
                chain.Add(node.PredicateIndex);
                for (var i = 0; i < node.ResultCount; i++)
                    output.Add(new LovePlusFriendDebugConditionPath(results[resultIndices[node.ResultOffset + i]], chain.ToArray()));
                var child = node.TrueRelativeIndex;
                var siblings = new HashSet<int>();
                while (child != 0)
                {
                    if (!siblings.Add(child)) throw new FormatException("Debug condition sibling cycle");
                    Visit(child);
                    child = nodes[RequireNode(baseNode, child)].AlternateRelativeIndex;
                }
                chain.RemoveAt(chain.Count - 1);
                ancestors.Remove(index);
            }
            var root = 0;
            var roots = new HashSet<int>();
            do
            {
                if (!roots.Add(root)) throw new FormatException("Debug condition root cycle");
                Visit(root);
                root = nodes[RequireNode(baseNode, root)].AlternateRelativeIndex;
            } while (root != 0);
            return output;
        }
    }
}
