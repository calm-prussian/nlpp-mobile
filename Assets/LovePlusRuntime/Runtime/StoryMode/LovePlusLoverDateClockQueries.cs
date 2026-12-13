using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateClockQueries
    {
        public static void Configure(NativeCommandRegistry commands, LovePlusPlayerProfile profile,
            DateTime? confession, Func<DateTime> clock, LovePlusLoverCalendar calendar, byte realTime = 1)
        {
            if(commands==null || clock==null) throw new ArgumentNullException();
            uint Rhythm(NativeCommandContext c, bool grade)
            {
                if(c.Arguments.Count!=1) return (uint)c.Arguments.Count;
                var value=0;
                if(profile!=null)
                {
                    if(!confession.HasValue) throw new InvalidOperationException("Biorhythm requires the actual Profile+38 date.");
                    var axis=c.RequireLastArgument();
                    //3e1b98 uses28 days outside selectors0..3, exactly axis1.
                    value=LovePlusLoverBiorhythm.Value(profile.BirthMonth,profile.BirthDay,
                        confession.Value,clock(),axis<4?(int)axis:1);
                }
                return grade?(uint)LovePlusLoverBiorhythm.Grade(value):unchecked((uint)value);
            }
            commands.Register(670,c=>ScenarioCommandResult.Completed(Rhythm(c,false)),replace:true);
            commands.Register(671,c=>LovePlusPlayerRhythmCommands.TryExecuteBound(c,out var boundRhythm)
                ? boundRhythm : LovePlusPlayerRhythmCommands.Execute(c, new LovePlusPlayerRhythmCommands.Inputs
                {
                    ProcessPresent = true, ProfilePresent = profile != null, Profile = profile,
                    BaseDate = () => confession, Clock = () => clock()
                }), replace:true);
            commands.Register(1069,c=>LovePlusLightweightQueryCommands.TryExecuteBound(c,1069,out var bound)
                ?bound:ScenarioCommandResult.Completed(realTime!=0 && calendar!=null && calendar.IsExamSoon(clock())?1u:0u),replace:true);
        }
    }
}
