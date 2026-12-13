using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    /// <summary>Queries of the Telephone borrowed by this ScriptProcess.</summary>
    public static class LovePlusTelephoneQueryCommands
    {
        public sealed class Inputs
        {
            public bool ProcessPresent = true;
            public bool TelephonePresent;
            public Func<byte> OutgoingType;
            public Func<byte> IncomingType;
            public Func<uint> DateTelephoneType;
            public Func<uint> AnswerphoneType;
            public Func<LovePlusLoverModeState> Relationship;
            public Func<uint> CancelTiming;
            public Action Validate;
        }

        private sealed class Binding
        {
            public Inputs Inputs;
            public ScenarioGameState State;
            public LovePlusLoverScriptProcessState Process;
            public LovePlusLoverDateStageContext Stage;
            public LovePlusLoverScriptProcessState DateProcess;
            public Action ValidateHost;
            public LovePlusLoverCalendar Calendar;
            public bool Retired;
        }

        private static readonly uint[] ids = { 106, 107, 108, 110, 111 };
        private static readonly ConditionalWeakTable<ScenarioRuntime, Binding> bindings = new();
        private static readonly ConditionalWeakTable<LovePlusLoverTelephoneManagerSession.OutgoingCall, ScenarioRuntime> owners = new();

        public static void ConfigureDefault(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            foreach (var id in ids) commands.Register(id, Execute, replace: true);
        }

        public static void Bind(ScenarioRuntime runtime, Inputs inputs)
        {
            if (runtime == null || inputs == null) throw new ArgumentNullException();
            if (bindings.TryGetValue(runtime, out var previous) && previous.Retired)
                throw new InvalidOperationException("A retired Telephone Process cannot be rebound.");
            bindings.Remove(runtime);
            bindings.Add(runtime, new Binding
            {
                Inputs = inputs, State = runtime.GameState, Process = runtime.LoverScriptProcess,
                Stage = runtime.LoverDateStageContext, DateProcess = runtime.LoverDateStageContext?.Process
            });
        }

        public static void ConfigureTransaction(NativeCommandRegistry commands, ScenarioRuntime runtime,
            LovePlusLoverTelephoneManagerSession.OutgoingCall telephone,
            LovePlusLoverModeState relationship, Func<uint> dateType, Func<uint> cancelTiming,
            Func<bool> isActive, bool answerphoneRecordPresent = true)
        {
            if (commands == null || runtime == null || telephone == null || isActive == null)
                throw new ArgumentNullException();
            if (owners.TryGetValue(telephone, out var previous) && !ReferenceEquals(previous, runtime))
                throw new InvalidOperationException("A Telephone transaction belongs to its original VM.");
            if (previous == null)
            {
                Bind(runtime, new Inputs
                {
                    //The concrete telephone task supplies a real Process even
                    //when its host models that identity by the VM itself.
                    ProcessPresent = true, TelephonePresent = true,
                    OutgoingType = () => telephone.Capture().outgoing_46,
                    IncomingType = () => telephone.Capture().incoming_47,
                    DateTelephoneType = dateType, CancelTiming = cancelTiming,
                    AnswerphoneType = () => ReadAnswerphone(runtime.GameState, answerphoneRecordPresent),
                    Relationship = () => CurrentRelationship(runtime, relationship),
                    Validate = () =>
                    {
                        if (!isActive()) throw new InvalidOperationException("The Telephone transaction has retired.");
                        _ = telephone.ReadSpecialDay(); //Validates the shared manager's actual script lifetime.
                    }
                });
                owners.Add(telephone, runtime);
            }
            foreach (var id in ids) commands.Register(id, context =>
            {
                if (!ReferenceEquals(context.Runtime, runtime))
                    throw new InvalidOperationException("The Telephone query belongs to another VM.");
                return Execute(context);
            }, replace: true);
        }

        public static void BindHostValidation(ScenarioRuntime runtime, Action validate)
        {
            if (runtime == null || validate == null) throw new ArgumentNullException();
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("Telephone validation requires its active Process.");
            binding.ValidateHost = validate;
        }

        public static void BindCalendar(ScenarioRuntime runtime, LovePlusLoverCalendar calendar)
        {
            if (runtime == null || calendar == null) throw new ArgumentNullException();
            if (!bindings.TryGetValue(runtime, out var binding) || binding.Retired)
                throw new InvalidOperationException("The Telephone calendar requires its active Process.");
            binding.Calendar = calendar;
        }

        public static void Retire(ScenarioRuntime runtime)
        {
            if (runtime != null && bindings.TryGetValue(runtime, out var binding)) binding.Retired = true;
        }

        public static ScenarioCommandResult Execute(NativeCommandContext context)
        {
            if (!bindings.TryGetValue(context.Runtime, out var binding))
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            var runtime = context.Runtime;
            if (binding.Retired || !ReferenceEquals(binding.State, context.GameState) ||
                !ReferenceEquals(binding.Process, runtime.LoverScriptProcess) ||
                !ReferenceEquals(binding.Stage, runtime.LoverDateStageContext) ||
                !ReferenceEquals(binding.DateProcess, runtime.LoverDateStageContext?.Process) ||
                binding.Process?.Kvs.IsDisposed == true || binding.Stage?.IsDisposed == true)
                throw new InvalidOperationException("The Telephone query has a retired or replaced Process.");
            var input = binding.Inputs;
            input.Validate?.Invoke();
            binding.ValidateHost?.Invoke();
            if (!input.ProcessPresent || !input.TelephonePresent)
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            uint result;
            switch (context.Operation.function_id)
            {
                case 106:
                    var outgoing = (input.OutgoingType ?? throw Missing("outgoing byte"))();
                    result = outgoing != 0 ? outgoing : (input.IncomingType ?? throw Missing("incoming byte"))();
                    break;
                case 107:
                    result = (input.DateTelephoneType ?? throw Missing("date query inputs"))();
                    break;
                case 108:
                    result = (input.AnswerphoneType ?? throw Missing("persistent record"))();
                    break;
                case 110:
                    result = ReadFeeling(input.Relationship?.Invoke());
                    break;
                case 111:
                    result = (input.CancelTiming ?? throw Missing("appointment clock"))();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(context));
            }
            return ScenarioCommandResult.Completed(result);
        }

        private static NotSupportedException Missing(string field) =>
            new NotSupportedException("The actual Telephone " + field + " is unavailable.");

        public static LovePlusLoverModeState CurrentRelationship(ScenarioRuntime runtime, LovePlusLoverModeState fallback)
        {
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var input)) return fallback;
            input.Validate?.Invoke();
            return input.ProcessPresent && input.RelationshipPresent ? input.Lover : null;
        }

        public static uint ReadFeeling(LovePlusLoverModeState relationship)
        {
            if (relationship == null || relationship.NativeMode is not (2 or 3) || relationship.GirlId < 0 || relationship.GirlId > 2)
                return 2;
            return (uint)LovePlusLoverTelephoneRules.FeelingTier(
                relationship.CharacterType ?? throw Missing("relationship personality"),
                unchecked((short)(relationship.Feeling ?? throw Missing("relationship Feeling"))));
        }

        public static uint ReadAnswerphone(ScenarioGameState state, bool recordPresent)
        {
            if (!recordPresent) return 0;
            if (!new LovePlusLoverDateParentReturn(state).TryReadRecentPriority(out var priority))
                throw Missing("persistent answerphone byte");
            return priority;
        }

        public static uint ReadDateType(ScenarioGameState state, byte outgoing,
            LovePlusLoverAppointmentState appointments, DateTime clock,
            LovePlusLoverCalendar calendar = null, byte? skipWeekday = null, byte? skipSlot = null,
            ScenarioRuntime runtime = null, Func<DateTime> appointmentClock = null,
            Func<DateTime, int, bool> calendarQuery = null)
        {
            if (skipWeekday.HasValue)
            {
                if (!skipSlot.HasValue) throw Missing("Skip slot");
                return skipWeekday == 0 && skipSlot == 0 ? 0u : 1u;
            }
            if (appointments == null || !appointments.Draft.TryReadNativeDate(out var draft))
                throw Missing("draft date");
            bool Holiday(DateTime date) => date.DayOfWeek == DayOfWeek.Sunday ||
                LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(date);
            if (outgoing != 0)
            {
                if (draft.Date != clock.Date) return outgoing == 3 && !Holiday(draft) ? 3u : 2u;
                return !Holiday(draft) && LovePlusLoverTelephoneRules.TimeBandForHour(clock.Hour) < 5 ? 3u : 0u;
            }
            if (Holiday(clock))
            {
                if (calendar == null && runtime != null && bindings.TryGetValue(runtime, out var binding))
                    calendar = binding.Calendar;
                if (calendarQuery == null && calendar == null) throw Missing("incoming date calendar");
                //5d761c freezes the Telephone clock, but its5d351c query reads
                //Appointments+60 through5d47fc/70c9cc independently. The actual
                //Home clock is present on these ordinary telephone tasks.
                var current = (appointmentClock ?? runtime?.RealTimeClock ??
                    throw Missing("appointment RTC"))();
                var schoolGate = state.ReadBitFlag(0x01000012) != 0 || state.ReadBitFlag(0x02000012) != 0 ||
                    state.ReadBitFlag(0x03000012) != 0;
                var bands = LovePlusLoverAppointmentTime.PermittedBands(current, clock,
                    LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(clock), state.ReadBitFlag(0x0400063c) != 0,
                    appointments.Record(2), band => LovePlusLoverTelephoneRules.IsCalendarBusy(band, query =>
                    {
                        if (calendarQuery != null) return calendarQuery(clock, query);
                        if (!calendar.TryIsDay(clock, query, out var value)) throw Missing("incoming date predicate");
                        return value;
                    }, false, schoolGate));
                if (bands != 0) return 0;
            }
            return state.NextRandom(100) > 50 ? 1u : 2u;
        }

        public static uint ReadCancelTiming(LovePlusLoverAppointmentState appointments, DateTime clock,
            byte? skipWeekday = null, byte? skipSlot = null)
        {
            if (skipWeekday.HasValue)
            {
                if (!skipSlot.HasValue) throw Missing("Skip slot");
                return skipWeekday == 0 && skipSlot == 0 ? 0u : 1u;
            }
            if (appointments == null) throw Missing("appointment owner");
            var date = appointments.MainDate?.Date;
            if (!date.HasValue || date.Value < clock) return uint.MaxValue;
            return unchecked((uint)(sbyte)(date.Value.Date - clock.Date).Days);
        }
    }
}
