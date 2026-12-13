using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Eight original Process queries. Inputs are observed owners and
    /// captured fields, not inferred from the active UI or save-key defaults.</summary>
    public static class LovePlusLightweightQueryCommands
    {
        public sealed class Inputs
        {
            public bool? ProcessPresent;
            //3eaad4 must run the actual Fashion projection, including its
            //background filter/lazy child effects. Null result means observed
            //absent owner; a missing provider means unknown, not absent.
            public Func<uint, LovePlusCoordinateAppearance> ProjectFashion;
            public bool? PlayerPresent;
            public Func<int, short?> ReadAbilityAxis;
            public Func<sbyte?> Hour;
            public Func<byte?> RawWeekday;
            public Func<byte?> ClockMode;
            public bool? TodayPresent;
            public LovePlusLoverCalendar Calendar;
            public Func<DateTime?> Clock;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Input;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public bool Retired;
        }

        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings =
            new ConditionalWeakTable<ScenarioRuntime, Binding>();

        public static void Bind(ScenarioRuntime runtime, Inputs input)
        {
            if (runtime == null || input == null) throw new ArgumentNullException();
            input.Validate?.Invoke();
            if (bindings.TryGetValue(runtime, out var previous)) previous.Retired = true;
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Input = input, State = runtime.GameState,
                Process = runtime.LoverScriptProcess, Stage = runtime.LoverDateStageContext
            });
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        //Existing specialized registrars can delegate without replacing an
        //archive wrapper which has already captured their command handler.
        //Their old explicit component inputs remain usable before a Bind.
        public static bool TryExecuteBound(NativeCommandContext command, uint native,
            out ScenarioCommandResult result)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (!bindings.TryGetValue(command.Runtime, out _))
            {
                result = default;
                return false;
            }
            result = Execute(command, native);
            return true;
        }

        private static Inputs Read(NativeCommandContext command)
        {
            if (!bindings.TryGetValue(command.Runtime, out var binding))
                throw new NotSupportedException("The query has no observed ScriptProcess binding.");
            if (binding.Retired || !ReferenceEquals(binding.State, command.Runtime.GameState) ||
                !ReferenceEquals(binding.Process, command.Runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, command.Runtime.LoverDateStageContext) ||
                binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The query's ScriptProcess has retired or been replaced.");
            binding.Input.Validate?.Invoke();
            return binding.Input;
        }

        private static bool Present(bool? observed, string owner) => observed ??
            throw new NotSupportedException("The query has no observed " + owner + " presence.");

        private static T Required<T>(Func<T?> read, string field) where T : struct => read?.Invoke() ??
            throw new NotSupportedException("The query has no observed " + field + ".");

        public static short? ReadAbilityAxis(ScenarioGameState state, int selector)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (selector < 0 || selector >= LovePlusPlayerAbilityState.AbilityCount)
                throw new ArgumentOutOfRangeException(nameof(selector));
            return state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)selector), out var raw)
                ? unchecked((short)raw) : (short?)null;
        }

        //3f2ae0/728f28 sums grades of four independent signed16 current
        //scalars. Missing old fields must never become an observed grade0.
        public static uint AbilityPointTotal(Func<int, short?> read)
        {
            if (read == null) throw new NotSupportedException("Player ability owner has not been bound.");
            var total = 0;
            for (var axis = 0; axis < LovePlusPlayerAbilityState.AbilityCount; axis++)
            {
                var value = read(axis) ?? throw new NotSupportedException("Player ability axis " + axis + " is unknown.");
                total += LovePlusLoverDatePowerRules.Grade(value);
            }
            return (uint)total;
        }

        //410304 fallback uses raw unsigned weekday, not DateTime.DayOfWeek.
        //The mode and Today gates precede every date/calendar dependency.
        public static bool IsSchoolHolidayTomorrow(byte clockMode, bool todayPresent,
            Func<byte?> weekday, Func<DateTime?> clock, LovePlusLoverCalendar calendar)
        {
            if (clockMode == 0 || !todayPresent) return (Required(weekday, "raw Process weekday") + 1) % 7 == 0;
            if (calendar == null) throw new NotSupportedException("The actual Today school calendar is unavailable.");
            return calendar.IsSchoolHoliday(Required(clock, "captured Process clock").Date.AddDays(1));
        }

        public static ScenarioCommandResult Execute(NativeCommandContext command, uint native)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            var fashion = native == 198 || native == 199 || native == 824 || native == 1091;
            if (!fashion && native != 962 && native != 1067 && native != 958 && native != 1069)
                throw new ArgumentOutOfRangeException(nameof(native));
            //The original arity/girl guard cannot read or create Fashion.
            if (fashion && (command.Arguments.Count == 0 || command.RequireLastArgument() >= 3))
                return ScenarioCommandResult.Completed(0);
            if (!bindings.TryGetValue(command.Runtime, out _))
            {
                //1067 already has an explicit captured-field API. Preserve it
                //for standalone callers; never replace it with live RTC.
                if (native == 1067 && command.Runtime.ScriptClockHour.HasValue)
                    return ScenarioCommandResult.Completed(unchecked((uint)(sbyte)command.Runtime.ScriptClockHour.Value));
                //A standalone VM with no Process or captured input follows
                //the original NULL Process branch. A present/partly observed
                //Process needs its actual owner binding, not guessed values.
                if (command.Runtime.LoverScriptProcess == null && command.Runtime.LoverDateStageContext == null &&
                    !command.Runtime.ScriptInputClock.HasValue && !command.Runtime.ScriptClockHour.HasValue)
                    return ScenarioCommandResult.Completed(0);
            }
            var input = Read(command);
            if (!Present(input.ProcessPresent, "ScriptProcess")) return ScenarioCommandResult.Completed(0);
            uint value;
            if (fashion)
            {
                if (input.ProjectFashion == null)
                    throw new NotSupportedException("The query has no actual Fashion projection reader.");
                value = LovePlusVisibleFashionQueries.Evaluate(native, input.ProjectFashion(command.RequireLastArgument()));
            }
            else if (native == 962)
                value = Present(input.PlayerPresent, "Process Player") ? AbilityPointTotal(input.ReadAbilityAxis) : 0u;
            else if (native == 1067)
                value = unchecked((uint)Required(input.Hour, "signed Process hour"));
            else
            {
                var mode = Required(input.ClockMode, "Process clock mode");
                //A zero mode skips the original Today pointer entirely.
                var today = mode != 0 && Present(input.TodayPresent, "Process Today");
                if (native == 958)
                    value = IsSchoolHolidayTomorrow(mode, today, input.RawWeekday, input.Clock, input.Calendar) ? 1u : 0u;
                else if (!today) value = 0;
                else
                {
                    if (input.Calendar == null) throw new NotSupportedException("The actual Today exam calendar is unavailable.");
                    value = input.Calendar.IsExamSoon(Required(input.Clock, "captured Process clock")) ? 1u : 0u;
                }
            }
            return ScenarioCommandResult.Completed(value);
        }
    }
}
