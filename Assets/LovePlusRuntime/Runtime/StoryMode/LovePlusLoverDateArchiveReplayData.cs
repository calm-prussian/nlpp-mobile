using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>3b0078/3acbd4/3aeca4 restore of an actual f002/version17 stream.
    /// All mutable owners are private replay state. The caller owns the reader.</summary>
    public sealed class LovePlusLoverDateArchiveReplayData
    {
        public sealed class Context
        {
            public int GirlId { get; }
            public DateTime OriginalClock { get; }
            //3a8804 does not copy Player+0c: this is the replay's actual
            //current Profile environment, not an invented archived name/birthday.
            public LovePlusPlayerProfile ReplayProfile { get; }
            public IReadOnlyList<short> OriginalAbilityValues { get; }
            public Context(int girlId, DateTime originalClock, short[] originalAbilityValues,
                LovePlusPlayerProfile replayProfile)
            {
                if (girlId < 0 || girlId >= 3) throw new ArgumentOutOfRangeException(nameof(girlId));
                if (originalAbilityValues?.Length != 4 || replayProfile == null)
                    throw new NotSupportedException("Recorded player ability or the actual replay Profile environment is unavailable.");
                GirlId = girlId; OriginalClock = originalClock; ReplayProfile = replayProfile;
                OriginalAbilityValues = Array.AsReadOnly((short[])originalAbilityValues.Clone());
            }
        }

        public sealed class RecordedEvent
        {
            public ushort ArchiveIndex { get; }
            public ulong Token { get; }
            public short Background { get; }
            public uint Weather { get; }
            public uint Lighting { get; }
            public uint? Wind { get; }
            public ushort ChoiceCursor { get; }
            private readonly byte[] fashion;
            public byte[] FashionDescriptor => (byte[])fashion.Clone();
            internal RecordedEvent(ushort index, LovePlusLoverDateArchive.Event value,
                ushort choiceCursor, byte[] descriptor)
            {
                ArchiveIndex = index; Token = value.token; Background = unchecked((short)value.background);
                Weather = value.weather; Lighting = value.lighting; Wind = value.wind; ChoiceCursor = choiceCursor;
                fashion = (byte[])descriptor.Clone();
            }
        }

        private readonly ushort[] parameters;
        private readonly byte[] qualifications, initialFashion;
        public Context ArchivedContext { get; }
        public int GirlId => ArchivedContext.GirlId;
        public const byte Version = 17;
        public LovePlusLoverDateEntryContext Entry { get; }
        public LovePlusLoverDateScriptState Date { get; }
        public LovePlusLoverDateEvaluationState Evaluation { get; }
        public IReadOnlyList<ushort> Parameters { get; }
        public IReadOnlyList<byte> Qualifications { get; }
        public IReadOnlyList<int> SelectedGrades { get; }
        public IReadOnlyList<int> BiorhythmGrades { get; }
        public IReadOnlyList<int> OriginalAbilityGrades { get; }
        public IReadOnlyList<short> ReplayAbilityValues { get; }
        public IReadOnlyList<RecordedEvent> RecordedEvents { get; }
        public byte[] InitialFashionDescriptor => (byte[])initialFashion.Clone();
        public byte ContextClockMode { get; }
        public byte NativeWeekday => (byte)ArchivedContext.OriginalClock.DayOfWeek;
        public byte AppearanceEvent { get; }
        public uint AppearanceType { get; }
        public uint InitialWeather { get; }
        public uint? InitialWind { get; }
        public uint ReplayBaselineWeather { get; }
        //3aeca4 copies the first recorded event+10 into Date+460 verbatim.
        public uint RecordedEnvironment460 { get; }

        private LovePlusLoverDateArchiveReplayData(Context context, LovePlusLoverDateEntryContext entry,
            ushort[] header, byte[] initialDescriptor, RecordedEvent[] events, byte[] records, uint? initialWind)
        {
            ArchivedContext = context; Entry = entry; initialFashion = initialDescriptor;
            ContextClockMode = (byte)(~(header[6] >> 1) & 1);
            var selected = UnpackNibbles(header[8]); var rhythm = UnpackNibbles(header[7]);
            //3aeca4's first grade refresh uses the original archived player's
            //raw abilities; selected header grades are then written to that
            //replay player's separate ability owners by3ab640.
            OriginalAbilityGrades = Array.AsReadOnly(context.OriginalAbilityValues
                .Select(value => LovePlusLoverDatePowerRules.Grade(value)).ToArray());
            SelectedGrades = Array.AsReadOnly(selected); BiorhythmGrades = Array.AsReadOnly(rhythm);
            ReplayAbilityValues = Array.AsReadOnly(selected.Select(value =>
                checked((short)LovePlusLoverDatePowerRules.GradeValue(value))).ToArray());
            parameters = header.Skip(17).Take(8).ToArray(); Parameters = Array.AsReadOnly(parameters);
            qualifications = Enumerable.Range(0, 10).Select(i => (byte)((header[15] >> i) & 1)).ToArray();
            Qualifications = Array.AsReadOnly(qualifications);
            AppearanceEvent = unchecked((byte)header[12]); AppearanceType = (uint)(header[12] >> 8) & 15;
            InitialWeather = (uint)header[11] & 15; ReplayBaselineWeather = (uint)(header[11] >> 4) & 15;
            InitialWind = initialWind;
            RecordedEvents = Array.AsReadOnly(events);
            RecordedEnvironment460 = events.Length == 0 ? 0 : events[0].Lighting;
            Evaluation = LovePlusLoverDateEvaluationState.Restore(new LovePlusLoverDateEvaluationState.Snapshot
            {
                replay = true, points = Math.Min(1000, (int)header[13]),
                possible_points = Math.Min(1000, (int)header[14])
            });
            //The refresh runs while3abf3c's main_map is still -1. Its original
            //required-axis bytes are all -1, so multipleSkills is true. Actual
            //context+40 assignment and hunger initialization happen afterwards.
            var power = LovePlusLoverDatePowerRules.Evaluate(selected, rhythm, entry.DateType, true, false);
            Date = LovePlusLoverDateScriptState.FromArchiveReplay(entry, header, records,
                checked((ushort)events.Length), power);
        }

        public static LovePlusLoverDateArchiveReplayData Decode(LovePlusLoverDateArchive source,
            LovePlusLoverDateArchiveReader reader, Context archivedContext)
        {
            if (source == null || reader == null) throw new ArgumentNullException();
            if (archivedContext == null)
                throw new NotSupportedException("Recorded Date context is unavailable; current player data cannot replace it.");
            var first = reader.CurrentEvent;
            if (first == LovePlusLoverDateArchive.None)
                throw new InvalidOperationException("Select an actual archive summary before decoding its Date head.");
            //These existing traversals reject cycles, missing owners, and
            //out-of-range links before any result can be published.
            var chain = source.ReadEvents(first);
            var snapshot = source.CaptureSnapshot();
            var words = source.ReadWords(first);
            var prefix = reader.RecordEnabled == 0 ? 0 : 8;
            if (words.Count < prefix + 61 || words[prefix] != 0xf002 || words[prefix + 6] >> 8 != Version)
                throw new NotSupportedException("A complete recorded f002/version17 Date head is required.");
            var expected = words.Skip(prefix).Take(61).ToArray();
            var count = Math.Min(8, (int)expected[60]);
            if (chain.Count < count + 1)
                throw new FormatException("Recorded Date event chain is shorter than its saved count.");
            var eventWords = new ushort[count];
            RequireReadableRoot(snapshot, first);
            for (var i = 0; i < count; i++)
            {
                RequireReadableRoot(snapshot, chain[i + 1]);
                var stream = source.ReadWords(chain[i + 1]);
                if (stream.Count == 0) throw new FormatException("Recorded Date event is missing its choice cursor.");
                eventWords[i] = stream[0];
            }
            var head = new ushort[61];
            RequireMatchingEvent(snapshot, reader, first);
            for (var i = 0; i < head.Length; i++) head[i] = ReadWord(reader, expected[i]);
            var initial = ExpandDescriptor(reader.ReadDescriptor());
            var events = new RecordedEvent[count];
            var records = new byte[LovePlusLoverDateEventRecording.RecordSize * LovePlusLoverDateEventRecording.RecordCapacity];
            for (var i = 0; i < count; i++)
            {
                if (!reader.NextEvent() || reader.CurrentEvent != chain[i + 1])
                    throw new FormatException("Recorded Date reader does not match its saved event chain.");
                RequireMatchingEvent(snapshot, reader, chain[i + 1]);
                var item = reader.ReadEvent();
                var choice = ReadWord(reader, eventWords[i]);
                var descriptor = ExpandDescriptor(reader.ReadDescriptor());
                events[i] = new RecordedEvent(chain[i + 1], item, choice, descriptor);
                var offset = i * LovePlusLoverDateEventRecording.RecordSize;
                Put(records, offset, item.token, 8); Put(records, offset + 8, item.background, 2);
                Put(records, offset + 12, item.weather, 4); Put(records, offset + 16, item.lighting, 4);
                Put(records, offset + 20, choice, 2); Array.Copy(descriptor, 0, records, offset + 0x18, descriptor.Length);
            }
            LovePlusLoverDateEntryContext entry;
            try
            {
                var packed = head[3]; var hour = packed & 31; var day = (packed >> 5) & 31; var month = (packed >> 10) & 15;
                var execution = new DateTime(head[2], month, day, hour, head[4] / 60, head[4] % 60,
                    archivedContext.OriginalClock.Millisecond, archivedContext.OriginalClock.Kind);
                entry = LovePlusLoverDateEntryContext.FromArchive(head[1], unchecked((short)head[10]), execution,
                    checked((byte)(head[5] / 60)), checked((byte)(head[5] % 60)));
                return new LovePlusLoverDateArchiveReplayData(archivedContext, entry, head, initial, events, records,
                    snapshot.events[first].wind);
            }
            catch (ArgumentException e) { throw new FormatException("Invalid recorded Date context or ability grades.", e); }
        }

        public ushort ReadParameter(uint index) => index < 8 ? parameters[index] : (ushort)0;
        public void WriteParameter(uint index, ushort value) { if (index < 8) parameters[index] = value; }
        public void ConfigureCommands(NativeCommandRegistry commands)
        {
            if (commands == null) throw new ArgumentNullException(nameof(commands));
            LovePlusLoverDateArchiveCapture.ConfigureSnapshotQueries(commands, true, AppearanceEvent, qualifications);
            LovePlusLoverDateArchiveCapture.ConfigureEventPersonalityQuery(commands, true, AppearanceEvent, AppearanceType);
            LovePlusLoverDateArchiveCapture.ConfigureReplayFields(commands, Date, ReadParameter, WriteParameter);
        }

        private static ushort ReadWord(LovePlusLoverDateArchiveReader reader, ushort expected)
        {
            if (!reader.HasReadableWord) throw new FormatException("Recorded Date word is unavailable.");
            ushort value = 0; reader.ReadWord(ref value);
            if (value != expected) throw new FormatException("Recorded Date reader does not match its saved word stream.");
            return value;
        }
        private static void RequireReadableRoot(LovePlusLoverDateArchive.Snapshot source, ushort index)
        {
            var root = source.events[index].word;
            if (root >= source.words.Length || source.words[root].sequence != 0)
                throw new FormatException("Recorded Date word root is unavailable.");
        }
        private static void RequireMatchingEvent(LovePlusLoverDateArchive.Snapshot source,
            LovePlusLoverDateArchiveReader reader, ushort index)
        {
            var expected = source.events[index]; var actual = reader.ReadEvent();
            if (actual == null || expected.used != actual.used || expected.token != actual.token ||
                expected.background != actual.background || expected.descriptor != actual.descriptor ||
                expected.word != actual.word || expected.ordinal != actual.ordinal || expected.next != actual.next ||
                expected.wind != actual.wind ||
                expected.weather != actual.weather || expected.lighting != actual.lighting ||
                actual.descriptor >= source.descriptors.Length ||
                !source.descriptors[actual.descriptor].semantic.SequenceEqual(reader.ReadDescriptor() ?? Array.Empty<byte>()))
                throw new FormatException("Recorded Date reader does not belong to its saved archive context.");
        }
        private static int[] UnpackNibbles(ushort value) => new[] { value & 15, (value >> 4) & 15, (value >> 8) & 15, value >> 12 };
        private static byte[] ExpandDescriptor(byte[] semantic)
        {
            if (semantic?.Length != 42) throw new NotSupportedException("Recorded Fashion descriptor is unavailable.");
            var result = new byte[0x3c];
            for (var slot = 0; slot < 4; slot++) Array.Copy(semantic, slot * 3, result, 12 + slot * 4, 3);
            Array.Copy(semantic, 12, result, 0x1c, 30);
            return result;
        }
        private static void Put(byte[] target, int offset, ulong value, int count)
        { for (var i = 0; i < count; i++) target[offset + i] = (byte)(value >> (i * 8)); }
    }
}
