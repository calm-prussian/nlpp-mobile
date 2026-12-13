using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>One daily Diary's3a90c8 manager:20 summaries and its date chain.
    /// The typed pools belong to the same day, not to a global Date history.</summary>
    public sealed class LovePlusLoverArchiveSummaryState
    {
        public const ushort None = ushort.MaxValue;
        public const int Capacity = 20;

        [Serializable]
        public sealed class Entry
        {
            // Nullable fields preserve partial saved records. A missing field
            // must not become the original constructor's known zero.
            public byte? used, locked, prefetch, subtype;
            public ulong? clock, observed_clock;
            public ushort? root, previous, next;
            public uint? flags;
            public uint? record_2c, record_30;
            public LovePlusLoverDiaryContextSnapshot context;
        }

        [Serializable]
        public sealed class Snapshot
        {
            public int? schema;
            public int? count;
            //Manager+18 is copied by3a983c; no implemented query consumes it.
            //Keep a missing historical value independent from the known chain.
            public uint? record_18;
            public ushort? head;
            public Entry[] entries;
        }

        public sealed class CommitResult
        {
            public LovePlusLoverArchiveSummaryState Summaries { get; internal set; }
            public LovePlusLoverDateArchive Archive { get; internal set; }
            public ushort Index { get; internal set; }
            public ushort RecycledIndex { get; internal set; } = None;
            public bool ReclaimedTypedRecord { get; internal set; }
        }

        /// <summary>3aa520 pending replacement. Its private pools may be written
        /// by the actual process; nothing is published until that root ends.</summary>
        public sealed class DeferredCapture : IDisposable
        {
            private readonly Snapshot summaries;
            private readonly Entry pending;
            private readonly ushort index;
            private readonly bool reclaimed;
            private bool closed;
            internal bool IsOpen => !closed;
            public LovePlusLoverDateArchive Archive { get; }
            public Entry Summary => !closed ? Copy(pending) :
                throw new ObjectDisposedException(nameof(DeferredCapture));

            internal DeferredCapture(Snapshot summaries, Entry pending, ushort index,
                LovePlusLoverDateArchive archive, bool reclaimed)
            {
                this.summaries = summaries; this.pending = pending; this.index = index;
                Archive = archive; this.reclaimed = reclaimed;
            }

            //3a88f8 then3aa6b0: set completed, clear bit0 only when unlocked,
            //and copy to the same manager index without sorting or appending.
            internal CommitResult Complete()
            {
                if (closed) throw new ObjectDisposedException(nameof(DeferredCapture));
                var result = Clone(summaries);
                var replacement = Copy(pending);
                replacement.flags |= 0x02000000u;
                if (replacement.locked == 0) replacement.flags &= ~1u;
                result.entries[index] = replacement;
                var pools = LovePlusLoverDateArchive.FromSnapshot(Archive.CaptureSnapshot());
                closed = true;
                return new CommitResult { Summaries = new LovePlusLoverArchiveSummaryState(result),
                    Archive = pools, Index = index, ReclaimedTypedRecord = reclaimed };
            }

            public void Dispose() => closed = true;
        }

        private readonly Snapshot state;
        private LovePlusLoverArchiveSummaryState(Snapshot value) { state = value; }
        public int Count => state.count.Value;

        public static LovePlusLoverArchiveSummaryState CreateNew() => new LovePlusLoverArchiveSummaryState(new Snapshot
        {
            schema = 1, count = 0, record_18 = 0, head = None,
            entries = Enumerable.Range(0, Capacity).Select(_ => Empty()).ToArray()
        });

        private static Entry Empty() => new Entry
        {
            used = 0, locked = 0, prefetch = 0, subtype = 0, clock = 0, observed_clock = 0,
            root = None, previous = None, next = None, flags = 0, record_2c = 0, record_30 = 3
        };

        /// <summary>4b7ae4/3aa24c: actual new capture has a known prefetch0.
        /// The caller supplies both observed original clocks and the same-day root.</summary>
        public static Entry CreateCaptured(ulong clock, ulong observedClock, byte subtype,
            ushort root, uint flags, LovePlusLoverDiaryContextSnapshot context)
        {
            if (root >= 192 || subtype >= 0x31) throw new ArgumentOutOfRangeException();
            if (context == null) throw new ArgumentNullException(nameof(context));
            var entry = Empty();
            entry.clock = clock; entry.observed_clock = observedClock; entry.subtype = subtype;
            entry.root = root; entry.flags = flags; entry.context = LovePlusLoverDiaryDay.Copy(context);
            entry.record_30 = context.summary_record_30;
            return entry;
        }

        public Snapshot CaptureSnapshot() => Clone(state);
        public Entry Get(ushort index) => index < Capacity && state.entries[index].used != 0 ? Copy(state.entries[index]) : null;
        public IReadOnlyList<ushort> OrderedIndices()
        {
            var result = new List<ushort>();
            for (var index = state.head.Value; index != None; index = state.entries[index].next.Value) result.Add(index);
            return result.AsReadOnly();
        }

        internal DeferredCapture BeginDeferredCapture(ushort index, LovePlusLoverDateArchive archive)
        {
            var pending = Get(index) ?? throw new ArgumentOutOfRangeException(nameof(index));
            if (archive == null) throw new ArgumentNullException(nameof(archive));
            var pools = archive.CaptureSnapshot();
            var root = pending.root.Value;
            //3a42b0(mode0) selects only a root whose ordinal is0. A rejected
            //selection retains the previous cursors; deletion has its own gate.
            if (root < 192 && pools.events[root].ordinal == 0)
            {
                pools.event_cursor.previous = None; pools.event_cursor.current = root;
                pools.event_cursor.enabled = 0;
                var word = pools.events[root].word;
                if (word < 1024 && pools.words[word].sequence == 0)
                {
                    pools.word_cursor.previous = None; pools.word_cursor.current = word;
                    pools.word_cursor.enabled = 0;
                }
            }
            var reclaimed = RemoveTypedRecord(pools, root);
            var working = LovePlusLoverDateArchive.FromSnapshot(pools);
            var nextRoot = working.BeginRecord();
            if (nextRoot == None) throw new InvalidOperationException("Deferred Diary capture has no free typed root.");
            pending.root = nextRoot;
            return new DeferredCapture(Clone(state), pending, index, working, reclaimed);
        }

        public static void ValidateSavedShape(Snapshot value)
        {
            if (value == null) return;
            if (value.schema.HasValue && value.schema != 1 || value.count.HasValue && (value.count < 0 || value.count > Capacity) ||
                value.head.HasValue && value.head != None && value.head >= Capacity ||
                value.entries != null && value.entries.Length != Capacity)
                throw new FormatException("Invalid daily archive summary owner.");
            if (value.entries == null) return;
            foreach (var entry in value.entries)
            {
                if (entry == null) continue;
                if (entry.root.HasValue && entry.root != None && entry.root >= 192 ||
                    entry.previous.HasValue && entry.previous != None && entry.previous >= Capacity ||
                    entry.next.HasValue && entry.next != None && entry.next >= Capacity ||
                    entry.subtype.HasValue && entry.subtype >= 0x31)
                    throw new FormatException("Invalid daily archive summary record.");
                LovePlusLoverDiaryDay.ValidateContext(entry.context);
            }
        }

        public static bool TryRestore(Snapshot value, out LovePlusLoverArchiveSummaryState result)
        {
            result = null;
            ValidateSavedShape(value);
            if (value == null || value.schema != 1 || !value.count.HasValue || !value.head.HasValue || value.entries == null ||
                value.entries.Any(entry => !Complete(entry))) return false;
            var visited = new HashSet<ushort>();
            var previous = None;
            long? clock = null;
            for (var index = value.head.Value; index != None; index = value.entries[index].next.Value)
            {
                if (!visited.Add(index) || value.entries[index].used == 0 || value.entries[index].previous != previous)
                    throw new FormatException("Invalid daily archive summary date chain.");
                var current = unchecked((long)value.entries[index].clock.Value);
                if (clock.HasValue && clock > current) throw new FormatException("Unordered archive summary date chain.");
                clock = current; previous = index;
            }
            if (visited.Count != value.count || value.entries.Count(entry => entry.used != 0) != value.count)
                throw new FormatException("Archive summary count and chain disagree.");
            result = new LovePlusLoverArchiveSummaryState(Clone(value));
            return true;
        }

        private static bool Complete(Entry entry) => entry != null && entry.used.HasValue && entry.locked.HasValue &&
            entry.prefetch.HasValue && entry.subtype.HasValue && entry.clock.HasValue && entry.observed_clock.HasValue &&
            entry.root.HasValue && entry.previous.HasValue && entry.next.HasValue && entry.flags.HasValue;

        /// <summary>3a955c. Both owners are copied before sorting/reclamation;
        /// the caller publishes the returned owners together in its Diary transaction.</summary>
        public bool TryCommitCaptured(Entry captured, LovePlusLoverDateArchive archive, out CommitResult result)
        {
            result = null;
            if (!Complete(captured) || captured.used != 0 || captured.locked != 0 || captured.prefetch != 0 ||
                captured.previous != None || captured.next != None || captured.root >= 192 || captured.context == null)
                throw new ArgumentException("A complete original fresh archive capture is required.", nameof(captured));
            if (archive == null) throw new ArgumentNullException(nameof(archive));
            ValidateSavedShape(new Snapshot { entries = Enumerable.Range(0, Capacity).Select(_ => captured).ToArray() });
            var next = new LovePlusLoverArchiveSummaryState(Clone(state));
            var pools = archive.CaptureSnapshot();
            if (pools.events[captured.root.Value].used == 0 || pools.events[captured.root.Value].ordinal != 0)
                throw new InvalidOperationException("Summary root is not an actual same-day archive record.");
            var recycled = None;
            var reclaimed = false;
            if (next.Count == Capacity)
            {
                foreach (var candidate in next.OrderedIndices())
                    if (next.state.entries[candidate].locked == 0) { recycled = candidate; break; }
                if (recycled == None) return false;
                var old = next.state.entries[recycled];
                if (old.root == captured.root) throw new InvalidOperationException("Cannot recycle the new capture's own root.");
                if (old.previous == None) next.state.head = old.next;
                else next.state.entries[old.previous.Value].next = old.next;
                if (old.next != None) next.state.entries[old.next.Value].previous = old.previous;
                reclaimed = RemoveTypedRecord(pools, old.root.Value);
                old.used = 0; old.locked = 0; old.clock = 0; old.observed_clock = 0; old.root = None;
                old.subtype = 0; old.flags = 0; old.previous = None; old.next = None;
                next.state.count--;
            }
            var free = Array.FindIndex(next.state.entries, entry => entry.used == 0);
            if (free < 0) return false;
            var previous = None;
            var following = next.state.head.Value;
            var incomingClock = unchecked((long)captured.clock.Value);
            while (following != None && unchecked((long)next.state.entries[following].clock.Value) < incomingClock)
            { previous = following; following = next.state.entries[following].next.Value; }
            var added = Copy(captured); added.used = 1; added.previous = previous; added.next = following;
            var id = checked((ushort)free);
            next.state.entries[id] = added;
            if (previous == None) next.state.head = id;
            else next.state.entries[previous].next = id;
            if (following != None) next.state.entries[following].previous = id;
            next.state.count++;
            result = new CommitResult { Summaries = next, Archive = LovePlusLoverDateArchive.FromSnapshot(pools),
                Index = id, RecycledIndex = recycled, ReclaimedTypedRecord = reclaimed };
            return true;
        }

        //3aa904→3a89c0 affects only the real linked summary, and only unlocked records.
        public void ClearResultFlag0(ushort index)
        {
            if (index >= Capacity || state.entries[index].used == 0) throw new ArgumentOutOfRangeException(nameof(index));
            if (state.entries[index].locked == 0) state.entries[index].flags &= ~1u;
        }

        private static bool RemoveTypedRecord(LovePlusLoverDateArchive.Snapshot pools, ushort first)
        {
            //3a48b4's guard is the CURRENT event ordinal, not the removed root.
            var cursor = pools.event_cursor;
            if (first == None || first >= 192 || cursor.enabled != 0 || cursor.current == None ||
                pools.events[cursor.current].ordinal != 0) return false;
            var indices = new List<ushort>(); var visited = new HashSet<ushort>();
            for (var index = first; index != None; index = pools.events[index].next)
            {
                if (index >= 192 || !visited.Add(index)) throw new FormatException("Corrupt reclaimed event chain.");
                indices.Add(index);
            }
            foreach (var index in indices)
            {
                var entry = pools.events[index];
                if (entry.descriptor < 32 && pools.descriptors[entry.descriptor].references != 0)
                    pools.descriptors[entry.descriptor].references--;
                if (entry.word != None)
                {
                    if (entry.word >= 1024) throw new FormatException("Corrupt reclaimed word root.");
                    //3a3ca4 refuses a nonzero sequence at the root.
                    if (pools.words[entry.word].sequence == 0)
                    {
                        var words = new List<ushort>(); var seen = new HashSet<ushort>();
                        for (var word = entry.word; word != None; word = pools.words[word].next)
                        {
                            if (word >= 1024 || !seen.Add(word)) throw new FormatException("Corrupt reclaimed word chain.");
                            words.Add(word);
                        }
                        foreach (var word in words)
                        { pools.words[word].sequence = None; pools.words[word].value = 0; pools.words[word].next = None; }
                    }
                }
                entry.used = 0; entry.token = 0; entry.background = None; entry.descriptor = None;
                entry.word = None; entry.ordinal = 0; entry.next = None;
                //Weather/lighting and the pool cursors are deliberately retained.
            }
            return true;
        }

        public static ulong EncodeClock(DateTime clock) => unchecked((ulong)((clock.Ticks - new DateTime(2000, 1, 1).Ticks) /
            TimeSpan.TicksPerMillisecond));
        public static DateTime NormalizeObservedHour(DateTime clock) => clock.AddHours(8 - clock.Hour);
        //731240's RTM branch picks slot0 before slot1, unlike DatePlay's entry selection.
        public static ulong ReadRealtimeMainAppointmentClock(LovePlusLoverAppointmentState appointments)
        {
            if (appointments == null) throw new ArgumentNullException(nameof(appointments));
            var selected = appointments.Record(0);
            if (!selected.IsActive) selected = appointments.Record(1);
            return selected.IsActive ? EncodeClock(selected.Date ?? throw new InvalidOperationException("Appointment clock is unavailable.")) : 0;
        }

        internal static Snapshot Clone(Snapshot value) => new Snapshot
        { schema = value.schema, count = value.count, record_18 = value.record_18, head = value.head,
            entries = value.entries?.Select(Copy).ToArray() };
        private static Entry Copy(Entry entry) => entry == null ? null : new Entry
        {
            used = entry.used, locked = entry.locked, prefetch = entry.prefetch, subtype = entry.subtype,
            clock = entry.clock, observed_clock = entry.observed_clock, root = entry.root,
            previous = entry.previous, next = entry.next, flags = entry.flags,
            record_2c = entry.record_2c, record_30 = entry.record_30,
            context = LovePlusLoverDiaryDay.Copy(entry.context)
        };
    }
}
