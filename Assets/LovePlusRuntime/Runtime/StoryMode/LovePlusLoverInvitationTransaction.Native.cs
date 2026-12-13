using System;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverInvitationTransaction
    {
        private Func<DateTime> readRealtimeClock = () => DateTime.Now;
        private Func<byte> timeSelectorContextMode;
        //An unbound Calendar observation is not a native NULL pointer. The
        //original helper only reads this on its zero-argument weekday branch.
        private Func<DateTime, bool> timeSelectorHoliday = _ =>
            throw new NotSupportedException("The time selector's actual Calendar holiday owner is unknown.");
        private Func<DateTime, bool?> forecastCalendar;
        private LovePlusTelephoneTimeSelection.Window timeWindow;
        private LovePlusTelephoneAppointmentCommands.Inputs appointmentQueryInputs;
        public int CalendarSelector { get; private set; } = -1;

        public void BindRealtimeClock(Func<DateTime> read) =>
            readRealtimeClock = read ?? throw new ArgumentNullException(nameof(read));

        public void BindTimeSelectorContext(Func<byte> contextClockMode, Func<DateTime, bool> calendarHoliday)
        {
            timeSelectorContextMode = contextClockMode ?? throw new ArgumentNullException(nameof(contextClockMode));
            timeSelectorHoliday = calendarHoliday;
        }

        public void BindForecastCalendar(Func<DateTime, bool?> forcedSunny) =>
            forecastCalendar = forcedSunny ?? throw new ArgumentNullException(nameof(forcedSunny));

        private DateTime ReadRealtimeClock() => readRealtimeClock();

        private DateTime ReadDraftDate() => Appointments.Draft.TryReadNativeDate(out var date) ? date :
            throw new NotSupportedException("The appointment's native draft date is unknown.");

        private LovePlusLoverModeState CurrentRelationship => appointmentRuntime == null
            ? scriptRelationship ?? lover
            : LovePlusTelephoneQueryCommands.CurrentRelationship(appointmentRuntime, scriptRelationship) ??
                throw new NotSupportedException("The appointment has no actual current Relationship.");

        private static byte NativeReplay(ScenarioRuntime runtime) => runtime.LoverScriptProcess?.Replay ??
            runtime.LoverDateStageContext?.Process.Replay ??
            (LovePlusReviewedStateQueryCommands.TryGetInputs(runtime, out var input) ? input.Replay : (byte)0);

        private int ReadDraftCost() => Appointments.DraftKind switch
        {
            0 => LovePlusLoverAppointmentCatalog.Find(Appointments.Draft.Spot).Cost,
            1 => 20,
            2 => LovePlusLoverMeetingMap.Entries.First(row => row.Spot == Appointments.Draft.Spot).Cost,
            _ => 0
        };

        //3f0b0c consumes the captured Process clock, independently of117's RTC.
        public void PrepareTimeSelector(uint? lastArgument)
        {
            if (appointmentRuntime == null || !appointmentRuntime.ScriptInputClock.HasValue || timeSelectorContextMode == null)
                throw new NotSupportedException("The time selector requires its actual Process clock/mode.");
            timeWindow = LovePlusTelephoneTimeSelection.Prepare(appointmentRuntime.ScriptInputClock.Value,
                timeSelectorContextMode(), Appointments, lastArgument, timeSelectorHoliday);
        }

        private void BindAppointmentQueries(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Func<DateTime> telephoneClock)
        {
            //A concrete Telephone Context observes these owners even when the
            //generic VM's typed Process slot has not yet been installed.
            appointmentQueryInputs ??= new LovePlusTelephoneAppointmentCommands.Inputs
            {
                ProcessPresent = true, AppointmentPresent = true, TelephonePresent = true,
                Owner = () => Appointments,
                WeatherForecast = () => LovePlusTelephoneAppointmentCommands.ReadWeatherForecast(Appointments,
                    forecastCalendar ?? throw new NotSupportedException("Invitation forecast requires the actual Calendar.")),
                MeetingResult = () => MeetingAccepted ? (sbyte)1 : (sbyte)0,
                ScheduleResult = () => DateAccepted ? (sbyte)1 : (sbyte)0,
                PlaceResult = () => PlaceAccepted ? (sbyte)1 : (sbyte)0,
                TimeResult = CheckTime,
                DateModeSelectable = () => LovePlusTelephoneAppointmentCommands.ReadDateModeSelectable(IsSkip,
                    skipSlot, IsSkip ? (byte?)skipWeekday : null, telephoneClock),
                DraftStatus = () => Appointments.Draft.Status,
                Validate = () =>
                {
                    if (IsCommitted || !ReferenceEquals(appointmentRuntime, runtime) || !ReferenceEquals(runtime.GameState, State))
                        throw new InvalidOperationException("The invitation Appointment owner has retired.");
                }
            };
            LovePlusTelephoneAppointmentCommands.Bind(runtime, appointmentQueryInputs);
            LovePlusTelephoneAppointmentCommands.ConfigureBoundQueries(commands, runtime);
        }
    }
}
