using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class ScenarioStateValue
    {
        public uint id;
        public uint value;
    }

    [Serializable]
    public sealed class ScenarioGameStateSnapshot
    {
        public const string Schema = "loveplus-scenario-game-state-v2";
        public const string PreviousSchema = "loveplus-scenario-game-state-v1";

        public string schema = Schema;
        public uint[] globals = Array.Empty<uint>();
        public ScenarioStateValue[] bit_flags = Array.Empty<ScenarioStateValue>();
        public ScenarioStateValue[] u8_flags = Array.Empty<ScenarioStateValue>();
        public ScenarioStateValue[] native_values = Array.Empty<ScenarioStateValue>();
        public int[] encounter_log = { -1, -1, -1, -1, -1, -1, -1, -1 };
        public uint random_state;
        public uint[] random_state_words = Array.Empty<uint>();
        public LovePlusSavedAppearance[] saved_appearance;
        public LovePlusNativeWeatherState native_weather;
        public LovePlusLplusSharedState.Snapshot lplus_shared;
        //An activity-copy input, not a per-slot record. The JSON save store
        //publishes common settings independently of the selected Player slot.
        [Newtonsoft.Json.JsonIgnore] public LovePlusSharedBandSettingsSnapshot shared_band_settings;
    }

    public sealed class ScenarioGameState
    {
        public const int LovePlusGlobalSlotCount = 118;
        public const int EncounterLogCapacity = 8;
        public const int EmptyEncounterLogEntry = -1;
        public const uint EncounterGirlCount = 3;

        private readonly uint[] globals;
        private readonly Dictionary<uint, uint> bitFlags = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, byte> u8Flags = new Dictionary<uint, byte>();
        private readonly Dictionary<uint, uint> nativeValues = new Dictionary<uint, uint>();
        private HashSet<uint> mailBitWrites, mailByteWrites, mailNativeWrites;
        internal LovePlusProgressionSnapshot MailPulseProgressionBefore { get; private set; }
        internal LovePlusProgressionSnapshot MailPulseProgressionAfter { get; private set; }
        internal bool MailPulsePublishesProgression { get; private set; }
        internal enum MailParameterKind { LoverFeeling, FriendFeeling, Callback10 }
        internal readonly struct MailParameterWrite
        {
            public readonly MailParameterKind Kind;
            public readonly uint Girl;
            public readonly int Delta;
            public MailParameterWrite(MailParameterKind kind, uint girl, int delta)
            { Kind = kind; Girl = girl; Delta = delta; }
        }
        private List<MailParameterWrite> mailParameterWrites;
        internal IReadOnlyList<MailParameterWrite> MailParameterWrites => mailParameterWrites ??
            throw new InvalidOperationException("Missing prepared MailHost parameter journal.");
        internal void BeginMailPulse(LovePlusProgressionSnapshot before)
        {
            mailBitWrites=new HashSet<uint>();mailByteWrites=new HashSet<uint>();mailNativeWrites=new HashSet<uint>();
            MailPulseProgressionBefore=before;
            MailPulseProgressionAfter=null;mailParameterWrites=new List<MailParameterWrite>();
        }
        internal void RecordMailParameterWrite(MailParameterKind kind, uint girl, int delta)
        {
            //Delivery also has standalone consumers. Only a prepared Host
            //pulse owns this transient journal; it never enters a save.
            if (mailParameterWrites == null) return;
            if (MailPulseProgressionAfter != null) throw new InvalidOperationException("The MailHost pulse is sealed.");
            if (girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            mailParameterWrites.Add(new MailParameterWrite(kind, girl, delta));
        }
        internal void SealMailPulse(LovePlusProgressionSnapshot after, bool publishesProgression = true)
        {
            if (mailParameterWrites == null || MailPulseProgressionAfter != null || after == null)
                throw new InvalidOperationException("A MailHost pulse can be sealed once.");
            MailPulseProgressionAfter = after;
            MailPulsePublishesProgression = publishesProgression;
        }
        internal void ApplyMailParameterWrites(LovePlusLoverModeState lover,
            LovePlusFriendMailCallbackState axes, Func<uint, LovePlusRelationshipState> friends = null)
        {
            foreach (var write in MailParameterWrites)
                switch (write.Kind)
                {
                    case MailParameterKind.LoverFeeling:
                        if (lover == null) break; //An unbound telephone has no private clone yet.
                        if (lover.GirlId != write.Girl) throw new InvalidOperationException("Mail Feeling belongs to another Lover.");
                        lover.ApplyDateFeelingDelta(write.Delta);
                        break;
                    case MailParameterKind.FriendFeeling:
                        friends?.Invoke(write.Girl).AddFeeling(write.Delta);
                        break;
                    case MailParameterKind.Callback10:
                        axes?.Add10(write.Delta);
                        break;
                    default: throw new InvalidOperationException("Unknown MailHost parameter write.");
                }
        }
        private readonly int[] encounterLog = CreateEmptyEncounterLog();
        private const uint OriginalRandomSeed = 123456789u;
        private ScenarioRandomStream randomStream = new ScenarioRandomStream(OriginalRandomSeed);
        private uint[] randomStateWords => randomStream.StateWords;
        private LovePlusSavedAppearance[] savedAppearance = CreateSavedAppearance();
        public LovePlusNativeWeatherState NativeWeather { get; private set; } = new LovePlusNativeWeatherState();
        public LovePlusNativeWeatherState CaptureNativeWeather() => NativeWeather?.Copy();
        public void RestoreNativeWeather(LovePlusNativeWeatherState weather) =>
            NativeWeather = weather?.Copy() ?? new LovePlusNativeWeatherState();
        public uint[] CaptureRandomWords() => (uint[])randomStateWords.Clone();
        public void RestoreRandomWords(uint[] words)
        {
            if (words != null && words.Length == randomStateWords.Length)
                Array.Copy(words, randomStateWords, randomStateWords.Length);
        }
        public LovePlusLplusSharedState LplusShared { get; private set; }
        public void InitializeLplusShared()
        {
            if (LplusShared != null) throw new InvalidOperationException("L+ shared owner already contains observations.");
            LplusShared = LovePlusLplusSharedState.NativeConstructor();
        }
        public void RestoreLplusShared(LovePlusLplusSharedState.Snapshot snapshot)
            => LplusShared = LovePlusLplusSharedState.Restore(snapshot);
        //Explicit approved migration for the new L+ Shared payload only.
        //This does not initialize unrelated section17 children or any reading-month data.
        public void UpgradeMissingLplusFeaturesWithNativeDefaults()
            => LplusShared = LplusShared == null ? LovePlusLplusSharedState.UpgradedNativeConstructor() : LplusShared.UpgradeMissingFeaturesWithNativeDefaults();
        public LovePlusSharedBandSettings SharedBandSettings { get; private set; }
        public void RestoreSharedBandSettings(LovePlusSharedBandSettingsSnapshot snapshot)
            => SharedBandSettings = LovePlusSharedBandSettings.Restore(snapshot);

        public void InitializeSharedBandSettings()
        {
            if (SharedBandSettings != null) throw new InvalidOperationException("Shared Band settings already contain observations.");
            SharedBandSettings = LovePlusSharedBandSettings.NativeConstructor();
        }

        public void ObserveSharedBandWrite(byte value)
        {
            if (SharedBandSettings == null) SharedBandSettings = LovePlusSharedBandSettings.ObservedWrite(value);
            else SharedBandSettings.ObserveWrite(value);
        }

        private static LovePlusSavedAppearance[] CreateSavedAppearance() => new[]
        {
            new LovePlusSavedAppearance(), new LovePlusSavedAppearance(), new LovePlusSavedAppearance()
        };

        public LovePlusSavedAppearance ReadSavedAppearance(uint girl) =>
            girl < savedAppearance.Length ? savedAppearance[girl]?.Copy() : null;

        public void WriteSavedAppearance(uint girl, LovePlusSavedAppearance value)
        {
            if (girl >= savedAppearance.Length) throw new ArgumentOutOfRangeException(nameof(girl));
            savedAppearance[girl] = value?.Copy();
        }

        public ScenarioGameState(int globalSlotCount = LovePlusGlobalSlotCount)
        {
            if (globalSlotCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(globalSlotCount));
            }

            globals = new uint[globalSlotCount];
        }

        /// <summary>
        /// Ordinary load adopts the live process stream; transaction recovery
        /// explicitly restores the captured stream before replaying a script.
        /// </summary>
        public void BindRandomStream(ScenarioRandomStream stream, bool restoreSnapshotState = false)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            var captured = restoreSnapshotState ? CaptureRandomState() : null;
            randomStream = stream;
            if (captured != null) Array.Copy(captured, randomStateWords, captured.Length);
        }

        public uint[] CaptureRandomState() => (uint[])randomStateWords.Clone();

        //71d044 reseeds the process-owned four words. Keep aliases bound to
        //the same stream; replacing it would split UI and script RNG state.
        public void ReseedRandom(uint seed)
        {
            var seeded = CreateNativeRandomState(seed);
            Array.Copy(seeded, randomStateWords, seeded.Length);
        }

        public int GlobalSlotCount => globals.Length;

        public uint ReadGlobal(int slot)
        {
            ValidateGlobalSlot(slot);
            return globals[slot];
        }

        public void WriteGlobal(int slot, uint value)
        {
            ValidateGlobalSlot(slot);
            globals[slot] = value;
        }

        public uint ReadBitFlag(uint flagId) => bitFlags.TryGetValue(flagId, out var value) ? value : 0u;

        public event Action<uint, uint> BitFlagWritten;

        public void WriteBitFlag(uint flagId, uint value)
        {
            var normalizedValue = value == 0 ? 0u : 1u;
            bitFlags[flagId] = normalizedValue;
            mailBitWrites?.Add(flagId);
            BitFlagWritten?.Invoke(flagId, normalizedValue);
        }

        public int ReadEncounterLog(int index)
        {
            if (index < 0 || index >= encounterLog.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            return encounterLog[index];
        }

        public int[] SnapshotEncounterLog() => (int[])encounterLog.Clone();

        /// <summary>
        /// Pushes a girl selector into the original global eight-entry encounter history.
        /// Entry zero is newest; duplicates are retained and selectors outside 0..2 are ignored.
        /// </summary>
        public bool PushEncounterLog(uint girlSelector)
        {
            if (girlSelector >= EncounterGirlCount)
            {
                return false;
            }

            for (var index = encounterLog.Length - 1; index > 0; index--)
            {
                encounterLog[index] = encounterLog[index - 1];
            }
            encounterLog[0] = checked((int)girlSelector);
            return true;
        }

        public uint ReadU8Flag(uint flagId) => u8Flags.TryGetValue(flagId, out var value) ? value : 0u;
        public bool TryReadU8Flag(uint flagId, out byte value) => u8Flags.TryGetValue(flagId, out value);

        public void WriteU8Flag(uint flagId, uint value)
        { u8Flags[flagId]=unchecked((byte)value);mailByteWrites?.Add(flagId); }

        public uint ReadNativeValue(uint key, uint defaultValue = 0u) =>
            nativeValues.TryGetValue(key, out var value) ? value : defaultValue;

        public bool TryReadNativeValue(uint key, out uint value) => nativeValues.TryGetValue(key, out value);

        public void WriteNativeValue(uint key, uint value)
        { nativeValues[key]=value;mailNativeWrites?.Add(key); }

        //FIFO shifts must preserve absence as well as raw partial records.
        //Reading an absent source as zero would fabricate historical data.
        public void CopyNativeValue(uint sourceKey, uint destinationKey)
        {
            mailNativeWrites?.Add(destinationKey);
            if (nativeValues.TryGetValue(sourceKey, out var value)) nativeValues[destinationKey] = value;
            else nativeValues.Remove(destinationKey);
        }

        internal void CopyNativeValueFrom(ScenarioGameState source, uint sourceKey, uint destinationKey)
        {
            mailNativeWrites?.Add(destinationKey);
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.nativeValues.TryGetValue(sourceKey, out var value)) nativeValues[destinationKey] = value;
            else nativeValues.Remove(destinationKey);
        }

        public uint AddNativeValue(uint key, uint delta)
        {
            var value = unchecked(ReadNativeValue(key) + delta);
            WriteNativeValue(key,value);
            return value;
        }

        public uint IncrementNativeValue(uint key) => AddNativeValue(key, 1u);

        public uint NextRandom(uint upperBound)
        {
            var result = NextRandomWord();
            return upperBound == 0 ? 0u : result % upperBound;
        }

        /// <summary>
        /// Native 0x6ebbf0 builds a float mantissa from the low 23 bits of one
        /// RNG word, then subtracts one. This exact binary fraction is in [0, 1).
        /// Integer callers retain their separate modulo-based sampling.
        /// </summary>
        public float NextRandomUnitFloat() =>
            (NextRandomWord() & 0x007fffffu) * (1f / 8388608f);

        private uint NextRandomWord()
        {
            var first = randomStateWords[0];
            var fourth = randomStateWords[3];
            var mixed = unchecked(first ^ first << 11);
            var result = unchecked(mixed ^ mixed >> 8 ^ fourth ^ fourth >> 19);
            randomStateWords[0] = randomStateWords[1];
            randomStateWords[1] = randomStateWords[2];
            randomStateWords[2] = fourth;
            randomStateWords[3] = result;
            return result;
        }

        public static uint NativeDateSeededRandom(uint seed, uint upperBound)
        {
            var state = CreateNativeRandomState(seed);
            var first = state[0];
            var fourth = state[3];
            var mixed = unchecked(first ^ first << 11);
            var result = unchecked(mixed ^ mixed >> 8 ^ fourth ^ fourth >> 19);
            return upperBound == 0 ? 0u : result % upperBound;
        }

        public uint[] SnapshotGlobals() => (uint[])globals.Clone();

        public IReadOnlyDictionary<uint, uint> SnapshotBitFlags() =>
            bitFlags.ToDictionary(pair => pair.Key, pair => pair.Value);

        public IReadOnlyDictionary<uint, byte> SnapshotU8Flags() =>
            u8Flags.ToDictionary(pair => pair.Key, pair => pair.Value);

        public IReadOnlyDictionary<uint, uint> SnapshotNativeValues() =>
            nativeValues.ToDictionary(pair => pair.Key, pair => pair.Value);

        public ScenarioGameStateSnapshot CaptureSnapshot()
        {
            return new ScenarioGameStateSnapshot
            {
                globals = SnapshotGlobals(),
                bit_flags = bitFlags
                    .OrderBy(pair => pair.Key)
                    .Select(pair => new ScenarioStateValue { id = pair.Key, value = pair.Value })
                    .ToArray(),
                u8_flags = u8Flags
                    .OrderBy(pair => pair.Key)
                    .Select(pair => new ScenarioStateValue { id = pair.Key, value = pair.Value })
                    .ToArray(),
                native_values = nativeValues
                    .OrderBy(pair => pair.Key)
                    .Select(pair => new ScenarioStateValue { id = pair.Key, value = pair.Value })
                    .ToArray(),
                encounter_log = SnapshotEncounterLog(),
                saved_appearance = savedAppearance.Select(value => value?.Copy()).ToArray(),
                native_weather = NativeWeather.Copy(),
                lplus_shared = LplusShared?.CaptureSnapshot(),
                shared_band_settings = SharedBandSettings?.Capture(),
                random_state = randomStateWords[3],
                random_state_words = (uint[])randomStateWords.Clone()
            };
        }

        public ScenarioGameState CloneInMemory() => ForkForMailPulse();

        public void CopyFrom(ScenarioGameState source, bool restoreRandomState = true)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            if (source.globals.Length != globals.Length)
                throw new FormatException(
                    $"ScenarioGameState source has {source.globals.Length} globals; expected {globals.Length}.");
            var nextAppearance = new LovePlusSavedAppearance[source.savedAppearance.Length];
            for (var i = 0; i < nextAppearance.Length; i++) nextAppearance[i] = source.savedAppearance[i]?.Copy();
            var nextWeather = source.NativeWeather.Copy();
            var nextLplusShared = source.LplusShared == null
                ? LovePlusLplusSharedState.MigrateKnownLegacy(source.nativeValues)
                : LovePlusLplusSharedState.Restore(source.LplusShared.CaptureSnapshot());
            var nextBand = LovePlusSharedBandSettings.Restore(source.SharedBandSettings?.Capture());
            Array.Copy(source.globals, globals, globals.Length);
            bitFlags.Clear();
            foreach (var pair in source.bitFlags) bitFlags.Add(pair.Key, pair.Value);
            u8Flags.Clear();
            foreach (var pair in source.u8Flags) u8Flags.Add(pair.Key, pair.Value);
            nativeValues.Clear();
            foreach (var pair in source.nativeValues) nativeValues.Add(pair.Key, pair.Value);
            Array.Copy(source.encounterLog, encounterLog, encounterLog.Length);
            savedAppearance = nextAppearance;
            NativeWeather = nextWeather;
            LplusShared = nextLplusShared;
            SharedBandSettings = nextBand;
            if (restoreRandomState) Array.Copy(source.randomStateWords, randomStateWords, randomStateWords.Length);
        }

        private static ulong SplitMix64(ulong z)
        {
            z = unchecked((z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL);
            z = unchecked((z ^ (z >> 27)) * 0x94d049bb133111ebUL);
            return z ^ (z >> 31);
        }

        public (ulong Low, ulong High, long Length) ComputeInMemoryFingerprint(bool includeRandomState = true)
        {
            var h1 = 14695981039346656037UL;
            var h2 = 7809847782465536322UL;
            for (var i = 0; i < globals.Length; i++)
            {
                h1 = SplitMix64(h1 ^ globals[i]);
                h2 = SplitMix64(h2 + globals[i] + (ulong)i);
            }
            for (var i = 0; i < encounterLog.Length; i++)
            {
                var v = unchecked((uint)encounterLog[i]);
                h1 = SplitMix64(h1 ^ v);
                h2 = SplitMix64(h2 + v + 0x100UL + (ulong)i);
            }
            if (includeRandomState)
            {
                for (var i = 0; i < randomStateWords.Length; i++)
                {
                    h1 = SplitMix64(h1 ^ randomStateWords[i]);
                    h2 = SplitMix64(h2 + randomStateWords[i] + 0x200UL + (ulong)i);
                }
            }
            // Order-independent 128-bit accumulators over dictionary entries.
            ulong sum1 = 0, xor1 = 0, sum2 = 0, xor2 = 0;
            foreach (var pair in bitFlags)
            {
                var a = SplitMix64(0x1100000000000000UL ^ ((ulong)pair.Key << 1) ^ pair.Value);
                var b = SplitMix64(a ^ 0x9e3779b97f4a7c15UL);
                unchecked { sum1 += a; xor1 ^= b; sum2 += b; xor2 ^= a; }
            }
            foreach (var pair in u8Flags)
            {
                var a = SplitMix64(0x2200000000000000UL ^ ((ulong)pair.Key << 8) ^ pair.Value);
                var b = SplitMix64(a ^ 0x517cc1b727220a95UL);
                unchecked { sum1 += a; xor1 ^= b; sum2 += b; xor2 ^= a; }
            }
            foreach (var pair in nativeValues)
            {
                var a = SplitMix64(0x3300000000000000UL ^ ((ulong)pair.Key << 32) ^ pair.Value);
                var b = SplitMix64(a ^ 0x85ebca6b27d4eb2fUL);
                unchecked { sum1 += a; xor1 ^= b; sum2 += b; xor2 ^= a; }
            }
            h1 = SplitMix64(h1 ^ sum1) ^ SplitMix64(xor1);
            h2 = SplitMix64(h2 ^ sum2) ^ SplitMix64(xor2);
            var tail = LovePlusPersistentSession.ComputeSnapshotFingerprint((
                savedAppearance,
                NativeWeather,
                LplusShared?.CaptureSnapshot(),
                SharedBandSettings?.Capture()));
            h1 = SplitMix64(h1 ^ tail.Low);
            h2 = SplitMix64(h2 ^ tail.High);
            var totalCount = (long)globals.Length + bitFlags.Count + u8Flags.Count + nativeValues.Count + tail.Length;
            return (h1, h2, totalCount);
        }

        // A synchronous MailHost transaction forks a live state. Copy its
        // in-memory owners directly and reserve sorted records for disk saves.
        internal ScenarioGameState ForkForMailPulse()
        {
            var fork = new ScenarioGameState(globals.Length)
            {
                savedAppearance = savedAppearance.Select(value => value?.Copy()).ToArray(),
                NativeWeather = NativeWeather.Copy(),
                LplusShared = LplusShared == null ? LovePlusLplusSharedState.MigrateKnownLegacy(nativeValues) :
                    LovePlusLplusSharedState.Restore(LplusShared.CaptureSnapshot()),
                SharedBandSettings = LovePlusSharedBandSettings.Restore(SharedBandSettings?.Capture())
            };
            Array.Copy(globals, fork.globals, globals.Length);
            Array.Copy(encounterLog, fork.encounterLog, encounterLog.Length);
            Array.Copy(randomStateWords, fork.randomStateWords, randomStateWords.Length);
            foreach (var pair in bitFlags) fork.bitFlags.Add(pair.Key, pair.Value);
            foreach (var pair in u8Flags) fork.u8Flags.Add(pair.Key, pair.Value);
            foreach (var pair in nativeValues) fork.nativeValues.Add(pair.Key, pair.Value);
            return fork;
        }

        //MailHost runs beside a live ScriptProcess. Only its KVS and RNG
        //writes publish; weather, shared Band, appearance and global owners
        //must keep their identity for commands already bound by that process.
        internal void ApplyMailPulse(ScenarioGameState prepared)
        {
            if (prepared == null) throw new ArgumentNullException(nameof(prepared));
            if(prepared.mailNativeWrites==null)throw new InvalidOperationException("A mail publication needs its actual write journal.");
            foreach(var key in prepared.mailBitWrites)bitFlags[key]=prepared.bitFlags[key];
            foreach(var key in prepared.mailByteWrites)u8Flags[key]=prepared.u8Flags[key];
            foreach(var key in prepared.mailNativeWrites)
                if(prepared.nativeValues.TryGetValue(key,out var value))nativeValues[key]=value;
                else nativeValues.Remove(key);
            Array.Copy(prepared.randomStateWords,randomStateWords,randomStateWords.Length);
        }

        internal bool HasMailStateChanges(ScenarioGameState before,uint ignoredNativeLow,uint ignoredNativeHigh)
        {
            if(mailNativeWrites==null)throw new InvalidOperationException("Missing mail write journal.");
            return mailBitWrites.Any(key=>!before.bitFlags.TryGetValue(key,out var old)||old!=bitFlags[key]) ||
                mailByteWrites.Any(key=>!before.u8Flags.TryGetValue(key,out var old)||old!=u8Flags[key]) ||
                mailNativeWrites.Where(key=>key!=ignoredNativeLow && key!=ignoredNativeHigh).Any(key=>
                    nativeValues.TryGetValue(key,out var next)!=before.nativeValues.TryGetValue(key,out var old)||next!=old) ||
                !randomStateWords.SequenceEqual(before.randomStateWords);
        }

        public void RestoreSnapshot(ScenarioGameStateSnapshot snapshot, bool restoreRandomState = true)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException(nameof(snapshot));
            }
            var isPreviousSchema = snapshot.schema == ScenarioGameStateSnapshot.PreviousSchema;
            if (!isPreviousSchema && snapshot.schema != ScenarioGameStateSnapshot.Schema)
            {
                throw new FormatException(
                    $"Unsupported ScenarioGameState snapshot schema: {snapshot.schema ?? "<missing>"}");
            }
            if (snapshot.globals == null || snapshot.globals.Length != globals.Length)
            {
                throw new FormatException(
                    $"ScenarioGameState snapshot has {snapshot.globals?.Length ?? 0} globals; expected {globals.Length}.");
            }

            var restoredBitFlags = ValidateStateValues(snapshot.bit_flags, 1u, "bit flag");
            var restoredU8Flags = ValidateStateValues(snapshot.u8_flags, byte.MaxValue, "u8 flag");
            var restoredNativeValues = ValidateStateValues(
                snapshot.native_values, uint.MaxValue, "native value");
            var restoredLplusShared = snapshot.lplus_shared == null
                ? LovePlusLplusSharedState.MigrateKnownLegacy(restoredNativeValues)
                : LovePlusLplusSharedState.Restore(snapshot.lplus_shared);
            var restoredEncounterLog = isPreviousSchema
                ? CreateEmptyEncounterLog()
                : ValidateEncounterLog(snapshot.encounter_log);
            if (snapshot.saved_appearance != null && snapshot.saved_appearance.Length != 3)
                throw new FormatException("Saved appearance requires the three original girl records.");
            var restoredAppearance = snapshot.saved_appearance == null ? CreateSavedAppearance() :
                snapshot.saved_appearance.Select(value => value?.Copy()).ToArray();
            // Old portable snapshots collapsed script/date weather into key 180.
            // Preserve that known script value, but do not invent an absent date
            // owner's baseline or history from it.
            var restoredWeather = snapshot.native_weather?.Copy() ?? new LovePlusNativeWeatherState
            {
                weather = restoredNativeValues.TryGetValue(unchecked(0xA5000000u + 180u * 65537u), out var oldWeather) ? oldWeather : 0u,
                wind = restoredNativeValues.TryGetValue(unchecked(0xA5000000u + 1113u * 65537u), out var oldWind) ? oldWind : 0u
            };

            Array.Copy(snapshot.globals, globals, globals.Length);
            bitFlags.Clear();
            foreach (var pair in restoredBitFlags)
            {
                bitFlags.Add(pair.Key, pair.Value);
            }
            u8Flags.Clear();
            foreach (var pair in restoredU8Flags)
            {
                u8Flags.Add(pair.Key, checked((byte)pair.Value));
            }
            nativeValues.Clear();
            foreach (var pair in restoredNativeValues)
            {
                nativeValues.Add(pair.Key, pair.Value);
            }
            Array.Copy(restoredEncounterLog, encounterLog, encounterLog.Length);
            savedAppearance = restoredAppearance;
            NativeWeather = restoredWeather;
            LplusShared = restoredLplusShared;
            SharedBandSettings = LovePlusSharedBandSettings.Restore(snapshot.shared_band_settings);
            var restoredRandom = snapshot.random_state_words;
            if (restoredRandom != null && restoredRandom.Length != 0 &&
                restoredRandom.Length != randomStateWords.Length)
            {
                throw new FormatException("Native random state requires four words.");
            }
            var randomValues = restoredRandom != null && restoredRandom.Length == 4
                ? restoredRandom
                : CreateNativeRandomState(
                    snapshot.random_state == 0 ? OriginalRandomSeed : snapshot.random_state);
            if (restoreRandomState) Array.Copy(randomValues, randomStateWords, randomStateWords.Length);
        }

        public static ScenarioGameState FromSnapshot(ScenarioGameStateSnapshot snapshot)
        {
            if (snapshot?.globals == null || snapshot.globals.Length <= 0)
            {
                throw new FormatException("ScenarioGameState snapshot has no global slots.");
            }

            var state = new ScenarioGameState(snapshot.globals.Length);
            state.RestoreSnapshot(snapshot);
            return state;
        }

        private static Dictionary<uint, uint> ValidateStateValues(
            ScenarioStateValue[] values,
            uint maximumValue,
            string domain)
        {
            var result = new Dictionary<uint, uint>();
            foreach (var item in values ?? Array.Empty<ScenarioStateValue>())
            {
                if (item == null)
                {
                    throw new FormatException($"ScenarioGameState snapshot contains a null {domain}.");
                }
                if (item.value > maximumValue)
                {
                    throw new FormatException(
                        $"ScenarioGameState snapshot {domain} {item.id} has invalid value {item.value}.");
                }
                if (result.ContainsKey(item.id))
                {
                    throw new FormatException(
                        $"ScenarioGameState snapshot repeats {domain} {item.id}.");
                }
                result.Add(item.id, item.value);
            }
            return result;
        }

        private static int[] ValidateEncounterLog(int[] values)
        {
            if (values == null || values.Length != EncounterLogCapacity)
            {
                throw new FormatException(
                    $"ScenarioGameState snapshot has {values?.Length ?? 0} encounter log entries; " +
                    $"expected {EncounterLogCapacity}.");
            }

            var result = (int[])values.Clone();
            foreach (var value in result)
            {
                if (value < EmptyEncounterLogEntry || value >= EncounterGirlCount)
                {
                    throw new FormatException(
                        $"ScenarioGameState snapshot encounter log has invalid girl selector {value}.");
                }
            }
            return result;
        }

        private static int[] CreateEmptyEncounterLog()
        {
            var result = new int[EncounterLogCapacity];
            for (var index = 0; index < result.Length; index++)
            {
                result[index] = EmptyEncounterLogEntry;
            }
            return result;
        }

        private static uint[] CreateNativeRandomState(uint seed) =>
            ScenarioRandomStream.CreateState(seed);

        private void ValidateGlobalSlot(int slot)
        {
            if (slot < 0 || slot >= globals.Length)
            {
                throw new IndexOutOfRangeException(
                    $"Global slot {slot} is outside the Common State range 0..{globals.Length - 1}.");
            }
        }
    }

    public sealed class ScenarioExecutionSlots
    {
        private const int ArgumentSlotCount = 4;
        private readonly Dictionary<int, uint> arguments = new Dictionary<int, uint>();
        private ScenarioLocalContext locals = new ScenarioLocalContext();
        private readonly ScenarioGameState gameState;

        public ScenarioExecutionSlots(ScenarioGameState gameState)
        {
            this.gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        }

        public void Reset(IReadOnlyList<uint> values)
        {
            arguments.Clear();
            locals = new ScenarioLocalContext();
            if (values == null)
            {
                return;
            }

            for (var index = 0; index < values.Count; index++)
            {
                if (index >= ArgumentSlotCount)
                {
                    throw new IndexOutOfRangeException(
                        $"Scenario argument list exceeds the original {ArgumentSlotCount}-slot frame.");
                }
                arguments[index] = values[index];
            }
        }

        internal void WriteArgumentFromHost(int slot, uint value)
        {
            if (slot < 0 || slot >= ArgumentSlotCount)
            {
                throw new IndexOutOfRangeException(
                    $"Argument slot {slot} is outside the original frame 0..{ArgumentSlotCount - 1}.");
            }
            arguments[slot] = value;
        }

        internal Dictionary<int, uint> CaptureLocals()
        {
            return locals.Capture();
        }

        internal Dictionary<int, uint> CaptureArguments()
        {
            var snapshot = new Dictionary<int, uint>();
            for (var slot = 0; slot < ArgumentSlotCount; slot++)
            {
                snapshot.Add(slot, arguments.TryGetValue(slot, out var value) ? value : 0u);
            }
            return snapshot;
        }

        internal void BindLocals(ScenarioLocalContext context)
        {
            locals = context ?? throw new ArgumentNullException(nameof(context));
        }

        public uint Read(string domain, int slot)
        {
            if (slot < 0)
            {
                throw new IndexOutOfRangeException($"Negative {domain} slot {slot}.");
            }

            switch (domain)
            {
                case "argument":
                    return arguments.TryGetValue(slot, out var argument) ? argument : 0u;
                case "global":
                    return gameState.ReadGlobal(slot);
                case "local":
                    return locals.Read(slot);
                default:
                    throw new NotSupportedException($"Unsupported Scenario IR slot domain: {domain}");
            }
        }

        public void Write(string domain, int slot, uint value)
        {
            if (slot < 0)
            {
                throw new IndexOutOfRangeException($"Negative {domain} slot {slot}.");
            }

            switch (domain)
            {
                case "global":
                    gameState.WriteGlobal(slot, value);
                    break;
                case "local":
                    locals.Write(slot, value);
                    break;
                case "argument":
                    throw new InvalidOperationException("Scenario argument slots are read-only.");
                default:
                    throw new NotSupportedException($"Unsupported Scenario IR slot domain: {domain}");
            }
        }
    }
}
