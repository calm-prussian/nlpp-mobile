using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverHomeSecondarySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof=JObject.Parse(File.ReadAllText("tools/data/home_secondary_native.json"));var count=0;
            foreach(var row in proof["rows"])
            {
                var actual=LovePlusLoverHomeSecondaryRules.Choice((int)row["unit"],(int)row["sleep"]!=0,
                    (int)row["youth"]!=0,(int)row["skip"]!=0,(int)row["depart"]!=0,(int)row["restricted"]!=0);
                Require(actual==(int)row["choice"],"Original Home mask differs: "+row);count++;
            }
            foreach(var row in proof["appointment_windows"])
            {
                var progression = new LovePlusProgressionState();
                var relation = progression.Relationship(0);
                relation.SetCharacterType(0);
                var lover = progression.LoverMode;
                lover.CompleteConfession(0, relation, new LovePlusOriginalCalendarDate(2012,8,17,LovePlusOriginalCalendarDateSeed.Id));
                lover.ApplyClockFeeling(240);
                var owner = lover.Appointments;
                foreach(var property in ((JObject)row["records"]).Properties())
                {
                    owner.BeginDraft(int.Parse(property.Name));
                    owner.SelectDate(DateTime.Parse((string)property.Value,System.Globalization.CultureInfo.InvariantCulture));
                    owner.SelectSpot(0);owner.CommitDraft(false);
                }
                var now=DateTime.Parse((string)row["now"],System.Globalization.CultureInfo.InvariantCulture);
                var appointmentState = new ScenarioGameState();
                LovePlusLoverDateMailRequests.InitializeNewSave(appointmentState);
                var day = LovePlusLoverDayState.CreateFresh(now);
                Require(LovePlusLoverHomeSecondaryRules.AppointmentDeparting(owner,now,(record,calling)=>calling?15:30)==
                    ((int)row["depart"]!=0),"Original departure owner differs: "+row);
                Require(LovePlusLoverHomeSecondaryRules.StudyStarted(owner,now)==((int)row["restricted"]!=0),
                    "Original study owner differs: "+row);
                var delta = (int)row["feeling_delta"];
                var scheduleNotice = ((JArray)row["notices"]).Count != 0;
                var expectedSlot = -1;
                byte expectedCategory = 0;
                if (scheduleNotice)
                    Require(LovePlusLoverDateDispatch.TryGetDateAction(owner, now, out expectedSlot, out expectedCategory),
                        "Fixture missed-date action must have an active scheduled band.");
                Require(LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(progression, appointmentState,
                    day, now, (_, calling) => calling ? 15 : 30) == (delta != 0),
                    "Original Home appointment expiration differs: " + row);
                var restoredSave = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(progression, appointmentState, 1));
                var restoredProgression = restoredSave.Progression;
                var restored = restoredProgression.LoverMode;
                Require(lover.Feeling == 240 + delta && restored.Feeling == lover.Feeling,
                    "Original Home appointment feeling delta or readback differs: " + row);
                for (var slot = 0; slot < 4; slot++)
                {
                    Require(restored.Appointments.Record(slot).Status == (byte)row["status"][slot],
                        "Original Home appointment status or readback differs: " + row);
                    var action = day.Plan.Record(slot);
                    Require(slot == expectedSlot ? action.Category == expectedCategory && action.ExternalLocked == 1 &&
                        action.EventProcessed == 1 && action.Grade < 5 : action.Category == 0 && action.EventProcessed == 0,
                        "Original missed-date schedule notice differs: " + row);
                }
                var requests = LovePlusLoverDateMailRequests.FromGameState(appointmentState).CaptureSnapshot().requests;
                var originalRequests = (JArray)row["mail_requests"];
                Require(requests.Length == originalRequests.Count && (requests.Length == 0 ||
                    requests[0].kind == (byte)originalRequests[0] && requests[0].girl == 0), "Original missed-date mail request differs: " + row);
                if (delta != 0 && ((JObject)row["records"]).Count == 1)
                    Require(!LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(restoredProgression, restoredSave.ScenarioState,
                        day, now, (_, calling) => calling ? 15 : 30) &&
                        restored.Feeling == lover.Feeling, "A settled appointment must not apply another penalty after reload.");
            }
            foreach (var row in proof["automatic_appointments"])
            {
                var owner = new LovePlusLoverAppointmentState();
                owner.BeginDraft(2);
                owner.SelectDate(DateTime.Parse((string)row["scheduled"], System.Globalization.CultureInfo.InvariantCulture));
                owner.SelectSpot(12); owner.CommitDraft(false);
                //Exercise native stored status bytes, including inactive residue.
                var snapshot = owner.CaptureSnapshot(); snapshot.records[2].status = (byte)row["status"];
                owner = LovePlusLoverAppointmentState.Restore(snapshot);
                var now = DateTime.Parse((string)row["now"], System.Globalization.CultureInfo.InvariantCulture);
                Require(((bool)row["idle"] && LovePlusLoverDateDispatch.ShouldAutoRequestAppointment(owner, now)) == ((int)row["requests"] != 0),
                    "Original automatic appointment request differs: " + row);
            }
            foreach(var row in proof["rtc48"])
            {
                var time=new DateTime(2012,8,18,(int)row["hour"],(int)row["minute"],0);
                var input=new LovePlusLoverDreamProgressionInput(new LovePlusProgressionState(),time)
                    {NativeClockTime=time};
                var context=new LovePlusLoverDreamConditionContext(new ScenarioGameState(),input);
                Require(context.Evaluate(48,(uint)row["argument"],0,(short)row["operand"])==((int)row["result"]!=0),"RTC48 differs: "+row);
            }
            for(var girl=0;girl<3;girl++)
            {
                var progression=new LovePlusProgressionState();progression.Relationship((uint)girl).SetCharacterType(0);
                progression.LoverMode.CompleteConfession(girl,progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012,8,17,LovePlusOriginalCalendarDateSeed.Id));
                var flagState=new ScenarioGameState();var time=new DateTime(2012,8,18,22,0,0);
                var input=new LovePlusLoverDreamProgressionInput(progression,time,bitFlagsAvailable:true,scenarioState:flagState)
                    {NativeClockTime=time};
                var context=new LovePlusLoverDreamConditionContext(flagState,input);
                var selected=LovePlusLoverHomeSecondaryRules.Youth(time,girl,
                    LovePlusLoverSleepEventResolver.LoadFromResources(),context.Evaluate,n=>0);
                Require(selected!=null&&selected.Type==2&&selected.Subtype==44,"Full youthful refine should resolve first unseen scene, girl="+girl);
                flagState.WriteBitFlag(0x04000635,1);
                Require(LovePlusLoverHomeSecondaryRules.Youth(time,girl,
                    LovePlusLoverSleepEventResolver.LoadFromResources(),context.Evaluate,n=>0)==null,"Daily Youth flag must suppress replay.");
            }
            var state=new ScenarioGameState();state.WriteBitFlag(0x94003a17,1);
            var calendar=new LovePlusLoverCalendar(null,null,0);var appointments=new LovePlusLoverAppointmentState();
            var date=new DateTime(2012,8,18,18,0,0);
            var entry=LovePlusLoverHomeSecondaryRules.Skip(state,appointments,date,0,calendar);
            Require(entry?.Token==0x14006c03b6000000ul&&entry.Type==8&&entry.Subtype==47,"Seasonal task6b entry.");
            state.WriteBitFlag(0x94001be1,1);
            Require(LovePlusLoverHomeSecondaryRules.Skip(state,appointments,date,0,calendar)?.Token==0x0b006c03b6000000ul,"Original alternate token.");
            state.WriteBitFlag(0x04000642,1);
            Require(LovePlusLoverHomeSecondaryRules.Skip(state,appointments,date,0,calendar)==null,"Daily completed flag blocks entry.");
            state.WriteBitFlag(0x04000642,0);
            Require(LovePlusLoverHomeSecondaryRules.Skip(state,appointments,date.AddHours(4),0,calendar)==null,"Night has no task6b action slot.");
            Require(LovePlusLoverHomeSecondaryRules.Youth(new DateTime(1999,12,31),0,null,null,null)==null,"Original Youth epoch gate.");
            VerifyMissedAppointmentSave();
            Debug.Log("LoverHomeSecondarySmokeTest PASS " + count + " original ARM menu mask cases, " +
                ((JArray)proof["appointment_windows"]).Count + " appointment windows and settlements, 350 automatic requests, " +
                "missed appointment disk readback, RTC/Youth and seasonal event boundaries.");
        }

        private static void VerifyMissedAppointmentSave()
        {
            var directory = Path.Combine(Path.GetTempPath(), "lover-missed-appointment-" + Guid.NewGuid().ToString("N"));
            try
            {
                var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening();
                persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(0);
                var lover = persistent.Progression.LoverMode;
                lover.CompleteConfession(0, persistent.Progression.Relationship(0), persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                var time = new DateTime(2012, 8, 18, 14, 0, 0);
                var session = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
                session.InitializeLoverHome(observedTime: time);
                lover.ApplyClockFeeling(240);
                lover.Appointments.BeginDraft(0);
                lover.Appointments.SelectDate(time);
                lover.Appointments.SelectSpot(201);
                lover.Appointments.CommitDraft(true);
                var mail = persistent.Progression.FriendMode.Communications.TryReceiveNative(0, 237, 0, 0);
                Require(mail != null, "Fixture date reply mail is unavailable.");
                new LovePlusLoverMailDateEffects(persistent.ScenarioState).ObserveDateReplyEnabled(mail, true);
                var deadline = time.AddMinutes(30);
                Require(LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(persistent.Progression,
                    persistent.ScenarioState, session.LoverCurrentDay, deadline, (_, __) => 30),
                    "A missed appointment must settle at the original deadline.");
                persistent.Save();
                var restored = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory));
                Require(restored.TryLoad(), "The missed appointment save must reopen from disk.");
                var saved = restored.Progression.LoverMode;
                var record = saved.Appointments.Record(0);
                Require(saved.Feeling == 112 && saved.PreviousFeeling == 240 && record.Status == 4 &&
                    record.Date == time && record.Spot == 201 && record.IsGirlInvited,
                    "Missed appointment status, feeling or original record metadata were lost on disk.");
                var requests = LovePlusLoverDateMailRequests.FromGameState(restored.ScenarioState).CaptureSnapshot();
                Require(requests.category == 11 && requests.requests.Length == 1 && requests.requests[0].kind == 15 &&
                    new LovePlusLoverMailDateEffects(restored.ScenarioState).TryReadDateReplyEnabled(mail, out var enabled) && !enabled,
                    "Missed date request or cleared invitation reply was lost on disk.");
                var plan = restored.StoryMode.LoverCurrentDay.Plan.Record(1);
                Require(plan.Category == 24 && plan.ExternalLocked == 1 && plan.EventProcessed == 1 && plan.Grade < 5,
                    "Missed date schedule action was lost on disk.");
                Require(!LovePlusLoverHomeSecondaryRules.SettleExpiredAppointment(restored.Progression,
                    restored.ScenarioState, restored.StoryMode.LoverCurrentDay, deadline.AddMinutes(1), (_, __) => 30) &&
                    saved.Feeling == 112, "Cold load must not charge the same missed appointment again.");
                var restoredSession = new LovePlusStoryModeSession(restored.Progression, restored.ScenarioState,
                    restored.StoryMode, LovePlus.Demo.LovePlusStoryModeDemoContent.Create());
                restoredSession.ObserveLoverClock(deadline.AddDays(1), (_, __, ___, ____, _____, ______) =>
                    throw new InvalidOperationException("A missed date must not query an ordinary diary event."));
                var diary = restored.StoryMode.LoverDiary.GetOrCreate(time);
                Require(diary.Slot(1).category == 24 && diary.Slot(1).grade == plan.Grade &&
                    diary.CaptureSnapshot().events.Length == 0, "Missed date rollover must record only the schedule result.");
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
        }
        private static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    }
}
