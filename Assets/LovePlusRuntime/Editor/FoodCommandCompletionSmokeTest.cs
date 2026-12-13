using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText("tools/data/food_command_completion_native.json"));
            foreach (var row in doc["rows"])
            {
                var native = (uint)row["native"];
                if (native > 557) continue;
                var keys = new Dictionary<uint, uint> { { LovePlusFoodInputSession.Ready, (uint)row["ready"] } };
                var results = new[] { 0u, LovePlusFoodInputSession.HerResult, LovePlusFoodInputSession.FaceResult,
                    LovePlusFoodInputSession.ChoiceResult, LovePlusFoodInputSession.MeResult };
                keys[results[(int)row["input_result"]]] = 1;
                var wait = (bool)((int)row["wait"] != 0);
                var sounds = new List<uint>();
                var actual = LovePlusFoodInputSession.EvaluateCommandCompletion(native, (bool)row["present"] ? keys : null,
                    (byte)row["replay"], 1000000, (ulong)(1000000L + (int)row["elapsed"]), ref wait, sounds.Add);
                Require(actual == ((int)row["complete"] != 0) && wait == ((int)row["after_wait"] != 0) &&
                    sounds.SequenceEqual(row["sounds"].Values<uint>()), "Original command completion differs: " + row);
            }
            VerifyScriptSequence(false);
            VerifyScriptSequence(true);
            VerifyManagerWaits();
            Debug.Log("FoodCommandCompletionSmokeTest passed: original completion matrix and direct533/555/564/569 VM waits without synthetic native1.");
        }
        private static ScenarioRuntime Run(NativeCommandRegistry commands, params ScenarioOperation[] operations)
        {
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
            runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            });
            return runtime;
        }
        private static ScenarioOperation Call(uint id, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = args.Length, source_offsets = new[] { offset, offset + 1 },
            arguments = args.Select((v, i) => new ScenarioArgument { push_index = i,
                value = new ScenarioExpression { kind = "constant", value = v } }).ToArray()
        };
        private static void VerifyScriptSequence(bool fromMe)
        {
            ulong now = 0;
            var owner = new LovePlusFoodInputSession(() => now);
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            //Actual t970 order: starttouch ->555 ->endtouch ->query. No native1.
            var runtime = Run(commands, Call(533, 0), Call(fromMe ? 545u : 537u, 2),
                Call(fromMe ? 550u : 539u, 4, 15000), Call(555, 6, 15000),
                Call(fromMe ? 551u : 540u, 8), Call(fromMe ? 552u : 541u, 10));
            Require(ReferenceEquals(runtime.PendingTicket, owner.PendingTicket), "533 did not directly suspend.");
            for (var i = 0; i < 16; i++)
                if (owner.Advance(false, false)) runtime.Resume(runtime.PendingTicket, owner.ResumeValue);
            Require(runtime.PendingTicket?.Label == "food-input-555" && owner.Input != null &&
                (fromMe ? owner.Input.FromMe : owner.Input.FromHer), "555 did not preserve active input before endtouch.");
            var released = owner.AdvanceTouch(true, true, 0, 0);
            Require(!released, "Touch command completed before press judgment.");
            if (fromMe) released = owner.AdvanceTouch(false, false, 0, 0);
            else { now = 500000000; released = owner.Advance(false, false); }
            Require(released, "Actual touch did not complete direct555 wait.");
            runtime.Resume(runtime.PendingTicket, owner.ResumeValue);
            Require(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 1 &&
                !(fromMe ? owner.Input.FromMe : owner.Input.FromHer), "Original endtouch/result sequence failed: " + runtime.Error);
        }
        private static void VerifyManagerWaits()
        {
            var owner = new LovePlusLoverFoodManagerState(LovePlusLoverItemInventory.CreateNew(), 0, _ => { }, _ => { }, () => { });
            var commands = LovePlusNativeCommands.CreateDefault(null); owner.Configure(commands);
            var runtime = Run(commands, Call(564, 0), Call(569, 2, 1), Call(563, 4, 0x5135b61b));
            Require(ReferenceEquals(runtime.PendingTicket, owner.PendingTicket) && owner.State == 3, "564 did not wait for actual resource load.");
            Require(owner.CompleteInitialLoad(owner.PendingTicket), "Resource completion rejected."); runtime.Resume(runtime.PendingTicket, owner.ResumeValue);
            Require(ReferenceEquals(runtime.PendingTicket, owner.PendingTicket) && owner.State == 6, "569 did not wait for actual model presentation.");
            Require(owner.CompleteFoodsetPresentation(owner.PendingTicket), "Presentation completion rejected."); runtime.Resume(runtime.PendingTicket, owner.ResumeValue);
            Require(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 1, "Original569 ->563 ran before resource completion.");
        }
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
