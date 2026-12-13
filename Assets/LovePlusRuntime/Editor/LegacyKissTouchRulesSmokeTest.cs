using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissTouchRulesSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_KISS_TOUCH_RULES_PASS checks=" + Verify());
        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_touch_native.json"));
            var checks = 0;
            foreach (var row in proof["rows"])
            {
                var result = LovePlusLegacyKissTouchRules.Classify((int)row[0], (byte)row[1], (int)row[2],
                    (ushort)row[3], (ushort)row[4], (uint)row[5], (int)row[6] != 0);
                if (result.Reaction != (byte)row[7] || result.Region != (byte)row[8] || result.FirstAxis != ((byte)row[9] != 0))
                    throw new InvalidOperationException("Actual55dcd8 differs: " + row);
                checks++;
            }
            return checks;
        }
    }
}
