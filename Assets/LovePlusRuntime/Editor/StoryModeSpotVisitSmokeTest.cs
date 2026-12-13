using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeSpotVisitSmokeTest
    {
        public static void RunNativeParityFromCommandLine()
        {
            try
            {
                var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                    "..", "build", "friend-spot-visit-cases.json")));
                Require((string)doc["code_sha256"] == LovePlusFriendSpotVisitTable.CodeSha256,
                    "native fixture hash");
                var state = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(state);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                var cases = (JArray)doc["cases"];
                for (var n = 0; n < cases.Count; n++)
                {
                    var row = cases[n];
                    runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(
                        new LovePlusOriginalCalendarDate((int)row["date"][0], (int)row["date"][1],
                            (int)row["date"][2], "native-fixture"), (byte)row["grade"],
                        (byte)row["mode"], (int)row["extra"] != 0)
                        { CurrentBackground = (int)row["background"] };
                    Execute(runtime, 75, (JArray)row["arguments"]);
                    Compare(state, row, n);
                    if (n % 41 == 0)
                    {
                        var save = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            new LovePlusProgressionState(), state, n));
                        state = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(save)).ScenarioState;
                        runtime = new ScenarioRuntime(state, commands);
                        Compare(state, row, n);
                    }
                }
                foreach (var row in (JArray)doc["queries"])
                {
                    runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(
                        new LovePlusOriginalCalendarDate(2026, 9, 22, "native-fixture"), mode: (byte)row["mode"])
                        { CurrentBackground = (int)row["background"] };
                    Execute(runtime, 588, (JArray)row["arguments"]);
                    Require(runtime.ReturnValue == (uint)row["expected"], "native588 " + row);
                }
                foreach (var date in (JArray)doc["dates"])
                    Require(LovePlusFriendSpotVisitCommands.OriginalWeek(new LovePlusOriginalCalendarDate(
                        (int)date[0], (int)date[1], (int)date[2], "native-fixture")) == (int)date[3],
                        "original Sunday/week52 calendar " + date);
                foreach (var row in (JArray)doc["background_identities"])
                    Require(LovePlusFriendSpotVisitCommands.CurrentBackground((uint)row[0], (uint)row[1]) == (int)row[3],
                        "original background setter/getter " + row);
                TestBackgroundBindingAndUnboundHost();
                VerifyBoundLocationCommands();
                VerifyClearBackgroundPeriodLook();
                Debug.Log($"LOVEPLUS_SPOT_VISIT_NATIVE_PARITY_OK writes={cases.Count} reads={((JArray)doc["queries"]).Count}");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        internal static void Execute(ScenarioRuntime runtime, int command, JArray args)
        {
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry", code_offset = 0 } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "entry", offset = 0,
                        operations = new[] { new ScenarioOperation
                        {
                            op = "call_native", function_id = (uint)command, function = "spot-visit-parity",
                            argument_count = args.Count, source_offsets = new[] { 4 },
                            arguments = args.Select((value, index) => new ScenarioArgument
                            {
                                push_index = index,
                                value = new ScenarioExpression { kind = "constant", value = new JValue((long)(uint)value) }
                            }).ToArray()
                        } },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) }
                        },
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            });
            Require(status == ScenarioRuntimeStatus.Completed, "command " + command + ": " + runtime.Error);
        }

        private static void TestBackgroundBindingAndUnboundHost()
        {
            var sink = new BackgroundIdentitySink();
            var commands = LovePlusNativeCommands.CreateDefault(null, background: sink);
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var runtime = new ScenarioRuntime(state, commands);
            Execute(runtime, 56, new JArray());
            Require(runtime.ReturnValue == 0, "native56 returns zero with no Process");
            LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs());
            Execute(runtime, 56, new JArray());
            Require(runtime.ReturnValue == uint.MaxValue, "native56 starts without a background");
            var before = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                new LovePlusProgressionState(), state, 0, DateTimeOffset.Parse("2026-09-22T00:00:00Z")));
            Execute(runtime, 75, new JArray(56u));
            Execute(runtime, 588, new JArray(0u, 56u));
            Require(runtime.ReturnValue == 0, "unbound host has no original shared owner");
            Require(before == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                new LovePlusProgressionState(), state, 0, DateTimeOffset.Parse("2026-09-22T00:00:00Z"))),
                "isolated commands cannot manufacture gameplay history");
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate(2026, 9, 22, "binding-test"), 2);
            Execute(runtime, 55, new JArray(56u));
            Require(runtime.SpotVisitContext.CurrentBackground == 56, "native55 publishes logical background, not image 10229");
            Execute(runtime, 56, new JArray());
            Require(runtime.ReturnValue == 56, "native56 reads the logical background");
            Execute(runtime, 75, new JArray());
            Execute(runtime, 588, new JArray(0u, 56u));
            Require(runtime.ReturnValue == 1, "55 -> implicit75 -> explicit588 real command chain");
            Execute(runtime, 55, new JArray(uint.MaxValue));
            Execute(runtime, 56, new JArray());
            Require(runtime.ReturnValue == uint.MaxValue, "native56 observes background clearing");
            Execute(runtime, 75, new JArray());
            Require(LovePlusFriendSpotCounts.Read(state, 0, 103) == 1, "cleared background does not revisit the old place");
            runtime.SpotVisitContext = null;
            Execute(runtime, 55, new JArray(56u));
            Execute(runtime, 56, new JArray());
            Require(runtime.ReturnValue == 56, "background queries do not require a shared visit owner");
        }

        public static void VerifyClearBackgroundPeriodLook()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var scriptState = new ScenarioGameState();
            var globalMap = new ScenarioGameState();
            var scriptByte = new LovePlusLoverClockRecoveryState(scriptState);
            var mapByte = new LovePlusLoverClockRecoveryState(globalMap);
            scriptByte.ObserveQuestTimeBits(0x86);
            mapByte.ObserveQuestTimeBits(0xd3);
            var runtime = new ScenarioRuntime(scriptState, commands);
            Execute(runtime, 1180, new JArray(17u));
            Require(runtime.ReturnValue == 1 && mapByte.TryReadQuestTimeBits(out var value) && value == 0xd3,
                "Native1180 used a Map with no Process.");

            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var source = new LovePlusFriendSpotVisitCommands.Inputs
            {
                C0Present = false, MapPresent = true, Map = globalMap
            };
            LovePlusFriendSpotVisitCommands.Bind(runtime, source);
            Execute(runtime, 1180, new JArray());
            Require(runtime.ReturnValue == 0 && mapByte.TryReadQuestTimeBits(out value) && value == 0xd3,
                "Native1180 modified the global Map without Process+b4, as in the formal Gallery.");

            source.C0Present = true;
            source.MapPresent = false;
            Execute(runtime, 1180, new JArray(88u, 93u));
            Require(runtime.ReturnValue == 2 && mapByte.TryReadQuestTimeBits(out value) && value == 0xd3,
                "Native1180 modified the Map when its global child was absent.");

            source.MapPresent = true;
            globalMap.WriteNativeValue(0xa5f61fffu, 0xad);
            runtime.LoverScriptProcess.SetBackgroundFlags(0x40, 4);
            Execute(runtime, 1180, new JArray());
            var restoredMap = ScenarioGameState.FromSnapshot(globalMap.CaptureSnapshot());
            Require(runtime.ReturnValue == 0 && mapByte.TryReadQuestTimeBits(out value) && value == 0 &&
                new LovePlusLoverClockRecoveryState(restoredMap).TryReadQuestTimeBits(out value) && value == 0 &&
                scriptByte.TryReadQuestTimeBits(out value) && value == 0x86 &&
                globalMap.ReadNativeValue(0xa5f61fffu) == 0xad && runtime.LoverScriptProcess.BackgroundPeriodFlags == 0x40,
                "Native1180 did not clear only the persisted byte of the actual global Map.");

            var legacyMap = new ScenarioGameState();
            source.Map = legacyMap;
            Execute(runtime, 1180, new JArray(1u, 2u, 3u));
            Require(runtime.ReturnValue == 3 &&
                new LovePlusLoverClockRecoveryState(legacyMap).TryReadQuestTimeBits(out value) && value == 0,
                "Native1180 full write did not establish known zero for a legacy Map.");
            Debug.Log("LOVEPLUS_CLEAR_BACKGROUND_PERIOD_LOOK_OK");
        }

        public static void VerifyBoundLocationCommands()
        {
            var date = new DateTime(2026, 11, 17, 8, 0, 0);
            var map = new ScenarioGameState();
            var state = new ScenarioGameState();
            LovePlusSharedMapState.InitializeNewPlayer(map);
            LovePlusSharedMapState.InitializeNewPlayer(state);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            var location = new LovePlusSkipLocationChoice();
            location.Configure(commands, date, () => runtime.ScriptBackground);
            var readsGrade = 0;
            var source = new LovePlusFriendSpotVisitCommands.Inputs
            {
                C0Present = true, MapPresent = true, Map = map,
                Background = () => LovePlusFriendSpotVisitCommands.ProcessBackground(runtime),
                Clock = () => date, Grade = () => { readsGrade++; return 1; },
                Extra = () => true, DatePresent = () => false
            };
            LovePlusFriendSpotVisitCommands.Bind(runtime, source);
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 139, 56);
            var park = LovePlusFriendSpotHistoryTable.SpotIndices[103];
            map.WriteNativeValue(0xa5f60100u + (uint)park, 1);
            Execute(runtime, 75, new JArray());
            Require(runtime.ReturnValue == 0 && readsGrade == 1 &&
                LovePlusFriendSpotCounts.Read(map, 0, 103) == 1 &&
                LovePlusFriendSpotCounts.Read(map, 0, 501) == 0 &&
                LovePlusFriendSpotCounts.Read(state, 0, 103) == 0 &&
                (LovePlusFriendSpotHistory.ReadRecord(map, park) >> 8 & 255u) == 2,
                "Native75 lost the effective background, real grade, extra flag or independent Map.");
            Execute(runtime, 75, new JArray(1u, 56u));
            Require(runtime.ReturnValue == 2 && readsGrade == 1 && LovePlusFriendSpotCounts.Read(map, 4, 103) == 1,
                "Native75 changes date counters and returns arity without reading the ordinary grade.");
            Execute(runtime, 75, new JArray(65537u, 56u));
            Require(runtime.ReturnValue == 2 && readsGrade == 2 && LovePlusFriendSpotCounts.Read(map, 2, 103) == 1,
                "Native75 truncated the full date argument.");
            Execute(runtime, 588, new JArray(258u, 56u));
            Require(runtime.ReturnValue == 1, "Native588 lost the low-byte group or the independent Map.");

            source.C0Present = false;
            Execute(runtime, 75, new JArray(56u));
            Require(runtime.ReturnValue == 1 && LovePlusFriendSpotCounts.Read(map, 0, 103) == 3,
                "Native75 wrote with C0 absent.");
            Execute(runtime, 588, new JArray(0u, 56u));
            Require(runtime.ReturnValue == 0, "Native588 read with C0 absent.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 56, 139);
            var shop = 0xa5f60100u + (uint)LovePlusFriendSpotHistoryTable.SpotIndices[501];
            map.WriteNativeValue(shop, 0x9b1e05u);
            Execute(runtime, 324, new JArray());
            Require(runtime.ReturnValue == 3 && readsGrade == 2 && map.ReadNativeValue(shop) == 0x9b1e01u,
                "Native324 depends on its own Map, consumes only bit2 and does not eagerly read grade.");
            Execute(runtime, 324, new JArray());
            Require(runtime.ReturnValue == 1 && readsGrade == 3, "Native324 missed the ordinary grade after consuming bit2.");
            source.MapPresent = false;
            Execute(runtime, 324, new JArray());
            Require(runtime.ReturnValue == 0 && readsGrade == 3, "Native324 read grade with known absent Map.");
            source.MapPresent = true;

            var theaterChoice = 0u;
            var stateBeforeSelection = state.SnapshotNativeValues().OrderBy(pair => pair.Key).ToArray();
            var mapBeforeSelection = map.SnapshotNativeValues().OrderBy(pair => pair.Key).ToArray();
            source.DatePresent = () => true;
            source.DateTheaterSelection = () => theaterChoice;
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 19, -1);
            Execute(runtime, 321, new JArray(7u));
            Require(runtime.ReturnValue == 1 && location.SelectedLocation == 10201, "Native321 ignored DatePlay's cinema choice.");
            theaterChoice = 1;
            Execute(runtime, 321, new JArray());
            Require(runtime.ReturnValue == 0 && location.SelectedLocation == 10201, "Native321 overwrote a cached choice on zero arguments.");
            Execute(runtime, 321, new JArray(7u));
            Require(location.SelectedLocation == 10202, "Native321 chose the same cinema programme for both DatePlay choices.");
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 256, -1);
            Execute(runtime, 321, new JArray(65537u));
            Require(location.SelectedLocation == 105, "Native321 truncated an out-of-range option.");
            Execute(runtime, 321, new JArray(7u, 3u));
            Require(runtime.ReturnValue == 2 && location.SelectedLocation == 10603 &&
                stateBeforeSelection.SequenceEqual(state.SnapshotNativeValues().OrderBy(pair => pair.Key)) &&
                mapBeforeSelection.SequenceEqual(map.SnapshotNativeValues().OrderBy(pair => pair.Key)),
                "Native321 lost the full arity, final argument or transient cache.");
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            try { _ = location.SelectedLocation; }
            catch (InvalidOperationException)
            {
                Debug.Log("LOVEPLUS_BOUND_LOCATION_COMMANDS_OK 75/588/321/324 map/c0/background/grade/extra/theater/lifetime");
                return;
            }
            throw new InvalidOperationException("A replaced Process retained the old location binding.");
        }

        private sealed class BackgroundIdentitySink : IScenarioBackgroundSink, IScenarioBackgroundIdentitySource,
            IScenarioOriginalBackgroundIdentitySource
        {
            private const uint ImageId = 10229;
            public int CurrentScriptBackground { get; private set; } = -1;
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                bool cleared = selector == uint.MaxValue;
                CurrentRawBackground = cleared ? -1 : (int)ImageId;
                CurrentBackgroundOverride = cleared ? -1 :
                    LovePlusReviewedStateQueryCommands.RawBackgroundOverride(selector, ImageId);
                CurrentScriptBackground = cleared ? -1 : LovePlusFriendSpotVisitCommands.CurrentBackground(selector, ImageId);
            }
        }

        private static void Compare(ScenarioGameState state, JToken row, int step)
        {
            for (var group = 0; group < 7; group++)
            {
                var bytes = new byte[LovePlusFriendSpotCountTable.NativeSaveStride];
                LovePlusFriendSpotCounts.WriteNativePayload(state, (uint)group, bytes);
                Require(bytes.Take(LovePlusFriendSpotCountTable.PayloadSize).SequenceEqual(
                    ((JArray)row["counts"][group]).Select(x => (byte)x)), $"write {step}: group {group}");
            }
            var expected = ((JArray)row["bits"]).Select(x => (byte)x).ToArray();
            for (var i = 0; i < expected.Length / 3; i++)
                Require(LovePlusFriendSpotHistory.ReadRecord(state, i) ==
                    (uint)(expected[i*3] | expected[i*3+1] << 8 | expected[i*3+2] << 16),
                    $"write {step}: experience/linked spot {i}");
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
