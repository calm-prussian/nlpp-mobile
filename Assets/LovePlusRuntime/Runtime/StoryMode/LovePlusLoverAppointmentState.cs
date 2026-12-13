using System;
using System.Globalization;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverAppointmentRecordSnapshot
    {
        public string date;
        public int spot = -1;
        public byte? status;
        public byte flags;
        //Missing legacy metadata is unknown, not the native reset sentinel.
        public bool? native_empty_date_known;
    }

    [Serializable]
    public sealed class LovePlusLoverAppointmentSnapshot
    {
        public int schema = 1;
        public LovePlusLoverAppointmentRecordSnapshot[] records;
        public LovePlusLoverAppointmentRecordSnapshot draft;
        public int draft_kind = -1;
        public bool draft_committed;
    }

    /// <summary>One native 0x10 appointment record. Status 1..3 is active (7311d8),
    /// not a Boolean. Slots 0/1 are alternative date appointments; slots 2/3 have
    /// independent producers and must not be collapsed into the date record.</summary>
    public sealed class LovePlusLoverAppointmentRecord
    {
        public DateTime? Date { get; internal set; }
        public short Spot { get; internal set; } = -1;
        private byte? nativeStatus;
        public byte Status
        {
            get => nativeStatus ?? throw new NotSupportedException("The original appointment status is unknown.");
            internal set => nativeStatus = value;
        }
        public byte Flags { get; internal set; }
        internal bool? NativeEmptyDateKnown { get; set; }
        public LovePlusLoverAppointmentRecord()
        {
            //Actual5d5250/5d47a0 construction. Restore explicitly replaces
            //both nullable observations, including missing legacy fields.
            nativeStatus = 0;
            NativeEmptyDateKnown = true;
        }
        public bool IsActive => Status >= 1 && Status <= 3;
        public bool IsGirlInvited => (Flags & 1) != 0;
        internal LovePlusLoverAppointmentRecord Clone() => new LovePlusLoverAppointmentRecord
        { Date = Date, Spot = Spot, nativeStatus = nativeStatus, Flags = Flags, NativeEmptyDateKnown = NativeEmptyDateKnown };
        internal LovePlusLoverAppointmentRecordSnapshot Capture() => new LovePlusLoverAppointmentRecordSnapshot
        { date = Date?.ToString("O", CultureInfo.InvariantCulture), spot = Spot, status = nativeStatus, flags = Flags,
            native_empty_date_known = NativeEmptyDateKnown };

        public bool TryReadNativeStatus(out byte status)
        {
            status = nativeStatus.GetValueOrDefault();
            return nativeStatus.HasValue;
        }

        public bool TryReadNativeDate(out DateTime date)
        {
            if (Date.HasValue) { date = Date.Value; return true; }
            //Actual750290/75b50c and5d3064 use8aabf8, signed native ms
            //-3155673600000. UI Date remains null until a real selection.
            if (NativeEmptyDateKnown == true) { date = new DateTime(1900, 1, 1); return true; }
            date = default; return false;
        }
        internal static LovePlusLoverAppointmentRecord Restore(LovePlusLoverAppointmentRecordSnapshot value, bool isDraft = false)
        {
            if (value == null || value.spot < short.MinValue || value.spot > short.MaxValue)
                throw new FormatException("Invalid Lover appointment record.");
            DateTime? date = null;
            if (value.date != null)
            {
                if (!DateTime.TryParseExact(value.date, "O", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var parsed)) throw new FormatException("Invalid appointment date.");
                date = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
            }
            if (!isDraft && value.status.HasValue && value.status.Value != 0 && !date.HasValue)
                throw new FormatException("An occupied appointment has no date.");
            if (value.native_empty_date_known == true && date.HasValue)
                throw new FormatException("An appointment has conflicting native empty-date metadata.");
            return new LovePlusLoverAppointmentRecord
            { Date = date, Spot = (short)value.spot, nativeStatus = value.status, Flags = value.flags,
                NativeEmptyDateKnown = value.native_empty_date_known };
        }
    }

    /// <summary>Appointment owner 5d5250: four saved records and the +50 draft.
    /// This owns accepted records, not the DatePlayProcess lifetime or the Friend planner.
    /// Eligibility/acceptance belongs to the original selectors and script: CommitDraft
    /// is called by native119 only after that script branch, never by a UI selection.</summary>
    public sealed class LovePlusLoverAppointmentState
    {
        private readonly LovePlusLoverAppointmentRecord[] records;
        private readonly bool usesSkipDraft;
        private LovePlusLoverAppointmentRecord draft;
        public int DraftKind { get; private set; } = -1;
        public bool DraftCommitted { get; private set; }
        //Schedule+94 is a transient proposal latch. It is neither the saved
        //draft's girl-initiated flag nor a new persistent appointment flag.
        private bool automaticProposalAccepted;
        public bool ReadAutomaticProposalAccepted() => automaticProposalAccepted;
        public LovePlusLoverAppointmentRecord Draft => draft.Clone();
        public LovePlusLoverAppointmentRecord Record(int slot) => records[RequireSlot(slot)].Clone();
        //5d43d4 selects the shared +50 draft only when the original
        //Schedule+64 mode is set. An ordinary editing draft does not select it.
        internal LovePlusLoverAppointmentRecord SelectNativeRecord(int slot) =>
            usesSkipDraft ? draft.Clone() : records[RequireSlot(slot)].Clone();
        public bool HasDate => usesSkipDraft ? draft.IsActive : records[0].IsActive || records[1].IsActive;
        //731240 returns the physical slot clock even when its active check
        //was answered by Skip's draft. Skip DatePlay itself reads the draft.
        public LovePlusLoverAppointmentRecord MainDate => records[0].IsActive ? records[0].Clone() :
            records[1].IsActive ? records[1].Clone() : null;

        public bool TryGetExecutedMainDateAction(DateTime date, out int slot, out byte category)
        {
            slot = -1;
            category = 0;
            if (usesSkipDraft) return false;
            for (var index = 1; index >= 0; index--)
            {
                var record = records[index];
                if (record.TryReadNativeStatus(out var status) && status == 6 &&
                    record.Date.HasValue && record.Date.Value.Date == date.Date)
                {
                    var candidateSlot = LovePlusLoverScheduleDirectory.SlotAt(record.Date.Value);
                    if (candidateSlot >= 0 && candidateSlot < 4)
                    {
                        slot = candidateSlot;
                        category = index == 1 ? (byte)0x19 : (byte)0x18;
                        return true;
                    }
                }
            }
            return false;
        }
        public int ChangeCount => draft.Status < 3 ? 0 : draft.Status - 1; // native121

        public LovePlusLoverAppointmentState() : this(usesSkipDraft: false) { }

        internal LovePlusLoverAppointmentState(bool usesSkipDraft)
        {
            this.usesSkipDraft = usesSkipDraft;
            records = Enumerable.Range(0, 4).Select(_ => new LovePlusLoverAppointmentRecord()).ToArray();
            ResetDraft();
        }

        // 5d3064 resets only the temporary owner; it never cancels saved appointments.
        public void ResetDraft()
        {
            draft = new LovePlusLoverAppointmentRecord { NativeEmptyDateKnown = true };
            DraftKind = -1;
            DraftCommitted = false;
            automaticProposalAccepted = false; //actual5d3064.
        }

        public LovePlusLoverAppointmentState CopyForTransaction(bool? usesSkipDraft = null)
        {
            var result = Restore(CaptureSnapshot(), usesSkipDraft ?? this.usesSkipDraft);
            result.automaticProposalAccepted = automaticProposalAccepted;
            return result;
        }

        internal void MarkAutomaticProposalAccepted() => automaticProposalAccepted = true;

        //5d4c98(-1) only changes the selector byte. The next native122(6)
        //does the actual reset/copy; retain the old temporary record meanwhile.
        public void BeginUnselectedTelephoneDraft() => DraftKind = -1;

        // The structural part of 5d4c98. Meeting/date/place acceptance is deliberately
        // separate: the caller must run the corresponding original predicates.
        public void BeginDraft(int kind, bool initiatedByGirl = false)
        {
            if (kind < 0 || kind > 6 || kind == 4) throw new ArgumentOutOfRangeException(nameof(kind));
            //Read only the records the native branch needs, before replacing
            //the live Draft. Unknown legacy status must leave it intact.
            var target = kind;
            LovePlusLoverAppointmentRecord selected = null;
            if (kind == 5)
            {
                target = records[0].IsActive ? 0 : records[1].IsActive ? 1 : 0;
                if (records[target].IsActive) selected = records[target].Clone();
            }
            else if (kind == 6)
            {
                target = 3;
                if (records[3].IsActive) selected = records[3].Clone();
            }
            //5d4c98 does not run5d3064. Callers preparing a new Calendar
            //explicitly reset first; in-place kind changes retain+94/flags.
            DraftKind = target;
            if (initiatedByGirl) draft.Flags |= 2;
            if (kind == 5)
            {
                if (selected != null) draft = selected;
                else draft.Status = 1;
            }
            else if (kind == 6)
            {
                if (selected != null) draft = selected;
                else draft.Status = 1;
            }
        }

        public void SelectDate(DateTime date)
        {
            RequireDraft();
            draft.Date = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            draft.NativeEmptyDateKnown = false;
        }
        public void SelectSpot(int spot)
        {
            RequireDraft();
            if (spot < short.MinValue || spot > short.MaxValue) throw new ArgumentOutOfRangeException(nameof(spot));
            draft.Spot = (short)spot;
        }

        //5d3324 sets the Skip draft to status1. RTM increments the physical
        //slot's status (1,2,3,1) and copies the twelve meaningful bytes.
        public void CommitDraft(bool invitedByGirl)
        {
            RequireDraft();
            if (!draft.TryReadNativeDate(out var date))
                throw new NotSupportedException("Original appointment draft date is unknown.");
            var previous = usesSkipDraft ? (byte)0 : records[DraftKind].Status;
            //Keep the occupied draft serializable even when the original
            //command retained the known Reset1900 timestamp.
            if (!draft.Date.HasValue) { draft.Date = date; draft.NativeEmptyDateKnown = false; }
            draft.Status = (byte)(previous < 3 ? previous + 1 : 1);
            if (invitedByGirl) draft.Flags |= 1;
            if (!usesSkipDraft) records[DraftKind] = draft.Clone();
            DraftCommitted = true;
        }

        // 5d47a0 intentionally leaves +b flags untouched. They are replaced at
        // the next commit. Clearing all flags here would diverge on save/restore.
        public void Clear(int slot)
        {
            var record = records[RequireSlot(slot)];
            record.Date = null; record.Spot = -1; record.Status = 0;
            record.NativeEmptyDateKnown = true;
        }
        public void CancelMainDates() { Clear(0); Clear(1); }

        //40fc10 ->7312cc/731300/731240/731308. In Skip,7311d8(0)
        //tests the draft, but731240 still reads the physical slot0 clock.
        //Slot1 is never active in that mode; slot3 remains a physical record.
        public bool IsMainDateOnTravelDays()
        {
            LovePlusLoverAppointmentRecord main;
            if (usesSkipDraft)
            {
                if (!draft.IsActive) return false;
                main = records[0];
            }
            else if (records[0].IsActive) main = records[0];
            else if (records[1].IsActive) main = records[1];
            else return false;
            if (!records[3].IsActive) return false;
            if (!main.TryReadNativeDate(out var date) || !records[3].TryReadNativeDate(out var travel))
                throw new NotSupportedException("The actual appointment date needed by native1149 is unknown.");
            var difference = (date.Date - travel.Date).Days;
            return difference == 0 || difference == 1;
        }
        internal void MarkMissed(int slot) => records[RequireSlot(slot)].Status = 4;
        public void ClearFinished()
        {
            if (usesSkipDraft)
            {
                if (draft.Status > 3) ResetDraft();
                return;
            }
            //The original records are always known. Portable partial records
            //must fail before clearing an earlier, otherwise valid slot.
            var statuses = records.Select(record => record.Status).ToArray();
            for (var i = 0; i < records.Length; i++) if (statuses[i] > 3) Clear(i); // 5d4f20
        }
        public void MarkDateExecuted(LovePlusLoverSharedStock stock = null)
        {
            if (usesSkipDraft)
            {
                draft.Status = 6;
                return;
            }
            // 5d4864(0) checks slot0 first, then slot1. Slot1's special-event
            // completion notification uses the original appointment spot,
            // after status6. A caller omitting stock performs structural work
            // only, matching a proven absent ItemMaster/category2 boundary.
            if (records[0].IsActive) records[0].Status = 6;
            else if (records[1].IsActive)
            {
                records[1].Status = 6;
                if (stock == null) return;
                for (var ticket = 0; ticket < 30; ticket++)
                    if (LovePlusLoverExtraDateRules.Spot(ticket) == records[1].Spot)
                    {
                        stock.ConsumeEventTicket(ticket);
                        return;
                    }
            }
        }

        public LovePlusLoverAppointmentSnapshot CaptureSnapshot() => new LovePlusLoverAppointmentSnapshot
        { records = records.Select(value => value.Capture()).ToArray(), draft = draft.Capture(),
            draft_kind = DraftKind, draft_committed = DraftCommitted };
        public static LovePlusLoverAppointmentState Restore(LovePlusLoverAppointmentSnapshot snapshot) =>
            Restore(snapshot, usesSkipDraft: false);

        internal static LovePlusLoverAppointmentState Restore(LovePlusLoverAppointmentSnapshot snapshot, bool usesSkipDraft)
        {
            if (snapshot == null) return null; // Legacy absence is unknown, never silently fresh.
            if (snapshot.schema != 1 || snapshot.records?.Length != 4 || snapshot.draft_kind < -1 || snapshot.draft_kind > 3)
                throw new FormatException("Invalid Lover appointment owner.");
            var result = new LovePlusLoverAppointmentState(usesSkipDraft);
            for (var i = 0; i < 4; i++) result.records[i] = LovePlusLoverAppointmentRecord.Restore(snapshot.records[i]);
            result.draft = LovePlusLoverAppointmentRecord.Restore(snapshot.draft, true);
            result.DraftKind = snapshot.draft_kind; result.DraftCommitted = snapshot.draft_committed;
            if (result.DraftCommitted && !result.draft.Date.HasValue)
                throw new FormatException("Committed appointment has no draft context.");
            return result;
        }
        private void RequireDraft()
        {
            if (DraftKind < 0 || DraftKind > 3) throw new InvalidOperationException("No appointment draft is active.");
        }
        private static int RequireSlot(int slot) => slot >= 0 && slot < 4 ? slot : throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
