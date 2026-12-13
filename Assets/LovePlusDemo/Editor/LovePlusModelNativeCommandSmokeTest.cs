using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusModelNativeCommandSmokeTest
    {
        private sealed class RecordingFashionSink : IScenarioFashionSink
        {
            public uint ClothSelector;
            public uint ClothVariant;
            public uint HairFieldOne;
            public uint HairFieldTwo;
            public uint SuntanMode;
            public uint SuntanStrength;
            public int CommitCount;
            public uint CommittedGirlAxis;

            public void SetCloth(uint selector, uint variant, uint girlAxis)
            {
                ClothSelector = selector;
                ClothVariant = variant;
            }

            public void Commit(uint girlAxis)
            {
                CommitCount++;
                CommittedGirlAxis = girlAxis;
            }
            public void AddItem(uint selector, uint girlAxis) { }
            public void RemoveItem(uint selector, uint girlAxis) { }
            public void ClearItems(uint girlAxis) { }

            public void SetHair(uint? fieldOne, uint? fieldTwo, uint girlAxis)
            {
                HairFieldOne = fieldOne ?? uint.MaxValue;
                HairFieldTwo = fieldTwo ?? uint.MaxValue;
            }

            public void SetHairColor(
                uint value0,
                uint value1,
                uint value2,
                uint girlAxis) { }

            public void SetSuntan(uint mode, uint? strength, uint girlAxis)
            {
                SuntanMode = mode;
                SuntanStrength = strength ?? uint.MaxValue;
            }

            public void Coordinate(uint context, uint girlAxis) { }
            public void SetLockMode(uint mode, uint girlAxis) { }
            public void SetMp3Equip(uint equip, uint girlAxis) { }
            public void SetCoatEquip(uint equip, uint girlAxis) { }
            public void SetOuterEquip(uint equip, uint girlAxis) { }
            public void InitializePresentBox(bool visible, uint girlAxis) { }
            public void SetPresentBoxVisible(bool visible, uint girlAxis) { }
        }

        [MenuItem("LovePlus/Demo/Run Model Native Command Smoke Test")]
        public static void Run()
        {
            var root = new GameObject("LovePlus model native command smoke");
            try
            {
                var presentation = root.AddComponent<UnityScenarioPresentationSink>();
                var fashion = new RecordingFashionSink();
                var visibility = new List<bool>();
                var motions = new List<(uint Selector, uint[] Arguments)>();
                var regions = new List<(ScenarioMotionRegion Region, uint[] Arguments)>();
                presentation.CharacterVisibleRequested +=
                    (visible, _) => visibility.Add(visible);
                presentation.MotionCommandRequested +=
                    (selector, _, arguments) =>
                        motions.Add((selector, arguments.ToArray()));
                presentation.MotionQueueRequested += (selector, arguments) => motions.Add((selector, arguments.ToArray()));
                presentation.MotionRegionControlRequested +=
                    (region, arguments) =>
                        regions.Add((region, arguments.ToArray()));

                var commands = LovePlusNativeCommands.CreateDefault(
                    presentation,
                    fashion: fashion);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var status = runtime.Start(new ScenarioObjectIr
                {
                    index = 0,
                    entry_points = new[]
                    {
                        new ScenarioEntryPoint
                        {
                            index = 0,
                            selector = 0,
                            target = "L_0000"
                        }
                    },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "L_0000",
                            operations = new[]
                            {
                                NativeCall(36, "fashionSetCloth",
                                    Constant(1), Constant(78), Constant(0)),
                                NativeCall(40, "fashionSetHairType",
                                    Constant(4), Constant(5), Constant(0)),
                                NativeCall(42, "fashionSetSuntan",
                                    Constant(2), Constant(9), Constant(0)),
                                NativeCall(33, "on", Constant(0)),
                                NativeCall(50, "motion", Constant(0), Constant(0x212)),
                                NativeCall(594, "motionUpper",
                                    Constant(1500), Constant(9)),
                                NativeCall(595, "motionLower",
                                    Constant(700), Constant(0)),
                                NativeCall(34, "off")
                            },
                            state_out = StateOut(Constant(0)),
                            terminator = new ScenarioTerminator
                            {
                                op = "return",
                                value = Constant(0)
                            }
                        }
                    }
                }, 0);

                Require(status == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
                Require(
                    fashion.ClothSelector == 78 && fashion.ClothVariant == 1,
                    "fashionSetCloth did not preserve selector/variant");
                Require(
                    fashion.CommitCount == 1 && fashion.CommittedGirlAxis == 0,
                    "on did not commit the pending fashion state");
                Require(
                    fashion.HairFieldOne == 5 && fashion.HairFieldTwo == 4,
                    "fashionSetHairType did not preserve native reverse-stack order");
                Require(
                    fashion.SuntanMode == 9 && fashion.SuntanStrength == 2,
                    "fashionSetSuntan did not preserve native reverse-stack order");
                Require(
                    visibility.SequenceEqual(new[] { true, false }),
                    "on/off did not drive character visibility");
                Require(
                    motions.Count == 1 &&
                    motions[0].Selector == 0x212 &&
                    motions[0].Arguments.SequenceEqual(new uint[] { 0, 0x212 }),
                    "motionUpper/motionLower incorrectly emitted a MOT request");
                Require(
                    regions.Count == 2 &&
                    regions[0].Region == ScenarioMotionRegion.Upper &&
                    regions[0].Arguments.SequenceEqual(new uint[] { 1500, 9 }) &&
                    regions[1].Region == ScenarioMotionRegion.Lower &&
                    regions[1].Arguments.SequenceEqual(new uint[] { 700, 0 }),
                    "motion region controls did not preserve their original arguments");

                Debug.Log(
                    "LOVEPLUS_MODEL_NATIVE_COMMAND_SMOKE_COMPLETE: " +
                    $"cloth={fashion.ClothSelector}, motion={motions[0].Selector}, " +
                    $"upper=[{string.Join(",", regions[0].Arguments)}], " +
                    $"lower=[{string.Join(",", regions[1].Arguments)}]");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        public static void RunFromCommandLine()
        {
            Run();
            EditorApplication.Exit(0);
        }

        private static ScenarioExpression Constant(uint value) => new ScenarioExpression
        {
            kind = "constant",
            value = new JValue(value)
        };

        private static ScenarioOperation NativeCall(
            long functionId,
            string function,
            params ScenarioExpression[] values) => new ScenarioOperation
        {
            op = "call_native",
            function_id = functionId,
            function = function,
            argument_count = values.Length,
            source_offsets = new[] { 0, 1 },
            arguments = values.Select((value, index) => new ScenarioArgument
            {
                push_index = index,
                value = value
            }).ToArray()
        };

        private static ScenarioBlockState StateOut(ScenarioExpression accumulator) =>
            new ScenarioBlockState
            {
                accumulator = accumulator,
                condition_flag = Constant(0)
            };

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message ?? "model native command smoke failed");
            }
        }
    }
}
