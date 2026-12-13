using System;
namespace LovePlus.Scenario
{
    public static class LovePlusLoverBeachArrival
    {
        //Date context+44 is task76 host+88: the original execution clock,
        //separate from the stage-adjusted ScriptProcess+50 appointment hour.
        public static Action Prepare(ScenarioGameState state,LovePlusLoverDateScriptState date,
            LovePlusLoverDateEntryContext entry,LovePlusLoverDateOutfit outfit)
        {
            if(state==null||date==null||entry==null)throw new ArgumentNullException();
            var weather=state.NativeWeather.date;
            if(outfit!=null&&weather==null)throw new InvalidOperationException("Beach arrival lacks its actual Date weather owner.");
            return () =>
            {
                if(!date.IsReplay)new LovePlusLoverBeachHistory(state).Append(
                    LovePlusLoverDateStageRules.Clock.FromDateTime(entry.ExecutedAt));
                if(!date.IsReplay&&outfit!=null)
                {
                    weather.mode=(int)date.Stage;weather.special=date.IsReplay;
                    outfit.ObserveBeachArrival(weather.Weather);
                }
            };
        }
    }
}
