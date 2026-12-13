using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendRivalryConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build", "friend-rivalry-condition-cases.json")));
            Require((string)document["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "native image");
            var compared = 0;
            var skippedInvalidState = 0;
            var mismatches = 0;
            var examples = new List<string>();
            foreach (var row in document["cases"])
            {
                // The public state setter rejects invalid states; those native
                // fallback probes remain Python-only, not corrupted Unity saves.
                if (row["states"].Values<uint>().Any(value => value > 7))
                {
                    skippedInvalidState++;
                    continue;
                }
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                if (row["flags"] != null)
                    foreach (var flag in row["flags"].Values<uint>()) state.WriteBitFlag(flag, 1);
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                {
                    progression.Relationship((uint)girl).SetNativeCandidateScores((int)row["scores"][girl], 0);
                    progression.Relationship((uint)girl).SetCharacterTypeChangeState((int)row["states"][girl]);
                }
                if (compared % 97 == 0)
                {
                    var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                        LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 1,
                            DateTimeOffset.Parse("2026-09-23T00:00:00Z")))));
                    progression = restored.Progression;
                    state = restored.ScenarioState;
                }
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(
                    typeof(LovePlusFriendConditionPredicate), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { (ushort)0, (short)row["selector"], (short)row["operand"],
                        (uint)row["argument"], (uint)row["auxiliary"] }, null);
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state), 1, 2, 7, -1);
                var actual = context.Evaluate(predicate);
                if (actual != (bool)row["expected"])
                {
                    mismatches++;
                    if (examples.Count < 8) examples.Add(row.ToString(Newtonsoft.Json.Formatting.None));
                }
                compared++;
            }
            Require(compared == 7600 && skippedInvalidState == 560, "case coverage");
            Require(mismatches == 0, "ARM differences=" + mismatches + " examples=" + string.Join(";", examples));
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var queryCases = 0;
            foreach (var row in document["paired_query_cases"])
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                    progression.Relationship((uint)girl).SetNativeCandidateScores((int)row["scores"][girl], 0);
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state), 1, 2, 7, -1);
                // Component isolation: unrelated gates are controlled true.
                // The actual 920 graph and both opposite 110/111 guards remain
                // intact; this is not a claim of natural 920 eligibility.
                var actual = database.Evaluate((string)row["query"], predicate =>
                    predicate.Selector == 110 || predicate.Selector == 111
                        ? context.Evaluate(predicate) : true)
                    .Select(result => "0x" + result.Token.ToString("x16")).Distinct().OrderBy(value => value);
                Require(actual.SequenceEqual(row["expected_tokens"].Values<string>()),
                    "original 920 coupled gates: " + row);
                queryCases++;
            }
            Require(queryCases == 18, "920 query cases");
            Debug.Log("LOVEPLUS_FRIEND_RIVALRY_CONDITION_NATIVE_OK cases=" + compared +
                " python_only_invalid_states=" + skippedInvalidState + " paired_queries=" + queryCases);
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition) throw new InvalidOperationException("Friend rivalry native parity: " + detail);
        }
    }
}
