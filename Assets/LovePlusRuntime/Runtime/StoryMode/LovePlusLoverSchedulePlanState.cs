using System;
using System.Globalization;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverSchedulePlanSnapshot
    {
        public int schema = 1;
        public byte active_slot = 4;
        public LovePlusLoverSchedulePlanSlotSnapshot[] slots;
    }

    [Serializable]
    public sealed class LovePlusLoverSchedulePlanSlotSnapshot
    {
        public byte category;
        public ushort variant;
        public ushort extra;
        public byte grade = 5;
        public byte action_lock;
        public byte external_lock;
        public byte event_processed;
        public LovePlusLoverSchedulePlanEventSnapshot event_state;
    }

    [Serializable]
    public sealed class LovePlusLoverSchedulePlanEventSnapshot
    {
        public byte type;
        public byte subtype;
        public ulong token;
        public string date;
    }

    public sealed class LovePlusLoverSchedulePlanRecord
    {
        public byte Category { get; }
        public ushort Variant { get; }
        public ushort Extra { get; }
        public byte Grade { get; }
        public byte ActionLocked { get; }
        public byte ExternalLocked { get; }
        public byte EventProcessed { get; }
        public LovePlusLoverScheduleEvent Event { get; }
        public LovePlusScheduleAction Action => new LovePlusScheduleAction(Category, Variant, Extra);

        internal LovePlusLoverSchedulePlanRecord(byte category, ushort variant, ushort extra,
            byte grade, byte actionLocked, byte externalLocked, byte eventProcessed,
            LovePlusLoverScheduleEvent descriptor)
        {
            Category = category; Variant = variant; Extra = extra; Grade = grade;
            ActionLocked = actionLocked; ExternalLocked = externalLocked;
            EventProcessed = eventProcessed; Event = descriptor;
        }
    }

    public enum LovePlusLoverSchedulePlanApplyStatus
    {
        Applied, InvalidSelection, SelectionLocked, MissingMapCost, MapUnavailable, InsufficientActive
    }

    public sealed class LovePlusLoverSchedulePlanApplyResult
    {
        public LovePlusLoverSchedulePlanApplyStatus Status { get; }
        public int OldCost { get; }
        public int NewCost { get; }
        public int Difference => NewCost - OldCost;
        internal LovePlusLoverSchedulePlanApplyResult(LovePlusLoverSchedulePlanApplyStatus status,
            int oldCost = 0, int newCost = 0)
        { Status = status; OldCost = oldCost; NewCost = newCost; }
    }

    /// <summary>Four RTM actions and their distinct native locks/event owners.
    /// Selection is staged outside this object. Apply validates all four slots
    /// before committing the plan and the native Active difference together.</summary>
    public sealed class LovePlusLoverSchedulePlanState
    {
        private readonly LovePlusLoverSchedulePlanRecord[] records;
        public byte ActiveSlot { get; private set; } = 4;
        private LovePlusLoverSchedulePlanState(LovePlusLoverSchedulePlanRecord[] records)
        { this.records = records; }

        public static LovePlusLoverSchedulePlanState CreateFresh()
        {
            var records = new LovePlusLoverSchedulePlanRecord[4];
            for (var i = 0; i < 4; i++)
                records[i] = new LovePlusLoverSchedulePlanRecord(0, 0, 0, 5, 0, 0, 0, null);
            return new LovePlusLoverSchedulePlanState(records);
        }

        public LovePlusLoverSchedulePlanRecord Record(int slot) => records[RequireSlot(slot)];
        public int Grade(int slot) => Record(slot).Grade;
        public bool IsSelectionLocked(int slot)
        {
            var row = Record(slot);
            // 4e01a8 tests external byte; 2005e0 tests grade and action+13.
            // EventState+20 is only the separate 4e0344 map-validation guard.
            return row.Grade != 5 || row.ActionLocked != 0 || row.ExternalLocked != 0;
        }

        public void SetNativeSlotState(int slot, byte grade, byte actionLocked,
            byte externalLocked, byte eventProcessed)
        {
            var old = Record(slot);
            if (grade > 5) throw new ArgumentOutOfRangeException(nameof(grade));
            records[slot] = new LovePlusLoverSchedulePlanRecord(old.Category, old.Variant, old.Extra,
                grade, actionLocked, externalLocked, eventProcessed, old.Event);
        }

        internal void SettleMissedDateAction(int slot, byte category, ScenarioGameState state)
        {
            var old = Record(slot);
            // 2005e0 may reject the category write. 54a9b4 and 54a880 still run.
            var replace = old.Grade == 5 && old.ActionLocked == 0;
            var grade = (byte)LovePlusLoverActionResolver.ResolveGrade(state, old.Grade);
            records[slot] = new LovePlusLoverSchedulePlanRecord(replace ? category : old.Category,
                replace ? (ushort)0 : old.Variant, replace ? (ushort)0 : old.Extra,
                grade, old.ActionLocked, 1, 1, old.Event);
        }

        internal void RecordExecutedDateAction(int slot, byte category)
        {
            var old = Record(slot);
            // 4b8630 message 15 writes 0x18/0x19 via 2005e0 and locks external byte via 54a9b4;
            // 4ce32c settles grade and ability effects at day rollover.
            var replace = old.Grade == 5 && old.ActionLocked == 0;
            records[slot] = new LovePlusLoverSchedulePlanRecord(replace ? category : old.Category,
                replace ? (ushort)0 : old.Variant, replace ? (ushort)0 : old.Extra,
                old.Grade, old.ActionLocked, 1, old.EventProcessed, old.Event);
        }

        // 549b5c followed by its Home caller's 549b50. This only reserves the
        // next slot; it does not roll a grade, resolve an event, or apply effects.
        public bool TrySelectDue(DateTime planDate, DateTime now, out int slot)
        {
            slot = -1;
            if (planDate.Date != now.Date || now.Hour < 8) return false;
            if (ActiveSlot != 4 && records[ActiveSlot].EventProcessed == 0) return false;
            ActiveSlot = 4;
            var last = LovePlusLoverScheduleDirectory.SlotAt(now);
            for (var index = 0; index < 4 && index <= last; index++)
            {
                var row = records[index];
                if (row.EventProcessed != 0 || row.Category == 0 ||
                    (row.Category >= 24 && row.Category <= 26) ||
                    (row.Category >= 38 && row.Category <= 40)) continue;
                slot = index;
                ActiveSlot = (byte)index;
                return true;
            }
            return false;
        }

        // 4cf754 -> 54a880 first sets EventState+20 via54afa8, then resolves
        // grade. +20 is therefore the begun/processed marker, not script-ended.
        // Host checkpoints must encompass this mutation, RNG and later effects.
        public bool TryBeginDue(ScenarioGameState state, out int slot, out int grade)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            slot = ActiveSlot;
            grade = 5;
            if (slot == 4 || records[slot].EventProcessed != 0) return false;
            var old = records[slot];
            grade = LovePlusLoverActionResolver.ResolveGrade(state, old.Grade);
            records[slot] = new LovePlusLoverSchedulePlanRecord(old.Category, old.Variant, old.Extra,
                (byte)grade, old.ActionLocked, old.ExternalLocked, 1, old.Event);
            return true;
        }

        // 54adc4 copies the descriptor only. Completion of a visible script
        // belongs to the host event transaction; it must not reset native +20.
        public void SetNativeEventDescriptor(int slot, LovePlusLoverScheduleEvent descriptor)
        {
            var old = Record(slot);
            records[slot] = new LovePlusLoverSchedulePlanRecord(old.Category, old.Variant, old.Extra,
                old.Grade, old.ActionLocked, old.ExternalLocked, old.EventProcessed, descriptor);
        }

        public static int OrdinaryCost(byte category)
        {
            if (category >= 41) throw new ArgumentOutOfRangeException(nameof(category));
            if (category == 2) throw new InvalidOperationException("Outing requires the original map cost from the host.");
            // 4e0558 and 4e06a0 explicitly exempt category34.
            return category == 34 ? 0 : LovePlusLoverScheduleCosts.Ordinary[category];
        }

        public bool TryApplySelection(LovePlusScheduleAction[] selections,
            LovePlusPlayerActiveState active, int?[] newMapCosts, int?[] oldMapCosts,
            out LovePlusLoverSchedulePlanApplyResult result,
            LovePlusLoverScheduleEvent[] selectedEvents = null) =>
            TryApplySelection(selections, active, newMapCosts, oldMapCosts, out result, selectedEvents, false);

        internal bool TryApplySelection(LovePlusScheduleAction[] selections,
            LovePlusPlayerActiveState active, int?[] newMapCosts, int?[] oldMapCosts,
            out LovePlusLoverSchedulePlanApplyResult result,
            LovePlusLoverScheduleEvent[] selectedEvents, bool preview)
        {
            if (selections == null || selections.Length != 4)
                throw new ArgumentException("Four RTM selections are required.", nameof(selections));
            if (active == null) throw new ArgumentNullException(nameof(active));
            ValidateOptionalArray(newMapCosts, nameof(newMapCosts));
            ValidateOptionalArray(oldMapCosts, nameof(oldMapCosts));
            ValidateOptionalArray(selectedEvents, nameof(selectedEvents));
            var replacements = new LovePlusLoverSchedulePlanRecord[4];
            var oldCost = 0;
            var newCost = 0;
            for (var slot = 0; slot < 4; slot++)
            {
                var action = selections[slot];
                var old = records[slot];
                if (action == null || action.Category >= 41)
                    return Reject(LovePlusLoverSchedulePlanApplyStatus.InvalidSelection, out result);
                var changed = action.Category != old.Category || action.Variant != old.Variant || action.Extra != old.Extra;
                // The original selector ignores a locked write. Reject the
                // whole host transaction before charging an ignored selection.
                if (changed && IsSelectionLocked(slot))
                    return Reject(LovePlusLoverSchedulePlanApplyStatus.SelectionLocked, out result);
                var pending = preview && LovePlusLoverOutingMap.NeedsDestination(action);
                var next = 0;
                if (!TryCost(old.Category, oldMapCosts, slot, out var previous) ||
                    (!pending && !TryCost(action.Category, newMapCosts, slot, out next)))
                    return Reject(LovePlusLoverSchedulePlanApplyStatus.MissingMapCost, out result);
                if (!pending && old.EventProcessed == 0 && action.Category == 2 && next == 0)
                    return Reject(LovePlusLoverSchedulePlanApplyStatus.MapUnavailable, out result);
                oldCost += previous;
                newCost += next;
                // 54adc4 -> 3b4fdc copies only the descriptor, not +20.
                // External lock skips the entire 4e01a8 update, including events.
                var descriptor = selectedEvents != null && old.ExternalLocked == 0 ? selectedEvents[slot] : old.Event;
                replacements[slot] = new LovePlusLoverSchedulePlanRecord(action.Category, action.Variant, action.Extra,
                    old.Grade, old.ActionLocked, old.ExternalLocked, old.EventProcessed, descriptor);
            }
            var difference = newCost - oldCost;
            if (active.Effective < difference)
            {
                result = new LovePlusLoverSchedulePlanApplyResult(
                    LovePlusLoverSchedulePlanApplyStatus.InsufficientActive, oldCost, newCost);
                return false;
            }
            // No callback or fallible resource lookup beyond this point.
            active.Add(-difference); // Native 3dfc48 also caps a refund at maximum.
            Array.Copy(replacements, records, 4);
            result = new LovePlusLoverSchedulePlanApplyResult(
                LovePlusLoverSchedulePlanApplyStatus.Applied, oldCost, newCost);
            return true;
        }

        public LovePlusLoverSchedulePlanSnapshot CaptureSnapshot()
        {
            var slots = new LovePlusLoverSchedulePlanSlotSnapshot[4];
            for (var i = 0; i < 4; i++)
            {
                var row = records[i];
                slots[i] = new LovePlusLoverSchedulePlanSlotSnapshot
                {
                    category = row.Category, variant = row.Variant, extra = row.Extra, grade = row.Grade,
                    action_lock = row.ActionLocked, external_lock = row.ExternalLocked, event_processed = row.EventProcessed,
                    event_state = row.Event == null ? null : new LovePlusLoverSchedulePlanEventSnapshot
                    {
                        type = row.Event.Type, subtype = row.Event.Subtype, token = row.Event.Token,
                        date = row.Event.Date.ToString("O", CultureInfo.InvariantCulture)
                    }
                };
            }
            return new LovePlusLoverSchedulePlanSnapshot { slots = slots, active_slot = ActiveSlot };
        }

        public static LovePlusLoverSchedulePlanState Restore(LovePlusLoverSchedulePlanSnapshot snapshot)
        {
            if (snapshot == null) return null; // Legacy absence is unknown.
            if (snapshot.schema != 1 || snapshot.slots?.Length != 4 || snapshot.active_slot > 4)
                throw new FormatException("Invalid RTM schedule plan snapshot.");
            var records = new LovePlusLoverSchedulePlanRecord[4];
            for (var slot = 0; slot < 4; slot++)
            {
                var row = snapshot.slots[slot];
                if (row == null || row.category >= 41 || row.grade > 5)
                    throw new FormatException("Invalid RTM schedule action record.");
                LovePlusLoverScheduleEvent descriptor = null;
                if (row.event_state != null)
                {
                    if (!DateTime.TryParseExact(row.event_state.date, "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                        throw new FormatException("Invalid RTM schedule event timestamp.");
                    descriptor = new LovePlusLoverScheduleEvent(row.event_state.type,
                        row.event_state.subtype, row.event_state.token, date);
                }
                records[slot] = new LovePlusLoverSchedulePlanRecord(row.category, row.variant, row.extra,
                    row.grade, row.action_lock, row.external_lock, row.event_processed, descriptor);
            }
            return new LovePlusLoverSchedulePlanState(records) { ActiveSlot = snapshot.active_slot };
        }

        private static bool TryCost(byte category, int?[] maps, int slot, out int cost)
        {
            if (category != 2) { cost = OrdinaryCost(category); return true; }
            cost = 0;
            if (maps == null || !maps[slot].HasValue) return false;
            cost = maps[slot].Value;
            if (cost < sbyte.MinValue || cost > sbyte.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(maps), "Native map cost is a signed byte.");
            return true;
        }
        private static bool Reject(LovePlusLoverSchedulePlanApplyStatus status,
            out LovePlusLoverSchedulePlanApplyResult result)
        { result = new LovePlusLoverSchedulePlanApplyResult(status); return false; }
        private static void ValidateOptionalArray(Array values, string name)
        {
            if (values != null && values.Length != 4) throw new ArgumentException("Four slot values are required.", name);
        }
        private static int RequireSlot(int slot) => slot >= 0 && slot < 4 ? slot :
            throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
