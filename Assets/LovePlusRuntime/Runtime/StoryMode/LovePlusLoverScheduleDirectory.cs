using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>The persistent part of native EventState; the native condition
    /// backend pointers are supplied by the host and never serialized.</summary>
    public sealed class LovePlusLoverScheduleEvent
    {
        public byte Type { get; }
        public byte Subtype { get; }
        public ulong Token { get; }
        public DateTime Date { get; }
        public LovePlusLoverScheduleEvent(byte type, byte subtype, ulong token, DateTime date)
        {
            Type = type;
            Subtype = subtype;
            Token = token;
            Date = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
        }
    }

    public sealed class LovePlusLoverScheduleCandidate
    {
        public byte Category { get; }
        public LovePlusLoverScheduleEvent Event { get; }
        public LovePlusLoverScheduleCandidate(byte category, LovePlusLoverScheduleEvent descriptor = null)
        {
            Category = category;
            Event = descriptor;
        }
    }

    /// <summary>Native 5482ac directory policy. The original forced/optional event
    /// resolvers are required inputs: unavailable condition owners must throw,
    /// rather than be converted to an empty event list or ordinary activities.</summary>
    public static class LovePlusLoverScheduleDirectory
    {
        private static readonly int[] SlotHours = { 8, 12, 15, 18 };
        private static readonly byte[] OptionalSubtypes = { 0x11, 0x20, 0x25 };

        // 54b930. 00:00..07:59 and 21:00..23:59 have no action slot.
        public static int SlotAt(DateTime date)
        {
            var hour = date.Hour;
            return hour < 8 || hour >= 21 ? 4 : hour < 12 ? 0 : hour < 15 ? 1 : hour < 18 ? 2 : 3;
        }

        // 54b94c resets minutes, seconds and milliseconds as well as the hour.
        public static DateTime SlotTime(DateTime date, int slot)
        {
            if (slot < 0 || slot >= 4) throw new ArgumentOutOfRangeException(nameof(slot));
            return DateTime.SpecifyKind(date.Date.AddHours(SlotHours[slot]), DateTimeKind.Unspecified);
        }

        // 200ce4. Unknown subtypes are native category zero, not an invented action.
        public static byte CategoryForSubtype(byte subtype)
        {
            switch (subtype)
            {
                case 5: case 6: case 9: case 0x2a: case 0x30: return 0x1d;
                case 7: return 0x1c;
                case 8: return 0x1b;
                case 0x11: return 0x14;
                case 0x20: return 0x22;
                case 0x25: return 0x1e;
                case 0x26: return 0x1f;
                case 0x27: return 0x20;
                case 0x28: return 0x21;
                case 0x29: return 0x15;
                default: return 0;
            }
        }

        public static IReadOnlyList<LovePlusLoverScheduleCandidate>[] Build(
            DateTime date, int dayKind, LovePlusLoverAppointmentState appointments,
            Func<int, bool> isFixedOrSettled,
            Func<int, LovePlusLoverScheduleCandidate> currentAction,
            Func<int, DateTime, LovePlusLoverScheduleEvent> resolveForced,
            Func<int, DateTime, byte, LovePlusLoverScheduleEvent> resolveOptional,
            bool calendarQuery141, int schoolCalendarClass)
        {
            return BuildIncremental(date, dayKind, appointments, isFixedOrSettled, currentAction,
                resolveForced, resolveOptional, calendarQuery141, schoolCalendarClass).ToArray();
        }

        // Yield only between complete slots, preserving candidate/RNG order.
        public static IEnumerable<IReadOnlyList<LovePlusLoverScheduleCandidate>> BuildIncremental(
            DateTime date, int dayKind, LovePlusLoverAppointmentState appointments,
            Func<int, bool> isFixedOrSettled,
            Func<int, LovePlusLoverScheduleCandidate> currentAction,
            Func<int, DateTime, LovePlusLoverScheduleEvent> resolveForced,
            Func<int, DateTime, byte, LovePlusLoverScheduleEvent> resolveOptional,
            bool calendarQuery141, int schoolCalendarClass)
        {
            if (dayKind < 0 || dayKind >= LovePlusStoryActionContract.DaySlotCategories.Length)
                throw new ArgumentOutOfRangeException(nameof(dayKind));
            if (appointments == null) throw new InvalidOperationException("The RTM appointment owner is unavailable.");
            if (isFixedOrSettled == null) throw new ArgumentNullException(nameof(isFixedOrSettled));
            if (currentAction == null) throw new ArgumentNullException(nameof(currentAction));
            if (resolveForced == null) throw new ArgumentNullException(nameof(resolveForced));
            if (resolveOptional == null) throw new ArgumentNullException(nameof(resolveOptional));
            var appointment = appointments.MainDate;
            var appointmentSlot = appointment?.Date?.Date == date.Date ? SlotAt(appointment.Date.Value) : 4;
            var appointmentCategory = appointments.Record(1).IsActive ? (byte)0x19 : (byte)0x18;
            if (appointmentSlot == 4 && appointments.TryGetExecutedMainDateAction(date, out var executedSlot, out var executedCategory))
            {
                appointmentSlot = executedSlot;
                appointmentCategory = executedCategory;
            }
            for (var slot = 0; slot < 4; slot++)
            {
                var rows = new List<LovePlusLoverScheduleCandidate>();
                if (slot == appointmentSlot)
                {
                    // The native category query checks slot1 first, although
                    // the main-date timestamp query checks slot0 first.
                    rows.Add(new LovePlusLoverScheduleCandidate(
                        appointmentCategory,
                        new LovePlusLoverScheduleEvent(2, 1, 0, date)));
                }
                else if (isFixedOrSettled(slot))
                {
                    rows.Add(currentAction(slot) ?? throw new InvalidOperationException("A fixed RTM slot has no action."));
                }
                else
                {
                    var time = SlotTime(date, slot);
                    var forced = resolveForced(slot, time);
                    if (forced != null && forced.Token != 0)
                        rows.Add(new LovePlusLoverScheduleCandidate(CategoryForSubtype(forced.Subtype), forced));
                    else
                    {
                        foreach (var category in LovePlusStoryActionContract.DaySlotCategories[dayKind][slot])
                            rows.Add(new LovePlusLoverScheduleCandidate(TransformCategory(
                                category, date.DayOfWeek, calendarQuery141, schoolCalendarClass)));
                        foreach (var subtype in OptionalSubtypes)
                        {
                            var optional = resolveOptional(slot, time, subtype);
                            if (optional == null || optional.Token == 0) continue;
                            var candidate = new LovePlusLoverScheduleCandidate(CategoryForSubtype(subtype), optional);
                            if (subtype == 0x25) rows.Insert(0, candidate);
                            else rows.Add(candidate);
                        }
                    }
                }
                yield return rows.AsReadOnly();
            }
        }

        public static byte TransformCategory(byte category, DayOfWeek weekday,
            bool calendarQuery141, int schoolCalendarClass)
        {
            if (category == 11 && calendarQuery141) return 18;
            if (category == 12 && weekday == DayOfWeek.Friday && schoolCalendarClass == 4) return 15;
            if (category == 13 && weekday == DayOfWeek.Wednesday && schoolCalendarClass == 3) return 16;
            if (category == 14 && weekday == DayOfWeek.Monday && schoolCalendarClass == 2) return 17;
            return category;
        }
    }
}
