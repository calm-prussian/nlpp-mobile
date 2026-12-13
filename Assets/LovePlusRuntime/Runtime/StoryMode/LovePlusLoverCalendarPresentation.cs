using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original Calendar UI event list (6cc008/4a9220). Reading this
    /// projection never creates diary entries, appointments or progression.</summary>
    public sealed partial class LovePlusLoverCalendarPresentation
    {
        public const int RotationTicks = 60;

        public readonly struct Event
        {
            public readonly int EventId;
            // Signed original index: -1 means a text-only event, not no event.
            public readonly int IconIndex;
            public readonly string Label;
            internal Event(int eventId)
            {
                EventId = eventId;
                IconIndex = EventIcons[eventId];
                Label = EventLabels[eventId];
            }
        }

        public readonly struct DayMarks
        {
            public readonly bool? CompleteDiary;
            public readonly bool? LockedDiary;
            public readonly bool HasPhotographs;
            public bool ShowDiaryFrame => CompleteDiary == true || LockedDiary == true;
            public int BadgeVariant => LockedDiary == true ? (HasPhotographs ? 0 : 1) : HasPhotographs ? 2 : -1;
            public DayMarks(bool? completeDiary, bool? lockedDiary, bool hasPhotographs)
            {
                CompleteDiary = completeDiary; LockedDiary = lockedDiary; HasPhotographs = hasPhotographs;
            }
        }

        public sealed class Day
        {
            // Pts_Calendar_D_Frame animations: -1 hidden, 0 red, 1 blue.
            // Today and selection use independent DayCur/SelCur overlays.
            public int Frame { get; internal set; }
            public DayMarks Marks { get; internal set; }
            public IReadOnlyList<Event> Events { get; internal set; }
        }

        private readonly LovePlusLoverCalendar calendar;
        private readonly DateTime? anniversary;
        private readonly int girl;
        private readonly LovePlusLoverAppointmentState appointments;
        private readonly LovePlusLoverDiaryArchive diary;
        private readonly Func<DateTime, bool> hasPhotographs;
        private readonly Func<DateTime, bool?> lockedDiary;

        public LovePlusLoverCalendarPresentation(LovePlusLoverCalendar calendar,
            DateTime? anniversary, int girl, LovePlusLoverAppointmentState appointments = null,
            LovePlusLoverDiaryArchive diary = null, Func<DateTime, bool> hasPhotographs = null,
            Func<DateTime, bool?> lockedDiary = null)
        {
            this.calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            this.anniversary = anniversary?.Date;
            this.girl = girl;
            this.appointments = appointments;
            this.diary = diary; this.hasPhotographs = hasPhotographs; this.lockedDiary = lockedDiary;
        }

        public Day Resolve(DateTime date)
        {
            date = date.Date;
            if (date.Year < LovePlusLoverCalendarMonth.FirstYear || date.Year > LovePlusLoverCalendarMonth.LastYear)
                throw new ArgumentOutOfRangeException(nameof(date));
            var events = new List<Event>();
            // 731240 prioritizes slot0 over slot1. Slot2 is a separate calling
            // date and does not produce the calendar's appointment icon.
            if (appointments?.MainDate?.Date?.Date == date) events.Add(new Event(55));
            var trip = appointments?.Record(3);
            if (trip?.IsActive == true && trip.Date?.Date == date) events.Add(new Event(56));

            // 4a9220 appends up to nine generic entries in original order.
            var generic = new List<Event>();
            for (var kind = 0; kind < SpecialEvents.Length; kind++)
            {
                if (SpecialEvents[kind] == 0) continue;
                var query = kind == 1 ? 74 : kind == 2 ? girl : kind == 3 ? 75 :
                    kind == 4 ? 10 : kind == 5 ? 13 : kind == 6 ? 40 : -1;
                var matches = kind == 7
                    ? anniversary.HasValue && date > anniversary.Value && !Matches(date, 75) &&
                      date.Day == Math.Min(anniversary.Value.Day, DateTime.DaysInMonth(date.Year, date.Month))
                    : Matches(date, query);
                if (matches) AddGeneric(generic, SpecialEvents[kind]);
            }
            for (var index = 0; index < EventQueries.Length && generic.Count < 9; index++)
                if (Matches(date, EventQueries[index])) AddGeneric(generic, QueryEvents[index]);
            events.AddRange(generic);
            return new Day
            {
                Marks = new DayMarks(CompleteDiary(date), lockedDiary?.Invoke(date), hasPhotographs?.Invoke(date) == true),
                Frame = Matches(date, 111) ? 0 : date.DayOfWeek == DayOfWeek.Saturday ? 1 : -1,
                Events = events.AsReadOnly()
            };
        }

        // Read only the header/category projection; avoid cloning every saved
        // event/context just to display a month of small date markers.
        private bool? CompleteDiary(DateTime date) => diary?.CalendarCategoriesPresent(date);

        private void AddGeneric(List<Event> entries, int eventId)
        {
            if (entries.Count >= 9) return;
            // 6cc1a4/6cc27c rewrite the heroine birthday text, retaining cake
            // icon5. The source table's event26 names Nene specifically.
            if (eventId == 26) eventId = girl == 0 ? 46 : girl == 1 ? 39 : 26;
            entries.Add(new Event(eventId));
        }

        private bool Matches(DateTime date, int query)
        {
            // Missing historical profile dates remain unknown and do not
            // fabricate birthdays or anniversaries from today's state.
            if (query == 75 && !anniversary.HasValue) return false;
            if (!calendar.TryIsDay(date, query, out var matches))
            {
                if (query == 74) return false;
                throw new InvalidOperationException("Original calendar query unavailable: " + query);
            }
            return matches;
        }
    }
}
