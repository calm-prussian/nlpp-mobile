using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual production handlers compared with opcode87 ARM evidence.
    /// Does not substitute for the natural task74 route or mobile UI acceptance.</summary>
    public static class CallingDateCommandCompletionSmokeTest
    {
        private const uint ClockCurrent = LovePlusLoverStatisticsState.AvailabilityKey + 1153;
        private const uint ClockPrevious = ClockCurrent + 1;
        private const uint HistoryFirst = 0x4c510000 + 16 + 135;
        private static readonly DateTime Now = new(2012, 4, 9, 18, 22, 33);

        public static void RunFromCommandLine() => Debug.Log("LOVEPLUS_CALLING_DATE_COMMANDS_OK checks=" +
            RunChecks(Path.GetFullPath(Path.Combine(Application.dataPath, ".."))));

        public static int RunChecks(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/calling_date_command_native.json")));
            Need((string)document["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Original code identity changed.");
            var checks = 0;
            foreach (var row in document["abi"])
            {
                var fixture = new Fixture((bool)row["process"], (byte)row["replay"]);
                fixture.State.WriteNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey, 9);
                fixture.State.WriteNativeValue(ClockCurrent, 17); fixture.State.WriteNativeValue(ClockPrevious, 71);
                fixture.Schedule = (bool)row["schedule"] ? Schedule((bool)row["skip"], -32767, 2, Now.Date) : null;
                fixture.Bind();
                var result = Execute(fixture.Runtime, Call((int)row["native"], Args(row)));
                Need(result == (uint)row["result"], "Native ABI result differs: " + row);
                Need(fixture.State.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == (uint)row["count"] &&
                    fixture.State.ReadNativeValue(ClockCurrent) == (uint)row["clock"] &&
                    fixture.State.ReadNativeValue(ClockPrevious) == (uint)row["previous"], "Native ABI independent writers differ.");
                var history = row["history"].Values<byte>().ToArray();
                for (var word = 0; word < 3; word++) Need(fixture.State.ReadNativeValue(HistoryFirst + (uint)word) ==
                    BitConverter.ToUInt32(history, word * 4), "Native330 history ordering differs.");
                checks++;
            }
            foreach (var row in document["arrivals"])
            {
                var scheduled = new DateTime(2012, 4, 9, 18, 0, 0);
                var fixture = new Fixture(true, 0) { Schedule = Schedule(false, 501, 0, scheduled),
                    Clock = scheduled.AddSeconds((int)row["lateness"]),
                    Relationship = Lover(0, (int)row["character"], (int)row["feeling"]) };
                fixture.Bind();
                Need(Execute(fixture.Runtime, Call(330, Args(row))) == (uint)row["result"],
                    "Native330 matching girl/last argument/patience differs: " + row);
                Need(fixture.State.ReadNativeValue(HistoryFirst) == 2012, "Native330 skipped history after its query.");
                checks++;
            }
            foreach (var row in document["writers"])
            {
                var fixture = new Fixture((bool)row["process"], (byte)row["replay"]);
                var clockState = FreshState(); var clock = new LovePlusLoverStatisticsState(clockState);
                fixture.State.WriteNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey, (uint)row["before"]);
                clockState.WriteNativeValue(ClockCurrent, 17); clockState.WriteNativeValue(ClockPrevious, 71);
                fixture.Bind(statistics: (bool)row["statistics"] ? fixture.Statistics : null,
                    invitationClock: (bool)row["clock"] ? clock : null, explicitWriters: true);
                Need(Execute(fixture.Runtime, Call(1081, Args(row))) == (uint)row["result"] &&
                    fixture.State.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == (uint)row["after"] &&
                    clockState.ReadNativeValue(ClockCurrent) == (uint)row["clockCurrent"] &&
                    clockState.ReadNativeValue(ClockPrevious) == (uint)row["clockPrevious"],
                    "Native1081 count and independent Clock owner differ: " + row);
                Need(fixture.State.ReadNativeValue(ClockCurrent) == 0 &&
                    clockState.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == 0,
                    "Native1081 borrowed the other statistics/Clock pointer.");
                checks++;
            }
            checks += VerifyBoundaries();
            checks += VerifyLiveLifecycle();
            return checks;
        }

        private static int VerifyLiveLifecycle()
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, "calling-lifecycle-test"));
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var appointment = progression.LoverMode.Appointments;
            appointment.BeginDraft(2, initiatedByGirl: true); appointment.SelectDate(Now.Date.AddHours(18));
            appointment.SelectSpot(501); appointment.CommitDraft(true);
            var state = FreshState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            using var meeting = new LovePlusLoverCallingDateSession(state, progression, Now);
            meeting.Configure(commands, runtime);
            Need(LovePlusCallingDateCommands.HasBinding(runtime) && Execute(runtime, Call(328)) == 1 &&
                Execute(runtime, Call(329)) == 501, "Task74 did not bind its actual appointment owner.");
            Execute(runtime, Call(330, 17, 0)); Execute(runtime, Call(1081, 7));
            Need(state.ReadNativeValue(HistoryFirst) == 2012 &&
                state.ReadNativeValue(LovePlusLoverStatisticsState.CallingDateCountKey) == 1,
                "Task74's original history and count did not reach its transaction state.");
            var other = new ScenarioRuntime(state, commands);
            Reject(() => Execute(other, Call(328)), "Task74 handlers escaped to another VM.");
            meeting.CompleteReturn(Now.AddMinutes(10));
            Need(meeting.ReturnCompleted && progression.LoverMode.Appointments.Record(2).Status == 6,
                "Task74's existing return contract changed.");
            Reject(() => Execute(runtime, Call(328)), "Completed task74 admitted another query.");
            meeting.Dispose();
            Reject(() => Execute(runtime, Call(1081)), "Disposed task74 admitted another count.");
            return 6;
        }

        private static int VerifyBoundaries()
        {
            var fixture = new Fixture(true, 0);
            var input = fixture.Inputs(); input.Schedule = null;
            LovePlusCallingDateCommands.Bind(fixture.Runtime, input);
            Reject(() => Execute(fixture.Runtime, Call(328)), "An unknown Schedule was accepted.");
            fixture.Bind();
            Need(Execute(fixture.Runtime, Call(330, 0)) == 4 && fixture.State.ReadNativeValue(HistoryFirst) == 2012,
                "NULL Schedule did not retain native330's independent history effect.");
            Execute(fixture.Runtime, Call(330, 0));
            Need(fixture.State.ReadNativeValue(HistoryFirst + 3) == 2012,
                "Native330 incorrectly deduplicated multiple calls on the same day.");
            fixture.Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Reject(() => Execute(fixture.Runtime, Call(329)), "A replaced actual Process was accepted.");

            fixture = new Fixture(true, 2) { Schedule = Schedule(false, 501, 0, Now.Date.AddHours(18)),
                Clock = Now.Date.AddHours(18).AddMinutes(1), Relationship = Lover(0, 3, 192) };
            fixture.Bind();
            var matched = Execute(fixture.Runtime, Call(330, 0));
            Need(matched != 4 && Execute(fixture.Runtime, Call(330, 0, uint.MaxValue)) == 4,
                "Native330 truncated or selected the first argument instead of full last girl.");
            Need(fixture.State.ReadNativeValue(HistoryFirst) == 0, "Replay2 unexpectedly wrote history.");
            var lover = fixture.Relationship.CaptureSnapshot(); lover.native_mode = 3;
            fixture.Relationship = LovePlusLoverModeState.FromSnapshot(lover); fixture.Bind();
            Need(Execute(fixture.Runtime, Call(330, 0)) == matched, "Mode3 lost the actual matching Lover.");
            fixture.Relationship = null;
            Need(Execute(fixture.Runtime, Call(330, 0)) == 4, "Absent Relationship borrowed live Lover.");

            fixture = new Fixture(true, 0) { Schedule = Schedule(false, 501, 0, Now.Date.AddHours(18)) };
            input = fixture.Inputs(); input.Relationship = null; LovePlusCallingDateCommands.Bind(fixture.Runtime, input);
            Reject(() => Execute(fixture.Runtime, Call(330, 0)), "Unknown Relationship was accepted for scheduled arrival.");
            Need(fixture.State.ReadNativeValue(HistoryFirst) == 0, "Failed timing query wrote history before computing.");
            fixture.Schedule = Schedule(false, 501, 0, Now.Date);
            Need(Execute(fixture.Runtime, Call(330, 0)) == 5, "Midnight failed before the unused Relationship branch.");
            var unknown = new LovePlusLoverStatisticsState(new ScenarioGameState());
            fixture = new Fixture(true, 0); fixture.Bind(statistics: unknown, invitationClock: fixture.Statistics, explicitWriters: true);
            Reject(() => Execute(fixture.Runtime, Call(1081)), "Unknown additive count was fabricated.");
            Need(fixture.State.ReadNativeValue(ClockCurrent) == 0, "Unknown count partially reset Clock.");
            var unknownClockState = new ScenarioGameState(); var unknownClock = new LovePlusLoverStatisticsState(unknownClockState);
            fixture.Bind(statistics: null, invitationClock: unknownClock, explicitWriters: true);
            Need(Execute(fixture.Runtime, Call(1081, 7, 8)) == 2 && unknownClock.TryReadCallingDateClock(out var current) && current == 0 &&
                !unknownClock.TryReadCallingDatePreviousClock(out _), "Absolute Clock reset invented an unknown previous value.");
            return 13;
        }

        private static uint[] Args(JToken row) => row["args"].Values<uint>().ToArray();
        private static ScenarioGameState FreshState()
        {
            var state = new ScenarioGameState(); new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusLoverDateArchiveHistory(state).InitializeNewSave(); return state;
        }
        private static LovePlusLoverModeState Lover(int girl, int character, int feeling)
        {
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(2012, 4, 9, "calling-command-test"));
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var snapshot = progression.LoverMode.CaptureSnapshot(); snapshot.shared.character_type = character;
            //The tested getter consumes +48; these independent personality fields remain original initialized values.
            snapshot.feeling = feeling; return LovePlusLoverModeState.FromSnapshot(snapshot);
        }
        private static LovePlusLoverAppointmentState Schedule(bool skip, short spot, byte flags, DateTime date)
        {
            var snapshot = new LovePlusLoverAppointmentState().CaptureSnapshot();
            snapshot.records[2].spot = spot; snapshot.records[2].flags = flags;
            snapshot.records[2].date = date.ToString("O"); snapshot.records[2].native_empty_date_known = false;
            snapshot.draft.spot = 501; snapshot.draft.flags = 0;
            snapshot.draft.date = date.ToString("O"); snapshot.draft.native_empty_date_known = false;
            return skip ? (LovePlusLoverAppointmentState)typeof(LovePlusLoverAppointmentState).GetMethod("Restore",
                BindingFlags.NonPublic | BindingFlags.Static, null,
                new[] { typeof(LovePlusLoverAppointmentSnapshot), typeof(bool) }, null).Invoke(null, new object[] { snapshot, true }) :
                LovePlusLoverAppointmentState.Restore(snapshot);
        }
        private sealed class Fixture
        {
            public readonly ScenarioGameState State = FreshState();
            public readonly ScenarioRuntime Runtime;
            public readonly LovePlusLoverStatisticsState Statistics;
            public LovePlusLoverAppointmentState Schedule;
            public LovePlusLoverModeState Relationship;
            public DateTime Clock = Now;
            public Fixture(bool present, byte replay)
            {
                Statistics = new LovePlusLoverStatisticsState(State);
                Runtime = new ScenarioRuntime(State, LovePlusNativeCommands.CreateDefault(null)) { RejectGenericPortableCommands = true };
                if (present) Runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
            }
            public LovePlusCallingDateCommands.Inputs Inputs() => new()
            {
                Schedule = () => Schedule, Relationship = () => Relationship, Clock = () => Clock,
                History = () => new LovePlusLoverDateArchiveHistory(State), Statistics = () => Statistics, InvitationClock = () => Statistics
            };
            public void Bind(LovePlusLoverStatisticsState statistics = null, LovePlusLoverStatisticsState invitationClock = null, bool explicitWriters = false)
            {
                var inputs = Inputs();
                if (explicitWriters) { inputs.Statistics = () => statistics; inputs.InvitationClock = () => invitationClock; }
                LovePlusCallingDateCommands.Bind(Runtime, inputs);
            }
        }
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { return; } catch (NotSupportedException) { return; } throw new InvalidOperationException(message); }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
