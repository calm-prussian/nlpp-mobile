using System;
using System.IO;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFeelingOwnersSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_feeling_owners_native.json")));
            var now=new DateTime(2000,1,22,4,0,0);
            var count=0;
            foreach(var row in proof["rows"])
            {
                var state=new ScenarioGameState();var statistics=new LovePlusLoverStatisticsState(state);
                statistics.InitializeNewSave();statistics.TryAdvanceClockCounters(16);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
                var clock=new LovePlusLoverMailFeelingClock(state);clock.InitializeNewSave();
                clock.ObserveOriginalClock(new DateTime(2000,1,1).AddHours((int)row["sent_hour"]));
                var progression=new LovePlusProgressionState(originalDate:new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
                progression.FriendMode.Complete(0);
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                var appointment=progression.LoverMode.Appointments.CaptureSnapshot();
                appointment.records[0].status=(byte)row["first"];appointment.records[1].status=(byte)row["second"];
                for(var i=0;i<2;i++)if(appointment.records[i].status!=0)
                {appointment.records[i].date=now.AddDays(2).ToString("O"); appointment.records[i].native_empty_date_known=false;appointment.records[i].spot=201;}
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointment));
                var story=new LovePlusStoryModeState();story.BeginOpening();story.CompleteOpening();story.CompleteFriendMode();
                var host=new LovePlusStoryModeSession(progression,state,story,LovePlusStoryModeDemoContent.Create());
                host.InitializeLoverHome(observedTime:now);
                var expected=row["calls"][0];
                Require(clock.TryDaysSinceSend(now.AddHours(1),out var days) && days==(int)expected["days"],"Native Mail+18 calendar-day subtraction");
                var input=new LovePlusLoverFeelingTickInput(16,16,16,days,(int)expected["active"]!=0,0,0,(_,__)=>false);
                var feeling=LovePlusLoverFeelingTick.Evaluate(240,0,0,1,input);
                host.ObserveLoverClock(now.AddHours(1));
                Require(progression.LoverMode.Feeling==feeling,"Real RTC host failed to consume actual mail/date owners");
                var restored=new ScenarioGameState();restored.RestoreSnapshot(state.CaptureSnapshot());
                Require(new LovePlusLoverMailFeelingClock(restored).TryDaysSinceSend(now,out var reloaded) && reloaded==days,"Mail send clock did not persist");
                count++;
            }
            Require(!new LovePlusLoverMailFeelingClock(new ScenarioGameState()).TryRead(out _),"Unknown legacy clock invented");
            Debug.Log("LoverFeelingOwnersSmokeTest passed: "+count+" original4d0a9c owner-input cases through real RTC host.");
        }
        private static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
