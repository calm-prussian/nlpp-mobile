using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverIncomingBiorhythmSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var path=Path.GetFullPath(Path.Combine(Application.dataPath,"../tools/data/lover_incoming_biorhythm_native.json"));
            var document=JObject.Parse(File.ReadAllText(path));
            foreach(var row in document["rows"])
                Verify(DateTime.Parse((string)row[0]),(uint)row[1]<<0,(int)row[2],(byte)row[3],null,
                    (byte)row[4],(ulong)row[5]);
            foreach(var row in document["appointments"])
                Verify(DateTime.Parse((string)row[0]),0,240,0,(double)row[1],(byte)row[2],(ulong)row[3]);
            foreach(var row in document["rows"].Where(value=>(byte)value[4]!=0).GroupBy(value=>(byte)value[4]).Select(group=>group.First()))
                VerifyScheduler(row);
            var quarrels=JObject.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(path),"lover_incoming_quarrel_native.json")));
            foreach(var row in quarrels["rows"])
            {
                var state=new ScenarioGameState();
                new LovePlusLoverDateParentReturn(state).ObserveFlags((uint)row[4]<<21,0);
                for(var girl=0;girl<3;girl++)
                {
                    state.WriteBitFlag(0x04000397u+(uint)girl,(uint)(((int)row[1]>>girl)&1));
                    state.WriteU8Flag(0x04000220u+(uint)girl,(uint)row[2][girl]);
                    state.WriteU8Flag(0x0400080du+(uint)girl,(uint)row[3][girl]);
                }
                var actual=LovePlusLoverIncomingQuarrelRules.Select(state,(int)row[0]);
                if(actual!=(byte)row[5])throw new InvalidOperationException("Original quarrel incoming differs: "+row+" actual="+actual);
            }
            Debug.Log("LOVEPLUS_LOVER_INCOMING_QUARREL_OK: "+quarrels["rows"].Count()+" complete5d9224 cases.");
            Debug.Log("LOVEPLUS_LOVER_INCOMING_BIORHYTHM_OK: "+(document["rows"].Count()+document["appointments"].Count())+" complete original5d9e78 inputs.");
        }
        private static void VerifyScheduler(JToken row)
        {
            var now=DateTime.Parse((string)row[0]);
            var state=new ScenarioGameState();
            var record=new LovePlusLoverDateParentReturn(state);record.InitializeNewSave();
            record.ObserveFlags(0,(uint)row[1]);
            var incoming=new LovePlusLoverIncomingTelephoneState(state);
            incoming.ObserveClock(now);incoming.ObservePreviousMorningProcessed((byte)row[3]);
            var progression=new LovePlusProgressionState(originalDate:new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship(0).SetCharacterType(0);
            progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling((int)row[2]);
            var document=LovePlusSaveCodec.Capture(progression,state,0);
            document.progression.profile_confession_date=new DateTime(2012,4,9).ToString("O");
            progression=LovePlusSaveCodec.Restore(document).Progression;
            var profile=new LovePlusPlayerProfile("主人","公","しゅじん","こう",2,29);
            var calendar=new LovePlusLoverCalendar(profile,progression.ProfileConfessionDate,0);
            var day=LovePlusLoverDayState.CreateFreshClock(now);
            var manager=LovePlusLoverTelephoneManagerSession.For(state);
            manager.PollAllInformationalIncoming(state,progression,profile,day,calendar,now,0,false);
            manager.PollAllInformationalIncoming(state,progression,profile,day,calendar,now,600,false);
            if(manager.IncomingKind!=(byte)row[4])throw new InvalidOperationException("Production incoming candidate chain differs: "+row);
        }
        private static void Verify(DateTime now,uint mask,int feeling,byte processed,double? hours,byte expected,ulong expectedFlags)
        {
            var state=new ScenarioGameState();var record=new LovePlusLoverDateParentReturn(state);
            record.ObserveFlags(0,mask);
            var progression=new LovePlusProgressionState(originalDate:new LovePlusOriginalCalendarDate(2012,4,9,LovePlusOriginalCalendarDateSeed.Id));
            progression.Relationship(0).SetCharacterType(0);
            progression.LoverMode.CompleteConfession(0,progression.Relationship(0),progression.Calendar.OriginalDate);
            progression.LoverMode.ApplyClockFeeling(feeling);
            if(hours.HasValue)
            {
                var appointments=progression.LoverMode.Appointments.CaptureSnapshot();
                appointments.records[0].status=1;appointments.records[0].spot=201;
                appointments.records[0].date=now.AddHours(hours.Value).ToString("O"); appointments.records[0].native_empty_date_known=false;
                progression.LoverMode.CommitAppointments(LovePlusLoverAppointmentState.Restore(appointments));
            }
            var profile=new LovePlusPlayerProfile("主人","公","しゅじん","こう",2,29);
            var actual=LovePlusLoverIncomingBiorhythmRules.Select(state,progression.LoverMode,profile,new DateTime(2012,4,9),now,()=>processed);
            if(actual!=expected)throw new InvalidOperationException("Original biorhythm incoming differs: "+now.ToString("O")+" mask="+mask+" feeling="+feeling+" processed="+processed+" hours="+hours+" expected="+expected+" actual="+actual);
            for(var bit=0;bit<64;bit++)
                if(!record.TryReadFlag(bit,out var value)||value!=((expectedFlags&(1UL<<bit))!=0))
                    throw new InvalidOperationException("Original biorhythm incoming flag differs: "+bit);
        }
    }
}
