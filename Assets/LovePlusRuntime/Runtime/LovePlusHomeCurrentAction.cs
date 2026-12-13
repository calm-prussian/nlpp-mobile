using System;

namespace LovePlus.Scenario
{
    /// <summary>2259b0 notification composition, 34c180 event selection, 45c97c panel kinds.</summary>
    public static partial class LovePlusHomeCurrentAction
    {
        private sealed class NoticeRow
        {
            public readonly int Id, Month, Day, StartHour, StartMinute, EndHour, EndMinute;
            public readonly uint[] Flags;
            public NoticeRow(int id, uint[] flags, int month, int day, int startHour, int startMinute, int endHour, int endMinute)
            { Id=id; Flags=flags; Month=month; Day=day; StartHour=startHour; StartMinute=startMinute; EndHour=endHour; EndMinute=endMinute; }
        }
        public sealed class Presentation
        {
            public int Kind, SpecialEvent, Category;
            public DateTime? ActionEnd, Appointment, SpecialStart, SpecialEnd;
            public bool EmptyPlan, Notice, Visible;
        }
        public static Presentation Resolve(DateTime clock, int girl, LovePlusPlayerProfile profile, DateTime? anniversary,
            LovePlusLoverSchedulePlanState plan, LovePlusLoverAppointmentState appointments, ScenarioGameState state)
        {
            var result = new Presentation();
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            if (plan != null && clock.Hour >= 8 && clock.Hour < 21 && slot >= 0 && slot < 4)
            {
                result.Category = plan.Record(slot).Category;
                result.ActionEnd = slot < 3 ? LovePlusLoverScheduleDirectory.SlotTime(clock.Date, slot+1) : clock.Date.AddHours(21);
            }
            var appointment = appointments?.MainDate;
            if (appointment?.IsActive == true && appointment.Date?.Date == clock.Date)
            { result.Appointment = appointment.Date; result.Category = 24; }
            var slotThree = appointments?.Record(3);
            var suppressPersonalDates = slotThree?.IsActive == true && slotThree.Date?.Date == clock.Date;
            foreach (var row in Notices)
            {
                if (girl < 0 || girl > 2 || row.Flags[girl] == 0 || state.ReadBitFlag(row.Flags[girl]) != 0) continue;
                var month = row.Month; var day = row.Day;
                if (row.Id == 1)
                {
                    if (suppressPersonalDates || profile == null) continue;
                    month = profile.BirthMonth; day = profile.BirthDay;
                }
                else if (row.Id == 5)
                {
                    if (suppressPersonalDates || !anniversary.HasValue || anniversary.Value.Year >= clock.Year) continue;
                    month = anniversary.Value.Month; day = anniversary.Value.Day;
                }
                else if (row.Id == 11)
                {
                    var first = new DateTime(clock.Year, 11, 1);
                    day = 15 + ((7 - (int)first.DayOfWeek) % 7); //3cda8c(year,11,3,Sunday).
                }
                if (month == 2 && day == 29 && !DateTime.IsLeapYear(clock.Year)) day = 28;
                if (clock.Month != month || clock.Day != day || clock.TimeOfDay > new TimeSpan(row.EndHour, row.EndMinute, 59)) continue;
                result.SpecialEvent = row.Id;
                result.SpecialStart = clock.Date.AddHours(row.StartHour).AddMinutes(row.StartMinute);
                result.SpecialEnd = clock.Date.AddHours(row.EndHour).AddMinutes(row.EndMinute);
                break;
            }
            result.EmptyPlan = plan != null && plan.Record(0).Category == 0;
            result.Notice = result.Appointment.HasValue || result.SpecialEvent != 0 || result.EmptyPlan;
            result.Kind = result.SpecialEvent != 0 ? result.Appointment.HasValue ? 7 : 5 : result.Appointment.HasValue ? 1 : 0;
            if (result.EmptyPlan) result.Kind = result.SpecialEvent != 0 ? result.Appointment.HasValue ? 10 : 9 : result.Appointment.HasValue ? 8 : 6;
            result.Visible = result.Notice || clock.Hour >= 8 && clock.Hour < 21;
            return result;
        }
    }
}
