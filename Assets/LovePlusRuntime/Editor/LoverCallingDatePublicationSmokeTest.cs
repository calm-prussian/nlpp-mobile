using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Publication contract with a minimal END VM. Natural t940 and its UI have
    // separate acceptance checks; this test does not substitute for them.
    public static class LoverCallingDatePublicationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var now = new DateTime(2012, 4, 15, 12, 0, 0);
            var root = Path.Combine(Application.dataPath, "../build/calling-date-publication", Guid.NewGuid().ToString("N"));
            var store = new LovePlusJsonSaveStore(root);
            var live = new LovePlusPersistentSession(store, localNowProvider: () => now);
            var lover = live.Progression.LoverMode;
            lover.CompleteConfession(0, live.Progression.Relationship(0), live.Progression.Calendar.OriginalDate);
            var appointments = lover.Appointments;
            appointments.BeginDraft(0); appointments.SelectDate(now.AddDays(7)); appointments.SelectSpot(201); appointments.CommitDraft(false);
            appointments.BeginDraft(2); appointments.SelectDate(now); appointments.SelectSpot(101); appointments.CommitDraft(true);
            live.ScenarioState.WriteBitFlag(0x04000398, 0);
            live.Save();
            var baseline = LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, live.Revision, storyMode: live.StoryMode);
            var copy = LovePlusSaveCodec.Restore(baseline);
            var owner = new LovePlusLoverCallingDateSession(copy.ScenarioState, copy.Progression, now);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(owner.State, registry);
            owner.Configure(registry, runtime);
            //Task74 copies the actual Home Context98=0. Root admission uses
            //that observation to enable camera interruption before its script.
            LovePlusAudioProcessCommands.Bind(runtime, new LovePlusAudioProcessCommands.Inputs
            { ContextMode = () => 0 });
            live.BeginEvent("lover-calling-date");
            Reject(() => live.PublishCompletedCallingDate(owner, baseline));
            Reject(() => owner.CompleteReturn(now));
            var before = JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot());
            runtime.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new ScenarioOperation[0],
                    state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                        condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } }
            });
            Need(owner.Photography.CanOpenStoryView && owner.Photography.Remaining == 5,
                "Immediate meeting did not use its original Home film.");
            owner.CompleteReturn(now.AddHours(2));
            Reject(() => owner.CompleteReturn(now.AddHours(3)));
            Need(before == JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) &&
                live.Progression.LoverMode.Appointments.Record(2).Status != 6, "Return leaked into live owners before publication");
            live.ScenarioState.WriteBitFlag(0x04000398, 1);
            Reject(() => live.PublishCompletedCallingDate(owner, baseline));
            Need(live.Progression.ActiveEventId == "lover-calling-date", "Rejected publication lost its event boundary");
            live.ScenarioState.WriteBitFlag(0x04000398, 0);
            live.PublishCompletedCallingDate(owner, baseline);
            Need(live.CanSave && live.Progression.LoverMode.Appointments.Record(2).Status == 6,
                "Completed calling date did not publish at the save boundary");
            Reject(() => live.PublishCompletedCallingDate(owner, baseline));
            live.Save();
            var loaded = new LovePlusPersistentSession(store, localNowProvider: () => now);
            Need(loaded.TryLoad(), "Calling-date disk result is unavailable");
            Need(JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(live.Progression, live.ScenarioState, live.Revision).progression) ==
                JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, loaded.Revision).progression),
                "Calling-date progression did not reload exactly");
            Need(JsonConvert.SerializeObject(live.ScenarioState.CaptureSnapshot()) ==
                JsonConvert.SerializeObject(loaded.ScenarioState.CaptureSnapshot()), "Calling-date state did not reload exactly");
            Need(JsonConvert.SerializeObject(loaded.Progression.LoverMode.Appointments.CaptureSnapshot().records[0]) ==
                JsonConvert.SerializeObject(appointments.CaptureSnapshot().records[0]), "Calling date consumed the ordinary appointment");
            Debug.Log("LOVEPLUS_CALLING_DATE_PUBLICATION_OK: isolation, pre-END rejection, stale-owner rejection, one return and disk reload");
        }

        private static void Reject(Action action)
        {
            try { action(); } catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Invalid calling-date publication was admitted");
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
