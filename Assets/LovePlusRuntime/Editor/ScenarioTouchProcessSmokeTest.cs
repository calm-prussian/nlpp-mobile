using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class ScenarioTouchProcessSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Process touch regression");
            try
            {
                var sink = host.AddComponent<UnityScenarioTouchSink>();
                var now = 0d;
                var masked = false;
                var model = true;
                var sounds = new System.Collections.Generic.List<uint>();
                var position = Vector2.zero;
                var absentPositions = 0;
                sink.ConfigureProcessInput(() => masked, () => model, () => true, sounds.Add, () => now);
                sink.PointerAccepted += p => position = p;
                sink.PointerAcceptedWithoutModel += () => absentPositions++;
                var rows = JObject.Parse(File.ReadAllText("tools/data/scenario_touch_native.json"))["rows"];
                var checks = 0;
                foreach (var row in rows)
                {
                    //The portrait pointer supplies HID bit0. Bit1 is a
                    //separate original device input, absent from this host.
                    if ((int)row["pressed"] == 2) continue;
                    now = 0;
                    model = (bool)row["model"];
                    masked = (bool)row["masked"];
                    var region = (byte)row["region"];
                    sink.ConfigureHitResolver(_ => region);
                    var ticket = sink.CreateTouchWaitTicket((uint)row["timeout"]);
                    if ((int)row["pressed"] == 1) sink.FeedEditorPointerBegan(new Vector2(25, 40));
                    now = (int)row["elapsed"] / 1000d;
                    var complete = sink.IsComplete(ticket);
                    var expected = (uint)row["status"];
                    Need(complete == (expected != 0) && sink.GetLastTouchStatus() == expected,
                        "Original pointer/mask/timeout result differs: " + row);
                    sink.CancelPendingTouches();
                    checks++;
                }

                now = 0; model = true; masked = false;
                var commands = LovePlusNativeCommands.CreateDefault(null, touch: sink);
                var process = new LovePlusLoverScriptProcessState();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
                Need(Execute(runtime, Call(213)) == 6, "A newly admitted root did not reset touch result6.");
                sounds.Clear();
                Need(runtime.Start(WaitAndRead()) == ScenarioRuntimeStatus.Suspended &&
                    sink.GetLastTouchStatus(runtime) == 0 && sink.HandshakeVisible &&
                    sounds.Count == 1 && sounds[0] == 0x01000354,
                    "Real212 did not reset the actual Process, show its hint and play startup cue.");
                var wait = runtime.PendingTicket;
                masked = true; now += 2;
                sink.FeedEditorPointerBegan(new Vector2(22, 0));
                Need(!sink.IsComplete(wait) && sink.GetLastTouchStatus(runtime) == 0 && !sink.HandshakeVisible,
                    "A camera mask consumed input or expired the suspended budget.");
                masked = false; now += .5;
                Need(!sink.IsComplete(wait) && sink.HandshakeVisible, "Unmasked half-second wait expired early.");
                now += .5;
                Need(sink.IsComplete(wait) && sink.GetLastTouchStatus(runtime) == 5 && !sink.HandshakeVisible,
                    "Unmasked elapsed time did not finish the original budget.");
                Need(runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 5,
                    "Formal212/213 continuation lost the process result.");
                Need(Execute(runtime, Call(213)) == 6, "A later root inherited the last wait's result.");

                now = 10; model = false;
                Need(runtime.Start(WaitAndRead()) == ScenarioRuntimeStatus.Suspended, "Missing-model poll fixture did not suspend.");
                wait = runtime.PendingTicket;
                sink.FeedEditorPointerBegan(new Vector2(25, 40));
                Need(sink.IsComplete(wait) && sink.GetLastTouchStatus(runtime) == 3 && absentPositions > 0 &&
                    sounds[sounds.Count - 1] == 0x0100034f, "Absent-model pointer/cue differs.");
                Need(runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 3,
                    "No-model result did not resume the real script.");
                model = true;
                sink.ConfigureHitResolver(_ => 22);
                Need(runtime.Start(WaitAndRead()) == ScenarioRuntimeStatus.Suspended, "Hand pointer fixture did not suspend.");
                wait = runtime.PendingTicket;
                sink.FeedEditorPointerBegan(new Vector2(25, 40));
                Need(sink.IsComplete(wait) && position == new Vector2(25, 40) &&
                    sounds[sounds.Count - 1] == 0x01000349, "Accepted coordinates or confirmation cue differ.");
                Need(runtime.Resume(wait, 0) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 2,
                    "Hand result lost signed Process storage.");
                Need(runtime.Start(WaitAndRead()) == ScenarioRuntimeStatus.Suspended, "Cancellation fixture did not suspend.");
                var oldWait = runtime.PendingTicket;
                runtime.ReportExternalFailure(new OperationCanceledException("Retire fixture"));
                Need(runtime.Start(WaitAndRead()) == ScenarioRuntimeStatus.Suspended, "Replacement root did not suspend.");
                Need(!sink.IsComplete(oldWait) && sink.HandshakeVisible && sink.GetLastTouchStatus(runtime) == 0,
                    "A retired wait hid or overwrote the replacement root.");
                runtime.ReportExternalFailure(new OperationCanceledException("Complete fixture"));
                var absent = new ScenarioRuntime(new ScenarioGameState(), commands);
                Need(Execute(absent, Call(213)) == 5 && Execute(absent, Call(212, 17)) == 1,
                    "Missing ScriptProcess borrowed a live touch sink.");
                var readOnly = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                Need(Execute(readOnly, Call(213)) == 6, "A process query depended on an unrelated input presenter.");
                Need(Execute(runtime, Call(211)) == 0 && Execute(runtime, Call(211, 2, 6)) == 2 && sink.IconSelector == 0,
                    "Retail211 changed a fake icon or lost argc.");
                Debug.Log("LOVEPLUS_SCENARIO_PROCESS_TOUCH_OK original=" + checks + " mask/cues/HUD/root/retired/absent");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static ScenarioObjectIr WaitAndRead()
        {
            var wait = Call(212, 1000);
            var read = Call(213);
            read.source_offsets = new[] { 10, 11 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 10 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { wait, read },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
