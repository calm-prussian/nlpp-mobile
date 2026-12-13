using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Original112/114..118/121 queries of this Process's borrowed
    /// Appointment and Telephone owners. The query never recreates a decision.</summary>
    public static class LovePlusTelephoneAppointmentCommands
    {
        public sealed class Inputs
        {
            //Concrete phone tasks can prove a Process exists while the host's
            //typed LoverScriptProcess property is null. These are observations.
            public bool ProcessPresent = true;
            public bool AppointmentPresent;
            public bool TelephonePresent;
            public Func<uint> WeatherForecast;
            public Func<sbyte> MeetingResult;
            public Func<sbyte> ScheduleResult;
            public Func<sbyte> PlaceResult;
            public Func<int> TimeResult;
            public Func<uint> DateModeSelectable;
            public Func<byte> DraftStatus;
            public Action Validate;
            //Optional actual owner getter also detects replacement of a
            //borrowed manager/record without guessing from a missing field.
            public Func<object> Owner;
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public LovePlusLoverScriptProcessState DateProcess;
            public object Owner;
            public Action ValidateHost;
            public bool Retired;
        }

        private static readonly uint[] ids = { 112, 114, 115, 116, 117, 118, 121 };
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            if (bindings.TryGetValue(runtime, out var previous))
            {
                if (!previous.Retired && ReferenceEquals(previous.Inputs, inputs)) return;
                throw new InvalidOperationException("An Appointment query binding belongs to its original Process inputs.");
            }
            bindings.Add(runtime, new Binding
            {
                Inputs = inputs, State = runtime.GameState, Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext, DateProcess = runtime.LoverDateStageContext?.Process,
                Owner = inputs.Owner?.Invoke()
            });
        }

        public static void ConfigureBoundQueries(NativeCommandRegistry commands, ScenarioRuntime runtime)
        {
            if (commands == null || runtime == null) throw new ArgumentNullException();
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("Bind the actual Appointment query inputs before installing handlers.");
            foreach (var id in ids) commands.Register(id, context =>
            {
                ValidateBound(context, runtime);
                return ExecuteValidated(context, binding.Inputs);
            }, replace: true);
        }

        public static void BindHostValidation(ScenarioRuntime runtime, Action validate)
        {
            if (runtime == null || validate == null) throw new ArgumentNullException();
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("Appointment host validation requires its active Process.");
            binding.ValidateHost = validate;
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        public static void ValidateBound(NativeCommandContext context, ScenarioRuntime runtime)
        {
            if (context == null || !ReferenceEquals(context.Runtime, runtime))
                throw new InvalidOperationException("Appointment commands belong to another or unbound VM.");
            ValidateBound(runtime);
        }

        public static void ValidateBound(ScenarioRuntime runtime)
        {
            if (runtime == null || !bindings.TryGetValue(runtime, out var binding))
                throw new InvalidOperationException("Appointment commands belong to another or unbound VM.");
            Validate(runtime, binding);
        }

        private static void Validate(ScenarioRuntime runtime, Binding binding)
        {
            if (binding.Retired || !ReferenceEquals(binding.State, runtime.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) ||
                !ReferenceEquals(binding.DateProcess, runtime.LoverDateStageContext?.Process) ||
                binding.Process?.Kvs.IsDisposed == true || binding.DateProcess?.Kvs.IsDisposed == true ||
                binding.Stage?.IsDisposed == true ||
                binding.Inputs.Owner != null && !ReferenceEquals(binding.Owner, binding.Inputs.Owner()))
                throw new InvalidOperationException("Appointment commands have a retired or replaced Process/owner.");
            binding.Inputs.Validate?.Invoke();
            binding.ValidateHost?.Invoke();
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (context == null) throw new ArgumentNullException(nameof(context));
            if (!bindings.TryGetValue(context.Runtime, out var binding)) return Absent(context);
            Validate(context.Runtime, binding);
            return ExecuteValidated(context, binding.Inputs);
        }

        private static ScenarioCommandResult Absent(NativeCommandContext context) =>
            ScenarioCommandResult.Completed(context.Operation.function_id is 118 or 121 ? 0u : (uint)context.Arguments.Count);

        private static ScenarioCommandResult ExecuteValidated(NativeCommandContext context, Inputs input)
        {
            var native = context.Operation.function_id;
            if (!input.ProcessPresent || (native == 118 ? !input.TelephonePresent : !input.AppointmentPresent))
                return Absent(context);
            uint result = native switch
            {
                112 => (input.WeatherForecast ?? throw Missing("forecast"))(),
                114 => unchecked((uint)(int)(input.MeetingResult ?? throw Missing("meeting cache"))()),
                115 => unchecked((uint)(int)(input.ScheduleResult ?? throw Missing("schedule cache"))()),
                116 => unchecked((uint)(int)(input.PlaceResult ?? throw Missing("place cache"))()),
                117 => unchecked((uint)(input.TimeResult ?? throw Missing("time query"))()),
                118 => (input.DateModeSelectable ?? throw Missing("date mode query"))(),
                121 => ChangeCount((input.DraftStatus ?? throw Missing("draft status"))()),
                _ => throw new ArgumentOutOfRangeException(nameof(context))
            };
            return ScenarioCommandResult.Completed(result);
        }

        private static NotSupportedException Missing(string field) =>
            new NotSupportedException("The actual Appointment " + field + " is unavailable.");

        public static uint ChangeCount(byte status) => status > 2 ? (uint)(status - 1) : 0;

        public static uint ReadWeatherForecast(LovePlusLoverAppointmentState appointments,
            Func<DateTime, bool?> forcedSunnyCalendarDay)
        {
            if (appointments == null) throw new ArgumentNullException(nameof(appointments));
            if (forcedSunnyCalendarDay == null) throw Missing("forecast Calendar predicate");
            //5d4718 uses0ms when neither ordinary record is active. The
            //Draft constructor/reset1900 timestamp is a different source.
            var date = appointments.MainDate?.Date ?? new DateTime(2000, 1, 1);
            return LovePlusLoverWeatherResolver.Forecast(date, forcedSunnyCalendarDay(date));
        }

        public static uint ReadDateModeSelectable(bool skipSlotPresent, byte slot,
            byte? weekday, Func<DateTime> telephoneClock)
        {
            if (!skipSlotPresent) return 0;
            //5d8014 borrows Telephone's weekday pointer when present; only
            //its absent-pointer branch reads5d894c's captured observation.
            var day = weekday ?? (byte)(telephoneClock ?? throw Missing("captured Telephone clock"))().DayOfWeek;
            return day != 0 && slot == 0 ? 1u : 0u;
        }
    }
}
