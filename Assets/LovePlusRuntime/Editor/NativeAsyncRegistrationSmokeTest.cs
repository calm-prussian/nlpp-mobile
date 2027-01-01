using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeAsyncRegistrationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/native_async_registration.json")));
            var accepted = new HashSet<uint>(fixture["registered_ids"].Values<uint>());
            for (uint id = 0; id < 65536; id++)
                Require(LovePlusNativeAsyncRegistration.IsRegistered(id) == accepted.Contains(id), "Async predicate differs at " + id);
            foreach (var row in fixture["uint32_bounds"])
                Require(LovePlusNativeAsyncRegistration.IsRegistered((uint)row["native"]) == (bool)row["registered"], "Async uint32 bound changed.");
            foreach (var suspended in new[] { false, true })
                foreach (var row in fixture["hosts"])
                    CheckBoundary(row["ids"].Values<uint>().ToArray(), (bool)row["preserve"], suspended);
            CheckCapacity(fixture);
            CheckNested();
            CheckDebugPause();
            CheckFaultAndRejectedResume();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusOrdinaryDialogueWaitSmokeTest", "RunFromCommandLine");
            ScenarioRuntimeSmokeTest.RunExternalFailureFromCommandLine();
            ScenarioRuntimeSmokeTest.RunAllPresentationBarrierFromCommandLine();
            OrdinaryDialogueByteCacheSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_ASYNC_REGISTRATION_OK 65536 IDs, uint32 bounds, duplicate/capacity, nested calls, immediate/suspended boundaries, failure cleanup");
        }

        private static void CheckBoundary(uint[] ids, bool preserved, bool suspended)
        {
            var commands = new NativeCommandRegistry();
            var snapshots = new List<uint[]>();
            foreach (var id in ids.Distinct()) commands.Register(id, _ => ScenarioCommandResult.Completed());
            var count = 0;
            commands.Register(1, context =>
            {
                snapshots.Add(context.Runtime.RegisteredAsyncCommands.ToArray());
                count++;
                return suspended && count == 1
                    ? ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.AllPresentation))
                    : ScenarioCommandResult.Completed();
            });
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var program = Program(ids.Select(id => Call((int)id)).Concat(new[] { Call(1), Call(1), Call(1) }).ToArray());
            var status = runtime.Start(program);
            if (suspended)
            {
                Require(status == ScenarioRuntimeStatus.Suspended, "Queue boundary did not suspend.");
                Require(runtime.RegisteredAsyncCommands.SequenceEqual(ids), "Suspended list was cleared too early.");
                status = runtime.Resume(runtime.PendingTicket);
            }
            Require(status == ScenarioRuntimeStatus.Completed, "Queue boundary failed: " + runtime.Error);
            Require(snapshots.Count == 3 && snapshots[0].SequenceEqual(ids) &&
                snapshots[1].SequenceEqual(preserved ? ids : Array.Empty<uint>()) &&
                snapshots[2].SequenceEqual(preserved ? ids : Array.Empty<uint>()), "Host +304 continuation differs.");
            runtime.Start(Program(Call(1)));
            Require(snapshots.Last().Length == 0, "A new root inherited async registrations.");
        }

        private static void CheckCapacity(JObject fixture)
        {
            var commands = new NativeCommandRegistry();
            foreach (var id in new uint[] { 50, 51, 516, 517 }) commands.Register(id, _ => ScenarioCommandResult.Completed());
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            var ids = new[] { 516, 517, 50, 51, 50 }.Concat(Enumerable.Repeat(50, 70)).ToArray();
            Require(runtime.Start(Program(ids.Select(id => Call(id)).ToArray())) == ScenarioRuntimeStatus.Completed,
                "Queue capacity execution failed.");
            Require(runtime.RegisteredAsyncCommands.SequenceEqual(fixture["queue"]["full"].Values<uint>()), "Duplicates/capacity changed.");
            var writable = runtime.RegisteredAsyncCommands as IList<uint>;
            var rejected = false;
            try { writable[0] = 999; } catch (NotSupportedException) { rejected = true; }
            Require(rejected && runtime.RegisteredAsyncCommands[0] == 50, "External code can mutate the VM queue.");
        }

        private static void CheckNested()
        {
            var child = Program(Call(50));
            child.route = new ScenarioDispatchRoute { dispatch_route_high = 0x10004900, dispatch_route_low = 0x22000000 };
            var catalog = new ScenarioScriptCatalog().Add(child);
            var commands = new NativeCommandRegistry();
            commands.Register(50, _ => ScenarioCommandResult.Completed());
            commands.Register(6, _ => ScenarioCommandResult.Completed());
            commands.Register(65500, context =>
            {
                Require(context.Runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 6u, 50u }), "A nested frame cleared the scene queue.");
                return ScenarioCommandResult.Completed();
            });
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands, scriptResolver: catalog);
            var nested = new ScenarioOperation { op = "dispatch_token64", target_route_high = 0x10004900,
                target_route_low = 0x22000000, entry_selector = 0, token_hex = "0x1000490022000000" };
            Require(runtime.Start(Program(Call(6), nested, Call(65500))) == ScenarioRuntimeStatus.Completed,
                "Nested registration execution failed: " + runtime.Error);
        }

        private static void CheckFaultAndRejectedResume()
        {
            var commands = new NativeCommandRegistry();
            commands.Register(50, _ => ScenarioCommandResult.Completed());
            commands.Register(5, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Timer)));
            commands.Register(65500, context =>
            {
                Require(context.Runtime.RegisteredAsyncCommands.Count == 0, "A completed ordinary yield retained registrations.");
                return ScenarioCommandResult.Completed();
            });
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            runtime.Start(Program(Call(50), Call(5), Call(65500)));
            var pending = runtime.PendingTicket;
            try { runtime.Resume(new ScenarioAsyncTicket(ScenarioTicketKind.Timer)); }
            catch (InvalidOperationException) { }
            Require(runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 50u, 5u }), "Rejected resume consumed registrations.");
            Require(runtime.Resume(pending) == ScenarioRuntimeStatus.Completed, "Normal continuation failed.");
            runtime.Start(Program(Call(50), Call(5)));
            runtime.ReportExternalFailure(new InvalidOperationException("Retired scene"));
            Require(runtime.RegisteredAsyncCommands.Count == 0 && runtime.PendingTicket == null, "Fault retained async list/ticket.");
        }

        private static void CheckDebugPause()
        {
            var commands = new NativeCommandRegistry();
            commands.Register(50, _ => ScenarioCommandResult.Completed());
            commands.Register(6, _ => ScenarioCommandResult.Completed());
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            runtime.Debugger.AddNativeBreakpoint(6);
            Require(runtime.Start(Program(Call(50), Call(6))) == ScenarioRuntimeStatus.DebugPaused &&
                runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 50u }), "Debug pause changed async registrations.");
            Require(runtime.ResumeDebug() == ScenarioRuntimeStatus.Completed &&
                runtime.RegisteredAsyncCommands.SequenceEqual(new[] { 50u, 6u }), "Debug continuation started a new async slice.");
        }

        internal static ScenarioOperation Call(int id) => new ScenarioOperation
        { op = "call_native", function_id = id, argument_count = 0, arguments = Array.Empty<ScenarioArgument>() };
        internal static ScenarioObjectIr Program(params ScenarioOperation[] operations)
        {
            for (var index = 0; index < operations.Length; index++) operations[index].source_offsets = new[] { index };
            var zero = new ScenarioExpression { kind = "constant", value = 0 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = zero, condition_flag = zero },
                    terminator = new ScenarioTerminator { op = "return", value = zero } } }
            };
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
