using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateSpotSelectionSmokeTest
    {
        public static void RunCompletionFromCommandLine()
        {
            RunFromCommandLine();
            VerifyCommandOwners();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var sites = VerifyFormalCallSites(root);
            LoverDateWalkRulesSmokeTest.RunBackgroundFlagFromCommandLine();
            Debug.Log("LOVEPLUS_DATE_SPOT_COMMAND_COMPLETION_OK formal_sites=" + sites +
                "; actual command bindings and isolated original callsites, no complete DatePlay claim.");
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_spot_selection_native.json")));
            var prepares = 0;
            var selections = 0;
            foreach (var row in proof["cases"])
            {
                var owner = new LovePlusLoverDateSpotSelection();
                owner.RestoreSnapshot(row["before"].ToObject<LovePlusLoverDateSpotSelection.Snapshot>());
                var input = ReadInput(row["input"]);
                var draws = 0;
                var preparation = owner.Prepare((int)row["map"], input, bound =>
                {
                    Require(bound == 100, "Original146 random bound");
                    draws++;
                    return (uint)row["input"]["raw_random"];
                });
                Compare(owner, row["after"]);
                Require(draws == (int)row["draws"], "Original146 RNG count");
                Require(preparation.Count == (uint)row["after"]["count"], "Original146 result");
                Require(preparation.SpecialRandomCacheWrite.HasValue == (draws != 0), "Original146 cache write gate");
                Require((preparation.SpecialRandomCacheWrite ?? input.SpecialRandomCache) == (byte)row["cache_after"], "Original146 cache");
                Require(preparation.LabelMaps.SequenceEqual(row["labels"].Select(value => (short)value[1])), "Original146 label maps");
                Require(row["labels"].Select(value => (int)value[0]).SequenceEqual(Enumerable.Range(24, preparation.LabelMaps.Count)), "Original146 text slots");
                prepares++;
                foreach (var choice in row["selections"])
                {
                    owner.RestoreSnapshot(row["after"].ToObject<LovePlusLoverDateSpotSelection.Snapshot>());
                    var selected = owner.Select((uint)choice["choice"], (byte)choice["script_replay"]);
                    Require((selected?.Map ?? -321) == (int)choice["map"], "Original147 selected map/817");
                    Require((selected?.CinemaFlag ?? true) == ((int)choice["cinema_flag"] != 0), "Original147 cinema flag");
                    Compare(owner, choice["after"]);
                    selections++;
                }
            }
            foreach (var sequence in proof["sequences"])
            {
                var owner = new LovePlusLoverDateSpotSelection();
                var input = ReadInput(sequence["input"]);
                foreach (var row in sequence["steps"])
                {
                    var draws = 0;
                    owner.Prepare((int)sequence["map"], input, bound => { draws++; return (uint)sequence["input"]["raw_random"]; });
                    Compare(owner, row["before"]);
                    var selected = owner.Select(1);
                    Require(unchecked((uint)selected.Map) == (uint)row["selected"], "Original consecutive147 result");
                    Require(draws == (int)row["draws"], "Original consecutive146 RNG");
                    Compare(owner, row["after"]);
                    prepares++; selections++;
                }
            }
            //147's parent3 flag is the selected menu index, not the submap.
            var cinema = new LovePlusLoverDateSpotSelection();
            var snapshot = cinema.CaptureSnapshot();
            snapshot.parent_map = 3; snapshot.submaps[0] = 10201;
            cinema.RestoreSnapshot(snapshot);
            Require(cinema.Select(1).CinemaFlag == true && cinema.Select(0).CinemaFlag == false, "Original cinema selection flag");
            Debug.Log("LOVEPLUS_LOVER_DATE_SPOT_SELECTION_OK prepares=" + prepares + " selections=" + selections +
                "; original146/147 owner comparison, no complete DatePlay claim.");
        }

        private static void VerifyCommandOwners()
        {
            var dateAbsent = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null));
            Require(Execute(dateAbsent, LoverDateScriptSmokeTest.Call(146, 103)) == 0 &&
                    Execute(dateAbsent, LoverDateScriptSmokeTest.Call(147, 8, 2)) == 2 &&
                    Execute(dateAbsent, LoverDateScriptSmokeTest.Call(817, 9)) == uint.MaxValue,
                "Missing Date owner did not return the original 146/147/817 results.");

            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var snapshot = new LovePlusLoverDateScriptState(replay == 0).CaptureSnapshot();
                snapshot.remembered_map = -321;
                snapshot.spot_selection.parent_map = 3;
                snapshot.spot_selection.count = 2;
                snapshot.spot_selection.submaps[0] = 10201;
                snapshot.spot_selection.submaps[1] = 10202;
                snapshot.spot_selection.keys[0] = 1;
                snapshot.spot_selection.keys[1] = 2;
                var state = LovePlusLoverDateScriptState.Restore(snapshot);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var game = NewGame();
                var runtime = new ScenarioRuntime(game, commands);
                using var stage = Bind(commands, runtime, state, 0, replay);
                Require(Execute(runtime, LoverDateScriptSmokeTest.Call(147)) == 0 && state.SelectedSpot == -321,
                    "Zero-argument 147 mutated Date+e.");
                Require(Execute(runtime, LoverDateScriptSmokeTest.Call(147, 42, 1)) == 2 &&
                        Execute(runtime, LoverDateScriptSmokeTest.Call(817, 999)) == (replay == 0 ? 10201u : unchecked((uint)-321)) &&
                        state.CinemaSelection == (replay == 0 ? 1u : 0u) &&
                        state.CaptureSnapshot().spot_selection.used[1] == (replay == 0 ? 1 : 0),
                    "147/817 lost original arity, signed value, real selection or Process replay gate.");
                Require(Execute(runtime, LoverDateScriptSmokeTest.Call(147, 2)) == 1 &&
                        state.SelectedSpot == (replay == 0 ? 10202 : -321) && state.CinemaSelection == 0,
                    "147 did not mark a second program independently of DateContext replay.");
                Require(Execute(runtime, LoverDateScriptSmokeTest.Call(147, 0x10001)) == 1 &&
                        state.SelectedSpot != 10201 && state.CinemaSelection == 0,
                    "147 truncated the one-based choice to its low sixteen bits.");

                var foreign = new ScenarioRuntime(game, commands);
                Require(Run(foreign, new[] { LoverDateScriptSmokeTest.Call(147, 1) }) == ScenarioRuntimeStatus.Faulted,
                    "147 accepted another stage VM.");
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                Require(Run(runtime, new[] { LoverDateScriptSmokeTest.Call(146, 103) }) == ScenarioRuntimeStatus.Faulted,
                    "146 accepted a different ScriptProcess.");
                runtime.LoverScriptProcess = stage.Process;
                stage.Dispose();
                var selected = state.SelectedSpot;
                Require(Run(runtime, new[] { LoverDateScriptSmokeTest.Call(147, 1) }) == ScenarioRuntimeStatus.Faulted &&
                        Run(runtime, new[] { LoverDateScriptSmokeTest.Call(817) }) == ScenarioRuntimeStatus.Faulted &&
                        state.SelectedSpot == selected, "Retired Date stage still published its spot selection.");
            }
        }

        private static int VerifyFormalCallSites(string root)
        {
            var content = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            if (string.IsNullOrEmpty(content)) content = Path.Combine(root, "build/LovePlusContent/v1");
            var counts = new Dictionary<long, int> { [146] = 0, [147] = 0, [817] = 0, [858] = 0 };
            for (var girl = 0; girl < 3; girl++)
            foreach (var suffix in new[] { "900", "912" })
            {
                var script = "tka"[girl] + suffix;
                using var file = File.OpenRead(Path.Combine(content, "scenarios/script", script + ".scenario.json.gz"));
                using var gzip = new GZipStream(file, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var doc = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Require(doc.source.Replace('\\', '/').EndsWith("/script/" + script + ".sbin2", StringComparison.Ordinal),
                    "Spot regression requires the original formal bank " + script);
                foreach (var obj in doc.objects)
                foreach (var block in obj.blocks)
                foreach (var operation in block.operations.Where(op => op.op == "call_native" && counts.ContainsKey(op.function_id)))
                {
                    VerifyFormalOperation(girl, suffix, block, operation);
                    counts[operation.function_id]++;
                }
            }
            Require(counts[146] == 45 && counts[147] == 27 && counts[817] == 18 && counts[858] == 54,
                "Formal Date spot command sites changed.");
            return counts.Values.Sum();
        }

        private static void VerifyFormalOperation(int girl, string bank, ScenarioBasicBlock block, ScenarioOperation operation)
        {
            var game = NewGame();
            var state = new LovePlusLoverDateScriptState();
            state.SetPart(36);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(game, commands);
            IReadOnlyList<short> labels = Array.Empty<short>();
            using var stage = Bind(commands, runtime, state, girl, 0, maps => labels = maps);
            stage.Process.SetBackground(474, 474);
            runtime.ScriptBackground = 474;
            LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 474, 474);
            var args = operation.arguments;
            Require(args.Length == (operation.function_id == 817 ? 0 : 1) && args.Length == operation.argument_count &&
                    (bank == "900" || operation.function_id == 858), "Formal site has unexpected operands or bank.");
            var input = operation.function_id == 146 ? 103u : operation.function_id == 858 ? 474u : 2u;
            var operations = new List<ScenarioOperation>();
            var operand = args.Length == 0 ? null : args[0].value;
            if (operand?.kind == "slot_read")
            {
                if (operand.domain == "local") operations.Add(new ScenarioOperation
                {
                    op = "slot_write", domain = operand.domain, slot = operand.slot,
                    value = new ScenarioExpression { kind = "constant", value = input }
                });
                operations.Add(new ScenarioOperation
                {
                    op = "slot_snapshot", domain = operand.domain, slot = operand.slot,
                    source_offsets = new[] { operand.source_offset }
                });
            }
            else if (operand?.kind == "operation_result")
            {
                var read = block.operations.Single(op => op.source_offsets.Contains(operand.source_offset));
                Require(read.function_id == 56, "858 no longer reads the original background query.");
                operations.Add(read);
            }
            else Require(operand == null || operand.kind == "constant" && (uint)operand.value == 1,
                "Formal spot operand shape changed.");

            if (operation.function_id is 147 or 817)
            {
                Require(Execute(runtime, LoverDateScriptSmokeTest.Call(146, 103)) == 6, "Formal fixture could not open original map103.");
                if (operation.function_id == 817) Execute(runtime, LoverDateScriptSmokeTest.Call(147, 2));
            }
            operations.Add(operation);
            var expected = operation.function_id == 146 ? 6u : operation.function_id == 817 ? 10502u : 1u;
            Require(Run(runtime, operations, new[] { input }) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == expected,
                "Formal spot command had an unexpected result at " + operation.source_offsets[0] + ": " + runtime.Error);
            if (operation.function_id == 146)
                Require(labels.SequenceEqual(new short[] { 10501, 10502, 10503, 10504, 10505, 10506 }),
                    "146 did not publish all six labels to the bound host.");
            if (operation.function_id == 147)
                Require(state.SelectedSpot == (operand.kind == "constant" ? 10501 : 10502),
                    "Formal 147 did not commit its actual argument into Date+e.");
        }

        private static LovePlusLoverDateStageContext Bind(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverDateScriptState state, int girl, byte replay, Action<IReadOnlyList<short>> labels = null)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 103, new DateTime(2012, 4, 15, 20, 0, 0), 20, 0);
            return LovePlusLoverDateStageCommands.Configure(commands, runtime, state,
                new LovePlusLoverDateEvaluationState(state.IsReplay), entry, progression.LoverMode,
                new LovePlusLoverCalendar(null, new DateTime(2012, 4, 9), girl), progression.FriendMode.MailCallbacks,
                progression.Relationship, replay, setSpotLabels: labels);
        }

        private static ScenarioGameState NewGame()
        {
            var game = new ScenarioGameState();
            game.NativeWeather.date = new LovePlusNativeDateWeatherState { selected = 0, baseline = 2 };
            game.WriteBitFlag(0x04000029, 1);
            return game;
        }

        private static ScenarioRuntimeStatus Run(ScenarioRuntime runtime, IEnumerable<ScenarioOperation> operations, uint[] input = null)
        {
            var local = operations.ToArray();
            var result = new ScenarioExpression
                { kind = "operation_result", operation = "call_native", source_offset = local.Last().source_offsets[0] };
            return runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = local,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            }, arguments: input);
        }

        private static uint Execute(ScenarioRuntime runtime, ScenarioOperation operation) => LoverDateScriptSmokeTest.Execute(runtime, operation);

        private static LovePlusLoverDateSpotSelection.Input ReadInput(JToken input) =>
            new LovePlusLoverDateSpotSelection.Input((uint)input["year"], (sbyte)input["month"],
                (sbyte)input["day"], (sbyte)input["hour"], (bool)input["flags_present"],
                (int)input["block_special"] != 0, (byte)input["context_replay"], (byte)input["cached_random"],
                (uint)input["stage"], (uint)input["weather"], (uint)input["return_weather"]);

        private static void Compare(LovePlusLoverDateSpotSelection owner, JToken expected)
        {
            var state = owner.CaptureSnapshot();
            Require(state.count == (uint)expected["count"] && state.parent_map == (short)expected["parent_map"] &&
                state.used.SequenceEqual(expected["used"].Select(value => (byte)value)) &&
                state.submaps.SequenceEqual(expected["submaps"].Select(value => (short)value)) &&
                state.keys.SequenceEqual(expected["keys"].Select(value => (uint)value)), "Original date menu differs: " + expected);
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
