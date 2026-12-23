using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Read-only projection for the portrait two-column diary.
    /// Does not infer missing history from today's plan or change archive owners.</summary>
    public sealed class LovePlusLoverDiaryPresentation
    {
        public enum ProjectionContext { Unknown, CurrentDay, StoredDay }

        // Original 0x7c4bac: the same overlay can have different state gates.
        private static readonly string[] Bases = { null, "01", "01", "01", "01", "02", "01", "01", "01", "01", "02" };
        private static readonly string[] Overlays = { null, "03_Obj03", "03_Obj04", "03_Obj01", "03_Obj02", "02_Obj01", "01_Obj02", "01_Obj03", "01_Obj01", "01_Obj03", "02_Obj01" };

        public sealed class Event
        {
            public int Index { get; }
            public ushort? SummaryIndex { get; }
            public int Group { get; }
            public int BadgeIndex { get; }
            public string BaseTexture => "Scd_TimeLine_Btn_Base" + Bases[BadgeIndex];
            public string OverlayTexture => "Scd_TimeLine_Btn" + Overlays[BadgeIndex];
            public bool IsOther => BadgeIndex == 5 || BadgeIndex == 10;
            internal Event(int index, int group, int badgeIndex, ushort? summaryIndex = null)
            { Index = index; Group = group; BadgeIndex = badgeIndex; SummaryIndex = summaryIndex; }
        }

        public sealed class Slot
        {
            public int Index { get; }
            public byte Category { get; }
            public byte Grade { get; }
            public bool HasAction => Category > 1;
            public string Title { get; }
            public IReadOnlyList<Event> Events { get; }
            public bool BadgeStateKnown { get; }
            internal Slot(int index, LovePlusLoverDiarySlotSnapshot record, List<Event> events, bool badgeStateKnown,
                LovePlusLoverSchedulePlanRecord live = null, byte? categoryOverride = null, string titleOverride = null)
            {
                Index = index;
                BadgeStateKnown = badgeStateKnown;
                Category = categoryOverride ?? live?.Category ?? record?.category ?? 0;
                // Native200cd0 suppresses evaluation overlays for special actions.
                Grade = Category >= 2 && Category <= 19 ? live?.Grade ?? record?.grade ?? (byte)5 : (byte)5;
                if (titleOverride != null)
                {
                    Title = titleOverride;
                }
                else
                {
                    // Native 0x4a9fa4 resolves TextResource 0x0500[category] directly when available.
                    var label = ResolveNativeActionTitle(Category);
                    if (string.IsNullOrWhiteSpace(label))
                    {
                        label = LovePlusOriginalActionDisplayCatalog.ForCategory(Category);
                        if (Category == 0x07 || Category == 0x08) label = label.Replace("课程", "");
                    }
                    Title = !HasAction ? (events.Count > 0 ? "事件" : "无记录") : label.StartsWith("行动 0x", StringComparison.Ordinal)
                        ? (events.Count > 0 ? "事件" : "日程") : label;
                }
                Events = events.AsReadOnly();
            }

            internal Slot(int index, byte category, string title)
            {
                Index = index;
                BadgeStateKnown = true;
                Category = category;
                Grade = 5;
                Title = title ?? (!HasAction ? "无记录" : string.Empty);
                Events = Array.Empty<Event>();
            }

            private static string ResolveNativeActionTitle(byte category)
            {
                if (category < 2 || category > 0x28) return null;
                try
                {
                    var text = LovePlusFriendMailTextCatalog.TryLoadFromResources()?.Resolve(0x0500, category);
                    return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
                }
                catch
                {
                    return null;
                }
            }
        }

        public DateTime Date { get; }
        public ProjectionContext Context { get; }
        public IReadOnlyList<Slot> Slots { get; }
        // Retained API. Original 4a9b04 puts the early/late periods in morning/night.
        public IReadOnlyList<Event> OutsideSlots { get; } = Array.Empty<Event>();

        public LovePlusLoverDiaryPresentation(DateTime date, LovePlusLoverDiaryDaySnapshot day,
            DateTime? observedDate = null, LovePlusLoverSchedulePlanState currentPlan = null,
            LovePlusLoverAppointmentState appointments = null)
        {
            Date = date.Date;
            // 6d0fb4: equality uses 4a9f0c; past/future stored dates use 4aac9c;
            // future dates (> observedDate) first project active appointments (6d1048..6d1358).
            // No observed date means the original entry context is unavailable.
            Context = !observedDate.HasValue ? ProjectionContext.Unknown : observedDate.Value.Date == Date
                ? ProjectionContext.CurrentDay : ProjectionContext.StoredDay;
            if (day != null && (day.slots?.Length != 4 || day.events == null || day.events.Length > 18 ||
                day.slots.Any(slot => slot == null || slot.grade > 5 ||
                    slot.event_index != ushort.MaxValue && slot.event_index >= day.events.Length) ||
                day.events.Any(entry => entry == null) ||
                day.date != Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))
                throw new ArgumentException("Diary snapshot must belong to the selected date.");
            if (observedDate.HasValue && Date > observedDate.Value.Date &&
                TryBuildFutureAppointmentSlots(Date, appointments, out var futureSlots))
            {
                Slots = futureSlots;
                return;
            }
            var candidates = Enumerable.Range(0, 4).Select(_ => new List<Event>()).ToArray();
            LovePlusLoverArchiveSummaryState summaries = null;
            var native = day?.archive_summary_indices != null &&
                LovePlusLoverArchiveSummaryState.TryRestore(day.archive_summaries, out summaries);
            // The original linked list begins at the latest appended entry.
            // Keep its first six eligible records, then sort; do not sort all and truncate.
            for (var index = (native ? day.archive_summary_indices.Length : day?.events.Length ?? 0)-1; index >= 0; index--)
            {
                var summaryId = native ? (ushort?)day.archive_summary_indices[index] : null;
                var summary = summaryId.HasValue ? summaries.Get(summaryId.Value) : null;
                if (native && summary == null) throw new ArgumentException("Diary summary ID has no record owner.");
                var entry = native ? null : day.events[index];
                // Native collector reads occurrence clock +10, not observed
                // clock +18 or the independent portable UI projection ordinal.
                var time = native ? new DateTime(2000, 1, 1).AddMilliseconds(unchecked((long)summary.clock.Value)) :
                    DateTime.ParseExact(entry.date, "O", CultureInfo.InvariantCulture, DateTimeStyles.None);
                if (!native && time.Date != Date) throw new ArgumentException("Diary event belongs to a different date.");
                var slot = NativeBadgeSlot(time);
                var group = LovePlusLoverDiaryDay.DiaryGroup(native ? summary.subtype.Value : entry.subtype);
                var badge = ((native ? summary.flags.Value : entry.flags) & 2u) != 0 ? 6 : group;
                if (badge != 0 && candidates[slot].Count < 6)
                    candidates[slot].Add(new Event(summaryId ?? index, group, badge, summaryId));
            }
            byte todayMainDateCategory = 0;
            var todayMainDate = Context == ProjectionContext.CurrentDay
                ? ResolveActiveMainDate(appointments, out todayMainDateCategory)
                : null;
            var todayMainDateSlot = todayMainDate != null && todayMainDate.Date.Value.Date == Date
                ? LovePlusLoverScheduleDirectory.SlotAt(todayMainDate.Date.Value)
                : -1;
            var todayTrip = Context == ProjectionContext.CurrentDay
                ? ResolveActiveTrip(appointments)
                : null;
            var slots = new List<Slot>(4);
            for (var index = 0; index < 4; index++)
            {
                var record = day?.slots[index];
                var live = Context == ProjectionContext.CurrentDay ? currentPlan?.Record(index) : null;
                byte? categoryOverride = null;
                string titleOverride = null;
                if (Context == ProjectionContext.CurrentDay)
                {
                    if (todayMainDate != null && index == todayMainDateSlot)
                    {
                        // Native 0x4a9f68..0x4aa1a4: active appointment overrides today's slot category
                        // and displays meeting time HH:MM while unprocessed (0x54afc8 == 0).
                        categoryOverride = todayMainDateCategory;
                        if (live != null && live.EventProcessed == 0)
                            titleOverride = FormatAppointmentTime(todayMainDate.Date.Value);
                    }
                    var effectiveCategory = categoryOverride ?? live?.Category ?? record?.category ?? 0;
                    if (effectiveCategory >= 0x26 && effectiveCategory <= 0x28 &&
                        live != null && live.EventProcessed == 0)
                    {
                        // Native 0x4a9fcc..0x4aa24c (0x200cbc): unprocessed travel shows departure HH:MM
                        // on MORNING (slot 0) of departure day and blank titles on slots 1..3.
                        if (index == 0 && todayTrip != null && todayTrip.Date.Value.Date == Date)
                            titleOverride = FormatAppointmentTime(todayTrip.Date.Value);
                        else if (index > 0)
                            titleOverride = string.Empty;
                    }
                }
                var known = day == null || Context != ProjectionContext.Unknown &&
                    (Context == ProjectionContext.CurrentDay ? live != null : day.native_flags.HasValue);
                var shown = new List<Event>();
                var visible = known && day != null && (Context == ProjectionContext.CurrentDay
                    ? live.Grade != 5 : day.native_flags.Value != 0);
                if (visible)
                {
                    foreach (var entry in candidates[index].OrderBy(value => value.BadgeIndex).ThenBy(value => value.Index))
                    {
                        var badge = entry.BadgeIndex;
                        // 4aa25c/4aaf44: the date/travel categories change a yellow heart to purple.
                        var category = categoryOverride ?? live?.Category ?? record.category;
                        if (badge == 8 && (category == 25 || category == 26)) badge = 7;
                        if (badge == 9 || badge == 10)
                        {
                            if (Context == ProjectionContext.StoredDay) continue;
                            // 3aaad8 reads the stored index, independently of present.
                            // This gate applies only to9/10; bit0 is not a global event filter.
                            if (native)
                            {
                                if (!record.archive_summary_index.HasValue) continue;
                                if (record.archive_summary_index != ushort.MaxValue &&
                                    (summaries.Get(record.archive_summary_index.Value)?.flags.GetValueOrDefault() & 1u) == 0) continue;
                            }
                            else if (record.event_index != ushort.MaxValue &&
                                (day.events[record.event_index].flags & 1u) == 0) continue;
                        }
                        shown.Add(new Event(entry.Index, entry.Group, badge, entry.SummaryIndex));
                    }
                }
                slots.Add(new Slot(index, record, shown, known, live, categoryOverride, titleOverride));
            }
            Slots = slots.AsReadOnly();
        }

        // Native 0x6d1048..0x6d1358: future dates check active date appointments (slot 0 -> 0x18,
        // slot 1 -> 0x19) before travel (slot 3 -> day 1: 0x26/0x27/0x28/0x28, day 2: 0x28/0x27/0x27/0x26).
        // Slot 2 (calling date) is intentionally excluded, matching 0x731240.
        private static bool TryBuildFutureAppointmentSlots(DateTime date,
            LovePlusLoverAppointmentState appointments, out IReadOnlyList<Slot> result)
        {
            result = null;
            if (appointments == null) return false;
            var mainDate = ResolveActiveMainDate(appointments, out var mainCategory);
            if (mainDate != null)
            {
                if (mainDate.Date.Value.Date != date) return false;
                var slotIndex = LovePlusLoverScheduleDirectory.SlotAt(mainDate.Date.Value);
                var meetingTime = FormatAppointmentTime(mainDate.Date.Value);
                var slots = new List<Slot>(4);
                for (var index = 0; index < 4; index++)
                {
                    if (index == slotIndex)
                        slots.Add(new Slot(index, mainCategory, meetingTime));
                    else
                        slots.Add(new Slot(index, 0, null));
                }
                result = slots.AsReadOnly();
                return true;
            }
            var trip = ResolveActiveTrip(appointments);
            if (trip != null)
            {
                var startDate = trip.Date.Value.Date;
                if (startDate == date)
                {
                    var departure = FormatAppointmentTime(trip.Date.Value);
                    result = new[]
                    {
                        new Slot(0, 0x26, departure),
                        new Slot(1, 0x27, string.Empty),
                        new Slot(2, 0x28, string.Empty),
                        new Slot(3, 0x28, string.Empty)
                    };
                    return true;
                }
                if (startDate.AddDays(1) == date)
                {
                    result = new[]
                    {
                        new Slot(0, 0x28, string.Empty),
                        new Slot(1, 0x27, string.Empty),
                        new Slot(2, 0x27, string.Empty),
                        new Slot(3, 0x26, string.Empty)
                    };
                    return true;
                }
            }
            return false;
        }

        private static LovePlusLoverAppointmentRecord ResolveActiveMainDate(
            LovePlusLoverAppointmentState appointments, out byte category)
        {
            category = 0;
            if (appointments == null) return null;
            var slot0 = appointments.Record(0);
            if (IsActiveAppointment(slot0))
            {
                category = 0x18;
                return slot0;
            }
            var slot1 = appointments.Record(1);
            if (IsActiveAppointment(slot1))
            {
                category = 0x19;
                return slot1;
            }
            return null;
        }

        private static LovePlusLoverAppointmentRecord ResolveActiveTrip(LovePlusLoverAppointmentState appointments)
        {
            if (appointments == null) return null;
            var trip = appointments.Record(3);
            return IsActiveAppointment(trip) ? trip : null;
        }

        private static bool IsActiveAppointment(LovePlusLoverAppointmentRecord record) =>
            record != null && record.Date.HasValue &&
            record.TryReadNativeStatus(out var status) && status >= 1 && status <= 3;

        private static string FormatAppointmentTime(DateTime time) =>
            time.ToString("HH:mm", CultureInfo.InvariantCulture);

        // Original70d420 ->54b930 and4a9bc0/4a9bd4: dawn joins morning,
        // midnight and after21:00 join night. Links do not relocate occurrence time.
        private static int NativeBadgeSlot(DateTime time) => time.Hour < 5 || time.Hour >= 18 ? 3 :
            time.Hour < 12 ? 0 : time.Hour < 15 ? 1 : 2;
    }
}
