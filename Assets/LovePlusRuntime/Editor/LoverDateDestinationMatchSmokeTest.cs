using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateDestinationMatchSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_DATE_DESTINATION_MATCH_OK: " + Verify());

        public static int Verify()
        {
            var rows = JObject.Parse(File.ReadAllText("tools/data/lover_date_destination_match_native.json"))["rows"];
            foreach (var row in rows)
            {
                var snapshot = new LovePlusLoverDateScriptState((byte)row["replay"] != 0).CaptureSnapshot();
                snapshot.stage = 24;
                snapshot.current_background = unchecked((int)(uint)row["background"]);
                snapshot.extra_map = unchecked((short)(uint)row["extra_map"]);
                snapshot.main_map = 201;
                snapshot.remembered_map = 401;
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var beforeDate = JsonConvert.SerializeObject(date.CaptureSnapshot());
                var registry = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["present"]) date.Configure(registry, rawScriptReplay: (byte)row["replay"]);
                var state = new ScenarioGameState();
                state.WriteNativeValue(177, 99);
                state.WriteNativeValue(178, 88);
                var beforeState = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var runtime = new ScenarioRuntime(state, registry) { RejectGenericPortableCommands = true };
                var actual = Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray()));
                Require(actual == (uint)row["result"], "Original destination comparison differs: " + row);
                Require(beforeDate == JsonConvert.SerializeObject(date.CaptureSnapshot()) &&
                    beforeState == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Read-only destination query changed Date or persistent state.");
            }
            return rows.Count();
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
