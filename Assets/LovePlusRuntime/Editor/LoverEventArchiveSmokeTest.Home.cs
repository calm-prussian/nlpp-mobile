using System;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverEventArchiveSmokeTest
    {
        public static void RunHomeRegressionsFromCommandLine()
        {
            RunHomeCapacityChecks();
            ItemSpriteSmokeTest.RunFromCommandLine();
            LoverInterruptCheckpointSmokeTest.RunFromCommandLine();
            LoverHomeRtcSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_HOME_EVENT_CHECKPOINT_RTC_OK");
            //Movie parity at the end of this existing aggregate exits Editor.
            LoverEventReplaySmokeTest.RunRegressionsFromCommandLine();
        }

        private static void RunHomeCaptureChecks()
        {
            var count = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var ending in new[] { "complete", "abort", "fault" })
            {
                var clock = new DateTime(2026, 10, 30, 18, 37, 29, 123);
                var observation = clock.AddHours(2).AddMinutes(11).AddSeconds(3);
                var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(clock);
                diary.Current.RecordOutcome(0, 2, 1);
                diary.Current.RecordOutcome(2, 3, 4);
                var source = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
                var before = diary.CaptureCurrentSnapshot();
                var context = new LovePlusLoverDiaryContextSnapshot { girl = girl, abilities = new[] { 1, 2, 3, 4 } };
                var selected = new LovePlusEventState(5, 8, 0x1403a90000010000ul + (uint)girl);
                var commands = new NativeCommandRegistry();
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                commands.Register(33, _ => ScenarioCommandResult.Completed(1));
                commands.Register(6000, _ => ScenarioCommandResult.Suspended(ticket));
                commands.Register(909, _ => ScenarioCommandResult.Completed(0x12345678u));
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { ScriptWeather = 2 };
                using (var capture = LovePlusLoverEventArchiveCapture.BeginHomeEvent(vm, commands, diary, clock, observation, selected,
                    context, _ => new LovePlusCoordinateAppearance(), () => 17))
                {
                    Need(vm.Start(CaptureOperations(new[] { (33u, new uint[] { (uint)girl }),
                        (6000u, Array.Empty<uint>()), (909u, Array.Empty<uint>()) })) == ScenarioRuntimeStatus.Suspended,
                        "Home capture did not suspend at its actual component wait.");
                    Reject(() => capture.Complete(vm), "Home archive published while its root was suspended.");
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Home capture published a partial day.");
                    if (ending == "abort")
                    {
                        capture.Dispose();
                        Reject(() => capture.Complete(vm), "Retired Home capture published through a late callback.");
                    }
                    else if (ending == "fault")
                    {
                        vm.ReportExternalFailure(new InvalidOperationException("Explicit Home presentation failure."));
                        Reject(() => capture.Complete(vm), "Faulted Home root published a summary.");
                    }
                    else
                    {
                        Need(vm.Resume(ticket, 2) == ScenarioRuntimeStatus.Completed, "Home root did not actually END.");
                        var completed = capture.Complete(vm);
                        Need(completed.Current.TryGetArchiveOwners(out var summaries, out var archive, out var indices) && indices.Length == 1,
                            "Home capture lost its independent daily archive.");
                        var record = summaries.Get(indices[0]); var after = completed.CaptureCurrentSnapshot();
                        Need(record.subtype == 8 && record.flags == 0x02000000u && record.prefetch == 0 &&
                            record.clock == LovePlusLoverArchiveSummaryState.EncodeClock(clock) &&
                            record.observed_clock == LovePlusLoverArchiveSummaryState.EncodeClock(LovePlusLoverArchiveSummaryState.NormalizeObservedHour(observation)) &&
                            archive.CaptureSnapshot().events[record.root.Value].token == selected.Token &&
                            archive.ReadWords(record.root.Value).SequenceEqual(new ushort[] { 2, 0x5678, 0x1234 }) &&
                            JsonConvert.SerializeObject(record.context) == JsonConvert.SerializeObject(context),
                            "Home clock, context, root, query or choice stream differs from actual capture.");
                        Need(after.native_flags == 1 && after.native_observed_clock == record.observed_clock &&
                            JsonConvert.SerializeObject(after.slots) == JsonConvert.SerializeObject(before.slots) &&
                            JsonConvert.SerializeObject(after.events) == JsonConvert.SerializeObject(before.events),
                            "Home capture omitted native day flag1 or fabricated an action-slot/projection link.");
                        var restored = LovePlusLoverDiaryArchive.Restore(completed.CaptureArchivedSnapshot(),
                            JsonConvert.DeserializeObject<LovePlusLoverDiaryDaySnapshot>(JsonConvert.SerializeObject(after)));
                        Need(JsonConvert.SerializeObject(restored.CaptureCurrentSnapshot()) == JsonConvert.SerializeObject(after),
                            "Home native owners did not survive complete Diary serialization.");
                        Reject(() => capture.Complete(vm), "Home root published twice.");
                    }
                    Need(source == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Home capture changed the source day.");
                }
                count++;
            }
            for (var subtype = 0; subtype < 256; subtype++)
            {
                var selected = new LovePlusEventState(5, (byte)subtype, 1);
                Need(LovePlusLoverEventArchiveCapture.CanRecordHomeEvent(selected) ==
                    (subtype < 49 && subtype != 0 && subtype != 21 && subtype != 27),
                    "Home record gate changed its supported original branch.");
            }
            Need(!LovePlusLoverEventArchiveCapture.CanRecordHomeEvent(null) &&
                !LovePlusLoverEventArchiveCapture.CanRecordHomeEvent(new LovePlusEventState(3, 8, 1)) &&
                !LovePlusLoverEventArchiveCapture.CanRecordHomeEvent(new LovePlusEventState(5, 8, 0)),
                "Missing or foreign Home descriptor was accepted.");
            Debug.Log("LOVEPLUS_HOME_EVENT_CAPTURE_OK cases=" + count + " source/complete/abort/fault/slots/flag/context/clock/serialize/256-gates");
        }
    }
}
