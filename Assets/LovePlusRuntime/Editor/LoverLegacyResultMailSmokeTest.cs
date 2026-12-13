using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverLegacyResultMailSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_LEGACY_RESULT_MAIL_OK: " + Verify());
        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_mail_native.json"));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                if (!(bool)row["date_present"] || !(bool)row["backend_present"]) continue;
                var source = new LovePlusLoverDateMailRequests.Snapshot
                {
                    category = (byte)row["category"],
                    requests = row["before"].Select(r => new LovePlusLoverDateMailRequests.Request
                        { girl = (byte)r[0], kind = (byte)r[1] }).ToArray()
                };
                var before = JsonConvert.SerializeObject(source);
                var mail = new LovePlusLoverDateMailRequests(source);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateMailRequests.Configure(commands, mail, (byte)row["replay"]);
                var state = new ScenarioGameState();
                Execute(new ScenarioRuntime(state, commands), Call(157, row["arguments"].ToObject<uint[]>()));
                var result = mail.CaptureSnapshot();
                var expected = row["after"];
                Require(result.category == (byte)expected["category"] && result.requests.Length == expected["requests"].Count(),
                    "Original157 mail category/queue length differs: " + row);
                for (var index = 0; index < result.requests.Length; index++)
                    Require(result.requests[index].girl == (byte)expected["requests"][index][0] &&
                        result.requests[index].kind == (byte)expected["requests"][index][1], "Original157 priority/order differs: " + row);
                Require(JsonConvert.SerializeObject(source) == before, "Mail mutated its transaction source snapshot.");
                mail.StoreInGameState(state);
                var encoded = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1, DateTimeOffset.UnixEpoch);
                var restored = LovePlusSaveCodec.Restore(JsonConvert.DeserializeObject<LovePlusSaveDocument>(JsonConvert.SerializeObject(encoded)));
                Require(JsonConvert.SerializeObject(LovePlusLoverDateMailRequests.FromGameState(restored.ScenarioState).CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(result), "Old interaction mail request was lost on save/reload.");
                count++;
            }
            return count;
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
