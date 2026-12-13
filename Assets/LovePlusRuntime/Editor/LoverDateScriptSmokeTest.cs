using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateScriptSmokeTest
    {
        public static void RunEntryFromCommandLine()
        {
            RunFromCommandLine();
            LoverDatePreparationSmokeTest.RunFromCommandLine();
            LoverWeatherSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_LOVER_DATE_ENTRY_COMPONENTS_OK");
        }
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            VerifyLoverFeelingOwner();
            var count = LoverDateScriptComparison.Verify(root);
            var startCount = LoverDateStartComparison.Verify(root);
            var entryCount = LoverDateEntryComparison.Verify(root);
            var destinationCount = LoverDateDestinationComparison.Verify(root);
            VerifyWeatherBindings();
            LoverDateStageClockSmokeTest.RunFromCommandLine();
            LoverDateArrivalSmokeTest.RunFromCommandLine();
            LoverDateRelationshipSmokeTest.RunFromCommandLine();
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_script_native.json")));
            foreach (var row in document["evaluation_dispatch"])
            {
                var evaluation = LovePlusLoverDateEvaluationState.Restore(new LovePlusLoverDateEvaluationState.Snapshot
                { replay = (int)row["date_replay"] != 0, points = 30, possible_points = 100 });
                var registryEvaluation = new NativeCommandRegistry();
                evaluation.Configure(registryEvaluation, (int)row["script_replay"] != 0);
                var vmEvaluation = new ScenarioRuntime(new ScenarioGameState(), registryEvaluation);
                Execute(vmEvaluation, Call((int)row["native"], row["arguments"].ToObject<uint[]>()));
                Require(Execute(vmEvaluation, Call(136)) == (uint)row["points"] &&
                    evaluation.PreviousPoints == (int)row["previous"] && evaluation.PossiblePoints == (int)row["possible"] &&
                    evaluation.PreviousPossiblePoints == (int)row["previous_possible"],
                    "Date evaluation dispatcher order or replay guard differs: " + row);
                var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusLoverDateEvaluationState.Snapshot>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(evaluation.CaptureSnapshot()));
                var restoredEvaluation = LovePlusLoverDateEvaluationState.Restore(saved);
                saved.points = 999;
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(restoredEvaluation.CaptureSnapshot()) ==
                    Newtonsoft.Json.JsonConvert.SerializeObject(evaluation.CaptureSnapshot()), "Evaluation snapshot lost its previous values or aliases input.");
            }
            foreach (var row in document["flags"])
            {
                var owner = new LovePlusLoverDateScriptState();
                var commands = new NativeCommandRegistry(); owner.Configure(commands);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                Execute(vm, Call(837, (uint)row["value"], (uint)row["index"]));
                Require(Execute(vm, Call(838, (uint)row["index"])) == (uint)row["result"], "837/838 stack order differs.");
            }
            foreach (var row in document["rest"])
            {
                var snapshot = new LovePlusLoverDateScriptState().CaptureSnapshot();
                snapshot.invite_to_eat_rest = (short)row["value"];
                var owner = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = new NativeCommandRegistry(); owner.Configure(commands, (int)row["replay"] == 1);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands);
                Require(Execute(vm, Call(1076)) == (uint)row["before"], "1076 script replay guard differs.");
                Execute(vm, Call(868));
                Require(Execute(vm, Call(1076)) == (uint)row["result"], "868 replay dispatch differs.");
            }
            var absentState = new ScenarioGameState();
            var absentBefore = Newtonsoft.Json.JsonConvert.SerializeObject(absentState.CaptureSnapshot());
            var absentVm = new ScenarioRuntime(absentState, LovePlusNativeCommands.CreateDefault(null));
            Require(Execute(absentVm, Call(139, 100, 0)) == 0 &&
                Newtonsoft.Json.JsonConvert.SerializeObject(absentState.CaptureSnapshot()) == absentBefore,
                "Absent DatePlay owner consumed RNG or returned a random value.");
            Require(Execute(absentVm, Call(142)) == 0, "Missing date returned a destination change.");
            Execute(absentVm, Call(840, 404)); Execute(absentVm, Call(867)); Execute(absentVm, Call(133, 20));
            Require(Execute(absentVm, Call(134)) == 0 && Execute(absentVm, Call(143)) == uint.MaxValue &&
                Execute(absentVm, Call(836)) == 5 && Execute(absentVm, Call(140, 0)) == 1 &&
                Execute(absentVm, Call(175, 203, 0)) == 0, "Absent date defaults differ from original owners.");
            Require(Newtonsoft.Json.JsonConvert.SerializeObject(absentState.CaptureSnapshot()) == absentBefore,
                "Missing date environment wrote substitute native-value state.");
            var state = new ScenarioGameState();
            var date = new LovePlusLoverDateScriptState();
            date.SetSelectedSkills(new[] { 28, 4, 5 });
            var registry = new NativeCommandRegistry();
            date.Configure(registry, liveGirlFeeling: girl => girl == 0 ? 4u : 0u);
            var runtime = new ScenarioRuntime(state, registry);
            Require(Execute(runtime, Call(586, 28)) == 1 && Execute(runtime, Call(586, 6)) == 0,
                "586 is not a ranked-skill lookup.");
            Require(Execute(runtime, Call(857, 1, 0)) == 4 && date.GetCachedFeeling(1) == 4,
                "857 live girl/cache stack order differs.");
            Require(Execute(runtime, Call(857, 9, 0)) == 4 && date.GetCachedFeeling(9) == 0,
                "857 out-of-range live lookup differs.");
            Require(Execute(runtime, Call(857, 1, 2)) == 0 && date.GetCachedFeeling(1) == 0,
                "Missing girl must overwrite previous feeling cache.");
            Execute(runtime, Call(857, 1, 0));
            var replayCommands = new NativeCommandRegistry();
            date.Configure(replayCommands, true, _ => throw new Exception("Replay consulted live girl"));
            var replayVm = new ScenarioRuntime(state, replayCommands);
            Require(Execute(replayVm, Call(857, 1, 2)) == 4 && Execute(replayVm, Call(857, 9, 0)) == 0,
                "857 replay cache scope differs.");
            Execute(runtime, Call(133, 20));
            Require(Execute(runtime, Call(134)) == 20 && Execute(runtime, Call(143)) == uint.MaxValue,
                "Date stage commands lost their shared owner.");

            // Run the unchanged random-call operations from the actual t900
            // meeting script. This validates ABI integration, not the whole stage.
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, LovePlusScenarioPlayerLoader.LoadCatalog(scan), 0x14038403e8030000UL);
            var randomCalls = loaded.ScenarioObject.blocks.SelectMany(block => block.operations)
                .Where(operation => operation.op == "call_native" && operation.function_id == 139).ToArray();
            Require(randomCalls.Length > 0, "Original t900 random operations are missing.");
            var expectedState = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            foreach (var operation in randomCalls)
            {
                Require(operation.arguments.Length == 2 && operation.arguments.All(argument => argument.value.kind == "constant"),
                    "Meeting random operation needs a different expression environment.");
                var bound = (uint)operation.arguments[0].value.value;
                var index = (uint)operation.arguments[1].value.value;
                var expected = expectedState.NextRandom(bound);
                Require(Execute(runtime, operation) == expected && date.CaptureSnapshot().random_cache[index] == unchecked((byte)expected),
                    "Original meeting random operation dispatched incorrectly.");
            }
            Require(Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()) ==
                Newtonsoft.Json.JsonConvert.SerializeObject(expectedState.CaptureSnapshot()), "Date random consumed an extra RNG draw.");
            var restored = date.CaptureSnapshot(); restored.replay = true;
            var replay = LovePlusLoverDateScriptState.Restore(restored);
            replay.Configure(replayCommands);
            var beforeReplay = Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var operation in randomCalls)
                Require(Execute(replayVm, operation) == restored.random_cache[(uint)operation.arguments[1].value.value], "Random replay did not reuse saved byte.");
            Require(Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()) == beforeReplay, "Random replay changed RNG.");
            Debug.Log("LOVEPLUS_LOVER_DATE_SCRIPT_OK nativeCases=" + count + " appointmentEntryCases=" + entryCount + " destinationCases=" + destinationCount + " dateStartCases=" + startCount + " originalMeetingRandomCalls=" + randomCalls.Length +
                "; stage/flag/maps/skills/meal/feeling/random snapshot and ABI checks; complete meeting host still separate.");
        }
        private static void VerifyWeatherBindings()
        {
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0);
            // Scheduled date deliberately differs from execution date/hour.
            appointments.SelectDate(new DateTime(2012, 1, 1, 8, 0, 0));
            appointments.SelectSpot(303);
            appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 4, 15, 12, 0, 0));
            var game = new ScenarioGameState();
            game.NativeWeather.date = new LovePlusNativeDateWeatherState { selected = 2, baseline = 0 };
            var date = new LovePlusLoverDateScriptState();
            date.InitializeEntryLocationAndHunger(entry.MainMap, entry.ExecutedAt);
            date.SetPart(2);
            var commands = new NativeCommandRegistry();
            date.Configure(commands);
            //These component inputs observe a present Process with +120=NULL.
            new LovePlusLoverDateWeatherContext(date, game, entry, null).Configure(commands,
                observe142Process: () => new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(true, null));
            var vm = new ScenarioRuntime(game, commands);
            Require(Execute(vm, Call(142)) == 0, "Weather predicate used execution hour instead of scheduled hour.");
            Execute(vm, Call(840, 404));
            Require(Execute(vm, Call(143)) == 404 && Execute(vm, Call(142)) == 1,
                "Rainy map write was not visible to the next destination query.");
            Execute(vm, Call(133, 24));
            Require(Execute(vm, Call(143)) == 0 && Execute(vm, Call(142)) == 1,
                "Weather predicate read the stage-specific destination instead of main map.");
            var snapshot = date.CaptureSnapshot(); snapshot.replay = true; snapshot.context_umbrella = 0;
            var replay = LovePlusLoverDateScriptState.Restore(snapshot);
            var replayGame = ScenarioGameState.FromSnapshot(game.CaptureSnapshot());
            var replayCommands = new NativeCommandRegistry(); replay.Configure(replayCommands, true);
            new LovePlusLoverDateWeatherContext(replay, replayGame, entry, null).Configure(replayCommands,
                observe142Process: () => new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(true, null));
            var replayVm = new ScenarioRuntime(replayGame, replayCommands);
            Execute(replayVm, Call(133, 25));
            Require(Execute(replayVm, Call(180)) == 0 && Execute(replayVm, Call(142)) == 0,
                "Replay did not switch weather after changing stage on an existing VM.");
            Execute(replayVm, Call(867));
            Require(replay.ContextUmbrella == 1 && replay.CaptureSnapshot().pending_4ed == 1,
                "Umbrella incorrectly used replay baseline instead of selected weather.");
            Execute(replayVm, Call(181, 0));
            Execute(replayVm, Call(867));
            Require(replayGame.NativeWeather.weather == 0 && replay.CaptureSnapshot().pending_4ed == 0 &&
                replay.CaptureSnapshot().pending_4ee == 1 && game.NativeWeather.date.selected == 2 && date.Stage == 24,
                "Date weather mutation crossed its transaction boundary.");
            var restored = LovePlusLoverDateScriptState.Restore(Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusLoverDateScriptState.Snapshot>(
                Newtonsoft.Json.JsonConvert.SerializeObject(replay.CaptureSnapshot())));
            var restoredGame = ScenarioGameState.FromSnapshot(Newtonsoft.Json.JsonConvert.DeserializeObject<ScenarioGameStateSnapshot>(
                Newtonsoft.Json.JsonConvert.SerializeObject(replayGame.CaptureSnapshot())));
            var restoredCommands = new NativeCommandRegistry(); restored.Configure(restoredCommands, true);
            new LovePlusLoverDateWeatherContext(restored, restoredGame, entry, null).Configure(restoredCommands,
                observe142Process: () => new LovePlusLoverDateWeatherContext.ProcessCalendarObservation(true, null));
            var restoredVm = new ScenarioRuntime(restoredGame, restoredCommands);
            Require(Execute(restoredVm, Call(180)) == 0 && restored.ContextUmbrella == 1 && restored.MainMap == 404,
                "Weather/main map/context did not survive both snapshots and VM rebind.");

            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
            var calendar = new LovePlusLoverCalendar(profile, new DateTime(2012, 4, 9), 0);
            restoredGame.NativeWeather.date.selected = 2;
            restored.SetPart(2); restored.SetRainyMap(305);
            foreach (var day in new[] { 10, 11 })
            {
                var summer = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 7, day));
                var environment = new LovePlusLoverDateWeatherContext(restored, restoredGame, summer, calendar);
                Require(environment.NeedsDestinationChange() == (day == 11),
                    "Summer destination calendar used scheduled YMD or missed original query129 boundary.");
            }
        }
        private static void VerifyLoverFeelingOwner()
        {
            var progression = new LovePlusProgressionState();
            var original = progression.LoverMode;
            original.CompleteConfession(0, progression.Relationship(0),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var saved = original.CaptureSnapshot(); saved.shared.character_type = 0;
            var owner = LovePlusLoverModeState.FromSnapshot(saved);
            Require(owner.PreviousFeeling == null, "Missing previous feeling was invented.");
            owner.ApplyDateFeelingLevel(1);
            Require(owner.Feeling == 64 && owner.PreviousFeeling == 128,
                "Lover feeling incorrectly inherited Friend's81 lower bound.");
            var restored = LovePlusLoverModeState.FromSnapshot(Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusLoverModeSnapshot>(
                Newtonsoft.Json.JsonConvert.SerializeObject(owner.CaptureSnapshot())));
            Require(restored.Feeling == 64 && restored.PreviousFeeling == 128 && original.Feeling == 128,
                "Date feeling current/previous failed transaction persistence.");
            restored.ApplyDateFeelingLevel(0);
            Require(restored.Feeling == 0 && restored.PreviousFeeling == 64, "Level0 must set Lover raw feeling0.");
            restored.ApplyClockFeeling(100);
            Require(restored.PreviousFeeling == null, "Unaudited clock previous was retained as authoritative.");
        }
        internal static ScenarioOperation Call(int id, params uint[] arguments) => new ScenarioOperation
        {
            op = "call_native", function_id = id, argument_count = arguments.Length, source_offsets = new[] { 0, 1 },
            arguments = arguments.Select((value, index) => new ScenarioArgument
                { push_index = index, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray()
        };
        internal static uint Execute(ScenarioRuntime runtime, ScenarioOperation operation)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operation.source_offsets[0] };
            var status = runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = new[] { operation },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            });
            if (status != ScenarioRuntimeStatus.Completed) throw new InvalidOperationException("Date script command failed.", runtime.Error);
            return runtime.ReturnValue;
        }
        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
