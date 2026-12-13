using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class CallingDateFreeTimeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            Debug.Log("LOVEPLUS_CALLING_DATE_FREE_TIME_OK: " + Verify(Directory.GetCurrentDirectory()));
        }

        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/calling_date_free_time_native.json")));
            var count = 0;
            foreach (var row in document["starts"])
            {
                var girl = row["arguments"].Last.Value<uint>();
                var hunger = (bool)row["present"] ? (short)row["hunger"] : (short)0;
                var request = LovePlusLoverFreeTimeRequest.ForCallingDate(girl, hunger);
                Require(request.CaptureNativeDescriptor().SequenceEqual(row["descriptor"].ToObject<byte[]>()), "Calling Date descriptor " + row);
                Require(request.Mode == 11 && request.AllowsBackgroundInteraction && request.EnabledMenuIds.Count == 0, "Calling Date input permissions");
                count++;
            }
            foreach (var row in document["menus"])
            {
                var finished = LovePlusLoverFreeTimeRequest.TryResolveMenuResult((int)row["selected"],
                    (int)row["special"] != 0, (int)row["touch"] != 0, out var result);
                Require(finished == ((int)row["ending"] != 0) && result == (byte)row["end_type"], "Calling Date original feedback priority " + row);
                count++;
            }
            foreach (var row in document["background_starts"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.flags[20] = (byte)((int)row["flag4"] ^ 1);
                var date = LovePlusLoverDateScriptState.Restore(snapshot);
                var mode = (int)row["mode"];
                var request = mode == 11 ? LovePlusLoverFreeTimeRequest.ForCallingDate(0, 0) : mode == 7
                    ? LovePlusLoverFreeTimeRequest.ForPlayerRoom(0, date, LovePlusLoverItemInventory.CreateNew())
                    : LovePlusLoverFreeTimeRequest.ForDate(0, date, 0);
                Require((int)row["phase"] == 4 && row["calls"].Any(call => (int)call[0] == 0x458214 && (int)call[1] == 13)
                    && request.AllowsBackgroundInteraction, "Original normal feedback must remain available without special permission");
                Require(request.AllowsSpecialInteraction == (mode == 4 && (int)row["flag4"] != 0), "Special permission was confused with normal background input");
                count++;
            }
            var shows = 0; var closes = 0; var hungerReads = 0;
            using (var session = new LovePlusLoverFreeTimeSession((s, g) => shows++, g => closes++))
            {
                var registry = LovePlusNativeCommands.CreateDefault(null);
                session.ConfigureCallingDate(registry, () => { hungerReads++; return -3; });
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, registry);
                Execute(runtime, Call(525, 11u, 2u));
                var ticket = session.CreateAllWaitTicket(); var generation = session.Generation;
                Require(shows == 1 && hungerReads == 1 && session.Request.Girl == 2 && session.Request.Hunger == -3,
                    "Calling Date must read its real getter at startup");
                Require(ticket != null && !session.IsComplete(ticket), "Calling Date must await actual input");
                Require(!session.SubmitMenu(generation, 6) && !session.SubmitBackgroundFeedback(generation, true),
                    "Calling Date cannot offer Date menu or special interaction");
                Require(session.SubmitBackgroundFeedback(generation, false) && closes == 1 && !session.IsComplete(ticket),
                    "Calling Date feedback must await close");
                Require(session.CompleteClose(generation) && session.IsComplete(ticket), "Calling Date close must release wait");
                Require(Execute(runtime, Call(530)) == 11 && Execute(runtime, Call(532)) == 0,
                    "Calling Date query must expose original mode/result");
                Execute(runtime, Call(531));
                Require(!session.IsActive && !session.SubmitBackgroundFeedback(generation, false), "Released callback must expire");
                Execute(runtime, Call(525, 11u, 1u));
                Require(!session.CompleteClose(generation), "Previous generation cannot close new task");
                session.End();
                Require(!session.IsActive && game.CaptureSnapshot().native_values.Length == 0,
                    "Cancellation must not manufacture persisted result keys");
            }
            return count;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
