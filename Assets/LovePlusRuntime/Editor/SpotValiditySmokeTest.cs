using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class SpotValiditySmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_SPOT_VALIDITY_OK: " + Verify(Directory.GetCurrentDirectory()));
        public static int Verify(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/spot_validity_native.json")));
            var valid = new HashSet<uint>(proof["valid_unsigned16"].ToObject<uint[]>());
            for (uint raw = 0; raw < 65536; raw++)
                if (LovePlusMapBackgroundRules.IsValidSpot(raw) != valid.Contains(raw))
                    throw new InvalidOperationException("Native1115 signed16 mismatch: " + raw);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            runtime.RejectGenericPortableCommands = true;
            var count = 65536;
            foreach (var row in proof["cases"])
            {
                if (Execute(runtime, Call(1115, row["arguments"].ToObject<uint[]>())) != (uint)row["expected"])
                    throw new InvalidOperationException("Native1115 dispatch differs: " + row);
                count++;
            }
            return count;
        }
    }
}
