using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original40c35c: paged STAT query, in native order, packed IDs.
    /// Type1 objects and type2 voices share this collector, not their predicates.</summary>
    public static class LovePlusLplusConditionQuery
    {
        private static readonly string[] Girls = { "tkn", "kby", "ang" };

        public static IReadOnlyCollection<ushort> QueryIds(LovePlusFriendConditionDatabase database,
            int girl, int type, int capacity, Func<LovePlusFriendConditionPredicate, bool> predicate)
        {
            if (database == null) throw new ArgumentNullException(nameof(database));
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            if (girl < 0 || girl > 2 || type < 0 || type > 2 || capacity < 0 || capacity > 10000)
                throw new ArgumentOutOfRangeException();
            var output = new List<ushort>(capacity);
            for (var page = 0; page <= capacity / 100; page++)
            {
                var name = type == 0 ? "condition_057" + Girls[girl] + "_love_plus_talk_" :
                    type == 1 ? "condition_954" + Girls[girl] + "_program_" :
                    "condition_040" + Girls[girl] + "_love_plus_";
                var hash = LovePlusFriendConditionDatabase.NameHash(name + page.ToString("D3"));
                var qualified = LovePlusLoverDateEventResolver.MergeQualifiedQueries(new[] { hash },
                    key => database.Evaluate(key, predicate, LovePlusFriendConditionDatabase.OriginalResultCount));
                foreach (var row in qualified)
                {
                    if (output.Count >= capacity) break;
                    output.Add(unchecked((ushort)(row.Token >> 24)));
                }
            }
            return output;
        }
    }
}
