using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>3f375c -> 40ca44 -> 40c9b4 -> 4056d8, Friend live query.</summary>
    public sealed class LovePlusFriendCommandTalkResolver
    {
        private static readonly string[] GirlCodes = { "tkn", "kby", "ang" };
        private readonly LovePlusFriendConditionDatabase database;

        public LovePlusFriendCommandTalkResolver(LovePlusFriendConditionDatabase database)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
        }

        public static IReadOnlyList<string> QueryNames => GirlCodes.SelectMany(girl =>
            LovePlusFriendModeNativeContract.CommandTalkQueryPatterns.Select(pattern =>
                string.Format(pattern, girl))).ToArray();

        public ulong Resolve(ScenarioGameState state, LovePlusPlayerAbilityState abilities,
            LovePlusFriendConditionContext scriptContext)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (abilities == null) throw new ArgumentNullException(nameof(abilities));
            if (scriptContext == null) throw new ArgumentNullException(nameof(scriptContext));
            // 4056d8 changes query +14 only. It does NOT update the callback's
            // selected-girl field; Friend ScriptProcess context keeps that -1.
            foreach (var girl in RankGirls(state, abilities))
            {
                var matches = LovePlusFriendConditionSelection.Collect(database,
                    LovePlusFriendModeNativeContract.CommandTalkQueryPatterns.Select(pattern =>
                        string.Format(pattern, GirlCodes[girl])), scriptContext.Evaluate);
                var token = LovePlusFriendConditionSelection.Pick(matches, state)?.Result.Token ?? 0;
                if (token != 0) return token;
            }
            return 0;
        }

        public static IReadOnlyList<int> RankGirls(ScenarioGameState state,
            LovePlusPlayerAbilityState abilities)
            => LovePlusFriendConditionSelection.RankGirls(state, abilities);

        public static ulong PickResult(IReadOnlyList<LovePlusFriendConditionResult> matches,
            ScenarioGameState state)
        {
            var index = LovePlusFriendConditionSelection.PickIndex(matches, state);
            return index < 0 ? 0 : matches[index].Token;
        }
    }
}
