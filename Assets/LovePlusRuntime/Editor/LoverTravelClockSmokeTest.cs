using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace LovePlus.Scenario.Editor
{
    public static class LoverTravelClockSmokeTest
    {
        public static int Verify(string root)
        {
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root,"tools/data/lover_travel_clock_native.json")));
            var checks = 0;
            var beforeDate = new DateTime(2012,4,15,8,0,0);
            foreach (var row in doc["rows"])
            {
                var days = (int)row["days"];
                if (days == int.MaxValue) continue; //DateTime range; scalar overflow has the existing native Login proof.
                var old = (uint)row["old"];
                var state = new ScenarioGameState();
                var statistics = new LovePlusLoverStatisticsState(state); statistics.InitializeNewSave();
                for (uint i=0;i<3;i++) state.WriteNativeValue(LovePlusLoverStatisticsState.ClockTotalsKnownKey+1+i*2,old);
                foreach (var key in new uint[] { LovePlusLoverStatisticsState.ClockCounterA4Key, LovePlusLoverStatisticsState.ClockCounterE0Key,
                    LovePlusLoverStatisticsState.ClockCounterF4Key, LovePlusLoverStatisticsState.ClockCounterB8Key,
                    LovePlusLoverStatisticsState.ConsecutiveDaysKey, LovePlusLoverStatisticsState.AbsentDaysKey }) state.WriteNativeValue(key,old);
                var calling = (uint)typeof(LovePlusLoverStatisticsState).GetField("CallingDateClockCurrent",BindingFlags.Static|BindingFlags.NonPublic).GetRawConstantValue();
                state.WriteNativeValue(calling,old);
                state.WriteNativeValue(LovePlusLoverStatisticsState.AttendanceKnownKey,63);
                state.WriteNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey,7);
                state.WriteNativeValue(LovePlusLoverStatisticsState.MaximumConsecutiveDaysKey,9);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ClockChangeCooldownKey,30);
                state.WriteNativeValue(LovePlusLoverStatisticsState.ApplicationAbsentDaysKey,99);
                var save=LovePlusSaveCodec.Capture(new LovePlusProgressionState(),state,1,DateTimeOffset.UnixEpoch);
                save.progression.login_day_counter=new LovePlusLoginDayCounterSnapshot {value=old,last_observed_date="2012-04-15"};
                var progression=LovePlusSaveCodec.Restore(save).Progression;
                var daySnapshot=LovePlusLoverDayState.CreateFreshClock(beforeDate).CaptureSnapshot();daySnapshot.elapsed_days=old;
                var day=LovePlusLoverDayState.Restore(daySnapshot);
                var plan=JsonConvert.SerializeObject(day.Plan.CaptureSnapshot());
                state.WriteU8Flag(0x0400083c,1);
                var clock=beforeDate.AddDays(days);
                if(LovePlusLoverTravelClock.Observe(state,progression,day,clock)!=days)throw new InvalidOperationException("Travel calendar delta differs.");
                statistics.TryReadClockTotal(0x10,out var total10); statistics.TryReadClockTotal(0x7c,out var total7c);statistics.TryReadClockTotal(0xcc,out var totalcc);
                statistics.TryReadCallingDateClock(out var invitation);
                var actual=new uint[]{total10,day.ElapsedDays,progression.LoginDayCounter.Value,
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ConsecutiveDaysKey),state.ReadNativeValue(LovePlusLoverStatisticsState.AbsentDaysKey),
                    total7c,invitation,state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterA4Key),
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterB8Key),totalcc,
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterE0Key),state.ReadNativeValue(LovePlusLoverStatisticsState.ClockCounterF4Key)};
                if(!actual.SequenceEqual(row["values"].ToObject<uint[]>()) ||
                    state.ReadNativeValue(LovePlusLoverStatisticsState.MaximumAbsentDaysKey)!=(uint)row["maximum_absent"] ||
                    state.ReadNativeValue(LovePlusLoverStatisticsState.MaximumConsecutiveDaysKey)!=(uint)row["maximum_consecutive"] ||
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ClockChangeCooldownKey)!=(uint)row["cooldown"] ||
                    state.ReadNativeValue(LovePlusLoverStatisticsState.ApplicationAbsentDaysKey)!=(uint)row["application_absent"])
                    throw new InvalidOperationException("Travel shared counter differs from4c4f74: "+row+" actual="+JsonConvert.SerializeObject(actual));
                if(day.Date!=beforeDate.Date || day.ObservedAt!=beforeDate || day.CalendarObservedAt!=clock || JsonConvert.SerializeObject(day.Plan.CaptureSnapshot())!=plan)
                    throw new InvalidOperationException("Travel clock changed the RTM clock/Action plan or lost its independent calendar observation.");
                if(state.ReadU8Flag(0x0400083c)!=(days>0?(uint)Math.Min(3,1+days):1u))throw new InvalidOperationException("Travel day-order saturation differs.");
                checks++;
            }
            return checks;
        }
        public static void RunFromCommandLine()=>Debug.Log("TRAVEL_CLOCK_SMOKE_PASS checks="+Verify(Directory.GetCurrentDirectory()));
    }
}
