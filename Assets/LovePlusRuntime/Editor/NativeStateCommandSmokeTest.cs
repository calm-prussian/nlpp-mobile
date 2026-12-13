using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeStateCommandSmokeTest
    {
        private const uint TestFlagId = 0x81000001u;

        [MenuItem("LovePlus/Verify Native State Commands")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Native state commands passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_NATIVE_STATE_COMMANDS_OK");
        }

        private static void RunAll()
        {
            TestSetBitFlag();
            TestFriendModePushEncounterLog();
            TestEncounterLogSnapshot();
            TestLpmStatusTextCommand();
            TestBackgroundSceneName();
        }

        private static void TestSetBitFlag()
        {
            var state = new ScenarioGameState();
            var writtenIds = new List<uint>();
            var writtenValues = new List<uint>();
            state.BitFlagWritten += (flagId, value) =>
            {
                writtenIds.Add(flagId);
                writtenValues.Add(value);
            };

            var commands = LovePlusNativeCommands.CreateDefault(null);
            Require(commands.GetImplementationStatus(76) ==
                    NativeCommandImplementationStatus.Verified,
                "setBitFlag is verified");

            var runtime = new ScenarioRuntime(state, commands);
            var status = runtime.Start(CreateObject(
                Call(76, "setBitFlag"),
                Call(76, "setBitFlag", 99u),
                Call(76, "setBitFlag", 1u, 0x81234567u), //Outside the original bank's15544 bits.
                Call(76, "setBitFlag", 0xDEADBEEFu, 7u, TestFlagId),
                Call(76, "setBitFlag", 0u, TestFlagId)));

            Require(status == ScenarioRuntimeStatus.Completed,
                "setBitFlag scenario completed: " + runtime.Error);
            Require(runtime.ReturnValue == 0, "setBitFlag returns zero");
            Require(state.ReadBitFlag(TestFlagId) == 0,
                "setBitFlag clears with zero");
            Require(writtenIds.SequenceEqual(new[] { TestFlagId, TestFlagId }),
                "setBitFlag ignores calls with fewer than two arguments");
            Require(writtenValues.SequenceEqual(new[] { 1u, 0u }),
                "setBitFlag normalizes nonzero values and notifies every valid write");
        }

        private static void TestFriendModePushEncounterLog()
        {
            var state = new ScenarioGameState();
            Require(state.SnapshotEncounterLog().SequenceEqual(
                    Enumerable.Repeat(ScenarioGameState.EmptyEncounterLogEntry,
                        ScenarioGameState.EncounterLogCapacity)),
                "encounter log initializes to eight -1 entries");

            var commands = LovePlusNativeCommands.CreateDefault(null);
            Require(commands.GetImplementationStatus(302) ==
                    NativeCommandImplementationStatus.Verified,
                "friendModePushEncounterLog is verified");

            var runtime = new ScenarioRuntime(state, commands);
            var status = runtime.Start(CreateObject(
                Call(302, "friendModePushEncounterLog"),
                Call(302, "friendModePushEncounterLog", 3u),
                Call(302, "friendModePushEncounterLog", uint.MaxValue),
                Call(302, "friendModePushEncounterLog", 99u, 0u),
                Call(302, "friendModePushEncounterLog", 1u),
                Call(302, "friendModePushEncounterLog", 1u),
                Call(302, "friendModePushEncounterLog", 2u),
                Call(302, "friendModePushEncounterLog", 0u),
                Call(302, "friendModePushEncounterLog", 2u),
                Call(302, "friendModePushEncounterLog", 1u),
                Call(302, "friendModePushEncounterLog", 0u),
                Call(302, "friendModePushEncounterLog", 2u)));

            Require(status == ScenarioRuntimeStatus.Completed,
                "friendModePushEncounterLog scenario completed: " + runtime.Error);
            Require(runtime.ReturnValue == 0,
                "friendModePushEncounterLog returns zero");
            Require(state.SnapshotEncounterLog().SequenceEqual(
                    new[] { 2, 0, 1, 2, 0, 2, 1, 1 }),
                "encounter log preserves duplicates and evicts the oldest entry");
        }

        private static void TestEncounterLogSnapshot()
        {
            var state = new ScenarioGameState();
            state.PushEncounterLog(0);
            state.PushEncounterLog(2);
            var expected = state.SnapshotEncounterLog();

            var restored = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            Require(restored.SnapshotEncounterLog().SequenceEqual(expected),
                "encounter log survives state snapshot restore");

            var save = LovePlusSaveCodec.Capture(
                new LovePlusProgressionState(),
                state,
                revision: 1,
                savedAt: DateTimeOffset.Parse("2026-07-28T00:00:00Z"));
            var loaded = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(save)));
            Require(loaded.ScenarioState.SnapshotEncounterLog().SequenceEqual(expected),
                "encounter log survives complete save JSON round trip");

            var previous = state.CaptureSnapshot();
            previous.schema = ScenarioGameStateSnapshot.PreviousSchema;
            previous.encounter_log = null;
            var migrated = ScenarioGameState.FromSnapshot(previous);
            Require(migrated.SnapshotEncounterLog().All(value =>
                    value == ScenarioGameState.EmptyEncounterLogEntry),
                "v1 state snapshot migrates to an empty encounter log");

            var malformed = state.CaptureSnapshot();
            malformed.encounter_log[0] = 3;
            ExpectFormatException(
                () => ScenarioGameState.FromSnapshot(malformed),
                "invalid encounter selector is rejected");
        }

        private static void TestLpmStatusTextCommand()
        {
            var text = LovePlusLpmStatusTextCatalog.LoadFromResources();
            Require(
                text.ResolveItem(LovePlusLpmStatusTextCatalog.SchoolStudyItem) ==
                    "学习中" &&
                text.ResolveItem(LovePlusLpmStatusTextCatalog.ClubActivityItem) ==
                    "社团活动中" &&
                text.ResolveItem(LovePlusLpmStatusTextCatalog.PartTimeWorkItem) ==
                    "打工中" &&
                text.ResolveItem(LovePlusLpmStatusTextCatalog.GoingOutItem) ==
                    "外出",
                "LPM status labels come from the localized patch workbook");
            Require(
                text.TryResolveCommandSelector(2, out var selectorTwo) &&
                text.TryResolveCommandSelector(3, out var selectorThree) &&
                selectorTwo == "刚睡醒" && selectorThree == selectorTwo &&
                !text.TryResolveCommandSelector(64, out _),
                "code.bin lpmSetSpotName selector table is exact");

            var sink = new RecordingLpmStatusSink();
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(
                null,
                lpmStatus: sink);
            Require(
                commands.GetImplementationStatus(484) ==
                    NativeCommandImplementationStatus.Verified,
                "lpmSetSpotName is verified");
            var runtime = new ScenarioRuntime(state, commands);
            var status = runtime.Start(CreateObject(
                Call(484, "lpmSetSpotName"),
                Call(484, "lpmSetSpotName", 2u),
                Call(484, "lpmSetSpotName", 64u),
                Call(484, "lpmSetSpotName", 3u)));
            Require(
                status == ScenarioRuntimeStatus.Completed &&
                sink.TextItems.Count == 0,
                "lpmSetSpotName without an actual L+ task leaves the UI untouched");
            using var lplus = new LovePlusLplusScriptState(() => new DateTime(2026, 11, 16), () => null);
            lplus.Configure(commands, runtime, _ => { });
            uint? nativeReturn = null;
            runtime.NativeCommandExecuted += (context, result) =>
            { if (context.Operation.function_id == 484) nativeReturn = result.ReturnValue; };
            status = runtime.Start(CreateObject(
                Call(484, "lpmSetSpotName", 2u),
                Call(484, "lpmSetSpotName", 0x10002u)));
            Require(status == ScenarioRuntimeStatus.Completed && nativeReturn == 1 &&
                lplus.Status.TextItem == 1,
                "actual L+ InfoPlate receives the full-word selector and original arity return");
        }

        private static void TestBackgroundSceneName()
        {
            var text = LovePlusFriendMailTextCatalog.LoadFromResources();
            Require(
                text.Resolve(0x0303, 33) == "喷泉公园",
                "Chinese patch extended glyphs decode through the staged CDEI/CDEB tables");

            var locations = LovePlusBackgroundSceneNameCatalog.LoadFromResources();
            Require(
                locations.TryResolve(10033u, out var fountainPark) &&
                fountainPark == "喷泉公园",
                "p000 background 10033 resolves to the original fountain-park scene name");
            Require(
                locations.TryResolve(10047u, out var avenue) &&
                avenue == "喷泉公园/林荫道",
                "main background ids use TextResource 0x0303 item backgroundId-10000");
            Require(
                locations.TryResolve(20000u, out var special) &&
                !string.IsNullOrWhiteSpace(special) &&
                special.IndexOf('\ue000') < 0,
                "special background ids use the recovered 20000-series mapping");
            Require(
                !locations.TryResolve(9999u, out _) &&
                !locations.TryResolve(25005u, out _),
                "unsupported and out-of-range scene-name ids are rejected");
        }

        private sealed class RecordingLpmStatusSink : IScenarioLpmStatusSink
        {
            public readonly List<int> TextItems = new List<int>();

            public void SetLpmStatusTextItem(int textItem)
            {
                TextItems.Add(textItem);
            }
        }

        private static ScenarioObjectIr CreateObject(params ScenarioOperation[] operations)
        {
            return new ScenarioObjectIr
            {
                index = 0,
                local_storage_size = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_0",
                        code_offset = 0
                    }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0",
                        offset = 0,
                        operations = operations,
                        state_out = new ScenarioBlockState
                        {
                            accumulator = Constant(0),
                            condition_flag = Constant(0)
                        },
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            };
        }

        private static int nextSourceOffset;

        private static ScenarioOperation Call(uint functionId, string name, params uint[] values)
        {
            nextSourceOffset += 4;
            return new ScenarioOperation
            {
                op = "call_native",
                function_id = functionId,
                function = name,
                argument_count = values.Length,
                arguments = values.Select((value, index) => new ScenarioArgument
                {
                    push_index = index,
                    value = Constant(value)
                }).ToArray(),
                source_offsets = new[] { nextSourceOffset }
            };
        }

        private static ScenarioExpression Constant(uint value) =>
            new ScenarioExpression
            {
                kind = "constant",
                value = new JValue((long)value)
            };

        private static void ExpectFormatException(Action action, string label)
        {
            try
            {
                action();
            }
            catch (FormatException)
            {
                return;
            }
            throw new InvalidOperationException(
                "Native state command smoke failed: expected FormatException: " + label);
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Native state command smoke failed: " + label);
            }
        }
    }
}
