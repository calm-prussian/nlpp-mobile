using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RoomBackgroundSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("ROOM_BACKGROUND_1114_PASS checks=" + Verify());

        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/room_background_native.json"));
            var accepted = new HashSet<uint>(proof["valid_unsigned16"].ToObject<uint[]>());
            for (uint raw = 0; raw < 65536; raw++)
                Require(LovePlusMapBackgroundRules.IsMovementOr3DBackground(raw) == accepted.Contains(raw),
                    "Original1114 classification differs for raw input " + raw);
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var checks = 65536;
            foreach (var row in proof["cases"])
            {
                // The original complete VM matrix independently varies process,
                // e4 and replay. This pure classifier ignores all three owners.
                var result = Execute(runtime, Call(1114, row["arguments"].ToObject<uint[]>()));
                Require(result == (uint)row["expected"], "Actual1114 VM differs: " + row);
                Require(runtime.PendingTicket == null, "Pure1114 classification unexpectedly waits.");
                checks++;
            }
            return checks;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
