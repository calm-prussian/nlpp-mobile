using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendByteFlagConditionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "..", "build/friend-byte-flag-cases.json")));
            var differences = 0;
            var count = 0;
            var examples = new List<string>();
            foreach (short selector in new short[] { 20, 24, 28, 32 })
                if (!LovePlusFriendConditionContext.SupportsSelector(selector))
                    throw new InvalidOperationException("Unsupported byte selector " + selector);
            foreach (var row in proof["cases"])
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                state.WriteBitFlag((uint)row["flag"], (uint)row["bit"]);
                state.WriteU8Flag((uint)row["flag"], (uint)row["value"]);
                var predicate = (LovePlusFriendConditionPredicate)Activator.CreateInstance(
                    typeof(LovePlusFriendConditionPredicate), BindingFlags.Instance | BindingFlags.NonPublic,
                    null, new object[] { (ushort)0, (short)row["selector"], (short)row["operand"],
                        (uint)row["flag"], (uint)row["auxiliary"] }, null);
                var context = new LovePlusFriendConditionContext(progression, state,
                    new LovePlusPlayerAbilityState(state), 1, 2, 2, -1);
                var actual = context.Evaluate(predicate);
                if (actual != (bool)row["expected"])
                {
                    differences++;
                    if (examples.Count < 6) examples.Add(row.ToString(Newtonsoft.Json.Formatting.None));
                }
                count++;
            }
            if (count == 0 || differences != 0)
                throw new InvalidOperationException("Byte flag ARM differences=" + differences +
                    " cases=" + count + " examples=" + string.Join(";", examples));
            Debug.Log("LOVEPLUS_FRIEND_BYTE_FLAG_CONDITION_OK cases=" + count);
        }
    }
}
