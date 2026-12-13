using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventArchiveSmokeTest
    {
        private static void RunQueryBoundaryChecks()
        {
            foreach (var binding in new[] { "native-preserved", "argument-only" })
            foreach (var value in new[] { 0u, 0x12345678u, uint.MaxValue })
            foreach (var ending in new[] { "complete", "abort", "fault" })
            {
                var date = new DateTime(2026, 10, 25, 12, 23, 45, 678);
                var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(date);
                var source = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                var commands = new NativeCommandRegistry();
                ScenarioAsyncTicket queryTicket = null;
                commands.Register(891, _ =>
                {
                    queryTicket = binding == "argument-only"
                        ? new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3, "explicit-native-argument-only",
                            ScenarioResumeValueBinding.ArgumentSlot0,
                            choiceListKind: ScenarioChoiceListKind.NativeMenu)
                        //Default SceneData tagging must not turn a native query
                        //adapter's host input into a second archive choice.
                        : new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3, "explicit-preserved-native-result");
                    return ScenarioCommandResult.Suspended(queryTicket, value,
                        preserveNativeReturnValue: binding == "native-preserved");
                });
                commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(
                    ScenarioTicketKind.Choice, 3, "explicit-actual-scene-data-choice")));
                commands.Register(909, _ => ScenarioCommandResult.Completed(0xffeeddcc));
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 3 };
                var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(); plan.active_slot = 1;
                plan.slots[1].event_state = new LovePlusLoverSchedulePlanEventSnapshot
                {
                    type = 3, subtype = 10, token = 0x1003a800440003e8,
                    date = date.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                };
                var scenario = CaptureOperations(new[] { (1165u, new[] { 0u }), (891u, Array.Empty<uint>()),
                    (1165u, new[] { 1u }), (6000u, Array.Empty<uint>()), (909u, Array.Empty<uint>()) });
                scenario.blocks[0].terminator.value = new ScenarioExpression
                    { kind = "operation_result", source_offset = 1 };
                using (var capture = new LovePlusLoverEventArchiveCapture(runtime, commands, diary, date,
                    0x1003a800440003e8, 10, new LovePlusLoverDiaryContextSnapshot
                        { girl = 0, abilities = new[] { 1, 2, 3, 4 } }, plan, 1,
                    _ => new LovePlusCoordinateAppearance(), () => 2))
                {
                    Need(runtime.Start(scenario) == ScenarioRuntimeStatus.Suspended &&
                        ReferenceEquals(queryTicket, runtime.PendingTicket), "Query did not suspend at its actual ticket.");
                    Need(capture.UnavailableReason == null, "An explicitly known native result was rejected.");
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Pending native query changed the source diary.");
                    Reject(() => capture.Complete(runtime), "Pending native query published before root END.");
                    if (ending == "abort")
                    {
                        capture.Dispose();
                        Need(runtime.Resume(queryTicket, 2) == ScenarioRuntimeStatus.Faulted,
                            "Retired capture allowed its next1165 callback to continue.");
                        Reject(() => capture.Complete(runtime), "Retired capture accepted a late result.");
                    }
                    else if (ending == "fault")
                    {
                        runtime.ReportExternalFailure(new InvalidOperationException("Explicit query-adapter fault."));
                        Reject(() => runtime.Resume(queryTicket, 2), "Faulted VM accepted a late query result.");
                        Reject(() => capture.Complete(runtime), "Faulted query published a diary.");
                    }
                    else
                    {
                        var rejected = false;
                        try { runtime.Resume(queryTicket, 0); }
                        catch (ArgumentOutOfRangeException) { rejected = true; }
                        Need(rejected && ReferenceEquals(runtime.PendingTicket, queryTicket),
                            "Invalid input consumed the query or rewrote its native result.");
                        Need(runtime.Resume(queryTicket, 2) == ScenarioRuntimeStatus.Suspended,
                            "Known-result query did not reach the actual SceneData choice.");
                        var sceneTicket = runtime.PendingTicket;
                        Reject(() => runtime.Resume(queryTicket, 2), "Stale query input resumed the next SceneData choice.");
                        Need(runtime.Resume(sceneTicket, 3) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == value,
                            "Query's native accumulator was replaced by its argument/input result.");
                        var complete = capture.Complete(runtime);
                        Need(complete != null, "A known native result was rejected at completion.");
                        Need(complete.Current.TryGetArchiveOwners(out var summaries, out var archive, out var indices),
                            "A known native result did not produce complete daily archive owners.");
                        var entry = summaries.Get(indices[0]);
                        Need(archive.ReadWords(entry.root.Value).SequenceEqual(new ushort[]
                            { unchecked((ushort)value), unchecked((ushort)(value >> 16)), 3, 0xddcc, 0xffee }),
                            "Native callback words were deferred/replaced, duplicated as choices or suppressed by1165.");
                        Reject(() => runtime.Resume(sceneTicket, 3), "Completed VM accepted repeated host input.");
                        Reject(() => capture.Complete(runtime), "Known-result capture published twice.");
                    }
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()),
                        "Known-result completion/abort/failure changed its source diary.");
                }
            }
            Debug.Log("LOVEPLUS_EVENT_ARCHIVE_QUERY_BOUNDARY_OK 18 known-result/argument-only/zero/u32/gate/stale/duplicate/abort/fault cases; unknown deferred query remains explicit");
        }
    }
}
