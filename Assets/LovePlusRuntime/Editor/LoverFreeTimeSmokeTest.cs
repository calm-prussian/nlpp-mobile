using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFreeTimeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/lover_free_time_native.json"));
            var count = 0;
            foreach (var row in doc["starts"])
            {
                if (row["descriptor"].Type == JTokenType.Null) continue;
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.invite_to_eat_rest = (short)row["rest"];
                snapshot.extra_spots_remaining = (short)row["maximum"];
                snapshot.waypoint = (short)row["used"];
                snapshot.flags[20] = (byte)row["flag"];
                snapshot.hunger = (short)row["hunger"];
                var date = (bool)row["present"] ? LovePlusLoverDateScriptState.Restore(snapshot) : null;
                var args = row["arguments"].ToObject<uint[]>();
                var request = LovePlusLoverFreeTimeRequest.ForDate(args.Last(), date, (int)row["date_type"]);
                Require(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].ToObject<byte[]>()), "525 descriptor " + row);
                var copy = request.CaptureNativeDescriptor(); copy[5] ^= 1;
                Require(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].ToObject<byte[]>()), "Descriptor alias");
                count++;
            }
            foreach (var row in doc["menus"])
            {
                var finished = LovePlusLoverFreeTimeRequest.TryResolveMenuResult((int)row["selected"],
                    (int)row["special"] != 0, (int)row["touch"] != 0, out var result);
                Require(finished == ((int)row["ending"] != 0) && result == (byte)row["end_type"] &&
                    (int)row["state"] == 0, "3b55f4 menu precedence " + row);
            }
            VerifyHomeRequests(doc);
            VerifyClosingCommands();
            VerifyOriginalLoop();
            Debug.Log("LOVEPLUS_LOVER_FREE_TIME_OK: " + count + " mode4 descriptors,96 menu transitions; original t901 wait/input/close/global57; stale callbacks and cancellation");
        }

        private static void VerifyHomeRequests(JObject document)
        {
            foreach (var row in document["home_starts"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                var flags = row["flags"].ToObject<byte[]>();
                Array.Copy(flags, 0, snapshot.flags, 2, 3); snapshot.hunger = -3;
                var inventory = (bool)row["present"] ? LovePlusLoverItemInventory.CreateNew() : null;
                if (inventory != null) foreach (var index in row["owned"].ToObject<int[]>()) inventory.mediaOwned[index] = true;
                var request = LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, LovePlusLoverDateScriptState.Restore(snapshot), inventory);
                Require(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].ToObject<byte[]>()), "Mode7 actual media descriptor " + row);
                Require(request.Mode == 7 && request.AllowsBackgroundInteraction && request.VisibleMenuIds.SequenceEqual(new[] { 5, 6, 7 }), "Mode7 actual UI owners");
                var descriptor = row["descriptor"].ToObject<byte[]>();
                for (var menu = 5; menu <= 7; menu++)
                    Require(request.IsMenuEnabled(menu) == (descriptor[5 + menu] != 0), "Mode7 menu ID must read its original descriptor slot " + menu + ": " + row);
            }
            var home = LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, new LovePlusLoverDateScriptState(), LovePlusLoverItemInventory.CreateNew());
            foreach (var row in document["home_menus"])
            {
                var selected = (int)row["selected"];
                byte result;
                var finished = selected == -1 ? LovePlusLoverFreeTimeRequest.TryResolveMenuResult(-1,
                    (int)row["special"] != 0, (int)row["touch"] != 0, out result) : home.TryResolveMenuResult(selected, out result);
                Require(finished == ((int)row["ending"] != 0) && result == (byte)row["end_type"], "Mode7 original input result " + row);
            }
            try
            {
                LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, new LovePlusLoverDateScriptState(), new LovePlusLoverItemInventory());
                throw new InvalidOperationException("Unknown legacy media collection was silently treated as empty.");
            }
            catch (NotSupportedException) { }
            var owned = LovePlusLoverItemInventory.CreateNew(); owned.mediaOwned[29] = owned.mediaOwned[35] = true;
            var copied = owned.Copy(); copied.mediaOwned[29] = false;
            Require(owned.mediaOwned[29], "Media ownership aliases a transaction copy.");
            var restored = JsonConvert.DeserializeObject<LovePlusLoverItemInventory>(JsonConvert.SerializeObject(owned));
            restored.Validate(); Require(restored.mediaOwned.SequenceEqual(owned.mediaOwned), "Media ownership changed after save restoration.");
        }

        private static void VerifyClosingCommands()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lover_date_closing_native.json"));
            Require(new LovePlusLoverDateScriptState().CarriedPresent == (uint)document["default_present"],
                "Date present constructor sentinel differs");
            foreach (var row in document["present_validity"])
            {
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                Require(Execute(runtime, Call(350, row["arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "350 must test the full unsigned ID, independently of inventory and replay: " + row);
            }
            foreach (var row in document["presents"])
            {
                var date = new LovePlusLoverDateScriptState();
                date.SetCarriedPresent((uint)row["initial"]);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                if ((bool)row["date_present"]) date.Configure(registry, rawScriptReplay: (byte)row["replay"]);
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var result = Execute(new ScenarioRuntime(game, registry),
                    Call((int)row["native"], row["arguments"].ToObject<uint[]>()));
                Require((int)row["native"] == 998 || result == (uint)row["result"], "Date present getter " + row);
                Require(date.CarriedPresent == (uint)row["after"] &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "Date present owner/replay " + row);
                var restored = LovePlusLoverDateScriptState.Restore(JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                    JsonConvert.SerializeObject(date.CaptureSnapshot())));
                Require(restored.CarriedPresent == date.CarriedPresent, "Carried present lost in snapshot");
            }
            var legacy = new LovePlusLoverDateScriptState().CaptureSnapshot();
            legacy.carried_present_484 = null;
            var unavailable = false;
            try { _ = LovePlusLoverDateScriptState.Restore(legacy).CarriedPresent; }
            catch (InvalidOperationException) { unavailable = true; }
            Require(unavailable, "Legacy date invented an absent present");
            foreach (var row in document["cases"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.flags[0] = (byte)row["flag"];
                snapshot.waypoint = (short)row["waypoint"];
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var evaluation = LovePlusLoverDateEvaluationState.Restore(new LovePlusLoverDateEvaluationState.Snapshot
                { points = (int)row["points"], possible_points = (int)row["possible"] });
                var registry = LovePlusNativeCommands.CreateDefault(null);
                date.Configure(registry, (int)row["replay"] == 1);
                evaluation.Configure(registry, (int)row["replay"] != 0);
                var result = Execute(new ScenarioRuntime(new ScenarioGameState(), registry),
                    Call((int)row["native"], row["arguments"].ToObject<uint[]>()));
                Require((int)row["native"] == 165 || result == (uint)row["result"], "Closing native result " + row);
                Require(date.CaptureSnapshot().flags[0] == (byte)row["after_flag"], "Closing flag/replay " + row);
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_CLOSING_OK: " + ((JArray)document["cases"]).Count + " closing calls; " +
                document["presents"].Count() + " carried-present calls; " + document["present_validity"].Count() + " ID validity calls");
        }

        private static void VerifyOriginalLoop()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var scan = LovePlusExternalContentScanner.Scan(string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(root, "build/LovePlusContent/v1") : configured);
            var route = LovePlusScenarioPlayerLoader.LoadRoute(scan, LovePlusScenarioPlayerLoader.LoadCatalog(scan), 0x1403850000000000UL);
            foreach (var menuId in new[] { 6, 7, 8, 9, -1, -2 })
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.invite_to_eat_rest = (short)(menuId == 7 ? 2 : 1);
                snapshot.extra_spots_remaining = (short)(menuId == 9 ? 2 : 1);
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var game = new ScenarioGameState();
                var before = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var showCount = 0; var closeCount = 0;
                using (var session = new LovePlusLoverFreeTimeSession((owner, generation) => showCount++, generation => closeCount++))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: session.CreateAllWaitTicket);
                    session.Configure(commands, date, 0);
                    var runtime = new ScenarioRuntime(game, commands, scriptResolver: route.Scripts);
                    Execute(runtime, Call(525, 4, 0));
                    Require(showCount == 1 && session.Request.Mode == 4 &&
                        JsonConvert.SerializeObject(game.CaptureSnapshot()) == before, "525 fabricated persistent state");
                    var status = runtime.Start(route.ScenarioObject, 0);
                    var ticket = runtime.PendingTicket;
                    Require(status == ScenarioRuntimeStatus.Suspended && ticket == session.CreateAllWaitTicket() && !session.IsComplete(ticket),
                        "Original t901 did not await actual input");
                    Require(!session.SubmitMenu(session.Generation, 0), "Disabled menu was accepted");
                    Require(!session.CompleteClose(session.Generation), "No input yet: close must not finish wait");
                    Require(menuId >= 0 ? session.SubmitMenu(session.Generation, menuId) :
                        session.SubmitBackgroundFeedback(session.Generation, menuId == -2), "Valid host input rejected");
                    Require(!session.IsComplete(ticket) && closeCount == 1, "Wait finished before menu closed");
                    Require(session.CompleteClose(session.Generation) && session.IsComplete(ticket), "Closed menu failed to release wait");
                    status = runtime.Resume(ticket, 0);
                    var expected = menuId == -1 ? 0u : menuId == -2 ? 4u : menuId < 8 ? 1u : 5u;
                    Require(status == ScenarioRuntimeStatus.Completed && game.ReadGlobal(57) == expected && !session.IsActive,
                        "Original t901 result/end sequence " + runtime.Error);
                    Execute(runtime, Call(525, 4, 0));
                    var staleGeneration = session.Generation;
                    var staleTicket = session.CreateAllWaitTicket();
                    Execute(runtime, Call(525, 260, 0));
                    Require(!session.SubmitMenu(staleGeneration, 6) && !session.CompleteClose(staleGeneration) &&
                        !session.IsComplete(staleTicket), "Old menu callback escaped replacement");
                    var nextTicket = session.CreateAllWaitTicket();
                    session.Dispose();
                    Require(!session.IsComplete(nextTicket) && !session.SubmitBackgroundFeedback(session.Generation, false),
                        "Disposed session fabricated completion");
                }
            }
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
