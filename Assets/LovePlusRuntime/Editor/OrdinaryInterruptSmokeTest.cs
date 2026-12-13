using System;
using System.IO;
using System.Linq;
using System.Globalization;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinaryInterruptSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/ordinary_interrupt_native.json"));
            foreach (var row in data["rows"])
            {
                var token = ulong.Parse((string)row["token"], NumberStyles.HexNumber);
                Require(LovePlusOrdinaryInterruptRules.Prohibited(token) == (bool)row["prohibited"], "Original script restriction differs: " + row);
            }
            foreach (var row in data["commands"])
            {
                if ((int)row["native"] != 1164) continue;
                var process = new LovePlusLoverScriptProcessState();
                var commands = LovePlusNativeCommands.CreateDefault(null);
                process.Configure(commands);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                Execute(vm, Call(1164, (uint)row["initial"]));
                var args = row["arguments"].ToObject<uint[]>();
                Execute(vm, Call(1164, args));
                Require(process.RepeatInterrupt == ((int)row["repeat"] != 0), "Native1164 arity differs.");
            }
            var once = new LovePlusLoverScriptProcessState(); once.ConsumeInterrupt();
            Require(once.InterruptConsumed, "First interruption must consume the background opportunity.");
            once.SetBackground(100, 100); Require(!once.InterruptConsumed, "Background failed to reset interruption.");
            ScenarioRuntimeSmokeTest.RunNativeScriptCallFromCommandLine();
            OrdinarySkinshipSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_ORDINARY_INTERRUPT_OK restrictions=" + data["rows"].Count());
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
