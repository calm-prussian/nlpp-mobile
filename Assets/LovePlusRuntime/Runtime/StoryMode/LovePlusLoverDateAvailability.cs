using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverDateAvailability
    {
        //402478 case1120: missing ScriptProcess/Today preserves the argument
        //count. Live and replay both query captured ScriptProcess+50, Today129.
        public static uint Swimming(LovePlusLoverCalendar calendar, DateTime? clock, uint argumentCount)
        {
            if (calendar == null || !clock.HasValue) return argumentCount;
            if (!calendar.TryIsDay(clock.Value, 129, out var allowed))
                throw new InvalidOperationException("The original swimming-season calendar is unavailable.");
            return allowed ? 1u : 0u;
        }

        //819 ->3adc94 ->3ab300. Date context copies the execution date and
        //weekday but uses the appointment hour, independently of stage time.
        public static uint FamilyAtHome(DateTime? clock, LovePlusPlayerProfile profile, DateTime? confession, DayOfWeek? weekday = null)
        {
            if (!clock.HasValue) return 1;
            if (profile == null) return 1;
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(clock.Value.Hour);
            if (band < 2 || band > 4) return 1;
            if (!confession.HasValue)
                throw new InvalidOperationException("Family availability requires the saved profile confession date.");
            var birthplace = LovePlusPlayerProfileCatalog.BirthplaceRegions
                .SelectMany(region => region.Birthplaces).ToList().IndexOf(profile.Birthplace);
            if (birthplace < 0) throw new InvalidOperationException("The profile birthplace has no original index.");
            return FamilyAtHome(clock.Value, profile.BirthMonth, profile.BirthDay, confession.Value, birthplace, weekday);
        }

        public static uint FamilyAtHome(DateTime clock, int birthMonth, int birthDay, DateTime confession, int birthplace, DayOfWeek? weekday = null)
        {
            var band = LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour);
            if (band < 2 || band > 4) return 1;
            var value = LovePlusLoverBiorhythm.Value(birthMonth, birthDay, confession, clock, 3);
            var nativeBirthplace = unchecked((short)birthplace);
            //The replay Context preserves its original weekday independently
            //of its restored execution date. Live callers use their real clock.
            if ((weekday ?? clock.DayOfWeek) == DayOfWeek.Sunday)
            {
                if (band == 2) return 1;
                if (band == 3) return (nativeBirthplace + value) % 3 == 0 ? 1u : 0u;
            }
            else if (band == 2 || band == 3) return 0;
            return band == 4 ? unchecked((uint)(~(nativeBirthplace ^ value) & 1)) : 1u;
        }

        public static void Configure(NativeCommandRegistry commands, Func<uint> familyAtHome)
        {
            commands.Register(1120, ExecuteSwimming, replace: true);
            commands.Register(819, _ => ScenarioCommandResult.Completed(familyAtHome()), replace: true);
        }

        internal static ScenarioCommandResult ExecuteSwimming(NativeCommandContext context)
        {
            var count = (uint)context.Arguments.Count;
            var runtime = context.Runtime;
            if (!LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var inputs))
            {
                if (LovePlusScriptProcessCommands.GetProcess(runtime) != null)
                    throw new NotSupportedException("Native1120's actual Process Calendar has not been observed.");
                return ScenarioCommandResult.Completed(count);
            }
            if (!inputs.ProcessPresent || inputs.Calendar == null) return ScenarioCommandResult.Completed(count);
            var clock = inputs.Clock?.Invoke() ?? runtime.ScriptInputClock ??
                throw new NotSupportedException("Native1120 requires the captured Process date.");
            return ScenarioCommandResult.Completed(Swimming(inputs.Calendar, clock, count));
        }
    }
}
