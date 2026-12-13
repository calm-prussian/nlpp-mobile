using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateRainyMapSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/lover_date_rainy_map_native.json")));
            Require((string)doc["schema"] == "loveplus-lover-date-rainy-map-native-v1", "Wrong rainy map oracle.");
            var calendar = new LovePlusLoverCalendar(new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14),
                new DateTime(2012, 4, 9), 0);
            var descriptorCount = 0;
            foreach (var row in doc["ui_cases"])
            {
                var input = row["input"];
                var game = History((int)input["history_flags"], (int)input["history_experience"]);
                var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(
                    (int)input["year"], (int)input["month"], (int)input["day"], (int)input["scheduled_hour"], 0, 0));
                var excluded = input["ui_excluded"].ToObject<int[]>();
                var candidates = LovePlusLoverDateRainyMapSelection.BuildCandidates(game, clock,
                    (uint)input["selected_weather"], calendar, excluded[0], excluded[1]);
                var actual = candidates.Any(candidate => candidate.Spot == (int)row["spot"]);
                Require(actual == ((int)row["enabled"] != 0) && actual == ((int)row["selectable"] != 0),
                    "TownMapSpot mode6 descriptor differs: " + row);
                descriptorCount++;
            }
            var selectedCount = 0;
            foreach (var row in doc["selected_read_cases"])
            {
                //The absent ScriptProcess branch is native-only; this bound
                //component represents a present process even without an open UI.
                if (!(bool)row["script_present"]) continue;
                var game = History(1, 10);
                var menu = Selection(game, () => 2u, calendar);
                menu.RestoreSnapshot(new LovePlusLoverDateRainyMapSelection.Snapshot { selected_map = unchecked((short)(int)row["stored"]) });
                var commands = new NativeCommandRegistry(); menu.Configure(commands, (byte)row["replay"]);
                var runtime = new ScenarioRuntime(game, commands);
                Require(Execute(runtime, Call(818, row["native_arguments"].ToObject<uint[]>())) == (uint)row["result"],
                    "818 signed-short persistence/replay differs: " + row);
                selectedCount++;
            }
            var lifecycleCount = VerifyLifecycle(doc, calendar);
            var globalCount = VerifyCompletionGlobals(doc, calendar);
            VerifySnapshotsAndEmptyMenu(calendar);
            VerifySharedProcessResult(calendar);
            var weatherCount = VerifyProcessWeather(doc);
            Debug.Log("LOVEPLUS_LOVER_DATE_RAINY_MAP_OK descriptors=" + descriptorCount + " selected=" + selectedCount +
                " lifecycle=" + lifecycleCount + " weather=" + weatherCount +
                " globals=" + globalCount +
                "; native124 opens before native1 waits; captured candidates/weather; signed818; no automatic fallback.");
        }

        private static void VerifySharedProcessResult(LovePlusLoverCalendar calendar)
        {
            var time = new DateTime(2026, 7, 25, 12, 0, 0);
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0); appointments.SelectDate(time); appointments.SelectSpot(201);
            appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, time);
            var game = History(1, 10);
            var date = new LovePlusLoverDateScriptState();
            var process = new LovePlusLoverScriptProcessState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var first = new ScenarioRuntime(game, commands);
            var stage = new LovePlusLoverDateStageContext(date, entry);
            stage.Bind(first);
            stage.BindProcess(commands, process);
            first.ScriptWeather = 0;
            stage.BindRainyMap(commands, first, calendar, _ => { });
            var menu = stage.RainyMap;
            var ticket = menu.Begin();
            var chosen = menu.Candidates[0].Spot;
            Require(menu.TryComplete(ticket, chosen) && menu.SelectedMap == -1 &&
                !menu.PollCompletion(first) && menu.PollCompletion(first) && menu.SelectedMap == chosen,
                "The retained 124 poll must publish exactly one selection.");
            stage.Dispose();

            var nextCommands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(game, nextCommands);
            using var nextStage = new LovePlusLoverDateStageContext(date, entry);
            nextStage.Bind(next);
            nextStage.BindProcess(nextCommands, process);
            Require(Execute(next, Call(818)) == (uint)chosen && !menu.TryComplete(ticket, -1),
                "818 lost its Process result when the previous stage retired.");
            var fresh = new ScenarioRuntime(game, LovePlusNativeCommands.CreateDefault(null));
            Require(Execute(fresh, Call(818)) == uint.MaxValue, "A new Process borrowed an old map result.");
        }

        private static int VerifyLifecycle(JObject doc, LovePlusLoverCalendar calendar)
        {
            var count = 0;
            foreach (var row in doc["lifecycle_cases"])
            {
                var args = row["arguments"].ToObject<uint[]>();
                if (!(bool)row["script_present"] || args.Length == 0 || args[0] != 6 ||
                    args.Length >= 3 && (args[2] & 0xffff) != 0) continue;
                var game = History(1, 10);
                game.WriteGlobal(1, (uint)row["initial_global1"]);
                var menu = Selection(game, () => 2u, calendar);
                menu.RestoreSnapshot(new LovePlusLoverDateRainyMapSelection.Snapshot { selected_map = 321 });
                var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () => menu.PendingTicket);
                menu.Configure(commands, (byte)row["replay"]);
                var runtime = new ScenarioRuntime(game, commands);
                var passedOpen = false;
                commands.Register(65500, c => { passedOpen = true; return ScenarioCommandResult.Completed(); });
                var status = runtime.Start(MenuProgram(row["vm_push_arguments"].ToObject<uint[]>()));
                Require(passedOpen, "124 suspended before the following native1.");
                Require(game.ReadGlobal(1) == (uint)row["pending_global1"], "Opening124 rewrote global1 before UI completion.");
                if ((byte)row["replay"] != 0)
                {
                    Require(status == ScenarioRuntimeStatus.Completed && !menu.IsPending &&
                        menu.SelectedMap == (short)row["opened"]["result_word"] && runtime.ReturnValue == (uint)row["pending_read"],
                        "124 replay must preserve the preceding closed menu selection.");
                    count++;
                    continue;
                }
                Require(status == ScenarioRuntimeStatus.Suspended && runtime.PendingTicket == menu.PendingTicket &&
                    menu.NativeSelectedMap == (uint)row["pending_read"] && menu.MenuWeather == (uint)row["opened"]["ui_weather"] &&
                    menu.MenuClock.hour == (byte)row["opened"]["ui_clock"]["hour"] && menu.MenuClock.minute == 0,
                    "124 process snapshot/reset or native1 wait differs.");
                Require(!menu.TryComplete(new ScenarioAsyncTicket(ScenarioTicketKind.Platform), 205) &&
                    !menu.TryComplete(menu.Ticket, 1) && game.ReadGlobal(1) == (uint)row["pending_global1"],
                    "Menu accepted an unrelated/ineligible selection or changed global1 on rejection.");
                var selected = (int)row["supplied_ui_selection"];
                //The native oracle can inject an ineligible UI result directly.
                //The real UI and this host guard selection before its callback.
                if (selected == 1) continue;
                if ((int)row["supplied_ui_state"] < 6)
                {
                    Require(menu.IsPending && menu.NativeSelectedMap == (uint)row["after_read"] &&
                        game.ReadGlobal(1) == (uint)row["global1_after"], "Unfinished UI exposed a selection or wrote global1.");
                    count++;
                    continue;
                }
                var ticket = menu.PendingTicket;
                Require(menu.TryComplete(ticket, selected) && game.ReadGlobal(1) == (uint)row["global1_after"] &&
                    runtime.Resume(ticket, 0) == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == (uint)row["after_read"] && menu.NativeSelectedMap == (uint)row["after_read"] &&
                    game.ReadGlobal(1) == (uint)row["global1_after"],
                    "Closed menu result differs from native818.");
                var date = new LovePlusLoverDateScriptState();
                date.Configure(commands);
                Execute(runtime, Call(840, menu.NativeSelectedMap));
                Require(date.MainMap == (short)row["main_after_840"], "840 replaced completed -1 with a fallback map.");
                count++;
            }
            return count;
        }

        private static int VerifyCompletionGlobals(JObject doc, LovePlusLoverCalendar calendar)
        {
            Require((string)doc["global1_descriptor"] == "44000004", "Oracle did not use the real common global1 descriptor.");
            var count = 0;
            foreach (var row in doc["global_completion_cases"])
            {
                var game = History(1, 10);
                game.WriteGlobal(1, (uint)row["initial_global1"]);
                var menu = Selection(game, () => (uint)row["opened"]["ui_weather"], calendar);
                var ticket = menu.Begin();
                Require(game.ReadGlobal(1) == (uint)row["pending_global1"], "Begin modified the global completion result.");
                if ((int)row["supplied_ui_state"] >= 6)
                    Require(menu.TryComplete(ticket, (int)row["supplied_ui_selection"]), "Original valid menu result was rejected.");
                Require(game.ReadGlobal(1) == (uint)row["global1_after"], "Original common global1 completion write differs.");
                menu.Dispose();
                Require(game.ReadGlobal(1) == (uint)row["global1_after"] && !menu.TryComplete(ticket, -1),
                    "Disposing the UI published a completion result.");
                count++;
            }
            return count;
        }

        private static void VerifySnapshotsAndEmptyMenu(LovePlusLoverCalendar calendar)
        {
            var game = History(1, 10);
            uint weather = 0;
            var menu = Selection(game, () => weather, calendar);
            var oldTicket = menu.Begin();
            Require(menu.Candidates.Any(row => row.Spot == 2) && menu.Candidates.Any(row => row.Spot == 101) &&
                menu.Candidates.Any(row => row.Spot == 301), "Mode6 incorrectly inherited business or ability gates.");
            var spots = menu.Candidates.Select(row => row.Spot).ToArray();
            weather = 2;
            for (var i = 0; i < 112; i++) game.WriteNativeValue(0xa5f60100u + (uint)i, 0);
            Require(menu.MenuWeather == 0 && menu.Candidates.Select(row => row.Spot).SequenceEqual(spots),
                "An open menu read mutable weather/history again.");
            var snapshot = JsonConvert.DeserializeObject<LovePlusLoverDateRainyMapSelection.Snapshot>(
                JsonConvert.SerializeObject(menu.CaptureSnapshot()));
            var restored = Selection(game, () => weather, calendar);
            restored.RestoreSnapshot(snapshot);
            snapshot.candidates[0] = -100;
            Require(restored.Candidates.Select(row => row.Spot).SequenceEqual(spots) &&
                !restored.TryComplete(oldTicket, 2) && restored.TryComplete(restored.Ticket, 2),
                "Pending snapshot aliases input, reused an old ticket, or recomputed captured candidates.");
            var closed = Selection(game, () => weather, calendar);
            closed.RestoreSnapshot(restored.CaptureSnapshot());
            Require(!closed.IsPending && closed.NativeSelectedMap == 2, "Closed selection did not persist.");
            var emptyTicket = closed.Begin();
            Require(closed.IsPending && closed.Candidates.Count == 0 && closed.SelectedMap == -1 &&
                !closed.TryComplete(emptyTicket, 205) && game.ReadGlobal(1) == 0 &&
                closed.TryComplete(emptyTicket, -1) && closed.NativeSelectedMap == uint.MaxValue && game.ReadGlobal(1) == 1,
                "Empty manual menu invented a destination or lost completed-without-selection semantics.");
            var before = JsonConvert.SerializeObject(closed.CaptureSnapshot());
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 9 } })
            {
                var commands = new NativeCommandRegistry(); closed.Configure(commands);
                var runtime = new ScenarioRuntime(game, commands);
                Require(runtime.Start(MenuProgram(args)) == ScenarioRuntimeStatus.Faulted &&
                    JsonConvert.SerializeObject(closed.CaptureSnapshot()) == before,
                    "Unsupported map mode silently opened a different menu.");
            }
            //Native124's clock mask was restored with the telephone selectors.
            //Frozen original row month7/hour18/mask16/mode6 selects noon.
            using (var masked = Selection(game, () => weather, calendar))
            {
                var commands = new NativeCommandRegistry(); masked.Configure(commands);
                var runtime = new ScenarioRuntime(game, commands);
                Require(Execute(runtime, Call(124, 16, 205, 6)) == 3 &&
                    masked.IsPending && masked.MenuClock.year == 2026 && masked.MenuClock.month == 7 &&
                    masked.MenuClock.day == 25 && masked.MenuClock.hour == 12 && masked.MenuClock.minute == 0 &&
                    masked.MenuClock.second == 0,
                    "Supported native124 clock mask lost its original noon selection.");
            }
            game.WriteGlobal(1, 77);
            var abandonedTicket = closed.Begin();
            var selectedBeforeExit = closed.SelectedMap;
            closed.Dispose();
            Require(!closed.IsPending && closed.SelectedMap == selectedBeforeExit &&
                !closed.TryComplete(abandonedTicket, -1) && game.ReadGlobal(1) == 77,
                "Stage exit completed or retained the old menu ticket/global write.");
            var reopened = false;
            try { closed.Begin(); reopened = true; }
            catch (ObjectDisposedException) { }
            Require(!reopened, "Disposed stage menu was reopened.");
            restored.Dispose();
            Require(restored.SelectedMap == 2 && game.ReadGlobal(1) == 77, "Dispose altered a completed selection/global result.");
        }

        private static int VerifyProcessWeather(JObject doc)
        {
            var appointments = new LovePlusLoverAppointmentState();
            appointments.BeginDraft(0); appointments.SelectDate(new DateTime(2026, 7, 25, 12, 0, 0));
            appointments.SelectSpot(205); appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, new DateTime(2026, 7, 25, 18, 43, 29));
            var count = 0;
            foreach (var row in doc["process_weather_cases"])
            {
                var game = new ScenarioGameState();
                game.NativeWeather.date = new LovePlusNativeDateWeatherState { baseline = 3, selected = 1 };
                var date = new LovePlusLoverDateScriptState((int)row["context_replay"] != 0);
                date.SetPart((uint)row["stage"]);
                var commands = new NativeCommandRegistry();
                var runtime = new ScenarioRuntime(game, commands) { ScriptWeather = 77 };
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    ProcessPresent = (bool)row["script_present"]
                });
                new LovePlusLoverDateWeatherContext(date, game, entry, null).Configure(commands, runtime);
                Require(Execute(runtime, Call(181, (uint)row["requested"])) == 1, "181 did not preserve its argument count.");
                Require(game.NativeWeather.date.selected == (uint)row["selected_after"] &&
                    runtime.ScriptWeather == (uint)row["script_weather_after"], "181 process weather copy differs: " + row);
                count++;
            }
            foreach (var raw in new[] { 0u, 3u, 4u, 257u, uint.MaxValue })
            {
                var game = new ScenarioGameState();
                game.NativeWeather.date = new LovePlusNativeDateWeatherState { baseline = raw, selected = 2 };
                var date = new LovePlusLoverDateScriptState(true); date.SetPart(25);
                var runtime = new ScenarioRuntime(game, new NativeCommandRegistry());
                var stage = new LovePlusLoverDateStageContext(date, entry); stage.Bind(runtime);
                Require(runtime.ScriptWeather == raw, "Stage entry truncated the original full-word weather copy.");
                game.NativeWeather.date = null;
                stage.Bind(runtime);
                Require(runtime.ScriptWeather == null, "Rebind retained a removed weather owner's process input.");
            }
            var ordinaryState = new ScenarioGameState();
            var oldDate = new LovePlusNativeDateWeatherState { selected = 2, baseline = 3 };
            ordinaryState.NativeWeather.date = oldDate;
            var ordinary = new ScenarioRuntime(ordinaryState, LovePlusNativeCommands.CreateDefault(null))
            { ScriptWeather = 77 };
            Require(Execute(ordinary, Call(181, 0)) == 1 && ordinary.ScriptWeather == 77 && oldDate.selected == 2,
                "181 with no Date or Process mutated stale weather.");
            LovePlusReviewedStateQueryCommands.Bind(ordinary, new LovePlusReviewedStateQueryCommands.Inputs());
            Require(Execute(ordinary, Call(181, 0, 0)) == 2 && ordinary.ScriptWeather == 1 && oldDate.selected == 2,
                "181's ordinary Process borrowed a previous Date weather owner or changed the argument count.");
            return count;
        }

        private static ScenarioGameState History(int flags, int experience)
        {
            var game = new ScenarioGameState();
            for (var i = 0; i < 112; i++) game.WriteNativeValue(0xa5f60100u + (uint)i, (uint)(flags | experience << 8));
            return game;
        }

        private static LovePlusLoverDateRainyMapSelection Selection(ScenarioGameState game, Func<uint?> weather,
            LovePlusLoverCalendar calendar) => new LovePlusLoverDateRainyMapSelection(game,
                LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, 7, 25, 18, 43, 29)), weather, calendar, _ => { });

        private static ScenarioObjectIr MenuProgram(uint[] arguments)
        {
            var operations = new[] { Call(124, arguments), Call(65500), Call(1), Call(818) };
            for (var i = 0; i < operations.Length; i++) operations[i].source_offsets = new[] { i * 2, i * 2 + 1 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 6 };
            return new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock
                {
                    label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result }
                } }
            };
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
