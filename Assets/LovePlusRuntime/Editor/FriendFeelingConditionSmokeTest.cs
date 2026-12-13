using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendFeelingConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build/friend-feeling-condition-cases.json")));
            var compared = 0;
            var mismatches = 0;
            var examples = new List<string>();
            foreach (var row in proof["cases"])
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                var relation = progression.Relationship((uint)row["girl"]);
                relation.SetCharacterType((int)row["character_type"]);
                // Restore an exact raw field, including signed-16 edge inputs;
                // AddFeeling intentionally clamps, so it is not this test seam.
                typeof(LovePlusRelationshipState).GetProperty("Feeling").SetValue(relation, (int)row["feeling"]);
                relation.SetFriendship(compared % 2 == 0 ? 0 : 255);
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(
                    typeof(LovePlusFriendConditionPredicate), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { (ushort)0, (short)row["selector"], (short)row["operand"],
                        (uint)row["argument"], 0u }, null);
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state), 1, 2, 2, -1);
                if (context.Evaluate(predicate) != (bool)row["expected"])
                {
                    mismatches++;
                    if (examples.Count < 6) examples.Add(row.ToString(Newtonsoft.Json.Formatting.None));
                }
                compared++;
            }
            if (compared == 0 || mismatches != 0)
                throw new InvalidOperationException("Feeling ARM differences=" + mismatches +
                    " cases=" + compared + " examples=" + string.Join(";", examples));
            Debug.Log("LOVEPLUS_FRIEND_FEELING_CONDITION_OK cases=" + compared);
        }
    }
}
