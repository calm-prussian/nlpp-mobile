using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LovePlusPhotoExhibitionTaskSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var child = NativeAsyncRegistrationSmokeTest.Program(Call(931, 22, 85));
            child.route = new ScenarioDispatchRoute { dispatch_route_high = 0x10005700, dispatch_route_low = 0 };
            var resolver = new ScenarioScriptCatalog().Add(child);
            var childCall = new ScenarioOperation
            {
                op = "dispatch_token64", target_route_high = 0x10005700, target_route_low = 0,
                entry_selector = 0, token_hex = "0x1000570000000000"
            };
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var state = new ScenarioGameState();
                var process = new LovePlusLoverScriptProcessState(replay);
                var runtime = new ScenarioRuntime(state, commands, scriptResolver: resolver)
                {
                    LoverScriptProcess = process,
                    RejectGenericPortableCommands = true
                };
                var rng = state.CaptureRandomState();
                LovePlusPhotoExhibitionTask first = null;
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var command = context.Operation.function_id;
                    Require(!result.IsSuspended && result.ReturnValue == (uint)context.Arguments.Count,
                        "Exhibition command changed the original argument count or waited.");
                    if (command == 931)
                    {
                        first ??= process.CurrentPhotoExhibition;
                        Require(first != null && ReferenceEquals(first, process.CurrentPhotoExhibition),
                            "Duplicate start replaced or skipped the Process's exhibition task.");
                    }
                    if (command == 1)
                    {
                        Require(runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 931, 931 }) &&
                            ReferenceEquals(first, process.CurrentPhotoExhibition),
                            "Native1 changed the two registrations or retired their live task.");
                    }
                    if (command == 940)
                    {
                        Require(runtime.RegisteredAsyncCommands.Count == 0 &&
                            process.CurrentPhotoExhibition == null && first?.IsRetired == true,
                            "End left a registered 940 or an owned exhibition task.");
                    }
                };
                var program = NativeAsyncRegistrationSmokeTest.Program(
                    Call(931), childCall, Call(1), Call(940, 19), Call(940));
                Require(runtime.Start(program) == ScenarioRuntimeStatus.Completed &&
                    state.CaptureRandomState().SequenceEqual(rng), "The script did not finish before any UI work.");
            }

            var absent = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
            Require(Execute(absent, Call(931, 7)) == 1 && Execute(absent, Call(940, 7, 8)) == 2,
                "The missing Process boundary changed the arity.");

            var live = new LovePlusLoverScriptProcessState();
            var terminating = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = live };
            LovePlusPhotoExhibitionTask rootTask = null;
            terminating.NativeCommandExecuted += (context, _) =>
            {
                if (context.Operation.function_id == 931) rootTask = live.CurrentPhotoExhibition;
            };
            Require(terminating.Start(NativeAsyncRegistrationSmokeTest.Program(Call(931))) == ScenarioRuntimeStatus.Completed &&
                rootTask?.IsRetired == true && live.CurrentPhotoExhibition == null, "Root teardown retained its exhibition task.");
            commands.Register(65000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Timer)));
            Require(terminating.Start(NativeAsyncRegistrationSmokeTest.Program(Call(931), Call(65000))) == ScenarioRuntimeStatus.Suspended,
                "The cancellation fixture did not reach its independent task.");
            terminating.ReportExternalFailure(new OperationCanceledException("Exhibition QA retirement"));
            Require(rootTask?.IsRetired == true && live.CurrentPhotoExhibition == null,
                "Fault teardown retained its exhibition task.");
            var parent = new GameObject("Photo exhibition script lifetime QA");
            var active = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = live };
            var driver = parent.AddComponent<ScenarioRuntimeDriver>();
            driver.Initialize(active);
            try
            {
                Require(driver.StartScenario(NativeAsyncRegistrationSmokeTest.Program(Call(931), Call(65000))) ==
                    ScenarioRuntimeStatus.Suspended, "Driver retirement fixture did not admit its task.");
                var attached = live.CurrentPhotoExhibition;
                // Edit-mode destruction does not run a play-mode MonoBehaviour's OnDestroy.
                driver.SendMessage("OnDestroy", SendMessageOptions.RequireReceiver);
                Require(attached?.IsRetired == true && live.CurrentPhotoExhibition == null,
                    "The presentation driver's destruction callback retained its exhibition task.");
            }
            finally { if (parent != null) UnityEngine.Object.DestroyImmediate(parent); }
            CheckFormalScript(commands);
            Debug.Log("LOVEPLUS_PHOTO_EXHIBITION_SLOT_OK arity, four replay bytes, nested duplicate-start identity, immediate native1, explicit/final/fault/driver retirement, formal p936/129");
        }

        private static void CheckFormalScript(NativeCommandRegistry commands)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT") ??
                Path.Combine(root, "build", "LovePlusContentFull", "v1");
            var original = Path.Combine(root, "extracted", "partition0", "romfs", "script", "bin", "script", "p936.sbin2");
            var executable = Path.Combine(content, "scenarios", "script", "p936.scenario.json.gz");
            using var sha = SHA256.Create();
            using (var file = File.OpenRead(original))
                Require(BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant() ==
                    "17448f6f8cadf87494b18b5942666d45ab02a7c00077eb4617bd62e3d668b539",
                    "The locked retail photo exhibition script changed.");

            using var compressed = File.OpenRead(executable);
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var text = new StreamReader(gzip);
            var script = ScenarioIrDocument.FromJson(text.ReadToEnd()).RequireObject(129);
            Require(script.route.Key == 0x1003a803e8000000ul, "The original p936/129 route changed.");
            var block = script.blocks.Single(value => value.offset == 0x48);
            var operations = block.operations.Where(value => value.source_offsets[0] >= 0x150 &&
                value.source_offsets[0] < 0x180).ToArray();
            Require(operations.Select(value => value.source_offsets[0]).SequenceEqual(new[] { 0x156, 0x166, 0x176 }) &&
                operations.Select(value => value.function_id).SequenceEqual(new long[] { 931, 1, 940 }) &&
                operations.All(value => value.argument_count == 0),
                "The exported p936/129 IR differs from the original photo command span.");
            // Run the retail photo span after p087 returns and before the following fade.
            block.operations = operations;
            script.blocks = new[] { block };

            var state = new ScenarioGameState();
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(state, commands)
            {
                LoverScriptProcess = process,
                RejectGenericPortableCommands = true
            };
            var rng = state.CaptureRandomState();
            var executed = new List<long>();
            LovePlusPhotoExhibitionTask task = null;
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var id = context.Operation.function_id;
                executed.Add(id);
                Require(!result.IsSuspended && result.ReturnValue == 0, "Formal photo command changed arity or suspended.");
                switch (id)
                {
                    case 931:
                        task = process.CurrentPhotoExhibition;
                        Require(task != null, "Native931 did not create a real Process-owned task.");
                        break;
                    case 1:
                        Require(ReferenceEquals(process.CurrentPhotoExhibition, task) &&
                            runtime.RegisteredAsyncCommands.SequenceEqual(new uint[] { 931 }),
                            "Native1 used a different wait/owner for the formal photo route.");
                        break;
                    case 940:
                        Require(process.CurrentPhotoExhibition == null && task?.IsRetired == true,
                            "Native940 failed to retire the task before the script returned.");
                        break;
                }
            };
            Require(runtime.Start(script, 0) == ScenarioRuntimeStatus.Completed &&
                executed.SequenceEqual(new long[] { 931, 1, 940 }) && state.CaptureRandomState().SequenceEqual(rng),
                "The isolated p936/129 photo span did not complete in order without consuming shared RNG.");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
