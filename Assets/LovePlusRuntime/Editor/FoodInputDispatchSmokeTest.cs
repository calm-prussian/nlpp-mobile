using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FoodInputDispatchSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/food_input_dispatch_native.json"));
            var count = 0;
            var initial = new Dictionary<uint, uint>
            {
                { LovePlusFoodInputSession.Ready, 7 }, { LovePlusFoodInputSession.HerResult, uint.MaxValue },
                { LovePlusFoodInputSession.FaceResult, 1 }, { LovePlusFoodInputSession.ChoiceResult, 2 },
                { LovePlusFoodInputSession.MeResult, 3 }, { LovePlusFoodInputSession.HandTool, 4 }
            };
            foreach (var row in proof["rows"])
            {
                var sounds = new List<uint>(); var messages = new List<uint[]>();
                using (var owner = new LovePlusFoodInputSession(() => 123456789, sounds.Add,
                    replay: (byte)row["replay"], existingProcessKeys: initial))
                {
                    if ((bool)row["present"])
                    {
                        owner.Execute(533, Array.Empty<uint>());
                        foreach (var pair in initial) owner.Notify(pair.Key, pair.Value);
                    }
                    owner.Message += (type, hash, value) => messages.Add(new[] { type, hash, value });
                    var result = owner.Execute((uint)row["native"], row["arguments"].Select(v => (uint)v).ToArray());
                    var actual = JObject.FromObject(new
                    {
                        result, messages, sounds, values = owner.CaptureValues().ToDictionary(p => p.Key.ToString(), p => p.Value),
                        deadline = owner.Deadline, wait = owner.WaitActive ? 1 : 0, owner = owner.HasOwner
                    });
                    foreach (var field in actual.Properties())
                        if (!JToken.DeepEquals(field.Value, row[field.Name]))
                            throw new InvalidOperationException("Original food dispatcher mismatch: " + field.Name + "\n" + row + "\nactual=" + actual);
                    count++;
                }
            }
            VerifyWait();
            VerifyTaskOwnershipAndArchive();
            VerifyDefaultProcessCommands();
            VerifyTaskHeart();
            Debug.Log("LOVEPLUS_FOOD_INPUT_DISPATCH_OK: " + count + " original dispatcher cases plus readiness, press edge, failure, deadline and release waits.");
        }

        private static void VerifyTaskOwnershipAndArchive()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var recorder = new LovePlusLoverTravelInputRecorder();
            runtime.LoverScriptProcess.BindTravelInputArchive(recorder);
            using var owner = new LovePlusFoodInputSession(() => 0);
            owner.Configure(commands, runtime);
            owner.Execute(533, Array.Empty<uint>());
            owner.Execute(539, new uint[] { 1000 });
            var oldInput = owner.Input;
            owner.Advance(true, true);
            owner.Advance(true, true);
            if (LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(541)) != uint.MaxValue ||
                !recorder.Capture().SequenceEqual(new byte[] { 1 }))
                throw new InvalidOperationException("Travel541 changed its live result or its one-byte record.");
            owner.Execute(535, Array.Empty<uint>());
            owner.Execute(533, Array.Empty<uint>());
            oldInput.AdvanceFromHer(500000000, true, true);
            if (owner.Read(LovePlusFoodInputSession.HerResult) != 0)
                throw new InvalidOperationException("Retired feeding input published to a replacement task.");
            var foreign = new ScenarioRuntime(state, commands) { LoverScriptProcess = runtime.LoverScriptProcess };
            if (foreign.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(535))) !=
                ScenarioRuntimeStatus.Faulted || !owner.HasOwner)
                throw new InvalidOperationException("A foreign VM released the active feeding task.");

            var replayCommands = LovePlusNativeCommands.CreateDefault(null);
            var replayRuntime = new ScenarioRuntime(state, replayCommands) { LoverScriptProcess = new LovePlusLoverScriptProcessState(1) };
            var reader = LovePlusLoverTravelInputRecorder.FromRecordedBytes(recorder.Capture());
            replayRuntime.LoverScriptProcess.BindTravelInputArchive(reader);
            using var replayOwner = new LovePlusFoodInputSession(() => 0);
            replayOwner.Configure(replayCommands, replayRuntime);
            replayOwner.Execute(533, Array.Empty<uint>());
            if (LoverDateScriptSmokeTest.Execute(replayRuntime, LoverDateScriptSmokeTest.Call(541)) != 1 ||
                reader.ReadCursor != 1 || replayOwner.Read(LovePlusFoodInputSession.HerResult) != 0)
                throw new InvalidOperationException("Travel replay invented live input or skipped its recorded byte.");
        }

        private static void VerifyDefaultProcessCommands()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            uint Run(int id, params uint[] args) => LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(id, args));
            if (Run(533) != 0 || Run(539, 500) != 1 || Run(541, 5) != 1 || runtime.FoodInput != null)
                throw new InvalidOperationException("Absent FoodComu produced a placeholder task or input result.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(1);
            var kvs = runtime.ProcessKvs;
            for (var id = 547; id <= 554; id++)
                if (Run(id, 3, 7) != 2 || runtime.FoodInput != null || kvs.Count != 0)
                    throw new InvalidOperationException("An absent feeding task created state or changed the native arity.");
            foreach (var key in new[] { LovePlusFoodInputSession.Ready, LovePlusFoodInputSession.HerResult,
                                      LovePlusFoodInputSession.HandTool })
            {
                kvs.Register(key);
                kvs.Publish(key, 7);
            }
            Run(534);
            if (kvs.Read(LovePlusFoodInputSession.Ready) != 0 || kvs.Read(LovePlusFoodInputSession.HerResult) != 7)
                throw new InvalidOperationException("Process-only534 touched a result or left Ready set.");
            Run(556);
            if (kvs.Read(LovePlusFoodInputSession.HerResult) != 0 || kvs.Read(LovePlusFoodInputSession.HandTool) != 7)
                throw new InvalidOperationException("Process-only556 did not preserve the sixth key.");
            var script = NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(555, 5000));
            script.blocks[0].terminator.value = new ScenarioExpression
                { kind = "operation_result", operation = "call_native", source_offset = 0 };
            if (runtime.Start(script) != ScenarioRuntimeStatus.Suspended ||
                runtime.PendingTicket.Kind != ScenarioTicketKind.Timer || runtime.PendingTicket.Payload > 1000 ||
                runtime.FoodInput?.HasOwner != false || runtime.Resume(runtime.PendingTicket, 42) != ScenarioRuntimeStatus.Completed ||
                runtime.ReturnValue != 1)
                throw new InvalidOperationException("Process-only555 skipped its capped deadline or lost arity.");
        }

        private static void VerifyTaskHeart()
        {
            const uint key = 0xf680c5be;
            using var owner = new LovePlusFoodInputSession(() => 0, existingProcessKeys: new Dictionary<uint, uint> { [key] = 99 });
            var field = typeof(LovePlusFoodInputSession).GetField("taskKvs", BindingFlags.Instance | BindingFlags.NonPublic);
            owner.Execute(533, Array.Empty<uint>());
            var bank = (LovePlusProcessKvs)field.GetValue(owner);
            if (!bank.TryReadPending(key, out var pending) || !pending)
                throw new InvalidOperationException("Food task did not register its private heart slot.");
            owner.Execute(553, new[] { 1u });
            owner.Execute(554, new[] { 1u });
            if (bank.Read(key) != 0 || !bank.TryReadPending(key, out pending) || pending)
                throw new InvalidOperationException("Food task did not clear a changed private heart value.");
            bank.Publish(key, uint.MaxValue);
            owner.Execute(554, new[] { 1u });
            if (bank.Read(key) != uint.MaxValue) throw new InvalidOperationException("Food task reset an unchanged private heart value.");
            bank.Remove(key);
            owner.Execute(553, new[] { 1u });
            if (bank.ContainsKey(key) || owner.Read(LovePlusFoodInputSession.ChoiceResult) != 0)
                throw new InvalidOperationException("Food task created a missing heart slot or a fake selection result.");
            owner.Execute(535, Array.Empty<uint>());
            if (!bank.IsDisposed || field.GetValue(owner) != null)
                throw new InvalidOperationException("Food task left its private heart bank alive.");
        }

        private static void VerifyWait()
        {
            ulong now = 0;
            using (var owner = new LovePlusFoodInputSession(() => now))
            {
                owner.Execute(533, Array.Empty<uint>());
                var ticket = owner.CreateAllWaitTicket();
                if (ticket == null) throw new InvalidOperationException("Food task initialization completed early.");
                for (var frame = 0; frame < 15; frame++)
                    if (owner.Advance(true, false)) throw new InvalidOperationException("Food ready before original16-frame signal.");
                if (!owner.Advance(true, false)) throw new InvalidOperationException("Food readiness signal did not release its waiter.");
                owner.Execute(537, Array.Empty<uint>());
                owner.Execute(539, new uint[] { 2000 });
                owner.Execute(555, new uint[] { 2000 });
                if (owner.CreateAllWaitTicket() == null) throw new InvalidOperationException("Food input completed without input.");
                owner.Advance(true, true);
                now = 499000000;
                if (owner.Advance(true, false)) throw new InvalidOperationException("Food touch accepted before500ms.");
                now = 500000000;
                if (!owner.Advance(true, false) || owner.Read(LovePlusFoodInputSession.HerResult) != 1)
                    throw new InvalidOperationException("A single stable press was not accepted.");
                owner.Execute(556, Array.Empty<uint>());
                owner.Execute(537, Array.Empty<uint>());
                owner.Execute(539, new uint[] { 2000 });
                owner.Notify(LovePlusFoodInputSession.Ready, 1);
                owner.Execute(555, new uint[] { 2000 });
                owner.CreateAllWaitTicket();
                owner.Advance(true, true);
                if (!owner.Advance(true, true) || owner.Read(LovePlusFoodInputSession.HerResult) != uint.MaxValue)
                    throw new InvalidOperationException("Repeated food press was not failure.");
                owner.Execute(535, Array.Empty<uint>());
                owner.Execute(555, new uint[] { 10 });
                if (owner.CreateAllWaitTicket() == null) throw new InvalidOperationException("Absent task skipped active script deadline.");
                now += 10000000;
                if (!owner.Advance(false, false) || owner.Read(LovePlusFoodInputSession.HerResult) != 0)
                    throw new InvalidOperationException("Food deadline fabricated a success or retained released state.");
                owner.Execute(533, Array.Empty<uint>());
                owner.Notify(LovePlusFoodInputSession.Ready, 1);
                owner.Execute(545, Array.Empty<uint>());
                owner.Execute(550, new uint[] { 2000 });
                owner.Execute(555, new uint[] { 2000 });
                owner.CreateAllWaitTicket();
                if (owner.AdvanceTouch(true, true, 0, 0))
                    throw new InvalidOperationException("Food drag succeeded on press before release.");
                if (!owner.AdvanceTouch(false, false, 0, 0) || owner.Read(LovePlusFoodInputSession.MeResult) != 1 ||
                    owner.Read(LovePlusFoodInputSession.ChoiceResult) != 1)
                    throw new InvalidOperationException("Original accepted drop did not deliver both task result keys.");
                owner.Execute(551, Array.Empty<uint>());
                owner.Execute(556, Array.Empty<uint>());
                owner.Notify(LovePlusFoodInputSession.Ready, 1);
                owner.Execute(550, new uint[] { 2000 });
                owner.Execute(555, new uint[] { 2000 });
                owner.CreateAllWaitTicket();
                owner.AdvanceTouch(true, true, 0, 0);
                owner.AdvanceTouch(true, false, 2000, 2000);
                if (owner.AdvanceTouch(false, false, 2000, 2000) || owner.Read(LovePlusFoodInputSession.MeResult) != 0)
                    throw new InvalidOperationException("A missed food drop was incorrectly accepted.");
            }
        }
    }
}
