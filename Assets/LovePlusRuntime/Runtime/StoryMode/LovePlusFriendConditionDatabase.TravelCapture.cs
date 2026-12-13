using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusFriendConditionDatabase
    {
        /// <summary>Original 6f1044(selector291,capacity2), 66b7d0 first-path
        /// capture and 6f0908 single-query collector. Predicates are visited in
        /// their original graph order, including failed root siblings.</summary>
        public IReadOnlyList<LovePlusLoverTravelQueue.Candidate> EvaluateTravelCaptured(
            string name, Func<LovePlusFriendConditionPredicate, bool> evaluatePredicate)
        {
            if (evaluatePredicate == null) throw new ArgumentNullException(nameof(evaluatePredicate));
            if (!ContainsQuery(name)) throw new InvalidOperationException("Missing original travel query: " + name);
            var hash = NameHash(name);
            var baseNode = checked((int)(queryNodeOffsets[hash] / 10));
            var output = new List<LovePlusFriendConditionResult>();
            var paths = new Dictionary<ushort, LovePlusLoverTravelQueue.TimeCondition[]>();
            var roots = new HashSet<int>();
            var root = 0;
            do
            {
                var absolute = RequireNode(baseNode, root);
                if (!roots.Add(absolute)) throw new FormatException("Travel query contains a root alternate cycle.");
                EvaluateTravelNode(baseNode, root, evaluatePredicate, output, paths,
                    Array.Empty<LovePlusLoverTravelQueue.TimeCondition>(), new HashSet<int>());
                root = nodes[absolute].AlternateRelativeIndex;
            }
            while (root != 0);
            // Travel collector 0x5a662c clears [collector+0x19] at 0x5a6674, disabling
            // highest-priority filtering in 0x6f0908/0x6ec104 so all qualified rows
            // remain in ascending result-index order for 0x5a68d8 time-window selection.
            var qualified = LovePlusLoverDateEventResolver.MergeQualifiedQueries(
                new[] { hash }, _ => output, filterByHighestPriority: false);
            return qualified.Select(candidate => new LovePlusLoverTravelQueue.Candidate(candidate.Token,
                paths[candidate.Result.Index])).ToArray();
        }

        private void EvaluateTravelNode(int baseNode, int relative,
            Func<LovePlusFriendConditionPredicate, bool> evaluate,
            List<LovePlusFriendConditionResult> output,
            Dictionary<ushort, LovePlusLoverTravelQueue.TimeCondition[]> paths,
            LovePlusLoverTravelQueue.TimeCondition[] parentPath, HashSet<int> chain)
        {
            var absolute = RequireNode(baseNode, relative);
            if (!chain.Add(absolute)) throw new FormatException("Travel condition node cycle.");
            var node = nodes[absolute];
            var predicate = predicates[node.PredicateIndex];
            // Native5a6548 handles these before delegating to the common backend.
            var passed = predicate.Selector == 291 ||
                (!(predicate.Selector >= 241 && predicate.Selector <= 253) && evaluate(predicate));
            if (!passed) { chain.Remove(absolute); return; }
            var path = parentPath;
            if (predicate.Selector == 291 && path.Length < 2)
            {
                path = new LovePlusLoverTravelQueue.TimeCondition[parentPath.Length + 1];
                Array.Copy(parentPath, path, parentPath.Length);
                path[path.Length - 1] = new LovePlusLoverTravelQueue.TimeCondition(291,
                    unchecked((ushort)predicate.Operand), predicate.Argument);
            }
            for (var i = 0; i < node.ResultCount; i++)
            {
                if (output.Count == 256) { chain.Remove(absolute); return; }
                var index = resultIndices[node.ResultOffset + i];
                if (paths.ContainsKey(index)) continue;
                paths.Add(index, path);
                output.Add(results[index]);
            }
            var child = node.TrueRelativeIndex;
            var siblings = new HashSet<int>();
            while (child != 0)
            {
                if (!siblings.Add(child)) throw new FormatException("Travel condition alternate cycle.");
                EvaluateTravelNode(baseNode, child, evaluate, output, paths, path, chain);
                child = nodes[RequireNode(baseNode, child)].AlternateRelativeIndex;
            }
            chain.Remove(absolute);
        }
    }
}
