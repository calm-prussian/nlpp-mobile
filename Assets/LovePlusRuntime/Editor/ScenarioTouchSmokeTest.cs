using System;
using System.IO;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ScenarioTouchSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Scenario touch regression");
            try
            {
                var sink = host.AddComponent<UnityScenarioTouchSink>();
                var expired = sink.CreateTouchWaitTicket(0);
                Require(sink.IsComplete(expired) && sink.GetLastTouchStatus() == 5,
                    "Original timeout must return5; zero means still waiting.");
                var rows = JObject.Parse(File.ReadAllText("tools/data/scenario_touch_native.json"))["rows"];
                var count = 0;
                foreach (var row in rows)
                {
                    if ((int)row["pressed"] != 1 || (bool)row["masked"] || (int)row["elapsed"] != 0) continue;
                    var region = (bool)row["model"] ? (byte)row["region"] : (byte)0;
                    sink.ConfigureHitResolver(_ => region);
                    var ticket = sink.CreateTouchWaitTicket(1000);
                    Require(sink.GetLastTouchStatus() == 0 && !sink.IsComplete(ticket), "New touch wait must stay pending.");
                    sink.FeedEditorPointerBegan(new Vector2(25, 40));
                    Require(sink.IsComplete(ticket) && sink.GetLastTouchStatus() == (uint)row["status"],
                        "Native touch hit classification differs: " + row);
                    Require(!sink.IsComplete(ticket), "Completed touch ticket was consumed twice.");
                    count++;
                }
                // First sample wins, even when another pointer arrives before polling.
                sink.ConfigureHitResolver(p => (byte)p.x);
                var first = sink.CreateTouchWaitTicket(1000);
                sink.FeedEditorPointerBegan(new Vector2(22, 0));
                sink.FeedEditorPointerBegan(new Vector2(1, 0));
                Require(sink.IsComplete(first) && sink.GetLastTouchStatus() == 2, "Later pointer replaced first hit.");
                var adapter = new CapturedWait();
                var vm = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, touch: adapter));
                Execute(vm, Call(212)); Require(adapter.Timeout == 1000, "Missing212 timeout must default to1000ms.");
                Require(Execute(vm, Call(212, 1, 4321)) == 2 && adapter.Timeout == 4321,
                    "212 must return arity and use native timeout pop order.");
                Require(Execute(vm, Call(213)) == 2, "213 ignored its touch owner.");
                var absent = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
                Require(Execute(absent, Call(213)) == 5, "Absent213 owner must return5.");
                Debug.Log("LOVEPLUS_SCENARIO_TOUCH_OK cases=" + count + " plus timeout/wait/first-pointer/consume-once");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        private sealed class CapturedWait : IScenarioTouchSink
        {
            public uint Timeout;
            public void SetTouchIcon(uint selector) { }
            public ScenarioAsyncTicket CreateTouchWaitTicket(uint timeout) { Timeout = timeout; return null; }
            public uint GetLastTouchStatus() => 2;
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
