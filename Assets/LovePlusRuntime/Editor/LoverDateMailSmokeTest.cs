using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateMailSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_date_mail_native.json"));
            Require((string)doc["schema"] == "loveplus-lover-date-mail-native-v1", "Wrong date mail fixture");
            var count = 0;
            foreach (var row in doc["rows"])
            {
                //Absent original owner evidence is not an initialized portable
                //mailbox. Our live binding requires the actual normal bank.
                if (!(bool)row["date_present"] || !(bool)row["backend_present"]) continue;
                var source = new LovePlusLoverDateMailRequests.Snapshot
                {
                    category = (byte)row["category"],
                    requests = row["before"].Select(r => new LovePlusLoverDateMailRequests.Request
                        { girl = (byte)r[0], kind = (byte)r[1] }).ToArray()
                };
                var baseline = JsonConvert.SerializeObject(source);
                var owner = new LovePlusLoverDateMailRequests(source);
                var game = new ScenarioGameState();
                var gameBefore = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                LovePlusLoverDateMailRequests.Configure(commands, owner, (byte)row["replay"]);
                var arguments = row["arguments"].ToObject<uint[]>();
                Require(Execute(new ScenarioRuntime(game, commands), Call(157, arguments)) == (uint)arguments.Length,
                    "157 did not preserve the original argument count.");
                var after = owner.CaptureSnapshot();
                var expected = row["after"];
                Require(after.category == (byte)expected["category"] && after.requests.Length == expected["requests"].Count(),
                    "Date mail category/count differs: " + row);
                for (var i = 0; i < after.requests.Length; i++)
                    Require(after.requests[i].girl == (byte)expected["requests"][i][0] &&
                        after.requests[i].kind == (byte)expected["requests"][i][1], "Date mail priority/order differs: " + row);
                Require(JsonConvert.SerializeObject(source) == baseline &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == gameBefore, "Request wrote outside its transaction owner");
                var saved = JsonConvert.SerializeObject(after);
                var restored = new LovePlusLoverDateMailRequests(JsonConvert.DeserializeObject<LovePlusLoverDateMailRequests.Snapshot>(saved));
                after.category ^= 255;
                if (after.requests.Length != 0) after.requests[0].girl ^= 255;
                Require(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == saved &&
                    JsonConvert.SerializeObject(owner.CaptureSnapshot()) == saved, "Mail request snapshot aliases or loses state");
                owner.StoreInGameState(game);
                Require(JsonConvert.SerializeObject(LovePlusLoverDateMailRequests.FromGameState(game).CaptureSnapshot()) == saved,
                    "Normal mail bank lost during game state storage");
                count++;
            }
            var unknown = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                { category = 7, requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() });
            var beforeUnknown = JsonConvert.SerializeObject(unknown.CaptureSnapshot());
            var rejected = false;
            try { unknown.Submit(200, 0); } catch (NotSupportedException) { rejected = true; }
            Require(rejected && JsonConvert.SerializeObject(unknown.CaptureSnapshot()) == beforeUnknown,
                "Unsupported mail producer changed state before rejection");
            unknown.Submit(17, 0);
            Require(unknown.Category == 1 && unknown.Count == 1, "Kind 17 should set Category 1 and enqueue.");
            VerifyDiskSave();
            Debug.Log("LOVEPLUS_LOVER_DATE_MAIL_OK: " + count +
                " original157 normal-bank cases; priority/capacity/category/replay/JSON/isolation/disk save. No inbox delivery claim.");
        }

        private static void VerifyDiskSave()
        {
            var game = new ScenarioGameState();
            Require(LovePlusLoverDateMailRequests.FromGameState(game) == null, "Legacy mail bank became empty");
            var owner = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
            {
                category = 7, requests = new[]
                {
                    new LovePlusLoverDateMailRequests.Request { girl = 2, kind = 1 },
                    new LovePlusLoverDateMailRequests.Request { girl = 1, kind = 3 }
                }
            });
            owner.Submit(9, 0);
            owner.StoreInGameState(game);
            var expected = JsonConvert.SerializeObject(owner.CaptureSnapshot());
            var store = new LovePlusJsonSaveStore(Path.Combine(Application.dataPath,
                "../build/lover-implementation-20261024/date-mail-save"));
            store.Save("mail", LovePlusSaveCodec.Capture(new LovePlusProgressionState(), game, 1));
            Require(store.TryLoad("mail", out var document), "Mail save missing");
            var restoredGame = LovePlusSaveCodec.Restore(document).ScenarioState;
            var restored = LovePlusLoverDateMailRequests.FromGameState(restoredGame);
            Require(restored != null && JsonConvert.SerializeObject(restored.CaptureSnapshot()) == expected,
                "Mail request category/order lost on disk save/load");
            var empty = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                { requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() });
            empty.StoreInGameState(restoredGame);
            Require(LovePlusLoverDateMailRequests.FromGameState(restoredGame).Count == 0 &&
                JsonConvert.SerializeObject(owner.CaptureSnapshot()) == expected,
                "Stored bank replacement retained stale requests or changed source");
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
