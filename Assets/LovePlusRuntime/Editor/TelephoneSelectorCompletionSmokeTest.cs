using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TelephoneSelectorCompletionSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_TELEPHONE_SELECTORS_OK checks=" +
            RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static int RunChecks(string root)
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/telephone_selector_native.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original selector source changed.");
            var checks = 0;
            foreach (var row in proof["time"])
            {
                var now = DateTime.Parse((string)row["now"], System.Globalization.CultureInfo.InvariantCulture);
                var date = DateTime.Parse((string)row["date"], System.Globalization.CultureInfo.InvariantCulture);
                var schedule = new LovePlusLoverAppointmentState(); schedule.BeginDraft((int)row["kind"]); schedule.SelectDate(date);
                uint? argument = row["argument"].Type == JTokenType.Null ? null : (uint?)row["argument"];
                var actual = LovePlusTelephoneTimeSelection.Prepare(now, (byte)row["context"], schedule, argument,
                    (bool)row["calendar"] ? new Func<DateTime, bool>(_ => (bool)row["holiday"]) : null);
                var values = row["window"].Values<int>().ToArray();
                Need(actual.MinimumMinutes == values[0] * 60 + values[1] &&
                    actual.MaximumMinutes == values[2] * 60 + values[3] &&
                    actual.InitialMinutes == values[4] * 60 + values[5] && actual.StepMinutes == values[6] &&
                    actual.Afternoon == ((int)row["afternoonArgument"] != 0 && (int)row["kind"] != 2),
                    "Original126 interval/initial/afternoon differs: " + row);
                Need(actual.HasChoices == (actual.MinimumMinutes <= actual.MaximumMinutes), "Invalid original interval was normalized.");
                if (actual.HasChoices) Need(actual.Contains(actual.InitialMinutes / 60, actual.InitialMinutes % 60), "Original initial time is not selectable.");
                checks++;
            }
            foreach (var row in proof["maps"])
            {
                var clock = LovePlusLoverDateStageRules.Clock.FromDateTime(new DateTime(2026, (int)row["month"], 15, (int)row["hour"], 43, 29).AddMilliseconds(987));
                var input = new LovePlusMapSelectionInput((uint)row["mode"], 489, (ushort)row["mask"]);
                var actual = input.CaptureClock(clock); var expected = row["clock"];
                Need(actual.year == (uint)expected["year"] && actual.month == (byte)expected["month"] && actual.day == (byte)expected["day"] &&
                    actual.hour == (byte)expected["hour"] && actual.minute == (byte)expected["minute"] && actual.second == 0 && actual.millisecond == 0,
                    "Original124 clock mask/argument order differs: " + row);
                checks++;
            }
            checks += VerifyTimeBoundaries();
            checks += VerifyMapProcess();
            checks += VerifyQuestProcess();
            return checks;
        }

        private static int VerifyTimeBoundaries()
        {
            var now = new DateTime(2012, 4, 9, 20, 59, 0);
            var schedule = new LovePlusLoverAppointmentState(); schedule.BeginDraft(2); schedule.SelectDate(now.Date);
            var immediate = LovePlusTelephoneTimeSelection.Prepare(now, 1, schedule, 1, _ => false);
            Need(!immediate.HasChoices && immediate.MinimumMinutes == 21 * 60 && !immediate.Afternoon && !immediate.Contains(20, 0),
                "Immediate meeting lost its original empty late interval or inherited an afternoon clamp.");
            var snapshot = schedule.CaptureSnapshot(); snapshot.draft.date = null; snapshot.draft.native_empty_date_known = null;
            schedule = LovePlusLoverAppointmentState.Restore(snapshot);
            Need(LovePlusTelephoneTimeSelection.Prepare(now, 1, schedule, 0).MinimumMinutes == 21 * 60,
                "Explicit immediate preparation read an unused unknown date.");
            schedule.BeginDraft(0); snapshot = schedule.CaptureSnapshot(); snapshot.draft.native_empty_date_known = null;
            schedule = LovePlusLoverAppointmentState.Restore(snapshot);
            Need(LovePlusTelephoneTimeSelection.Prepare(now, 0, schedule, null).InitialMinutes == 12 * 60,
                "Clock mode0 read an unused draft date.");
            Reject(() => LovePlusTelephoneTimeSelection.Prepare(now, 1, schedule, null), "Unknown draft was treated as a reset date.");
            return 4;
        }

        private static int VerifyMapProcess()
        {
            var clock = new DateTime(2026, 7, 25, 18, 43, 29);
            var input = LovePlusMapSelectionInput.Parse(new[] { 99u, 0x12340040u, 0xffff81ffu, 5u });
            Need(input.Mode == 5 && input.SourceBackground == unchecked((short)0x81ff) && input.TimeMask == 0x40,
                "124 did not take the original full mode/signed16/low16 last-three words.");
            Need(LovePlusMapSelectionInput.Parse(Array.Empty<uint>()).Mode == 3 &&
                LovePlusMapSelectionInput.Parse(new[] { 0x10005u }).Mode == 0x10005, "124 silently narrowed its mode.");
            var appointments = new LovePlusLoverAppointmentState(); appointments.BeginDraft(0);
            appointments.SelectDate(clock); appointments.SelectSpot(201); appointments.CommitDraft(false);
            var entry = LovePlusLoverDateEntryContext.FromMainDateTask(appointments, clock);
            var state = new ScenarioGameState();
            for (uint i = 0; i < 112; i++) state.WriteNativeValue(0xa5f60100 + i, 1 | 10 << 8);
            state.WriteGlobal(1, 77);
            var commands = LovePlusNativeCommands.CreateDefault(null); var runtime = new ScenarioRuntime(state, commands);
            var process = new LovePlusLoverScriptProcessState(); var date = new LovePlusLoverDateScriptState();
            var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 2000);
            commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
            using var stage = new LovePlusLoverDateStageContext(date, entry);
            stage.Bind(runtime); stage.BindProcess(commands, process); runtime.ScriptWeather = 0;
            stage.BindRainyMap(commands, runtime, null, _ => { });
            uint arity = uint.MaxValue;
            runtime.NativeCommandExecuted += (context, result) => { if (context.Operation.function_id == 124) arity = result.ReturnValue; };
            Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(124, 0x10010, 489, 5), Call(2000))) == ScenarioRuntimeStatus.Suspended,
                "Actual Date map launch failed.");
            var map = stage.RainyMap;
            Need(arity == 3 && map.MenuClock.hour == 12 && map.Area == 0 && map.SelectedMap == -1 && state.ReadGlobal(1) == 77,
                "Actual Date map did not preserve arity/mask/area or published before polling: " +
                arity + "/" + map.MenuClock.hour + "/" + map.Area + "/" + map.SelectedMap + "/" + state.ReadGlobal(1));
            var ticket = map.PendingTicket;
            map.Begin(5, 489, 0x40);
            Need(ReferenceEquals(ticket, map.PendingTicket) && map.MenuClock.hour == 19, "An existing map task was replaced instead of reconfigured.");
            var chosen = map.Candidates[0].Spot;
            Need(map.TryComplete(ticket, chosen) && map.SelectedMap == -1 && state.ReadGlobal(1) == 77,
                "UI completion published the map outside its retained poll.");
            map.Begin(5, 47, 0x10);
            var copy = ScenarioGameState.FromSnapshot(state.CaptureSnapshot());
            using (var restored = new LovePlusLoverDateRainyMapSelection(copy, map.MenuClock, () => 0, null, _ => { }))
            {
                restored.RestoreSnapshot(map.CaptureSnapshot());
                Need(!restored.PollCompletion(runtime) && restored.SelectedMap == chosen && state.ReadGlobal(1) == 77,
                    "A reconfigured ready-child snapshot lost its previous selected map or leaked into the original state.");
            }
            Need(!map.PollCompletion(runtime) && map.SelectedMap == chosen && state.ReadGlobal(1) == 0 && map.PollCompletion(runtime),
                "Original ready-child selection/retirement order differs.");
            runtime.Resume(checkpoint);
            stage.Dispose();
            Need(!map.TryComplete(ticket, -1), "A retired map callback changed the result.");
            var nextCommands = LovePlusNativeCommands.CreateDefault(null); var next = new ScenarioRuntime(state, nextCommands);
            using var nextStage = new LovePlusLoverDateStageContext(date, entry); nextStage.Bind(next); nextStage.BindProcess(nextCommands, process);
            Need(Execute(next, Call(818)) == (uint)chosen, "Map result did not belong to the Process across stages.");
            foreach (var replay in new byte[] { 1, 2 })
            {
                var replayCommands = LovePlusNativeCommands.CreateDefault(null); var replayRuntime = new ScenarioRuntime(state, replayCommands);
                var replayProcess = new LovePlusLoverScriptProcessState(replay);
                using var replayStage = new LovePlusLoverDateStageContext(date, entry); replayStage.Bind(replayRuntime); replayStage.BindProcess(replayCommands, replayProcess);
                var shown = 0; replayStage.BindRainyMap(replayCommands, replayRuntime, null, _ => shown++, replay);
                Need(Execute(replayRuntime, Call(124, 0xffff, 489, 5)) == 3 && shown == 0 && state.ReadGlobal(1) == 0,
                    "Replay map launched UI or lost argc.");
            }
            return 12;
        }

        private static int VerifyQuestProcess()
        {
            var checks = 0;
            foreach (var mode in new uint[] { 8, 9 })
            {
                var state = new ScenarioGameState();
                for (uint i = 0; i < 112; i++) state.WriteNativeValue(0xa5f60100 + i, 1 | 10 << 8);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState();
                var runtime = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
                runtime.BindScriptClock(new DateTime(2026, 7, 25, 18, 0, 0)); runtime.ScriptWeather = 0;
                LovePlusLoverDateRainyMapSelection map = null;
                LovePlusLoverDateRainyMapSelection.ConfigureQuest(commands, runtime, 0, value => map = value, null);
                var checkpoint = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, 2000);
                commands.Register(2000, _ => ScenarioCommandResult.Suspended(checkpoint));
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(Call(124, mode), Call(2000))) == ScenarioRuntimeStatus.Suspended &&
                    map != null && map.Mode == mode && map.Candidates.Count > 0, "An existing quest map lost its actual Process.");
                var chosen = map.Candidates[0].Spot;
                Need(map.TryComplete(map.PendingTicket, chosen) && !map.PollCompletion(runtime) && map.PollCompletion(runtime),
                    "Quest map publication no longer follows retained124 polling.");
                runtime.Resume(checkpoint);
                var reader = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { LoverScriptProcess = process };
                Need(Execute(reader, Call(818)) == (uint)chosen, "Quest result did not reach the real Process field.");
                checks++;
            }
            foreach (var absent in new[] { false, true })
            {
                var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands);
                if (!absent) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
                var shown = 0;
                LovePlusLoverDateRainyMapSelection.ConfigureQuest(commands, runtime, 0, _ => shown++, null);
                Need(Execute(runtime, Call(124, 8)) == 1 && shown == 0,
                    "Quest map trusted a supplied replay label or opened without Process.");
                checks++;
            }
            return checks;
        }
        private static void Reject(Action action, string message)
        { try { action(); } catch (NotSupportedException) { return; } throw new InvalidOperationException(message); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
