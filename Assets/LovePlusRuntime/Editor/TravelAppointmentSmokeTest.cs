using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class TravelAppointmentSmokeTest
    {
        private static readonly DateTime Epoch = new DateTime(2000, 1, 1);

        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/travel_appointment_native.json"));
            var count = 0;
            foreach (var row in proof["rows"])
            {
                var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
                for (var i = 0; i < 5; i++)
                {
                    var record = i == 4 ? snapshot.draft : snapshot.records[i];
                    var input = row["records"][i];
                    record.date = Epoch.AddMilliseconds((long)input[0]).ToString("O");
                    record.native_empty_date_known = false;
                    record.spot = (int)input[1]; record.status = (byte)input[2]; record.flags = (byte)input[3];
                }
                var appointments = Restore(snapshot, (bool)row["skip"]);
                var state = new ScenarioGameState(); state.WriteGlobal(60, 71); state.WriteNativeValue(1150, 81);
                var beforeState = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                if ((bool)row["process"])
                    LovePlusTravelAppointmentCommands.Configure(commands, runtime,
                        (bool)row["owner"] ? appointments : null, (byte)row["replay"], _ => { });
                var result = Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray()));
                Need(result == (uint)row["expected"]["result"], "Original return differs: " + row["label"]);
                Need(runtime.PendingTicket == null && runtime.RegisteredAsyncCommands.Count == 0,
                    "A synchronous travel appointment command registered a wait.");
                Need(beforeState == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Travel command changed globals or RNG.");
                for (var i = 0; i < 5; i++)
                {
                    var record = i == 4 ? appointments.Draft : appointments.Record(i);
                    var expected = row["expected"]["records"][i];
                    Need(record.TryReadNativeDate(out var date) && (long)(date - Epoch).TotalMilliseconds == (long)expected[0] &&
                        record.Spot == (short)expected[1] && record.Status == (byte)expected[2] && record.Flags == (byte)expected[3],
                        "Original appointment record differs: " + row["label"] + "/" + i);
                }
                var restored = Restore(JsonConvert.DeserializeObject<LovePlusLoverAppointmentSnapshot>(
                    JsonConvert.SerializeObject(appointments.CaptureSnapshot())), (bool)row["skip"]);
                Need(JsonConvert.SerializeObject(restored.CaptureSnapshot()) == JsonConvert.SerializeObject(appointments.CaptureSnapshot()),
                    "Appointment clear metadata did not survive JSON restore.");
                count++;
            }
            VerifyUnknownAndGuards();
            VerifyInvitationBinding();
            VerifyScheduledBinding();
            VerifySkipBinding();
            LoverTravelRescheduleSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_TRAVEL_APPOINTMENTS_PASS original=" + count +
                "; unknown/replay/VM guards; invitation/scheduled lifetime; original reschedule scripts.");
        }

        //Only the controlled component fixture uses the internal Skip restore;
        //production obtains this mode from the real Skip session constructor.
        private static LovePlusLoverAppointmentState Restore(LovePlusLoverAppointmentSnapshot snapshot, bool skip) =>
            (LovePlusLoverAppointmentState)typeof(LovePlusLoverAppointmentState).GetMethod("Restore",
                BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null).Invoke(null, new object[] { snapshot, skip });

        private static void VerifyUnknownAndGuards()
        {
            var snapshot = FixtureAppointments().CaptureSnapshot();
            snapshot.records[0].date = null; snapshot.records[0].status = 0; snapshot.records[0].native_empty_date_known = null;
            snapshot.draft.status = 1;
            var appointments = Restore(snapshot, true);
            var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var active = true;
            LovePlusTravelAppointmentCommands.Configure(commands, vm, appointments, 0, _ =>
            { if (!active) throw new InvalidOperationException("retired test owner"); });
            Need(!TryExecute(vm, 1149), "An unknown physical Skip date became a guessed result.");
            LovePlusTravelAppointmentCommands.Configure(commands, vm, appointments, 1, _ => { });
            Need(Execute(vm, Call(1149)) == 0, "Replay1 read unknown appointment state.");
            LovePlusTravelAppointmentCommands.Configure(commands, vm, appointments, 2, _ =>
            { if (!active) throw new InvalidOperationException("retired test owner"); });
            var before = JsonConvert.SerializeObject(appointments.CaptureSnapshot());
            var other = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(!TryExecute(other, 1150) && before == JsonConvert.SerializeObject(appointments.CaptureSnapshot()),
                "Another VM mutated the bound appointment owner.");
            active = false;
            Need(!TryExecute(vm, 1150) && before == JsonConvert.SerializeObject(appointments.CaptureSnapshot()),
                "A retired binding mutated its appointments.");
        }

        private static void VerifyInvitationBinding()
        {
            var state = new ScenarioGameState(); var progress = Progress();
            progress.LoverMode.CommitAppointments(FixtureAppointments());
            var live = JsonConvert.SerializeObject(progress.LoverMode.Appointments.CaptureSnapshot());
            var call = new LovePlusLoverInvitationTransaction(state, progress, new DateTime(2026, 11, 4, 12, 13, 0),
                (_, query) => false, _ => false, travelReschedule: true, travelCalendar: new LovePlusLoverCalendar(null, null, -1));
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(call.State, commands) { RejectGenericPortableCommands = true };
            var visit = new LovePlusFriendSpotVisitContext(progress.Calendar.OriginalDate, mode: 1, lover: progress.LoverMode);
            call.Configure(commands, vm, visit, _ => throw new Exception("No UI is used by these commands."));
            Need(Execute(vm, Call(1149)) == 1, "Telephone did not borrow the transaction's actual appointments.");
            Need(Execute(vm, Call(1150, 7, 11)) == 2 && !call.Appointments.Record(0).IsActive && !call.Appointments.Record(1).IsActive,
                "Telephone cancellation did not clear the private owner with arity.");
            Need(live == JsonConvert.SerializeObject(progress.LoverMode.Appointments.CaptureSnapshot()),
                "Telephone cancellation published before root END.");
            var nextCommands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(call.State, nextCommands) { RejectGenericPortableCommands = true };
            call.Configure(nextCommands, next, visit, _ => throw new Exception("No UI is used by these commands."));
            Need(!TryExecute(vm, 1150), "A rebound telephone command remained active.");
            Need(Execute(next, Call(1149)) == 0, "The new telephone binding lost the cleared owner.");
            call.Commit(next);
            Need(!progress.LoverMode.Appointments.Record(0).IsActive && !progress.LoverMode.Appointments.Record(1).IsActive &&
                progress.LoverMode.Appointments.Record(3).IsActive, "Root END did not publish exactly the intended appointment clear.");
            Need(!TryExecute(next, 1150), "A committed telephone retained an active command owner.");
        }

        private static void VerifyScheduledBinding()
        {
            var state = new ScenarioGameState(); var progress = Progress();
            progress.LoverMode.CommitAppointments(FixtureAppointments());
            var process = new LovePlusLoverScriptProcessState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            using (var owner = new LovePlusLoverScheduledTravelInvitation(state, progress.LoverMode, new DateTime(2026, 4, 1),
                new LovePlusLoverCalendar(null, null, -1), process))
            {
                owner.Configure(commands, vm, _ => throw new Exception("Unexpected Calendar UI."), _ => { });
                Need(Execute(vm, Call(1149)) == 1 && Execute(vm, Call(1150)) == 0 &&
                    !owner.Appointments.Record(0).IsActive && owner.Appointments.Record(3).IsActive,
                    "Scheduled commands did not use the scheduled checkpoint appointment owner.");
                var before = JsonConvert.SerializeObject(owner.Appointments.CaptureSnapshot());
                owner.Dispose();
                Need(!TryExecute(vm, 1150) && before == JsonConvert.SerializeObject(progress.LoverMode.Appointments.CaptureSnapshot()),
                    "A retired scheduled owner changed appointments.");
            }
        }

        private static LovePlusProgressionState Progress()
        {
            var progress = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2026, 11, 4, LovePlusOriginalCalendarDateSeed.Id));
            progress.Relationship(0).SetCharacterType(0);
            progress.LoverMode.CompleteConfession(0, progress.Relationship(0), progress.Calendar.OriginalDate);
            progress.LoverMode.ApplyClockFeeling(240);
            return progress;
        }

        private static void VerifySkipBinding()
        {
            var path = Path.Combine(Path.GetTempPath(), "loveplus-travel-appointments-" + Guid.NewGuid().ToString("N"));
            try
            {
                var now = new DateTime(2026, 11, 11, 8, 0, 0);
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2026, 11, 4, LovePlusOriginalCalendarDateSeed.Id));
                //The fixture skips the confession script; supply its separate
                //Profile date observation explicitly for the real resolver.
                typeof(LovePlusProgressionState).GetMethod("RecordProfileConfessionDate", BindingFlags.NonPublic | BindingFlags.Instance)
                    .Invoke(persistent.Progression, new object[] { 0u, new DateTime(2026, 11, 4) });
                persistent.StoryMode.CompleteFriendMode();
                var root = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_REFERENCE_ROOT") ?? ".";
                var resource = Path.Combine(root, "unity-assets/content/LovePlusDemo/Runtime");
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(resource,
                    "FriendMode/condition_database.bytes")));
                var host = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database));
                host.InitializeLoverHome(observedTime: now);
                persistent.Progression.LoverMode.CommitAppointments(FixtureAppointments());
                var live = JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appointments.CaptureSnapshot());
                var resolver = new LovePlusLoverScheduleEventResolver(new LovePlusLoverSleepEventResolver(database,
                    File.ReadAllBytes(Path.Combine(resource, "LoverMode/sleep_refine.bytes"))));
                var skip = new LovePlusSkipSession(persistent.Save(), now, resolver, () => now);
                //Explicit component input: a controlled Skip owner, not a claim
                //that a normal action naturally creates occupied physical slots.
                typeof(LovePlusSkipSession).GetProperty("Appointments").SetValue(skip,
                    Restore(FixtureAppointments().CaptureSnapshot(), true));
                skip.BeginAction();
                Need(skip.HasPendingScript, "The actual Skip resolver did not create a script for this fixture.");
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(skip.State, commands) { RejectGenericPortableCommands = true };
                skip.BindRuntime(commands, vm);
                Need(Execute(vm, Call(1149)) == 1 && Execute(vm, Call(1150, 17)) == 1 &&
                    !skip.Appointments.Record(0).IsActive && !skip.Appointments.Record(1).IsActive &&
                    skip.Appointments.Record(3).IsActive && skip.Appointments.Draft.IsActive,
                    "Skip did not use its actual separate appointment owner.");
                Need(live == JsonConvert.SerializeObject(persistent.Progression.LoverMode.Appointments.CaptureSnapshot()),
                    "Skip travel cancellation changed the RTM owner.");
                var before = JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot());
                var other = new ScenarioRuntime(skip.State, commands);
                Need(!TryExecute(other, 1150) && before == JsonConvert.SerializeObject(skip.Appointments.CaptureSnapshot()),
                    "A different VM used the Skip appointment binding.");
                skip.CompleteOriginalScript();
                Need(!TryExecute(vm, 1150), "The completed Skip slot kept its old appointment command active.");
            }
            finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
        }

        private static LovePlusLoverAppointmentState FixtureAppointments()
        {
            var owner = new LovePlusLoverAppointmentState();
            foreach (var slot in new[] { 0, 1, 3 })
            {
                owner.BeginDraft(slot); owner.SelectDate(new DateTime(2026, 11, 21, 8 + slot, 0, 0));
                owner.SelectSpot(slot == 3 ? 2 : 201); owner.CommitDraft(false);
            }
            return owner;
        }

        private static bool TryExecute(ScenarioRuntime runtime, int command)
        { try { Execute(runtime, Call(command)); return true; } catch (InvalidOperationException) { return false; } }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
