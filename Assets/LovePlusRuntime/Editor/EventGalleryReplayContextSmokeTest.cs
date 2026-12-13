using System;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class EventGalleryReplayContextSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var catalog = LovePlusEventGalleryCatalog.LoadResource();
            var entry = catalog.AllEntries.Single(row => row.Id == "memory:1:66");
            var state = LovePlusEventGalleryReplayContext.CreateState(entry);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            LovePlusEventGalleryReplayContext.ConfigureCommands(registry, entry);
            Require(Run(state, registry, 3) == 1, "replay query is boolean");
            Require(Run(state, registry, 90) == uint.MaxValue, "memory has no partner");
            Require(Run(state, registry, 91, 1) == 1, "Rinko type B is original type 1");
            Require(Run(state, registry, 92, 1) == 2, "Rinko type B script number");
            Run(state, registry, 76, 1, entry.UnlockHistoryId);
            Require(state.SnapshotBitFlags().Count == 0, "gallery suppresses history writes");
            foreach (var function in new uint[] { 73, 81, 84 })
            {
                var called = false;
                registry.Register(function, context =>
                {
                    called = true;
                    context.GameState.WriteBitFlag(0x94000001, 1);
                    return ScenarioCommandResult.Completed();
                }, replace: true);
                LovePlusEventGalleryReplayContext.ConfigureCommands(registry, entry);
                Run(state, registry, checked((int)function), 1, 0);
                Require(!called && state.SnapshotBitFlags().Count == 0,
                    "gallery overrides live-state command " + function);
            }
            const uint byteFlag = 0x01000001;
            Run(state, registry, 78, 5, byteFlag);
            Require(Run(state, registry, 79, byteFlag) == 5, "gallery allows byte set and read");
            Run(state, registry, 80, 3, byteFlag);
            Require(Run(state, registry, 79, byteFlag) == 5, "gallery suppresses byte addition");
            var mini = catalog.AllEntries.Single(row => row.Id == "minidrama:2:1");
            var miniState = LovePlusEventGalleryReplayContext.CreateState(mini);
            LovePlusEventGalleryReplayContext.ConfigureCommands(registry, mini);
            Require(Run(miniState, registry, 90) == 2, "mini drama chooses its heroine partner");
            Require(miniState.SnapshotBitFlags().Count == 0, "fresh context has no other save flags");
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var firstDate = catalog.AllEntries.Single(row => row.Id == $"memory:{girl}:76");
                var firstDateState = LovePlusEventGalleryReplayContext.CreateState(firstDate);
                var before = firstDateState.SnapshotNativeValues().OrderBy(pair => pair.Key).ToArray();
                LovePlusEventGalleryReplayContext.ConfigureCommands(registry, firstDate);
                var map = new uint[] { 304, 101, 3 }[girl];
                Require(Run(firstDateState, registry, 1046, map) == 1 &&
                    Run(firstDateState, registry, 1046, 7, map) == 2 &&
                    Run(firstDateState, registry, 1180) == 0 &&
                    Run(firstDateState, registry, 1180, 7, 9) == 2 &&
                    firstDateState.SnapshotNativeValues().OrderBy(pair => pair.Key).SequenceEqual(before),
                    "First date gallery wrote state or lost the original arity");
            }
            Debug.Log("LOVEPLUS_EVENT_GALLERY_REPLAY_CONTEXT_OK");
        }

        private static uint Run(ScenarioGameState state, NativeCommandRegistry registry, int function, params uint[] args)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            var runtime = new ScenarioRuntime(state, registry);
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main",
                    operations = new[] { new ScenarioOperation
                    {
                        op = "call_native", function_id = function, argument_count = args.Length,
                        source_offsets = new[] { 0, 1 },
                        arguments = args.Select((value, index) => new ScenarioArgument
                        {
                            push_index = index, value = new ScenarioExpression { kind = "constant", value = value }
                        }).ToArray()
                    } },
                    state_out = new ScenarioBlockState { accumulator = result,
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            });
            Require(status == ScenarioRuntimeStatus.Completed, "native command " + function + ": " + runtime.Error);
            return runtime.ReturnValue;
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
