using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDatePreparationSmokeTest
    {
        // Explicit stage-host boundary fixtures, not a claim of natural DatePlay entry.
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var angerProof = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                Path.Combine(root, "tools/data/lover_date_evaluation_native.json")));
            foreach (var row in angerProof["anger"])
            {
                var state = new ScenarioGameState();
                var anger = new LovePlusLoverDateAngerState(state);
                Require(!anger.IsAvailable, "Missing legacy anger counter became zero.");
                anger.InitializeNewSave();
                state.WriteNativeValue(LovePlusLoverDateAngerState.CountKey, (uint)row[1]);
                var clone = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
                var clonedAnger = new LovePlusLoverDateAngerState(clone);
                clonedAnger.Increment((int)row[0] != 0);
                Require(clonedAnger.Count == (int)row[2] && anger.Count == (int)row[1],
                    "Original anger counter/replay/transaction isolation differs.");
            }
            var native = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                Path.Combine(root, "tools/data/lover_date_power_native.json")))["consumption"].ToObject<int[][]>();
            foreach (var row in native)
            {
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, row[axis]);
                var host = new LovePlusLoverDatePreparation(state, new LovePlusLoverItemInventory(), 0,
                    new[] { 0, 0, 0, 0 }, grades => false, false);
                host.SelectAbility(new[] { row[4], row[5], row[6], row[7] });
                for (var axis = 0; axis < 4; axis++) Require(abilities.Get(axis) == row[8 + axis], "ARM selected ability differs.");
                for (uint selector = 0; selector < 18; selector++)
                    Require(host.ScriptState.GetActionPlan(selector) == (host.Power.HasEffect((int)selector) ? 1 : 0),
                        "Ability selection did not publish the original action plan.");
                host.ApplyRemainingAbility();
                for (var axis = 0; axis < 4; axis++) Require(abilities.Get(axis) == row[20 + axis], "ARM remaining ability differs.");
                host.RestoreOriginalAbility();
                for (var axis = 0; axis < 4; axis++) Require(abilities.Get(axis) == row[12 + axis], "ARM raw ability snapshot differs.");
            }
            CheckLateArrivalFactory();
            CheckStartBinding();
            CheckAbilitySelectionTask();
            CheckAbilitySelectionPublication();
            CheckRegisteredAbilitySelection();
            var count = 0;
            foreach (var mode in new[] { 0, 1, 2 }) //empty, gift, cancelled gift selector
            {
                var live = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(live);
                var raw = new[] {128,171,213,255};
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, raw[axis]);
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var state = ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
                var progression = new LovePlusProgressionState();
                var liveLover = progression.LoverMode;
                liveLover.CompleteConfession(0, progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var loverBaseline = JsonConvert.SerializeObject(liveLover.CaptureSnapshot());
                var transactionLover = LovePlusLoverModeState.FromSnapshot(liveLover.CaptureSnapshot());
                var liveInventory = new LovePlusLoverItemInventory();
                if (mode != 0) liveInventory.RecordPurchase(4, 2012, 4, 9);
                var inventoryBaseline = JsonConvert.SerializeObject(liveInventory);
                var inventory = liveInventory.Copy();
                var host = new LovePlusLoverDatePreparation(state, inventory, 0,
                    new[] { 4, 4, 4, 4 }, grades => grades[0] >= 2, true);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, 0x1003840001000000UL);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Date preparation fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(state, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                var preparationClock = new DateTime(2012, 4, 15, 12, 0, 0);
                runtime.BindScriptClock(preparationClock);
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                    { CalendarMode = 1, Clock = () => preparationClock });
                var selectedAbility = 0;
                var selectedGift = 0;
                state.WriteNativeValue(LovePlusScriptUmbrella.TypeStateKey, 3);
                host.Configure(commands, runtime, preparationClock, id =>
                {
                    if (id == 135)
                    {
                        host.SelectAbility(new[] { 1, 2, 3, 4 }); selectedAbility++;
                        var beforeEffects = JsonConvert.SerializeObject(host.ScriptState.CaptureSnapshot());
                        var rejected = false;
                        try { host.CompletePreparation(transactionLover); } catch (InvalidOperationException) { rejected = true; }
                        Require(rejected && JsonConvert.SerializeObject(host.ScriptState.CaptureSnapshot()) == beforeEffects,
                            "Date start effects ran before preparation VM ended.");
                    }
                    else if (id == 968) { host.SelectGift(mode == 2 ? (int?)null : 4); selectedGift++; }
                    else throw new InvalidOperationException("Unexpected preparation selector.");
                    return ScenarioCommandResult.Completed();
                });
                Require(state.ReadNativeValue(LovePlusScriptUmbrella.TypeStateKey) == 3 && new LovePlusLoverScriptProcessState().UmbrellaMode == 1,
                    "Fresh process must own its umbrella mode without overwriting saved compatibility keys.");
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                {
                    // Original cancellation returns to "take a gift?", rather
                    // than exiting preparation. Decline on that second prompt.
                    var choice = runtime.PendingTicket.Kind == ScenarioTicketKind.Choice && mode == 2 && selectedGift != 0 ? 2u : 1u;
                    status = runtime.Resume(runtime.PendingTicket, choice);
                }
                Require(status == ScenarioRuntimeStatus.Completed, "Stage1 mode=" + mode + " status=" + status +
                    " steps=" + runtime.ExecutedSteps + " ticket=" + runtime.PendingTicket + " error=" + runtime.Error +
                    " location=" + JsonConvert.SerializeObject(runtime.CaptureDebugSnapshot().location));
                Require(selectedAbility == 1 && host.Stage == 2 && state.ReadBitFlag(0x04000610) == 1,
                    "Original135/133 preparation chain was not executed.");
                Require(host.ScriptState.Stage == host.Stage, "Preparation discarded its DatePlay stage owner.");
                foreach (var skill in host.Power.Skills)
                    Require(host.ScriptState.CheckDateEffect(skill), "Preparation did not transfer selected date skills.");
                host.CompletePreparation(transactionLover);
                var dateSnapshot = host.ScriptState.CaptureSnapshot();
                Require(dateSnapshot.invite_to_eat_rest == (host.Power.HasEffect(7) ? 2 : host.Power.HasEffect(6) ? 1 : 0),
                    "Preparation completion lost its original ability effects.");
                var effectsApplied = JsonConvert.SerializeObject(dateSnapshot);
                var duplicateRejected = false;
                try { host.CompletePreparation(transactionLover); } catch (InvalidOperationException) { duplicateRejected = true; }
                Require(duplicateRejected && JsonConvert.SerializeObject(host.ScriptState.CaptureSnapshot()) == effectsApplied,
                    "Preparation start effects were applied twice.");
                Require(JsonConvert.SerializeObject(liveLover.CaptureSnapshot()) == loverBaseline,
                    "Date start published its temporary Lover before the date completed.");
                var later = LovePlusLoverDateScriptState.Restore(host.ScriptState.CaptureSnapshot());
                later.SetPart(10);
                Require(host.Stage == 2 && later.Stage == 10, "Later-stage snapshot changed preparation transaction.");
                Require(selectedGift == (mode == 0 ? 0 : 1), "Original997 gift gate differs.");
                Require(host.PresentToTake == (mode == 1 ? 4 : 513), "Original998 gift binding differs.");
                var laterCommands = LovePlusNativeCommands.CreateDefault(null);
                later.Configure(laterCommands);
                Require(LoverDateScriptSmokeTest.Execute(new ScenarioRuntime(state, laterCommands),
                    LoverDateScriptSmokeTest.Call(999)) == (uint)host.PresentToTake,
                    "The gift selected by original p900 was lost in a later stage VM");
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline &&
                    JsonConvert.SerializeObject(liveInventory) == inventoryBaseline, "Preparation published before date completion.");
                var temporary = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) Require(temporary.Get(axis) == (axis + 1) * 42, "Temporary ability grade mismatch.");
                host.ApplyRemainingAbility();
                for (var axis = 0; axis < 4; axis++) Require(temporary.Get(axis) == 84, "Remaining ability mismatch.");
                host.RestoreOriginalAbility();
                for (var axis = 0; axis < 4; axis++) Require(temporary.Get(axis) == raw[axis], "Replay raw ability restore mismatch.");
                count++;
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_PREPARATION_OK: " + count + " original p900 stage1 paths; " + native.Length + " native ability allocations; 12 anger owner cases; next stage2 remains uncommitted.");
        }
        private static void CheckLateArrivalFactory()
        {
            // Original map1 has a morning requirement2 and afternoon requirement0.
            // Both enter at12:59; only the appointment time changes the skill gate.
            var profile = new LovePlusPlayerProfile("主人", "公", "しゅじん", "こう", 4, 14);
            var confession = new DateTime(2012, 4, 9);
            var executed = new DateTime(2012, 4, 15, 12, 59, 0);
            var calendar = new LovePlusLoverCalendar(profile, confession, 0);
            foreach (var hour in new[] { 11, 12 })
            {
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
                var owner = LovePlusLoverDatePreparation.CreateOrdinary(game, new LovePlusLoverItemInventory(),
                    profile, confession, executed, new DateTime(2012, 4, 15, hour, 0, 0), 1, calendar);
                owner.SelectAbility(new[] { 5, 5, 0, 3 });
                var expected = hour == 11 ? new[] { 10, 28, 28 } : new[] { 10, 13, 20 }; //3ab688 explicit input5/5/0/3,biorhythm5/5/5/5
                Require(owner.Power.Skills.SequenceEqual(expected), "Late arrival used execution hour for appointment skill eligibility.");
                Require(owner.ScriptState.Destination == 1 && owner.ScriptState.CaptureSnapshot().extra_map == -1,
                    "Date entry replaced an absent additional destination with the appointment map.");
                Require(owner.ScriptState.Hunger == 4, //3b0078 at12:59, table index9;11:00 would be2.
                    "Date entry Hunger used appointment hour.");
            }
        }
        private static void CheckStartBinding()
        {
            var game = new ScenarioGameState();
            var statistics = new LovePlusLoverStatisticsState(game);
            statistics.InitializeNewSave();
            var host = new LovePlusLoverDatePreparation(game, new LovePlusLoverItemInventory(), 0,
                new[] { 0, 0, 0, 0 }, _ => false, false);
            var executed = new DateTime(2012, 4, 15, 12, 0, 0);
            for (var i = 0; i < 2; i++)
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                host.Configure(commands, new ScenarioRuntime(game, commands), executed,
                    _ => ScenarioCommandResult.Completed());
                Require(statistics.TryReadDateStartCounter(0, out var total, out var previous) && total == 1 && previous == 0 &&
                    statistics.TryReadDateStartCounter(1, out var ordinary, out previous) && ordinary == 1 && previous == 0 &&
                    statistics.TryReadLatestDateClock(out var clock) && clock.hour == 12 && clock.day == 15,
                    "Preparation rebinding duplicated start counters or lost execution clock");
            }
        }

        private static void CheckAbilitySelectionTask()
        {
            var game = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(game);
            for (var axis = 0; axis < 4; axis++) abilities.Set(axis, 255);
            var owner = new LovePlusLoverDatePreparation(game, new LovePlusLoverItemInventory(), 0,
                new[] { 0, 0, 0, 0 }, _ => false, false);
            string Snapshot() => JsonConvert.SerializeObject(new
            { state = game.CaptureSnapshot(), date = owner.ScriptState.CaptureSnapshot(), owner.Power, owner.AbilitySelected });
            var baseline = Snapshot();
            Require(owner.BeginAbilitySelection() && !owner.BeginAbilitySelection() && !owner.PollAbilitySelection() &&
                !owner.AbilitySelectionReady && Snapshot() == baseline,
                "Starting or polling an unconfirmed ability task changed the Date transaction.");
            foreach (var invalid in new[] { null, new[] { 1, 2, 3 }, new[] { -1, 0, 0, 0 }, new[] { int.MaxValue, 0, 0, 0 } })
            {
                var rejected = false;
                try { owner.SubmitAbilitySelection(invalid); } catch (ArgumentException) { rejected = true; }
                Require(rejected && !owner.AbilitySelectionReady && Snapshot() == baseline,
                    "Invalid ability confirmation changed the task or its transaction.");
            }
            var grades = new[] { 1, 2, 3, 4 };
            Require(owner.SubmitAbilitySelection(grades) && !owner.SubmitAbilitySelection(grades) &&
                owner.AbilitySelectionActive && owner.AbilitySelectionReady && Snapshot() == baseline,
                "Ability confirmation published before the retained135 was polled.");
            grades[0] = 0;
            Require(owner.PollAbilitySelection() && owner.AbilitySelected &&
                owner.SelectedGrades.SequenceEqual(new[] { 1, 2, 3, 4 }) && !owner.AbilitySelectionActive &&
                !owner.AbilitySelectionReady, "Ability polling lost its copied input or retained a released task.");
            var published = Snapshot();
            Require(owner.PollAbilitySelection() && !owner.SubmitAbilitySelection(grades) && Snapshot() == published,
                "A completed ability task published again or accepted its old confirmation.");

            foreach (var confirmed in new[] { false, true })
            {
                var retiredGame = new ScenarioGameState();
                var retired = new LovePlusLoverDatePreparation(retiredGame, new LovePlusLoverItemInventory(), 0,
                    new[] { 0, 0, 0, 0 }, _ => false, false);
                var before = JsonConvert.SerializeObject(retiredGame.CaptureSnapshot());
                Require(retired.BeginAbilitySelection(), "Fresh ability task did not start.");
                if (confirmed) Require(retired.SubmitAbilitySelection(new[] { 0, 0, 0, 0 }), "Ability task did not confirm.");
                retired.RetireAbilitySelection();
                Require(!retired.AbilitySelectionActive && !retired.AbilitySelectionReady &&
                    !retired.SubmitAbilitySelection(new[] { 0, 0, 0, 0 }) && retired.PollAbilitySelection() &&
                    !retired.AbilitySelected && JsonConvert.SerializeObject(retiredGame.CaptureSnapshot()) == before,
                    "Retired ability task accepted or published its stale input.");
            }
        }

        private static void CheckAbilitySelectionPublication()
        {
            var rows = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                "tools/data/date-selection-wait-native.json"))["publication"];
            Require(rows.Count() == 4, "Original ability publication coverage is incomplete.");
            foreach (var row in rows)
            {
                var game = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(game);
                var before = row["ui_raw"].ToObject<int[]>();
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, before[axis]);
                var owner = new LovePlusLoverDatePreparation(game, LovePlusLoverItemInventory.CreateNew(), 0,
                    new int[4], _ => false, false);
                Require(owner.BeginAbilitySelection() && owner.SubmitAbilitySelection(row["chosen"].ToObject<int[]>()),
                    "Legal original UI choice was not staged.");
                var current = row["raw_at_publication"].ToObject<int[]>();
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, current[axis]);
                Require(owner.PollAbilitySelection() && owner.SelectedGrades.SequenceEqual(row["published_grades"].ToObject<int[]>()) &&
                    abilities.Snapshot().SequenceEqual(row["selected_raw"].ToObject<int[]>()),
                    "Original publication revalidated or changed the frozen choice after abilities changed.");
                var published = JsonConvert.SerializeObject(game.CaptureSnapshot());
                Require(owner.PollAbilitySelection() && JsonConvert.SerializeObject(game.CaptureSnapshot()) == published,
                    "Changed-owner ability publication repeated.");
                owner.ApplyRemainingAbility();
                Require(abilities.Snapshot().SequenceEqual(row["later_remaining_raw"].ToObject<int[]>()),
                    "Remaining ability did not use the raw owner at publication.");
                owner.RestoreOriginalAbility();
                Require(abilities.Snapshot().SequenceEqual(row["saved_raw"].ToObject<int[]>()),
                    "Ability restore used the earlier UI values instead of the actual publication snapshot.");
            }
        }

        private static void CheckRegisteredAbilitySelection()
        {
            foreach (var full in new[] { false, true })
            foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 7 }, new uint[] { 11, 13, 17 } })
            {
                var game = new ScenarioGameState();
                var owner = new LovePlusLoverDatePreparation(game, new LovePlusLoverItemInventory(), 0,
                    new[] { 0, 0, 0, 0 }, _ => false, false);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(game, commands);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 135, "ability registration fixture");
                var calls = 0;
                owner.Configure(commands, runtime, new DateTime(2012, 4, 15, 12, 0, 0),
                    _ => throw new InvalidOperationException("Ability task fell back to its independent selector."),
                    registeredAbilitySelector: () =>
                    {
                        calls++;
                        Require(runtime.RegisteredAsyncCommands.Count == (full ? LovePlusNativeAsyncRegistration.Capacity : 2) &&
                            runtime.RegisteredAsyncCommands.Last() == (full ? 55u : 135u),
                            "Ability callback ran before the actual registration decision.");
                        Require(owner.BeginAbilitySelection() && owner.SubmitAbilitySelection(new[] { 0, 0, 0, 0 }),
                            "The registered ability fixture did not prepare its pending task.");
                        return ScenarioCommandResult.Suspended(ticket);
                    });
                var baseline = JsonConvert.SerializeObject(game.CaptureSnapshot());
                var operations = Enumerable.Range(0, full ? LovePlusNativeAsyncRegistration.Capacity : 1)
                    .Select(_ => LoverDateScriptSmokeTest.Call(55, 0)).Append(LoverDateScriptSmokeTest.Call(135, arguments)).ToArray();
                var program = NativeAsyncRegistrationSmokeTest.Program(operations);
                var result = new ScenarioExpression
                { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
                program.blocks[0].state_out.accumulator = result;
                program.blocks[0].terminator.value = result;
                Require(runtime.Start(program) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(runtime.PendingTicket, ticket) &&
                    calls == 1 && owner.AbilitySelectionReady && !owner.AbilitySelected &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Registered ability setup published a result or selected a different callback.");
                Require(runtime.Resume(ticket, 999) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == arguments.Length &&
                    !owner.AbilitySelectionActive && !owner.AbilitySelectionReady && !owner.AbilitySelected &&
                    JsonConvert.SerializeObject(game.CaptureSnapshot()) == baseline,
                    "Root END retained an unpublished ability task or replaced the native arity.");
            }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Presentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
