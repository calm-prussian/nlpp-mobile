using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusSkipPlanSnapshot
    {
        public byte weekday;
        public byte current_slot;
        public uint ordinal = 1;
        public LovePlusLoverSchedulePlanSlotSnapshot[] current;
        public LovePlusLoverSchedulePlanSlotSnapshot[] previous;
    }

    /// <summary>Skip54b648 owns different actions from RTM54a9c8. Its weekday
    /// advances independently of the hardware date and it never charges Active.</summary>
    public sealed class LovePlusSkipPlanState
    {
        private LovePlusSkipPlanSnapshot owner;
        public byte Weekday => owner.weekday;
        public byte CurrentSlot => owner.current_slot;
        public uint Ordinal => owner.ordinal;
        public bool IsDayComplete => CurrentSlot == 4;

        public LovePlusSkipPlanState(byte weekday)
        {
            if (weekday > 6) throw new ArgumentOutOfRangeException(nameof(weekday));
            owner = new LovePlusSkipPlanSnapshot { weekday = weekday, current = Empty(), previous = Empty() };
        }

        //5494e4→20016c: the Skip directory uses weekday directly, with no
        //RTM holiday transformation, fixed-icon or optional-event queries.
        public static IReadOnlyList<byte> Categories(byte weekday, int slot)
        {
            if (weekday > 6 || slot < 0 || slot >= 4) throw new ArgumentOutOfRangeException();
            return Array.AsReadOnly((byte[])LovePlusStoryActionContract.DaySlotCategories[weekday][slot].Clone());
        }
        public LovePlusScheduleAction Action(int slot)
        {
            var row = Row(slot);
            return new LovePlusScheduleAction(row.category, row.variant, row.extra);
        }
        public byte Grade(int slot) => Row(slot).grade;
        public bool Processed(int slot) => Row(slot).event_processed != 0;
        public void Select(int slot, byte category, ushort variant = 0, ushort extra = 0)
        {
            var row = Row(slot);
            if (slot < CurrentSlot || row.grade != 5 || row.action_lock != 0)
                throw new InvalidOperationException("The original Skip action has already begun.");
            if (!Categories(Weekday, slot).Contains(category))
                throw new ArgumentException("This action is not in the original Skip weekday directory.");
            row.category = category; row.variant = variant; row.extra = extra;
            row.event_state = null;
        }
        public int Begin(ScenarioGameState state)
        {
            if (IsDayComplete) throw new InvalidOperationException("The Skip day is complete.");
            var row = Row(CurrentSlot);
            if (row.category == 0 || row.event_processed != 0)
                throw new InvalidOperationException("The next Skip action is unavailable or already begun.");
            var grade = LovePlusSkipActionResolver.ResolveGrade(state, row.category, row.grade);
            row.grade = (byte)grade; row.event_processed = 1;
            return grade;
        }
        internal void RecordEvent(int slot, LovePlusLoverScheduleEvent value)
        {
            var row = Row(slot);
            row.event_state = value == null ? null : new LovePlusLoverSchedulePlanEventSnapshot
            {
                type = value.Type,
                subtype = value.Subtype,
                token = value.Token,
                date = value.Date.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
            };
        }
        internal void BeginDate(ScenarioGameState state)
        {
            var row = Row(CurrentSlot);
            row.category = 24; row.variant = 0; row.extra = 0;
            row.event_state = null;
            //4de9a4 still invokes Skip Plan's grade virtual for Date.
            Begin(state);
        }
        public void CompleteSlot()
        {
            if (IsDayComplete || !Processed(CurrentSlot))
                throw new InvalidOperationException("No begun Skip action can complete.");
            owner.current_slot++;
        }
        public void AdvanceDay()
        {
            if (CurrentSlot == 0) throw new InvalidOperationException("An untouched Skip day must not be settled.");
            owner.previous = owner.current.Select(Copy).ToArray();
            owner.current = Empty(); owner.current_slot = 0;
            owner.weekday = (byte)((owner.weekday + 1) % 7);
            owner.ordinal = Math.Min(99999u, owner.ordinal + 1);
        }
        public LovePlusSkipPlanSnapshot Capture() => new LovePlusSkipPlanSnapshot
        {
            weekday = Weekday, current_slot = CurrentSlot, ordinal = Ordinal,
            current = owner.current.Select(Copy).ToArray(), previous = owner.previous.Select(Copy).ToArray()
        };
        public static LovePlusSkipPlanState Restore(LovePlusSkipPlanSnapshot snapshot)
        {
            if (snapshot == null || snapshot.weekday > 6 || snapshot.current_slot > 4 ||
                snapshot.ordinal < 1 || snapshot.ordinal > 99999 ||
                snapshot.current?.Length != 4 || snapshot.previous?.Length != 4)
                throw new FormatException("Invalid Skip action owner.");
            var result = new LovePlusSkipPlanState(snapshot.weekday);
            result.owner = new LovePlusSkipPlanSnapshot { weekday = snapshot.weekday,
                current_slot = snapshot.current_slot, ordinal = snapshot.ordinal,
                current = snapshot.current.Select(Copy).ToArray(), previous = snapshot.previous.Select(Copy).ToArray() };
            return result;
        }
        internal void RestoreFrom(LovePlusSkipPlanSnapshot snapshot) => owner = Restore(snapshot).owner;

        private LovePlusLoverSchedulePlanSlotSnapshot Row(int slot) =>
            slot >= 0 && slot < 4 ? owner.current[slot] : throw new ArgumentOutOfRangeException(nameof(slot));
        private static LovePlusLoverSchedulePlanSlotSnapshot[] Empty() =>
            Enumerable.Range(0, 4).Select(_ => new LovePlusLoverSchedulePlanSlotSnapshot()).ToArray();
        private static LovePlusLoverSchedulePlanSlotSnapshot Copy(LovePlusLoverSchedulePlanSlotSnapshot row)
        {
            if (row == null || row.grade > 5 || row.category > 40)
                throw new FormatException("Invalid Skip action record.");
            return new LovePlusLoverSchedulePlanSlotSnapshot { category = row.category, variant = row.variant,
                extra = row.extra, grade = row.grade, action_lock = row.action_lock,
                external_lock = row.external_lock, event_processed = row.event_processed,
                event_state = row.event_state == null ? null : new LovePlusLoverSchedulePlanEventSnapshot {
                    type = row.event_state.type, subtype = row.event_state.subtype,
                    token = row.event_state.token, date = row.event_state.date } };
        }
    }
}
