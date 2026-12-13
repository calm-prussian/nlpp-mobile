using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class EventBackgroundSpriteSmokeTest
    {
        [MenuItem("LovePlus/Verify Event Background Sprite Contract")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog(
                "LovePlus", "Event background sprite contract passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_EVENT_BACKGROUND_SPRITE_OK");
        }

        private static void RunAll()
        {
            ValidateRecoveredResourceTable();

            var sink = new RecordingEventBackgroundSpriteSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                null,
                eventBackgroundSprite: sink);
            Require(
                commands.GetImplementationStatus(969) ==
                    NativeCommandImplementationStatus.Verified,
                "startEventBgSprite is verified");
            Require(
                commands.GetImplementationStatus(74) ==
                    NativeCommandImplementationStatus.Verified,
                "endEventBgSprite is verified");
            Require(
                RunCommand(commands, 969, new[] { 12u, 48u }) == 2u,
                "startEventBgSprite returns the number of arguments");
            Require(
                sink.StartCount == 1 && sink.Selector == 48u,
                "startEventBgSprite forwards only the final selector");
            Require(
                RunCommand(commands, 969, Array.Empty<uint>()) == 0u,
                "startEventBgSprite with no argument returns zero without starting");
            Require(
                RunCommand(commands, 969, new[] { 58u }) == 1u &&
                sink.StartCount == 1,
                "startEventBgSprite rejects selectors outside the native table");
            Require(
                RunCommand(commands, 74, new[] { 123u, 456u }) == 2u &&
                RunCommand(commands, 74, Array.Empty<uint>()) == 0u,
                "endEventBgSprite ignores arguments and returns their count");
            Require(sink.EndCount == 2, "endEventBgSprite reaches the sink even with zero arguments");
            RunCommand(commands, 969, new[] { 48u }, processPresent: false);
            RunCommand(commands, 74, Array.Empty<uint>(), processPresent: false);
            Require(sink.StartCount == 1 && sink.EndCount == 2, "No EventBg request without a Process");
        }

        private static void ValidateRecoveredResourceTable()
        {
            Require(
                LovePlusEventBackgroundSpriteData.Entries.Count == 58,
                "native EventBgSprite table has 58 selectors");
            RequireEntry(0, 1, "rgba8_evg_001");
            RequireEntry(12, 49, "rgba8_evg_310");
            RequireEntry(14, 13, "rgba8_evg_101");
            RequireEntry(28, 51, "rgba8_evg_312");
            RequireEntry(32, 27, "rgba8_evg_201");
            RequireEntry(44, 55, "rgba8_evg_316");
            RequireEntry(48, 39, "rgba8_evg_300");
            RequireEntry(49, 40, "rgba8_evg_301");
            RequireEntry(57, 48, "rgba8_evg_309");
            Require(
                LovePlusEventBackgroundSpriteData.Entries
                    .Select(entry => entry.ResourceId)
                    .Distinct()
                    .Count() == 58,
                "every selector maps to a unique 0x14f7 resource");
            Require(
                LovePlusEventBackgroundSpriteData.Entries
                    .Select(entry => entry.Asset)
                    .Distinct()
                    .Count() == 58,
                "every selector maps to a unique TEXI asset");
            Require(
                !LovePlusEventBackgroundSpriteData.TryResolve(58, out _),
                "selector 58 remains outside the native table");
        }

        private static void RequireEntry(
            uint selector,
            int descriptor,
            string asset)
        {
            Require(
                LovePlusEventBackgroundSpriteData.TryResolve(
                    selector,
                    out var entry) &&
                entry.Selector == selector &&
                entry.DescriptorIndex == descriptor &&
                entry.ResourceId == (0x14f70000u | checked((uint)descriptor)) &&
                entry.Asset == asset,
                $"selector {selector} resolves native descriptor {descriptor} ({asset})");
        }

        private static uint RunCommand(
            NativeCommandRegistry commands,
            uint functionId,
            uint[] arguments,
            bool processPresent = true)
        {
            const int sourceOffset = 0x100;
            var result = OperationResult(sourceOffset);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            if (processPresent) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_0000",
                    },
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[]
                        {
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function_id = checked((int)functionId),
                                function = functionId == 969
                                    ? "startEventBgSprite"
                                    : "endEventBgSprite",
                                argument_count = arguments.Length,
                                arguments = arguments
                                    .Select((value, index) => new ScenarioArgument
                                    {
                                        push_index = index,
                                        value = Constant(value),
                                    })
                                    .ToArray(),
                                source_offsets = new[] { sourceOffset },
                            },
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = result,
                            condition_flag = Constant(0),
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = result,
                        },
                    },
                },
            });
            Require(status == ScenarioRuntimeStatus.Completed, "command completes");
            return runtime.ReturnValue;
        }

        private static ScenarioExpression Constant(uint value) =>
            new ScenarioExpression
            {
                kind = "constant",
                value = new JValue(value),
            };

        private static ScenarioExpression OperationResult(int sourceOffset) =>
            new ScenarioExpression
            {
                kind = "operation_result",
                operation = "call_native",
                source_offset = sourceOffset,
            };

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Event background sprite smoke failed: " + label);
            }
        }

        private sealed class RecordingEventBackgroundSpriteSink :
            IScenarioEventBackgroundSpriteSink
        {
            public int StartCount { get; private set; }
            public int EndCount { get; private set; }
            public uint Selector { get; private set; }

            public void StartEventBackgroundSprite(uint selector)
            {
                StartCount++;
                Selector = selector;
            }

            public void EndEventBackgroundSprite()
            {
                EndCount++;
            }
        }
    }
}
