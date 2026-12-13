using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverIncomingAppointmentSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root=Path.GetFullPath(Path.Combine(Application.dataPath,".."));
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_forecast_native.json")));
            VerifyDailyReset(root);
            LoverIncomingBiorhythmSmokeTest.RunFromCommandLine();
            foreach(var row in proof["forecast"])
                Need(LovePlusLoverWeatherResolver.Forecast(DateTime.Parse((string)row[0]),(bool)row[1])==(uint)row[2],
                    "Original forecast differs: "+row);
            foreach(var row in proof["appointments"])
            {
                var state=new ScenarioGameState();
                var progression=new LovePlusProgressionState(originalDate:new LovePlusOriginalCalendarDate(2024,4,15,LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship(0).SetCharacterType(0);
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(240);
                var native=new LovePlusLoverDateParentReturn(state);var flags=(ulong)row[4];
                native.ObserveFlags((uint)flags,(uint)(flags>>32));
                var appointments=progression.LoverMode.Appointments.CaptureSnapshot();
                var now=new DateTime(2024,4,15,12,0,0);var slot=(int)row[0];
                appointments.records[slot].status=(byte)row[1];appointments.records[slot].spot=201;
                appointments.records[slot].date=now.AddDays((int)row[2]).AddMinutes(-(int)row[3]).ToString("O"); appointments.records[slot].native_empty_date_known=false;
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
                var result=LovePlusLoverIncomingAppointmentRules.Select(state,progression.LoverMode,now,_=>20,()=>0);
                Need(result==(byte)row[5],"Original appointment call differs: "+row+" actual="+result);
            }
            foreach(var row in proof["special_appointments"])
            {
                var state=new ScenarioGameState();
                var progression=new LovePlusProgressionState(originalDate:new LovePlusOriginalCalendarDate(2024,4,15,LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship(0).SetCharacterType(0);
                progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling((int)row[3]);
                var native=new LovePlusLoverDateParentReturn(state);
                native.ObserveFlags((uint)row[1]<<2,0);
                var ability=new LovePlusPlayerAbilityState(state);
                for(var axis=0;axis<4;axis++) ability.Set(axis,(int)row[2]);
                var now=new DateTime(2024,4,15,12,0,0);
                var scheduled=now.AddDays((int)row[0]);
                var appointments=progression.LoverMode.Appointments.CaptureSnapshot();
                appointments.records[1].status=1;appointments.records[1].spot=201;
                appointments.records[1].date=scheduled.ToString("O"); appointments.records[1].native_empty_date_known=false;
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
                var result=LovePlusLoverIncomingAppointmentRules.Select(state,progression.LoverMode,now,_=>20,
                    ()=>LovePlusLoverWeatherResolver.Forecast(scheduled,false));
                Need(result==(byte)row[4],"Original SP appointment call differs: "+row+" actual="+result);
            }
            Debug.Log("LOVEPLUS_LOVER_INCOMING_APPOINTMENT_OK: "+proof["forecast"].Count()+" original forecasts; "+
                (proof["appointments"].Count()+proof["special_appointments"].Count())+" original appointment-call candidates.");
        }
        private static void VerifyDailyReset(string root)
        {
            var live=new ScenarioGameState();
            new LovePlusLoverDateParentReturn(live).InitializeNewSave();
            var manager=LovePlusLoverTelephoneManagerSession.For(live);
            var staged=ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
            var before=Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot());
            var reset=manager.PrepareClockReset(staged,true);
            Need(before==Newtonsoft.Json.JsonConvert.SerializeObject(live.CaptureSnapshot()),"Clock reset leaked staged RNG/flags.");
            reset.Validate(); live.RestoreSnapshot(staged.CaptureSnapshot()); reset.Publish();
            staged=ScenarioGameState.FromSnapshot(live.CaptureSnapshot());
            before=Newtonsoft.Json.JsonConvert.SerializeObject(staged.CaptureSnapshot());
            var retained=manager.PrepareClockReset(staged,true);
            Need(before==Newtonsoft.Json.JsonConvert.SerializeObject(staged.CaptureSnapshot()),"Clock reset rerolled a timer already>=30 seconds.");
            retained.Publish();
            var proof=JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_telephone_daily_native.json")));
            foreach(var row in proof["rows"])
            {
                var state=new ScenarioGameState();
                var record=new LovePlusLoverDateParentReturn(state);
                record.InitializeNewSave(); record.ObserveFlags(uint.MaxValue,uint.MaxValue);
                var owner=new LovePlusLoverIncomingTelephoneState(state);
                var counter=(byte)row[1];
                owner.ObserveDailyCounters(counter,(byte)(255-counter),new byte[]{counter,0,1,7,255});
                var now=new DateTime(2024,4,15,12,0,0);
                var appointments=new LovePlusLoverAppointmentState().CaptureSnapshot();
                appointments.records[3].status=(byte)row[2];appointments.records[3].spot=201;
                appointments.records[3].date=now.AddDays(-(int)row[3]).ToString("O"); appointments.records[3].native_empty_date_known=false;
                owner.AdvanceRealTimeDay((uint)row[0],LovePlusLoverAppointmentState.Restore(appointments),now);
                var flags=(ulong)row[4];
                for(var bit=0;bit<64;bit++)
                    Need(record.TryReadFlag(bit,out var actual)&&actual==((flags&(1UL<<bit))!=0),"Daily telephone flag differs: "+row+" bit="+bit);
                Need(record.TryReadTimeBand(out var band)&&band==(uint)row[5],"Daily telephone band differs.");
                Need(owner.TryReadDailyCounters(out var invitation,out var alternative,out var counts),"Daily telephone bank missing.");
                Need(invitation==(byte)row[6][0]&&alternative==(byte)row[6][1],"Daily cooldown differs.");
                for(var i=0;i<5;i++) Need(counts[i]==(byte)row[7][i],"Daily biorhythm counter differs.");
            }
        }
        private static void Need(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    }
}
