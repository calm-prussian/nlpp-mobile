using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class EventSpriteSmokeTest
    {
        [MenuItem("LovePlus/Verify Event Sprite Contract")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Event sprite contract passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_EVENT_SPRITE_OK");
        }

        private static void RunAll()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                "LovePlusDemo/Runtime/unity_event_sprites_v1");
            Require(asset != null, "event sprite Unity resource is staged");

            var document = LovePlusEventSpriteDocument.FromJson(asset.text);
            Require(
                document.storage_width == 512 &&
                document.storage_height == 512 &&
                document.content_width == 384 &&
                document.content_height == 512,
                "event sprite TEXI storage padding is preserved in the runtime contract");
            Require(
                document.TryResolve(0x53u, 2u, out var resolution),
                "selector 0x53 girl 2 resolves");
            Require(
                resolution.ResourceId == 0x00070002u &&
                resolution.Asset == "a000_104a.png" &&
                resolution.ContentPath ==
                    "event_sprites/source_png/Package_00006/a000_104a.png",
                "selector 0x53 girl 2 maps to a000_104a");
            Require(
                LovePlusEventSpriteDocument.MaskIndexForMonth(4) == 0u &&
                LovePlusEventSpriteDocument.MaskIndexForMonth(7) == 1u &&
                LovePlusEventSpriteDocument.MaskIndexForMonth(10) == 2u &&
                LovePlusEventSpriteDocument.MaskIndexForMonth(1) == 3u &&
                LovePlusEventSpriteDocument.MaskIndexForMonth(13) == 4u,
                "calendar month maps to the original seasonal mask index");
            Require(
                document.TryResolve(0x800u, 0u, 1u, -1, out var fallback) &&
                fallback.Variant == 2 &&
                fallback.Asset == "t611_210_10.png",
                "negative variant uses the native unsigned fallback");

            var sink = new RecordingEventSpriteSink(document);
            var background = new RecordingBackgroundVisibilitySink();
            var commands = LovePlusNativeCommands.CreateDefault(
                null,
                background: background,
                eventSprite: sink);
            Require(
                commands.GetImplementationStatus(69) ==
                    NativeCommandImplementationStatus.Verified,
                "startEventSprite is verified");
            Require(
                commands.GetImplementationStatus(70) ==
                    NativeCommandImplementationStatus.Verified,
                "endEventSprite is verified");

            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            BindPresentationProcess(runtime);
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
                                function_id = 69,
                                function = "startEventSprite",
                                argument_count = 2,
                                arguments = new[]
                                {
                                    Argument(0, 0x53u),
                                    Argument(1, 2u),
                                },
                                source_offsets = new[] { 0x344 },
                            },
                            new ScenarioOperation
                            {
                                op = "call_native",
                                function_id = 70,
                                function = "endEventSprite",
                                argument_count = 0,
                                arguments = Array.Empty<ScenarioArgument>(),
                                source_offsets = new[] { 0x350 },
                            },
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = OperationResult(0x350),
                            condition_flag = Constant(0),
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = OperationResult(0x350),
                        },
                    },
                },
            });
            Require(
                status == ScenarioRuntimeStatus.Completed,
                "event sprite scriptlet completes");
            Require(
                runtime.ReturnValue == 0u,
                "endEventSprite returns the original argument count");
            Require(
                sink.StartCount == 1 &&
                sink.EndCount == 1 &&
                sink.Selector == 0x53u &&
                sink.Girl == 2u &&
                sink.DisplayEnabled &&
                sink.Resolution.Asset == "a000_104a.png",
                "native 69 dispatches the original lookup");
            Require(
                background.Visibility.Count == 2 &&
                !background.Visibility[0] &&
                background.Visibility[1],
                "start hides and end restores the background");

            var startCount = sink.StartCount;
            var visibilityCount = background.Visibility.Count;
            Require(
                RunCommand(commands, 69, Array.Empty<uint>()) == 0u &&
                RunCommand(commands, 69, new[] { 0x53u }) == 1u &&
                RunCommand(commands, 69, new[] { 0x53u, 2u }, processPresent: false) == 2u &&
                RunCommand(commands, 70, new[] { 15u }, processPresent: false) == 1u &&
                sink.StartCount == startCount &&
                background.Visibility.Count == visibilityCount,
                "CG wrappers return arity and skip presentation without their original Process/input");
            Require(
                RunCommand(commands, 69, new[] { 0xDEADu, 0u, 0x53u, 2u }) == 4u &&
                sink.StartCount == startCount + 1 &&
                !sink.DisplayEnabled &&
                sink.MaskIndex == 1u && sink.Variant == 0 &&
                sink.ObservationCount == 2 &&
                !background.Visibility[background.Visibility.Count - 1],
                "startEventSprite uses final pushes, captured summer, and the effective sentinel hair family");
            Require(
                RunCommand(commands, 70, new[] { 1u, 2u }) == 2u &&
                sink.EndCount == 2 &&
                background.Visibility[background.Visibility.Count - 1],
                "endEventSprite ignores arguments and restores the background");
        }

        private static uint RunCommand(
            NativeCommandRegistry commands,
            uint functionId,
            uint[] arguments,
            bool processPresent = true)
        {
            const int sourceOffset = 0x100;
            var expression = OperationResult(sourceOffset);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
            if (processPresent) BindPresentationProcess(runtime);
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
                                function = functionId == 69
                                    ? "startEventSprite"
                                    : "endEventSprite",
                                argument_count = arguments.Length,
                                arguments = arguments
                                    .Select((value, index) => Argument(index, value))
                                    .ToArray(),
                                source_offsets = new[] { sourceOffset },
                            },
                        },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = expression,
                            condition_flag = Constant(0),
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = expression,
                        },
                    },
                },
            });
            Require(status == ScenarioRuntimeStatus.Completed, "single command completes");
            return runtime.ReturnValue;
        }

        private static void BindPresentationProcess(ScenarioRuntime runtime)
        {
            runtime.BindScriptClock(new DateTime(2014, 7, 9));
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs());
            LovePlusEventSpriteCommands.Bind(runtime, _ => new LovePlusCoordinateAppearance { Hair = -1 });
        }

        private static ScenarioArgument Argument(int pushIndex, uint value) =>
            new ScenarioArgument
            {
                push_index = pushIndex,
                value = Constant(value),
            };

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
                throw new InvalidOperationException("Event sprite smoke failed: " + label);
            }
        }

        private sealed class RecordingEventSpriteSink : IScenarioNativeEventSpriteSink
        {
            private readonly LovePlusEventSpriteDocument document;

            public RecordingEventSpriteSink(LovePlusEventSpriteDocument document)
            {
                this.document = document;
            }

            public uint EventSpriteMaskIndex => 0;
            public int EventSpriteVariant => 1;
            public int StartCount { get; private set; }
            public int EndCount { get; private set; }
            public uint Selector { get; private set; }
            public uint Girl { get; private set; }
            public bool DisplayEnabled { get; private set; }
            public uint MaskIndex { get; private set; }
            public int Variant { get; private set; }
            public int ObservationCount { get; private set; }
            public LovePlusEventSpriteResolution Resolution { get; private set; }

            public void StartEventSprite(uint selector, uint girl, bool displayEnabled) =>
                StartEventSprite(selector, girl, EventSpriteMaskIndex, EventSpriteVariant, displayEnabled);

            public void StartEventSprite(uint selector, uint girl, uint maskIndex, int variant, bool displayEnabled)
            {
                StartCount++;
                Selector = selector;
                Girl = girl;
                MaskIndex = maskIndex;
                Variant = variant;
                DisplayEnabled = displayEnabled;
                Require(document.TryResolve(selector, girl, maskIndex, variant, out var resolution),
                    "recording sink resolves native event sprite");
                Resolution = resolution;
            }

            public void EndEventSprite() => EndCount++;

            public void StartNativeEventSprite(object process, uint selector, uint girl, uint maskIndex, int variant, bool display) =>
                StartEventSprite(selector, girl, maskIndex, variant, display);

            public void EndNativeEventSprite(object process) => EndEventSprite();

            public void ObserveNativeEventSprite(uint selector, uint girl, uint maskIndex, int variant) => ObservationCount++;

            public bool IsNativeEventSpriteBusy(object process, uint command) => false;
        }

        private sealed class RecordingBackgroundVisibilitySink :
            IScenarioBackgroundSink,
            IScenarioBackgroundVisibilitySink
        {
            public System.Collections.Generic.List<bool> Visibility { get; } =
                new System.Collections.Generic.List<bool>();

            public void SetBackground(
                uint selector,
                uint optionMask0,
                uint optionMask1)
            {
            }

            public void SetBackgroundVisible(bool visible)
            {
                Visibility.Add(visible);
            }
        }
    }
}
