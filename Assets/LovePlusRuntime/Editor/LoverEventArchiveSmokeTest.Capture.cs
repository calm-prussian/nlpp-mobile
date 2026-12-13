using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventArchiveSmokeTest
    {
        private static void RunCaptureChecks()
        {
            foreach (var action in new[] { "complete", "abort", "fault", "unrestored", "async-query", "electronics" })
            {
                var date = new DateTime(2026, 10, 25, 12, 23, 45, 678);
                var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(date);
                var source = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                var state = new ScenarioGameState();
                var commands = new NativeCommandRegistry();
                commands.Register(33, _ => ScenarioCommandResult.Completed(1));
                commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(
                    ScenarioTicketKind.Choice, 5, "explicit-component-scene-data-choice")));
                commands.Register(909, _ => ScenarioCommandResult.Completed(0x12345678));
                commands.Register(304, c => { c.Runtime.CommandTalkScriptToken = 0; return ScenarioCommandResult.Completed(); });
                commands.Register(802, _ => ScenarioCommandResult.Completed());
                commands.Register(181, c => { c.GameState.NativeWeather.ChangeDate(c.RequireLastArgument());
                    c.Runtime.ScriptWeather = c.GameState.NativeWeather.DateWeather; return ScenarioCommandResult.Completed(); });
                commands.Register(203, _ => ScenarioCommandResult.Completed());
                commands.Register(891, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(
                    ScenarioTicketKind.Dialogue, 0, "explicit-component-unrestored-query-boundary")));
                var runtime = new ScenarioRuntime(state, commands) { ScriptWeather = 3 };
                ScenarioAsyncTicket electronics = null;
                if (action == "electronics")
                {
                    commands.Register(1, _ => ScenarioCommandResult.Completed());
                    LovePlusElectronicsOutingMenu.ConfigureLive(commands, runtime, ticket => electronics = ticket);
                }
                var context = new LovePlusLoverDiaryContextSnapshot { girl = 0, abilities = new[] { 1, 2, 3, 4 } };
                var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(); plan.active_slot = 1;
                plan.slots[1].event_state = new LovePlusLoverSchedulePlanEventSnapshot
                    { type = 3, subtype = 10, token = 0x1003a800440003e8,
                        date = date.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
                using (var capture = new LovePlusLoverEventArchiveCapture(runtime, commands, diary, date,
                    0x1003a800440003e8, 10, context, plan, 1, _ => new LovePlusCoordinateAppearance(), () => 2))
                {
                    var status = runtime.Start(CaptureScript(action));
                    Need(status == ScenarioRuntimeStatus.Suspended, "Capture fixture did not actually suspend.");
                    Reject(() => capture.Complete(runtime), "Suspended VM published a diary.");
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Pending capture changed its source.");
                    if (action == "abort")
                    {
                        capture.Dispose();
                        Reject(() => capture.Complete(runtime), "Stopped capture accepted a late completion.");
                    }
                    else if (action == "fault")
                    {
                        runtime.ReportExternalFailure(new InvalidOperationException("Explicit component fault."));
                        Reject(() => capture.Complete(runtime), "Faulted capture published a diary.");
                    }
                    else
                    {
                        foreach (var value in new uint[] { 2, 3, 4 }) status = runtime.Resume(runtime.PendingTicket, value);
                        if (action == "async-query") status = runtime.Resume(runtime.PendingTicket, 8);
                        if (action == "electronics")
                        {
                            Need(ReferenceEquals(electronics, runtime.PendingTicket) && LovePlusElectronicsOutingMenu.IsChoice(electronics),
                                "Electronics capture did not reach the real all-wait choice.");
                            status = runtime.Resume(electronics, 7);
                        }
                        Need(status == ScenarioRuntimeStatus.Completed, "Capture fixture did not reach its actual root END.");
                        var completed = capture.Complete(runtime);
                        if (action == "unrestored" || action == "async-query")
                        {
                            Need(completed == null && capture.UnavailableReason != null,
                                "An incomplete ordinary token/query stream was published.");
                            Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Rejected capture changed its source day.");
                            continue;
                        }
                        Need(completed.Current.TryGetArchiveOwners(out var summaries, out var archive, out var indices) &&
                            indices.Length == 1, "Completed capture lost its daily owners.");
                        var entry = summaries.Get(indices[0]);
                        var expectedWords = action == "electronics" ? new ushort[] { 2, 0x5678, 0x1234, 4, 7 } :
                            new ushort[] { 2, 0x5678, 0x1234, 4 };
                        Need(entry.flags == 0x02000000 && entry.prefetch == 0 && entry.subtype == 10 &&
                            entry.clock == LovePlusLoverArchiveSummaryState.EncodeClock(date) &&
                            entry.observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(date.AddHours(-4)) &&
                            archive.ReadWords(entry.root.Value).SequenceEqual(expectedWords) &&
                            archive.CaptureSnapshot().events[entry.root.Value].weather == 3,
                            "Ordinary capture clocks, mode, native choices or root environment differ.");
                        var slot = completed.Current.Slot(1);
                        Need(slot.archive_summary_index == indices[0] && slot.event_index == 0 && slot.present == 1,
                            "Completed capture confused the original summary ID with its UI index.");
                        var pools = archive.CaptureSnapshot();
                        var next = pools.events[entry.root.Value].next;
                        Need(next != ushort.MaxValue && pools.events[next].token == 0, "Command304 zero token was lost.");
                        next = pools.events[next].next;
                        Need(next != ushort.MaxValue && pools.events[next].token == 0, "Command802 zero token was lost.");
                        next = pools.events[next].next;
                        Need(next != ushort.MaxValue && pools.events[next].weather == 1 && pools.events[next].lighting == 2 &&
                            runtime.ScriptWeather == 1, "Command181 effective environment was lost.");
                        Reject(() => capture.Complete(runtime), "Completed capture published twice.");
                        var restored = LovePlusLoverDiaryArchive.Restore(completed.CaptureArchivedSnapshot(),
                            JsonConvert.DeserializeObject<LovePlusLoverDiaryDaySnapshot>(JsonConvert.SerializeObject(completed.CaptureCurrentSnapshot())));
                        Need(restored.Current.TryGetArchiveOwners(out _, out _, out var loaded) && loaded.SequenceEqual(indices),
                            "Captured ordinary pools did not survive serialization.");
                    }
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Capture changed the source day.");
                }
            }
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 3 } })
            {
                var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null))
                    { ScriptWeather = 3 };
                Need(runtime.Start(CaptureOperations(new[] { (181u, args) })) == ScenarioRuntimeStatus.Completed &&
                    runtime.ScriptWeather == (args.Length == 0 ? 3u : 1u),
                    "Default181 did not preserve arity or synchronize the absent-Date process weather.");
            }
            RunQueryBoundaryChecks();
            RunHomeCaptureChecks();
            Debug.Log("LOVEPLUS_EVENT_ARCHIVE_CAPTURE_OK complete/abort/fault/duplicate/late/query/zero-token/weather/unrestored/async-query/clock/slot/serialize");
        }

        private static ScenarioObjectIr CaptureScript(string action)
        {
            var inputs = new[] { (33u, new uint[] { 0 }), (6000u, Array.Empty<uint>()),
                (1165u, new uint[] { 0 }), (6000u, Array.Empty<uint>()),
                (909u, Array.Empty<uint>()), (1165u, new uint[] { 1 }), (6000u, Array.Empty<uint>()),
                (304u, new uint[] { 0 }), (802u, new uint[] { 0 }), (181u, new uint[] { 3 }) };
            if (action == "unrestored") inputs = inputs.Concat(new[] { (203u, new uint[] { 0 }) }).ToArray();
            if (action == "async-query") inputs = inputs.Concat(new[] { (891u, Array.Empty<uint>()) }).ToArray();
            if (action == "electronics") inputs = inputs.Take(7).Concat(new[] {
                (929u, Array.Empty<uint>()), (1u, Array.Empty<uint>()) }).Concat(inputs.Skip(7)).ToArray();
            return CaptureOperations(inputs);
        }

        private static ScenarioObjectIr CaptureOperations((uint, uint[])[] inputs)
        {
            var operations = inputs.Select((input, n) => new ScenarioOperation { op = "call_native", function_id = input.Item1,
                argument_count = input.Item2.Length, source_offsets = new[] { n }, arguments = input.Item2.Select((value, i) =>
                    new ScenarioArgument { push_index = i, value = new ScenarioExpression { kind = "constant", value = value } }).ToArray() }).ToArray();
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
        }

        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, message);
        }
    }
}
