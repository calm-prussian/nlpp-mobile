using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverReceiveCommandSmokeTest
    {
        public static int Verify()
        {
            var count = 0;
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_receive_command_native.json"))["rows"])
            {
                var state = new ScenarioGameState();
                new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
                new LovePlusLoverSpecialItemState(state).InitializeNewSave();
                var inventory = LovePlusLoverItemInventory.CreateNew();
                var commands = new NativeCommandRegistry(); LovePlusLoverItemSession.Register(commands);
                var runtime = new ScenarioRuntime(state, commands);
                LovePlusLoverItemSession.AttachForDate(runtime, inventory,
                    LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026,11,1,18,0,0)), (int)row["replay"] != 0);
                var actual = LoverDateScriptSmokeTest.Execute(runtime,
                    LoverDateScriptSmokeTest.Call(352, (uint)row["item"], (uint)row["girl"]));
                Need(actual == (uint)row["result"], "352 original VM arity result differs.");
                Need(inventory.ReadDateAccessoryOwnership((int)row["item"]) == ((int)row["owned"] != 0),
                    "352 treated girl as category or wrote in replay.");
                count++;
            }
            foreach (var row in JObject.Parse(File.ReadAllText("tools/data/lover_receive_command_native.json"))["thresholds"])
            {
                var number = (int)row["count"];
                if (number == 0) continue; //No acquisition can produce an empty bank.
                var state = new ScenarioGameState();
                new LovePlusLoverReceivedGiftState(state).InitializeNewSave();
                var special = new LovePlusLoverSpecialItemState(state); special.InitializeNewSave();
                if ((int)row["already"] != 0) special.Acquire(46);
                var inventory = LovePlusLoverItemInventory.CreateNew();
                for (var i = 0; i < number - 1; i++) inventory.specialAccessoryOwned[i] = true;
                var registry = new NativeCommandRegistry(); LovePlusLoverItemSession.Register(registry);
                var runtime = new ScenarioRuntime(state, registry);
                LovePlusLoverItemSession.AttachForDate(runtime, inventory,
                    LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026,11,1,18,0,0)));
                LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(352, (uint)(number - 1), 0));
                Need(special.TryOwns(46, out var owned) && owned == ((int)row["owned"] != 0),
                    "4bbdd4 received-gift collection unlock differs.");
                count++;
            }
            Debug.Log("LOVER_RECEIVE_COMMAND_PASS " + count);
            return count;
        }
        private static void Need(bool value,string message) { if (!value) throw new InvalidOperationException(message); }
        public static void RunFromCommandLine() => Verify();
    }
}
