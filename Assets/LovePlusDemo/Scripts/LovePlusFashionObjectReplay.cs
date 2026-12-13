using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed class LovePlusFashionStateSnapshot
    {
        public LovePlusFashionStateSnapshot(
            uint storyGirlAxis,
            uint clothSelector,
            uint clothVariant,
            IEnumerable<uint?> clothSlots,
            IEnumerable<uint> activeItems,
            uint? hairFieldOne,
            uint? hairFieldTwo,
            uint? hairSelector,
            IEnumerable<uint> hairColor,
            uint suntanMode,
            uint? suntanStrength,
            uint coordinateContext,
            uint lockMode,
            uint mp3Equip,
            uint coatEquip,
            uint outerEquip,
            bool presentBoxInitialized,
            bool presentBoxVisible,
            bool hasCloth,
            bool hasCommittedFashion,
            bool hasPendingFashion)
        {
            StoryGirlAxis = storyGirlAxis;
            ClothSelector = clothSelector;
            ClothVariant = clothVariant;
            ClothSlots = (clothSlots ??
                    throw new ArgumentNullException(nameof(clothSlots)))
                .ToArray();
            ActiveItems = (activeItems ??
                    throw new ArgumentNullException(nameof(activeItems)))
                .OrderBy(value => value)
                .ToArray();
            HairFieldOne = hairFieldOne;
            HairFieldTwo = hairFieldTwo;
            HairSelector = hairSelector;
            HairColor = (hairColor ??
                    throw new ArgumentNullException(nameof(hairColor)))
                .ToArray();
            SuntanMode = suntanMode;
            SuntanStrength = suntanStrength;
            CoordinateContext = coordinateContext;
            LockMode = lockMode;
            Mp3Equip = mp3Equip;
            CoatEquip = coatEquip;
            OuterEquip = outerEquip;
            PresentBoxInitialized = presentBoxInitialized;
            PresentBoxVisible = presentBoxVisible;
            HasCloth = hasCloth;
            HasCommittedFashion = hasCommittedFashion;
            HasPendingFashion = hasPendingFashion;
        }

        public uint StoryGirlAxis { get; }
        public uint ClothSelector { get; }
        public uint ClothVariant { get; }
        public IReadOnlyList<uint?> ClothSlots { get; }
        public IReadOnlyList<uint> ActiveItems { get; }
        public uint? HairFieldOne { get; }
        public uint? HairFieldTwo { get; }
        public uint? HairSelector { get; }
        public IReadOnlyList<uint> HairColor { get; }
        public uint SuntanMode { get; }
        public uint? SuntanStrength { get; }
        public uint CoordinateContext { get; }
        public uint LockMode { get; }
        public bool Locked => LockMode != 0;
        public uint Mp3Equip { get; }
        public uint CoatEquip { get; }
        public uint OuterEquip { get; }
        public bool PresentBoxInitialized { get; }
        public bool PresentBoxVisible { get; }
        public bool HasCloth { get; }
        public bool HasCommittedFashion { get; }
        public bool HasPendingFashion { get; }

        public string FormatCompact()
        {
            var cloth = HasCloth
                ? $"{ClothSelector}/v{ClothVariant}"
                : "-";
            var slots = string.Join(
                "/",
                ClothSlots.Select(value =>
                    value.HasValue ? value.Value.ToString() : "-"));
            var items = ActiveItems.Count == 0
                ? "-"
                : string.Join(",", ActiveItems);
            var hair = HairSelector.HasValue
                ? HairSelector.Value.ToString()
                : $"{HairFieldOne?.ToString() ?? "-"}/" +
                  $"{HairFieldTwo?.ToString() ?? "-"}";
            return
                $"cloth={cloth} slots={slots} items={items} " +
                $"hair={hair} RGB={string.Join("/", HairColor)} " +
                $"tan={SuntanMode}" +
                (SuntanStrength.HasValue ? $"/{SuntanStrength.Value}" : "") +
                $" coord={CoordinateContext} lock={LockMode} MP3={Mp3Equip} " +
                $"coat={CoatEquip} outer={OuterEquip} " +
                $"pending={(HasPendingFashion ? 1 : 0)} " +
                $"committed={(HasCommittedFashion ? 1 : 0)}";
        }
    }

    public sealed class LovePlusFashionCommandTrace
    {
        internal LovePlusFashionCommandTrace(
            int sourceOffset,
            long functionId,
            string function,
            IReadOnlyList<uint> arguments,
            LovePlusFashionStateSnapshot before,
            LovePlusFashionStateSnapshot after)
        {
            SourceOffset = sourceOffset;
            FunctionId = functionId;
            Function = function;
            Arguments = arguments;
            Before = before;
            After = after;
        }

        public int SourceOffset { get; }
        public long FunctionId { get; }
        public string Function { get; }
        public IReadOnlyList<uint> Arguments { get; }
        public LovePlusFashionStateSnapshot Before { get; }
        public LovePlusFashionStateSnapshot After { get; }

        public string FormatLine()
        {
            return
                $"0x{SourceOffset:x4} {Function}(" +
                $"{string.Join(",", Arguments)})\n" +
                $"  前 {Before.FormatCompact()}\n" +
                $"  后 {After.FormatCompact()}";
        }
    }

    public sealed class LovePlusFashionObjectReplayTrace
    {
        internal LovePlusFashionObjectReplayTrace(
            string scriptName,
            int objectIndex,
            uint storyGirlAxis,
            IReadOnlyList<LovePlusFashionCommandTrace> commands,
            IReadOnlyList<LovePlusCommittedFashionState> commits,
            LovePlusFashionStateSnapshot finalState)
        {
            ScriptName = scriptName;
            ObjectIndex = objectIndex;
            StoryGirlAxis = storyGirlAxis;
            Commands = commands;
            Commits = commits;
            FinalState = finalState;
        }

        public string ScriptName { get; }
        public int ObjectIndex { get; }
        public uint StoryGirlAxis { get; }
        public IReadOnlyList<LovePlusFashionCommandTrace> Commands { get; }
        public IReadOnlyList<LovePlusCommittedFashionState> Commits { get; }
        public LovePlusFashionStateSnapshot FinalState { get; }
        public LovePlusCommittedFashionState FinalCommittedState =>
            Commits.Count == 0 ? null : Commits[Commits.Count - 1];

        public string FormatDetails(string loadedResource)
        {
            var result =
                $"{ScriptName}/object{ObjectIndex} · 原始 IR Fashion-only 重放\n" +
                $"命令 {Commands.Count} · commit {Commits.Count}\n\n" +
                string.Join("\n\n", Commands.Select(value => value.FormatLine())) +
                $"\n\n最终状态\n{FinalState.FormatCompact()}";
            if (!string.IsNullOrWhiteSpace(loadedResource))
            {
                result += $"\n\n实际模型\n{loadedResource}";
            }
            var committed = FinalCommittedState;
            if (committed != null)
            {
                result +=
                    $"\n资源 selector={committed.Resolution.Selector} " +
                    $"package={committed.Resolution.Resource.physical_package:D5} " +
                    $"models={string.Join(",", committed.Resolution.Resource.model_bases)}";
            }
            return result;
        }
    }

    public static class LovePlusFashionObjectReplay
    {
        public static LovePlusFashionObjectReplayTrace Replay(
            string scriptName,
            ScenarioIrDocument document,
            int objectIndex,
            uint storyGirlAxis,
            LovePlusFashionPresentationController fashion)
        {
            if (string.IsNullOrWhiteSpace(scriptName))
            {
                throw new ArgumentException(
                    "Original script name is required.",
                    nameof(scriptName));
            }
            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }
            if (fashion == null)
            {
                throw new ArgumentNullException(nameof(fashion));
            }

            var originalObject = document.RequireObject(objectIndex);
            var operations = (originalObject.blocks ??
                    Array.Empty<ScenarioBasicBlock>())
                .SelectMany(block =>
                    block?.operations ?? Array.Empty<ScenarioOperation>())
                .Where(IsFashionStateOperation)
                .OrderBy(RequireSourceOffset)
                .ToArray();
            if (operations.Length == 0)
            {
                throw new InvalidOperationException(
                    $"{scriptName}/object{objectIndex} contains no Fashion commands.");
            }
            foreach (var operation in operations)
            {
                foreach (var argument in
                         operation.arguments ?? Array.Empty<ScenarioArgument>())
                {
                    if (argument?.value?.kind != "constant")
                    {
                        throw new InvalidOperationException(
                            $"{scriptName}/object{objectIndex} Fashion command " +
                            $"{operation.function} has a non-constant argument.");
                    }
                }
            }

            fashion.ResetCharacter(storyGirlAxis);
            var commands = LovePlusNativeCommands.CreateDefault(
                null,
                fashion: fashion);
            var runtime = new ScenarioRuntime(
                new ScenarioGameState(),
                commands);
            var traces = new List<LovePlusFashionCommandTrace>();
            var commits = new List<LovePlusCommittedFashionState>();
            LovePlusFashionStateSnapshot before = null;
            fashion.FashionCommitted += commits.Add;
            runtime.NativeCommandStarted += _ =>
                before = fashion.CaptureState(storyGirlAxis);
            runtime.NativeCommandExecuted += (context, _) =>
            {
                traces.Add(
                    new LovePlusFashionCommandTrace(
                        RequireSourceOffset(context.Operation),
                        context.Operation.function_id,
                        context.Operation.function,
                        context.Arguments.ToArray(),
                        before,
                        fashion.CaptureState(storyGirlAxis)));
            };

            try
            {
                var status = runtime.Start(
                    CreateReplayObject(originalObject.index, operations),
                    stepBudget: Math.Max(100, operations.Length * 4));
                if (status != ScenarioRuntimeStatus.Completed)
                {
                    throw new InvalidOperationException(
                        $"{scriptName}/object{objectIndex} Fashion replay " +
                        $"ended as {status}: {runtime.Error}");
                }
            }
            finally
            {
                fashion.FashionCommitted -= commits.Add;
            }

            if (commits.Count == 0)
            {
                throw new InvalidOperationException(
                    $"{scriptName}/object{objectIndex} did not commit Fashion state.");
            }
            var trace = new LovePlusFashionObjectReplayTrace(
                scriptName,
                objectIndex,
                storyGirlAxis,
                traces,
                commits,
                fashion.CaptureState(storyGirlAxis));
            Debug.Log(
                "LOVEPLUS_FASHION_OBJECT_REPLAY: " +
                $"source={scriptName}/object{objectIndex}, " +
                $"storyGirl={storyGirlAxis}, commands={traces.Count}, " +
                $"commits={commits.Count}, " +
                $"final={trace.FinalState.FormatCompact()}");
            return trace;
        }

        private static bool IsFashionStateOperation(ScenarioOperation operation)
        {
            if (operation == null || operation.op != "call_native")
            {
                return false;
            }
            return operation.function_id == 33 ||
                operation.function_id >= 35 &&
                operation.function_id <= 49;
        }

        private static int RequireSourceOffset(ScenarioOperation operation)
        {
            if (operation?.source_offsets == null ||
                operation.source_offsets.Length == 0)
            {
                throw new InvalidOperationException(
                    "Original Fashion command has no source offset.");
            }
            return operation.source_offsets[0];
        }

        private static ScenarioObjectIr CreateReplayObject(
            int originalObjectIndex,
            ScenarioOperation[] operations)
        {
            const string blockLabel = "FASHION_REPLAY";
            return new ScenarioObjectIr
            {
                index = originalObjectIndex,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = blockLabel,
                        code_offset = 0
                    }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = blockLabel,
                        offset = 0,
                        operations = operations,
                        state_out = new ScenarioBlockState
                        {
                            accumulator = Constant(0),
                            condition_flag = Constant(0)
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = Constant(0)
                        }
                    }
                }
            };
        }

        private static ScenarioExpression Constant(uint value)
        {
            return new ScenarioExpression
            {
                kind = "constant",
                value = new JValue(value)
            };
        }
    }
}
