using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverDiaryContextSnapshot
    {
        public LovePlusPlayerProfileSnapshot profile;
        public int[] abilities;
        //Each original ability axis+24/+25, interleaved; null is unknown.
        public byte[] ability_flags;
        public int girl;
        public LovePlusLoverTransitionSource shared;
        public int? feeling;
        public byte? record_50;
        // Semantic3a86e4 copies; old entries remain null on restore. Raw legacy
        // fields below are retained for compatibility, not filled with pointers.
        public LovePlusPlayerCallingNameArchive calling_names;
        public LovePlusLoverDiaryPlayerType player_type;
        // These original name/type owner bytes are not in older portable saves.
        public byte[] native_name_owner;
        public byte[] native_player_type_owner;
        //ScriptProcess+1c owner+30 is the room style set by original native103.
        //It is independent from Summary.flags+24; missing old values stay unknown.
        public uint? summary_record_30;

        public static LovePlusLoverDiaryContextSnapshot Capture(LovePlusPlayerProfile profile,
            LovePlusProgressionState progression, ScenarioGameState state)
        {
            if (profile == null || progression == null || state == null) throw new ArgumentNullException();
            var lover = progression.LoverMode;
            if (!lover.IsActive) throw new InvalidOperationException("Diary requires an active Lover record.");
            var abilities = new int[4];
            for (var axis = 0; axis < 4; axis++)
                if (!state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var value))
                { abilities = null; break; }
                //3e33ec reads signed16 then uses the summary's bounded setter.
                else abilities[axis] = Math.Max(0, Math.Min(255, (int)unchecked((short)value)));
            var abilityFlags = new byte[8];
            for (var index = 0; index < 8; index++)
                if (!state.TryReadNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(index / 2, index % 2), out var value))
                { abilityFlags = null; break; }
                else if (value > byte.MaxValue) throw new FormatException("Invalid archived ability growth flag.");
                else abilityFlags[index] = (byte)value;
            return new LovePlusLoverDiaryContextSnapshot
            {
                profile = profile.CaptureSnapshot(), abilities = abilities, ability_flags = abilityFlags,
                girl = lover.GirlId, shared = lover.CaptureSnapshot().shared,
                feeling = lover.Feeling, record_50 = lover.RecordByte50,
                calling_names = LovePlusLoverPlayerNameSession.CopyArchive(LovePlusLoverPlayerNameSession.CaptureArchive(state), null),
                player_type = LovePlusLoverDiaryPlayerType.Capture(progression.FriendMode.MailCallbacks),
                summary_record_30 = progression.OpeningProfile.RoomStyle >= 0 ? (uint?)progression.OpeningProfile.RoomStyle : null
            };
        }
    }

    [Serializable]
    public sealed class LovePlusLoverDiarySlotSnapshot
    {
        public byte category;
        public byte grade = 5;
        public ushort event_index = ushort.MaxValue;
        public byte present;
        //Original slot+2 is a manager summary ID. Older portable event_index
        //instead indexed the UI projection's events array; do not conflate them.
        public ushort? archive_summary_index;

        internal LovePlusLoverDiarySlotSnapshot Copy() => (LovePlusLoverDiarySlotSnapshot)MemberwiseClone();
    }

    [Serializable]
    public sealed class LovePlusLoverDiaryEventSnapshot
    {
        public string date;
        public byte subtype;
        public ulong token;
        public uint flags = 1;
        public LovePlusLoverDiaryContextSnapshot context;
        public LovePlusLoverSchedulePlanSnapshot plan;
    }

    [Serializable]
    public sealed class LovePlusLoverDiaryDaySnapshot
    {
        public int schema = 1;
        public string date;
        public bool locked;
        public byte? native_flags; //Original day+0xc; absent older portable history remains unknown.
        public ulong? native_observed_clock; //Day+0x10; actual recording observations only, absent remains unknown.
        public LovePlusLoverDiarySlotSnapshot[] slots;
        public LovePlusLoverDiaryEventSnapshot[] events;
        public LovePlusLoverArchiveSummaryState.Snapshot archive_summaries;
        public LovePlusLoverDateArchive.Snapshot typed_archive;
        public ushort[] archive_summary_indices;
    }

    /// <summary>3aae18/3aa9e4 daily Diary. The four category bytes, not event
    /// flags, decide which ordinary actions4ce32c still needs to settle.</summary>
    public sealed class LovePlusLoverDiaryDay
    {
        private LovePlusLoverDiaryDaySnapshot snapshot;
        private LovePlusLoverArchiveSummaryState.DeferredCapture deferredCapture;
        public DateTime Date => DateTime.ParseExact(snapshot.date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        public int EventCount => snapshot.events.Length;
        public bool Locked => snapshot.locked;
        public void SetLocked(bool value) => snapshot.locked = value;
        internal bool? CalendarCategoriesPresent
        {
            get
            {
                //6ce6c4 -> 4aac9c requires an available native day header and
                //four nonzero category bytes. Legacy absence remains unknown.
                if (!snapshot.native_flags.HasValue) return null;
                if (snapshot.native_flags.Value == 0) return false;
                return snapshot.slots.All(slot => slot.category != 0);
            }
        }
        public byte? NativeFlags => snapshot.native_flags;
        internal void MarkTravelPlan() => snapshot.native_flags = 1; //5a586c
        internal void MarkEventRecording(ulong observedClock)
        { snapshot.native_flags = 1; ObserveRecordingClock(observedClock); } //4b6658→4b6c18/3aa030
        internal void ObserveRecordingClock(ulong observedClock) => snapshot.native_observed_clock = observedClock;
        //3a9538 reads the summary chain HEAD;3a97c8 copies its+10 script
        //clock. Do not use the UI events array, day header or observed clock.
        internal bool TryReadClockAdvanceHead(out ulong? clock)
        {
            clock = null;
            var summaries = snapshot.archive_summaries;
            if (summaries?.head == null) return false;
            var head = summaries.head.Value;
            if (head == LovePlusLoverArchiveSummaryState.None) return true;
            if (head >= LovePlusLoverArchiveSummaryState.Capacity || summaries.entries == null ||
                head >= summaries.entries.Length || summaries.entries[head]?.used == null) return false;
            var entry = summaries.entries[head];
            //The original output was freshly constructed with clock0. An
            //actually unused source does not copy it; unknown used is different.
            if (entry.used == 0) { clock = 0; return true; }
            if (!entry.clock.HasValue) return false;
            clock = entry.clock.Value;
            return true;
        }
        internal void PublishUnindexedEventArchive(LovePlusLoverDateArchive archive) =>
            snapshot.typed_archive = (archive ?? throw new ArgumentNullException(nameof(archive))).CaptureSnapshot();

        public LovePlusLoverDiarySlotSnapshot Slot(int slot) => snapshot.slots[RequireSlot(slot)]?.Copy();
        public bool NeedsSettlement(int slot) => snapshot.slots[RequireSlot(slot)].category <= 1;
        public static LovePlusLoverDiaryDay Create(DateTime date) => new LovePlusLoverDiaryDay
        {
            snapshot = new LovePlusLoverDiaryDaySnapshot
            {
                date = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                native_flags = 0, //3aae18
                slots = Enumerable.Range(0, 4).Select(_ => new LovePlusLoverDiarySlotSnapshot
                    { archive_summary_index = ushort.MaxValue }).ToArray(),
                events = Array.Empty<LovePlusLoverDiaryEventSnapshot>(),
                archive_summaries = LovePlusLoverArchiveSummaryState.CreateNew().CaptureSnapshot(),
                typed_archive = LovePlusLoverDateArchive.CreateNew().CaptureSnapshot(),
                archive_summary_indices = Array.Empty<ushort>()
            }
        };

        // 3aa430 preserves linkage, including a previously recorded event.
        public void RecordOutcome(int slot, byte category, byte grade)
        {
            if (grade > 5) throw new ArgumentOutOfRangeException(nameof(grade));
            var row = snapshot.slots[RequireSlot(slot)];
            row.category = category; row.grade = grade;
        }

        public ushort RecordEvent(DateTime date, byte subtype, ulong token,
            LovePlusLoverDiaryContextSnapshot context, LovePlusLoverSchedulePlanSnapshot plan,
            bool linkSlot = true, bool completed = false)
        {
            // Filtering belongs to4cf754/4ce32c, before3aa24c allocates a record.
            if (token == 0 || DiaryGroup(subtype) == 0) return ushort.MaxValue;
            if (date.Date != Date) throw new ArgumentException("Diary event belongs to a different day.");
            if (context == null || plan == null) throw new ArgumentNullException();
            var entry = new LovePlusLoverDiaryEventSnapshot
            {
                date = date.ToString("O", CultureInfo.InvariantCulture), subtype = subtype,
                token = token, context = Copy(context), plan = Copy(plan)
            };
            ushort? summaryIndex = null;
            LovePlusLoverArchiveSummaryState.CommitResult archiveCommit = null;
            if (TryGetArchiveOwners(out var summaries, out var archive, out var indices))
            {
                //3aa24c catches Begin failures before touching the slot link.
                if (indices.Length >= 18) return ushort.MaxValue;
                var root = archive.BeginRecord();
                if (root == ushort.MaxValue) return ushort.MaxValue;
                var pools = archive.CaptureSnapshot();
                pools.events[root].token = token; //3aa24c→3a4274, the actual root.
                archive = LovePlusLoverDateArchive.FromSnapshot(pools);
                var clock = LovePlusLoverArchiveSummaryState.EncodeClock(date);
                var captured = LovePlusLoverArchiveSummaryState.CreateCaptured(clock, clock,
                    subtype, root, 1u | (completed ? 0x02000000u : 0u), context);
                if (!summaries.TryCommitCaptured(captured, archive, out archiveCommit))
                {
                    PublishUnindexedEventArchive(archive);
                    var failedSlot = LovePlusLoverScheduleDirectory.SlotAt(date);
                    if (linkSlot && failedSlot < 4) SetEventLink(failedSlot, ushort.MaxValue, ushort.MaxValue);
                    return ushort.MaxValue;
                }
                summaryIndex = archiveCommit.Index;
            }
            else if (snapshot.events.Length >= 18) return ushort.MaxValue;
            var index = AppendProjection(entry);
            if (archiveCommit != null) PublishArchiveCommit(archiveCommit);
            var slot = LovePlusLoverScheduleDirectory.SlotAt(date);
            if (linkSlot && slot >= 0 && slot < 4)
            {
                SetEventLink(slot, summaryIndex, index);
            }
            return summaryIndex ?? index; // Actual manager ID when known; legacy UI index otherwise.
        }

        // 3aa904 invalidates only the linked event's bit0, retaining its index
        // in the daily event list. It must not delete or renumber older entries.
        public void ClearSlot(int slot)
        {
            var row = snapshot.slots[RequireSlot(slot)];
            if (row.event_index != ushort.MaxValue) snapshot.events[row.event_index].flags &= ~1u;
            if (row.archive_summary_index.HasValue && row.archive_summary_index != ushort.MaxValue &&
                LovePlusLoverArchiveSummaryState.TryRestore(snapshot.archive_summaries, out var summaries))
            {
                summaries.ClearResultFlag0(row.archive_summary_index.Value);
                snapshot.archive_summaries = summaries.CaptureSnapshot();
            }
            snapshot.slots[slot] = new LovePlusLoverDiarySlotSnapshot
            { archive_summary_index = row.archive_summary_index.HasValue ? (ushort?)ushort.MaxValue : null };
        }

        public bool TryGetArchiveOwners(out LovePlusLoverArchiveSummaryState summaries,
            out LovePlusLoverDateArchive archive, out ushort[] indices)
        {
            archive = null; indices = null;
            if (!LovePlusLoverArchiveSummaryState.TryRestore(snapshot.archive_summaries, out summaries) ||
                !HasCompleteTypedArchive(snapshot.typed_archive) || snapshot.archive_summary_indices == null) return false;
            archive = LovePlusLoverDateArchive.FromSnapshot(snapshot.typed_archive);
            indices = (ushort[])snapshot.archive_summary_indices.Clone();
            return true;
        }

        /// <summary>3aa040→3aa170 publication for an actual completed Date capture.
        /// The supplied typed archive is the modified copy from this day's transaction.</summary>
        public bool TryCommitCapturedSummary(LovePlusLoverArchiveSummaryState.Entry captured,
            LovePlusLoverDateArchive archive, out ushort index)
        {
            index = ushort.MaxValue;
            if (!TryGetArchiveOwners(out var summaries, out _, out var indices)) return false;
            if (indices.Length >= 18) throw new InvalidOperationException("Original daily Diary summary list is full.");
            if (!summaries.TryCommitCaptured(captured, archive, out var commit)) return false;
            PublishArchiveCommit(commit); index = commit.Index; return true;
        }

        internal LovePlusLoverArchiveSummaryState.DeferredCapture BeginDeferredCapture(ushort index)
        {
            if (deferredCapture?.IsOpen == true)
                throw new InvalidOperationException("This daily Diary already has a pending deferred capture.");
            if (!TryGetArchiveOwners(out var summaries, out var archive, out var indices))
                throw new NotSupportedException("Deferred Diary capture requires its actual daily archive owners.");
            //3aa520 keeps the original <18 guard even though it replaces an ID.
            if (indices.Length >= 18 || index == ushort.MaxValue || !indices.Contains(index))
                throw new InvalidOperationException("The selected daily Diary record cannot begin a deferred capture.");
            return deferredCapture = summaries.BeginDeferredCapture(index, archive);
        }

        internal void CommitDeferredCapture(LovePlusLoverArchiveSummaryState.DeferredCapture capture)
        {
            if (capture == null || !ReferenceEquals(capture, deferredCapture))
                throw new InvalidOperationException("The pending capture belongs to another daily Diary owner.");
            var commit = capture.Complete();
            //No new Day index, projection or RTM slot link is created by3aa6b0.
            snapshot.archive_summaries = commit.Summaries.CaptureSnapshot();
            snapshot.typed_archive = commit.Archive.CaptureSnapshot();
            deferredCapture = null;
        }

        //4b60e4 publishes the actual completed ordinary scene, then links that
        //manager summary to the real RTM slot. The legacy events array remains
        //a UI projection; its index is never the manager's summary ID.
        public void CommitExecutedEvent(DateTime clock, ulong token, byte subtype, LovePlusLoverDiaryContextSnapshot context,
            LovePlusLoverArchiveSummaryState.Entry captured, LovePlusLoverDateArchive archive, LovePlusLoverSchedulePlanSnapshot plan)
        {
            if (clock.Date != Date || token == 0 || context == null || DiaryGroup(subtype) == 0 || plan == null ||
                captured != null && (captured.subtype != subtype || captured.flags != 0x02000000u))
                throw new ArgumentException("An actual completed ordinary scene and its RTM slot are required.");
            var completedPlan = LovePlusLoverSchedulePlanState.Restore(plan);
            var id = ushort.MaxValue;
            var index = ushort.MaxValue;
            if (captured != null && TryCommitCapturedSummary(captured, archive, out id))
                index = AppendProjection(new LovePlusLoverDiaryEventSnapshot
                {
                    date = clock.ToString("O", CultureInfo.InvariantCulture), subtype = subtype,
                    token = token, flags = 0, context = Copy(context), plan = completedPlan.CaptureSnapshot()
                });
            else PublishUnindexedEventArchive(archive);
            //4b60e4 uses Event.date, not the active plan slot. A failed
            //publication still writes category/grade and FFFF/present0.
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            if (slot < 4)
            {
                var outcome = completedPlan.Record(slot);
                RecordOutcome(slot, outcome.Category, outcome.Grade);
                SetEventLink(slot, id, index);
            }
        }

        private ushort AppendProjection(LovePlusLoverDiaryEventSnapshot entry)
        {
            //The legacy UI array is not the native index list or its capacity.
            if (snapshot.events.Length >= 18) return ushort.MaxValue;
            var index = checked((ushort)snapshot.events.Length);
            snapshot.events = snapshot.events.Concat(new[] { entry }).ToArray();
            return index;
        }

        private void SetEventLink(int slot, ushort? summary, ushort projection)
        {
            var row = snapshot.slots[RequireSlot(slot)];
            row.archive_summary_index = summary;
            row.event_index = projection;
            var present = summary.HasValue ? summary.Value != ushort.MaxValue : projection != ushort.MaxValue;
            row.present = (byte)(present ? 1 : 0);
        }

        private void PublishArchiveCommit(LovePlusLoverArchiveSummaryState.CommitResult commit)
        {
            var summaries = commit.Summaries.CaptureSnapshot();
            var archive = commit.Archive.CaptureSnapshot();
            var indices = snapshot.archive_summary_indices.Concat(new[] { commit.Index }).ToArray();
            snapshot.archive_summaries = summaries; snapshot.typed_archive = archive;
            snapshot.archive_summary_indices = indices;
        }

        public LovePlusLoverDiaryDaySnapshot CaptureSnapshot() => Copy(snapshot);
        internal LovePlusLoverDiaryDay Clone() => new LovePlusLoverDiaryDay { snapshot = Copy(snapshot) };
        // Archive pools contain over a thousand records per day. Clone the typed
        // data directly while keeping the save independent from subsequent play.
        private static LovePlusLoverDiaryDaySnapshot Copy(LovePlusLoverDiaryDaySnapshot source)
        {
            var slots = new LovePlusLoverDiarySlotSnapshot[source.slots.Length];
            for (var i = 0; i < slots.Length; i++) slots[i] = source.slots[i].Copy();
            var events = source.events.Length == 0
                ? Array.Empty<LovePlusLoverDiaryEventSnapshot>()
                : new LovePlusLoverDiaryEventSnapshot[source.events.Length];
            for (var i = 0; i < events.Length; i++)
            {
                var entry = source.events[i];
                events[i] = new LovePlusLoverDiaryEventSnapshot
                {
                    date = entry.date, subtype = entry.subtype, token = entry.token, flags = entry.flags,
                    context = Copy(entry.context), plan = Copy(entry.plan)
                };
            }
            return new LovePlusLoverDiaryDaySnapshot
            {
                schema = source.schema,
                date = source.date,
                locked = source.locked,
                native_flags = source.native_flags,
                native_observed_clock = source.native_observed_clock,
                slots = slots,
                events = events,
                archive_summaries = source.archive_summaries == null ? null : LovePlusLoverArchiveSummaryState.Clone(source.archive_summaries),
                typed_archive = source.typed_archive == null ? null : LovePlusLoverDateArchive.Clone(source.typed_archive),
                archive_summary_indices = (ushort[])source.archive_summary_indices?.Clone()
            };
        }

        public static LovePlusLoverDiaryDay Restore(LovePlusLoverDiaryDaySnapshot value)
        {
            if (value == null) return null;
            if (value.schema != 1 || value.slots?.Length != 4 || value.events == null || value.events.Length > 18 ||
                !DateTime.TryParseExact(value.date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                throw new FormatException("Invalid daily Diary.");
            foreach (var slot in value.slots)
                if (slot == null || slot.grade > 5 || slot.present > 1 ||
                    slot.event_index != ushort.MaxValue && slot.event_index >= value.events.Length ||
                    slot.present != 0 && slot.event_index == ushort.MaxValue &&
                        (!slot.archive_summary_index.HasValue || slot.archive_summary_index == ushort.MaxValue))
                    throw new FormatException("Invalid Diary slot linkage.");
            foreach (var entry in value.events)
                if (entry == null || entry.context == null || entry.plan == null || entry.token == 0 ||
                    DiaryGroup(entry.subtype) == 0 || (entry.flags & ~3u) != 0 ||
                    !DateTime.TryParseExact(entry.date, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) || time.Date != day)
                    throw new FormatException("Invalid Diary event.");
            foreach (var entry in value.events) ValidateContext(entry.context);
            LovePlusLoverArchiveSummaryState.ValidateSavedShape(value.archive_summaries);
            // Validate complete known owners without manufacturing absent/partial
            // ones. All raw nullable snapshots are preserved by Copy below.
            var hasSummaries = LovePlusLoverArchiveSummaryState.TryRestore(value.archive_summaries, out var summaries);
            if (HasCompleteTypedArchive(value.typed_archive)) LovePlusLoverDateArchive.ValidateSnapshot(value.typed_archive);
            if (value.archive_summary_indices != null && (value.archive_summary_indices.Length > 18 ||
                value.archive_summary_indices.Any(index => index >= 20 || hasSummaries && summaries.Get(index) == null)))
                throw new FormatException("Invalid daily Diary summary index list.");
            foreach (var slot in value.slots)
                if (slot.archive_summary_index.HasValue && slot.archive_summary_index != ushort.MaxValue &&
                    (slot.archive_summary_index >= 20 || hasSummaries && summaries.Get(slot.archive_summary_index.Value) == null))
                    throw new FormatException("Invalid Diary native summary linkage.");
            return new LovePlusLoverDiaryDay { snapshot = Copy(value) };
        }

        internal static void ValidateContext(LovePlusLoverDiaryContextSnapshot context)
        {
            if (context != null)
            {
                if (context.abilities != null && context.abilities.Length != 4 ||
                    context.ability_flags != null && context.ability_flags.Length != 8)
                    throw new FormatException("Invalid Diary ability copy.");
                context.player_type?.Validate();
                var names = context.calling_names;
                if (names != null && (names.codes != null && names.codes.Length != 5 || names.kind > 4 ||
                    names.partial_codes != null && names.partial_codes.Length != 5 ||
                    names.partial_daily != null && names.partial_daily.Length != 5 ||
                    names.daily != null && (names.daily.Length != 5 || names.daily[2] > names.daily[3] ||
                        names.daily[0] < names.daily[2] || names.daily[0] > names.daily[3])))
                    throw new FormatException("Invalid Diary calling-name copy.");
            }
        }

        private static bool HasCompleteTypedArchive(LovePlusLoverDateArchive.Snapshot value)
        {
            if (value == null) return false;
            if (value.events != null && value.events.Length != 192 || value.words != null && value.words.Length != 1024 ||
                value.descriptors != null && value.descriptors.Length != 32 ||
                value.descriptors != null && value.descriptors.Any(entry => entry?.semantic != null && entry.semantic.Length != 42))
                throw new FormatException("Invalid daily typed archive pool shape.");
            var complete = value.events != null && value.events.All(entry => entry != null) &&
                value.words != null && value.words.All(entry => entry != null) &&
                value.descriptors != null && value.descriptors.All(entry => entry?.semantic?.Length == 42) &&
                value.event_cursor != null && value.word_cursor != null;
            if (!complete) throw new FormatException("Incomplete present daily typed archive owner.");
            return true;
        }

        public static int DiaryGroup(byte subtype) => DiaryGroups[subtype];
        // Original3a808c, table7a3cd5. Generated by the native fixture tool.
        private static readonly byte[] DiaryGroups =
        {
            0, 8, 8, 0, 0, 5, 1, 5, 2, 3, 5, 5, 5, 5, 5, 5,
            5, 5, 5, 5, 5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            10, 0, 0, 0, 0, 4, 4, 4, 4, 0, 5, 0, 0, 0, 0, 0,
            9, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        };
        private static int RequireSlot(int slot) => slot >= 0 && slot < 4 ? slot : throw new ArgumentOutOfRangeException(nameof(slot));
        internal static LovePlusLoverDiaryContextSnapshot Copy(LovePlusLoverDiaryContextSnapshot value)
        {
            if (value == null) return null;
            return new LovePlusLoverDiaryContextSnapshot
            {
                profile = CopyProfile(value.profile),
                abilities = (int[])value.abilities?.Clone(),
                ability_flags = (byte[])value.ability_flags?.Clone(),
                girl = value.girl,
                shared = CopyTransitionSource(value.shared),
                feeling = value.feeling,
                record_50 = value.record_50,
                calling_names = CopyCallingNames(value.calling_names),
                player_type = CopyPlayerType(value.player_type),
                native_name_owner = (byte[])value.native_name_owner?.Clone(),
                native_player_type_owner = (byte[])value.native_player_type_owner?.Clone(),
                summary_record_30 = value.summary_record_30
            };
        }
        internal static LovePlusLoverSchedulePlanSnapshot Copy(LovePlusLoverSchedulePlanSnapshot value)
        {
            if (value == null) return null;
            LovePlusLoverSchedulePlanSlotSnapshot[] slots = null;
            if (value.slots != null)
            {
                slots = new LovePlusLoverSchedulePlanSlotSnapshot[value.slots.Length];
                for (var i = 0; i < slots.Length; i++)
                {
                    var s = value.slots[i];
                    if (s == null) continue;
                    slots[i] = new LovePlusLoverSchedulePlanSlotSnapshot
                    {
                        category = s.category, variant = s.variant, extra = s.extra, grade = s.grade,
                        action_lock = s.action_lock, external_lock = s.external_lock, event_processed = s.event_processed,
                        event_state = s.event_state == null ? null : new LovePlusLoverSchedulePlanEventSnapshot
                        {
                            type = s.event_state.type, subtype = s.event_state.subtype, token = s.event_state.token
                        }
                    };
                }
            }
            return new LovePlusLoverSchedulePlanSnapshot
            {
                schema = value.schema,
                active_slot = value.active_slot,
                slots = slots
            };
        }
        private static LovePlusPlayerProfileSnapshot CopyProfile(LovePlusPlayerProfileSnapshot p) => p == null ? null :
            new LovePlusPlayerProfileSnapshot
            {
                family_name = p.family_name, given_name = p.given_name,
                family_name_reading = p.family_name_reading, given_name_reading = p.given_name_reading,
                family_name_reading_code = p.family_name_reading_code, given_name_reading_code = p.given_name_reading_code,
                handle_name = p.handle_name, birth_month = p.birth_month, birth_day = p.birth_day,
                blood_type = p.blood_type, birthplace = p.birthplace
            };
        private static LovePlusLoverTransitionSource CopyTransitionSource(LovePlusLoverTransitionSource s) => s == null ? null :
            new LovePlusLoverTransitionSource
            {
                character_type = s.character_type, axis_1c = s.axis_1c, axis_28 = s.axis_28,
                change_byte = s.change_byte, pending_type = s.pending_type, byte_40 = s.byte_40, byte_50 = s.byte_50,
                native_personality = s.native_personality == null ? null : new LovePlusNativePersonalityState
                {
                    first = s.native_personality.first, previous_first = s.native_personality.previous_first,
                    first_lower = s.native_personality.first_lower, first_upper = s.native_personality.first_upper,
                    second = s.native_personality.second, previous_second = s.native_personality.previous_second,
                    second_lower = s.native_personality.second_lower, second_upper = s.native_personality.second_upper,
                    kind = s.native_personality.kind, pending = s.native_personality.pending,
                    girl = s.native_personality.girl, change = s.native_personality.change
                }
            };
        private static LovePlusPlayerCallingNameArchive CopyCallingNames(LovePlusPlayerCallingNameArchive c) => c == null ? null :
            new LovePlusPlayerCallingNameArchive
            {
                codes = (uint[])c.codes?.Clone(), kind = c.kind, daily = (byte[])c.daily?.Clone(),
                partial_codes = (uint?[])c.partial_codes?.Clone(), partial_daily = (byte?[])c.partial_daily?.Clone(),
                custom_24 = c.custom_24, custom_28 = c.custom_28, custom_2c = c.custom_2c, custom_2d = c.custom_2d
            };
        private static LovePlusLoverDiaryPlayerType CopyPlayerType(LovePlusLoverDiaryPlayerType t) => t == null ? null :
            new LovePlusLoverDiaryPlayerType
            {
                first = t.first, second = t.second, previous_first = t.previous_first,
                previous_second = t.previous_second, kind = t.kind, change = t.change
            };
        internal static T Copy<T>(T value) => value is null ? default : JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));
    }

    /// <summary>Separate original49bde8 current daily owner and retained monthly
    /// records. A reset of the live day never deletes an archived same-date day.</summary>
    public sealed class LovePlusLoverDiaryArchive
    {
        private readonly SortedDictionary<DateTime, LovePlusLoverDiaryDay> days = new SortedDictionary<DateTime, LovePlusLoverDiaryDay>();
        public LovePlusLoverDiaryDay Current { get; private set; }
        internal bool? CalendarCategoriesPresent(DateTime date)
        {
            var day = Current?.Date == date.Date ? Current : days.TryGetValue(date.Date, out var found) ? found : null;
            return day?.CalendarCategoriesPresent;
        }
        public void BeginCurrentDay(DateTime date) => Current = LovePlusLoverDiaryDay.Create(date);
        public LovePlusLoverDiaryDay RequireCurrent(DateTime date)
        {
            if (Current == null || Current.Date != date.Date)
                throw new NotSupportedException("The separate current daily Diary owner is unavailable.");
            return Current;
        }
        public void ArchiveCurrentDay()
        {
            if (Current == null) throw new NotSupportedException("Current daily Diary is unavailable.");
            //4cfd0c→3a3220→3aa77c copies/replaces this day's monthly entry.
            days[Current.Date] = Current.Clone();
        }
        public bool IsDayLocked(DateTime date)
        {
            if (Current?.Date == date.Date) return Current.Locked;
            return days.TryGetValue(date.Date, out var found) && found.Locked;
        }
        public bool ToggleDayLock(DateTime date)
        {
            if (Current?.Date == date.Date)
            {
                Current.SetLocked(!Current.Locked);
                if (days.TryGetValue(date.Date, out var archivedSame))
                {
                    var copy = archivedSame.Clone();
                    copy.SetLocked(Current.Locked);
                    days[date.Date] = copy;
                }
                return Current.Locked;
            }
            if (days.TryGetValue(date.Date, out var found))
            {
                var copy = found.Clone();
                copy.SetLocked(!found.Locked);
                days[date.Date] = copy;
                return copy.Locked;
            }
            return false;
        }
        //4d0284 phases1/3 after an explicitly accepted Profile+62 clock sync.
        //The caller supplies the actual monthly archive cursor. This is not
        //ordinary RTC rollback and does not reset the independent live Diary.
        //Locked diary days remain protected from month reset.
        public void ResetMonthForExplicitSynchronization(DateTime cursor, DateTime target)
        {
            cursor = cursor.Date;
            target = target.Date;
            if (target < new DateTime(2000, 1, 2) || cursor < target)
                throw new ArgumentOutOfRangeException(nameof(target));
            if (cursor.Year == target.Year && cursor.Month == target.Month)
            {
                //3aa9e4→3aa030→3a3220 replaces target+1..cursor inclusive.
                //The target day, locked days, and entries beyond the cursor are retained.
                for (var date = target.AddDays(1); date <= cursor; date = date.AddDays(1))
                    if (!days.TryGetValue(date, out var existing) || !existing.Locked)
                        days[date] = LovePlusLoverDiaryDay.Create(date);
            }
            else
            {
                //3a33c4 clears unlocked monthly slots, including entries later
                //than the cursor day. Locked days remain protected.
                foreach (var date in days.Keys.Where(date => date.Year == cursor.Year && date.Month == cursor.Month).ToArray())
                    if (!days[date].Locked)
                        days.Remove(date);
            }
        }
        //3a3220 writes the monthly owner independently from49bde8's live day.
        public void ReplaceArchivedDay(LovePlusLoverDiaryDay day)
        {
            if (day == null) throw new ArgumentNullException(nameof(day));
            days[day.Date] = day.Clone();
        }
        public LovePlusLoverDiaryDay GetOrCreate(DateTime date)
        {
            if (Current?.Date == date.Date) return Current;
            if (days.TryGetValue(date.Date, out var existing))
            {
                // Copy-on-write so mutating the returned archived day never alters
                // another LovePlusLoverDiaryArchive clone sharing historical entries.
                var mutable = existing.Clone();
                days[date.Date] = mutable;
                return mutable;
            }
            var day = LovePlusLoverDiaryDay.Create(date);
            days.Add(date.Date, day);
            return day;
        }
        public LovePlusLoverDiaryDaySnapshot FindDay(DateTime date) => Current?.Date == date.Date
            ? Current.CaptureSnapshot() : FindArchivedDay(date);
        public LovePlusLoverDiaryDaySnapshot FindArchivedDay(DateTime date) =>
            days.TryGetValue(date.Date, out var day) ? day.CaptureSnapshot() : null;
        //Existing calendar consumers see the current record over the archived
        //one. Save/transaction code must retain both owners separately.
        public LovePlusLoverDiaryDaySnapshot[] CaptureSnapshot()
        {
            var visible = new SortedDictionary<DateTime, LovePlusLoverDiaryDay>(days);
            if (Current != null) visible[Current.Date] = Current;
            return visible.Values.Select(day => day.CaptureSnapshot()).ToArray();
        }
        public LovePlusLoverDiaryDaySnapshot[] CaptureArchivedSnapshot() => days.Values.Select(day => day.CaptureSnapshot()).ToArray();
        public LovePlusLoverDiaryDaySnapshot CaptureCurrentSnapshot() => Current?.CaptureSnapshot();
        public LovePlusLoverDiaryArchive Copy()
        {
            var result = new LovePlusLoverDiaryArchive();
            foreach (var pair in days) result.days.Add(pair.Key, pair.Value);
            result.Current = Current?.Clone();
            return result;
        }
        public static LovePlusLoverDiaryArchive Restore(LovePlusLoverDiaryDaySnapshot[] snapshot,
            LovePlusLoverDiaryDaySnapshot current = null)
        {
            if (snapshot == null)
            {
                if (current != null) throw new FormatException("Current Diary has no archive owner.");
                return null;
            }
            var result = new LovePlusLoverDiaryArchive();
            foreach (var value in snapshot)
            {
                var day = LovePlusLoverDiaryDay.Restore(value) ?? throw new FormatException("Missing Diary day.");
                if (result.days.ContainsKey(day.Date)) throw new FormatException("Duplicate Diary day.");
                result.days.Add(day.Date, day);
            }
            result.Current = LovePlusLoverDiaryDay.Restore(current);
            return result;
        }
        public static LovePlusLoverDiaryArchive RestoreSaved(LovePlusLoverDiaryDaySnapshot[] snapshot,
            LovePlusLoverDiaryDaySnapshot current, bool separated, LovePlusLoverDaySnapshot day)
        {
            if (!separated && current != null) throw new FormatException("Unversioned current Diary owner.");
            var result = Restore(snapshot, current);
            if (result == null || day == null) return result;
            var date = DateTime.ParseExact(day.date, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!separated && result.days.TryGetValue(date, out var legacyCurrent))
            {
                //The old implementation rejected cross-day backward clocks;
                //its matching current-date entry therefore was the live owner.
                result.Current = legacyCurrent;
                result.days.Remove(date);
            }
            if (result.Current != null && result.Current.Date != date)
                throw new FormatException("Current Diary and Action owners disagree.");
            //A missing legacy current record stays unknown, never fabricated.
            return result;
        }
    }
}
