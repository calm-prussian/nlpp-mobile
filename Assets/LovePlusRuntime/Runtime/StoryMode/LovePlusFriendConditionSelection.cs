using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Shared Friend query policy: 4054b4 / 405b98 / 6f0908 / 729998.</summary>
    internal static class LovePlusFriendConditionSelection
    {
        internal sealed class Match
        {
            public Match(int queryIndex, LovePlusFriendConditionResult result)
            {
                QueryIndex = queryIndex;
                Result = result;
            }

            public int QueryIndex { get; }
            public LovePlusFriendConditionResult Result { get; }
        }

        public static IReadOnlyList<int> RankGirls(ScenarioGameState state,
            LovePlusPlayerAbilityState abilities)
        {
            // 4054b4 packs signed halfwords without truncating each to a byte.
            // Repeated encounters zero the score; they never remove eligibility.
            var repeated = state.ReadEncounterLog(0);
            if (state.ReadEncounterLog(1) != repeated || state.ReadEncounterLog(2) != repeated)
                repeated = -1;
            return Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                .Where(girl => LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable((uint)girl, state))
                .OrderByDescending(girl => girl == repeated ? 0 :
                    LovePlusFriendModeNativeContract.CommandTalkAbilityPriority[girl]
                        .Aggregate(0, (score, ability) => unchecked((score << 8) | abilities.Get(ability))))
                .ThenBy(girl => girl).ToArray();
        }

        public static IReadOnlyList<Match> Collect(LovePlusFriendConditionDatabase database,
            IEnumerable<string> queries, Func<LovePlusFriendConditionPredicate, bool> evaluate,
            Func<uint, uint> readResultFlag = null)
        {
            var matches = new List<Match>();
            // The generated CommandTalk constants originate in base 405b98;
            // schedule constructors 404ba8/404f5c/404ff4/405330/40c334 inherit them.
            var priority = LovePlusFriendModeNativeContract.CommandTalkMinimumPriority;
            var queryIndex = 0;
            foreach (var query in queries)
            {
                var local = new List<Match>();
                var localPriority = priority;
                // 6ec104 sorts SINF indices within each descriptor. 6f0908
                // carries the maximum and clears earlier descriptors' losers.
                foreach (var result in database.Evaluate(query, evaluate, readResultFlag: readResultFlag).OrderBy(result => result.Index))
                {
                    // 6ec230 -> 6f29a4 -> 6f0f20 validates reserved bits and
                    // bank before comparing priority, including empty tokens.
                    var bank = result.Token >> 56;
                    if ((result.Token & LovePlusFriendModeNativeContract.FriendQueryTokenReservedMask) != 0 ||
                        bank == 0 || bank > (ulong)LovePlusFriendModeNativeContract.FriendQueryTokenBankMaximum)
                        continue;
                    if (result.Priority < localPriority) continue;
                    if (LovePlusFriendModeNativeContract.CommandTalkHighestPriorityOnly &&
                        result.Priority > localPriority)
                    {
                        localPriority = result.Priority;
                        local.Clear();
                    }
                    local.Add(new Match(queryIndex, result));
                    // 6ec3e8 stops at the descriptor's output capacity, even
                    // if an unvisited later SINF row has higher priority.
                    if (local.Count == LovePlusFriendModeNativeContract.FriendQueryDescriptorResultLimit)
                        break;
                }
                if (local.Count > 0 && localPriority > priority &&
                    LovePlusFriendModeNativeContract.CommandTalkHighestPriorityOnly)
                {
                    priority = localPriority;
                    matches.Clear();
                }
                foreach (var match in local)
                {
                    matches.Add(match);
                    // 6f0b1c terminates the entire descriptor loop at capacity.
                    if (matches.Count == LovePlusFriendModeNativeContract.FriendQueryCombinedResultLimit)
                        return matches;
                }
                queryIndex++;
            }
            return matches;
        }

        public static int PickIndex(IReadOnlyList<LovePlusFriendConditionResult> results,
            ScenarioGameState state, bool randomize = true)
        {
            if (results.Count == 0) return -1;
            if (results.Count == 1) return 0;
            // 6ec28c converts SINF+0f != 0 to runtime+0c, tested by 729998
            // modes 0/1. This is NOT the signed priority at source SINF+0c.
            var selectable = Enumerable.Range(0, results.Count)
                .Where(index => results[index].NativeFlag == 0).ToArray();
            if (selectable.Length == 1) return selectable[0];
            if (selectable.Length == 0) return checked((int)state.NextRandom((uint)results.Count));
            // Mode 0 still draws from the entire pool when all rows are flagged.
            if (!randomize) return selectable[0];
            return selectable[checked((int)state.NextRandom((uint)selectable.Length))];
        }

        public static Match Pick(IReadOnlyList<Match> matches, ScenarioGameState state, bool randomize = true)
        {
            var index = PickIndex(matches.Select(match => match.Result).ToArray(), state, randomize);
            return index < 0 ? null : matches[index];
        }
    }
}
