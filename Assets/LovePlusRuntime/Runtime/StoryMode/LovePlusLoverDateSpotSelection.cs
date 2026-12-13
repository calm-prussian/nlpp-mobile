using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Date+364's ordinary subspot menu. Native146 builds it synchronously;
    /// the original script owns Choice and native147 commits its one-based result.</summary>
    public sealed partial class LovePlusLoverDateSpotSelection
    {
        [Serializable]
        public sealed class Snapshot
        {
            public byte[] used = new byte[42];
            public short[] submaps = { -1, -1, -1, -1, -1, -1 };
            public uint[] keys = new uint[6];
            public uint count;
            public short parent_map = -1;
        }

        public sealed class Input
        {
            // Date context+44/48/49 are the unadjusted execution calendar;
            // +42 is the appointment hour. Neither is Stage.ScriptClock.
            public uint ExecutionYear { get; }
            public sbyte ExecutionMonth { get; }
            public sbyte ExecutionDay { get; }
            public sbyte ScheduledHour { get; }
            public bool FlagsOwnerPresent { get; }
            public bool BlockSpecial { get; }
            public byte ContextReplay { get; }
            public byte SpecialRandomCache { get; }
            public uint Stage { get; }
            public uint Weather { get; }
            public uint ReturnWeather { get; }

            public Input(uint executionYear, sbyte executionMonth, sbyte executionDay, sbyte scheduledHour,
                bool flagsOwnerPresent, bool blockSpecial, byte contextReplay, byte specialRandomCache,
                uint stage, uint weather, uint returnWeather)
            {
                ExecutionYear = executionYear; ExecutionMonth = executionMonth; ExecutionDay = executionDay;
                ScheduledHour = scheduledHour; FlagsOwnerPresent = flagsOwnerPresent; BlockSpecial = blockSpecial;
                ContextReplay = contextReplay; SpecialRandomCache = specialRandomCache; Stage = stage;
                Weather = weather; ReturnWeather = returnWeather;
            }

            public static Input FromEntry(LovePlusLoverDateEntryContext entry, bool flagsOwnerPresent,
                bool blockSpecial, byte contextReplay, byte specialRandomCache, uint stage,
                uint weather, uint returnWeather)
            {
                if (entry == null) throw new ArgumentNullException(nameof(entry));
                return new Input((uint)entry.ExecutedAt.Year, (sbyte)entry.ExecutedAt.Month,
                    (sbyte)entry.ExecutedAt.Day, (sbyte)entry.ScheduledAt.Hour, flagsOwnerPresent,
                    blockSpecial, contextReplay, specialRandomCache, stage, weather, returnWeather);
            }
        }

        public sealed class Preparation
        {
            internal Preparation(uint count, byte? cacheWrite, short[] labelMaps)
            { Count = count; SpecialRandomCacheWrite = cacheWrite; LabelMaps = Array.AsReadOnly(labelMaps); }
            public uint Count { get; }
            // The caller owns Date+4e7 (ScriptState.random_cache[5]). Null means no write.
            public byte? SpecialRandomCacheWrite { get; }
            // Native3e846c binds these map labels to text slots24..29, only count>0.
            public IReadOnlyList<short> LabelMaps { get; }
        }

        public sealed class Selection
        {
            internal Selection(short map, bool? cinemaFlag) { Map = map; CinemaFlag = cinemaFlag; }
            // The caller writes Date+e, also read by143/817. No duplicate cached map here.
            public short Map { get; }
            public bool? CinemaFlag { get; }
        }

        private Snapshot state = new Snapshot();
        public uint Count => state.count;
        public short ParentMap => state.parent_map;
        public Snapshot CaptureSnapshot() => Copy(state);
        public void RestoreSnapshot(Snapshot snapshot) { state = Copy(snapshot); }

        private static Snapshot Copy(Snapshot source)
        {
            if (source?.used == null || source.used.Length != 42 || source.submaps == null ||
                source.submaps.Length != 6 || source.keys == null || source.keys.Length != 6 || source.count > 6)
                throw new ArgumentException("Incomplete original date subspot owner.", nameof(source));
            return new Snapshot { used = (byte[])source.used.Clone(), submaps = (short[])source.submaps.Clone(),
                keys = (uint[])source.keys.Clone(), count = source.count, parent_map = source.parent_map };
        }

        public Preparation Prepare(int mapWord, Input input, Func<uint, uint> random)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            var map = unchecked((short)mapWord);
            byte? cacheWrite = null;
            var specialAllowed = false;
            if (input.FlagsOwnerPresent && !input.BlockSpecial)
            {
                uint value = input.SpecialRandomCache;
                if (input.ContextReplay == 0)
                {
                    if (random == null) throw new ArgumentNullException(nameof(random));
                    value = random(100);
                    if (value >= 100) throw new InvalidOperationException("Date subspot RNG exceeded its original bound.");
                    cacheWrite = unchecked((byte)value);
                }
                var threshold = input.ExecutionMonth >= 6 && input.ExecutionMonth <= 8 ? 90u : 60u;
                specialAllowed = value <= threshold;
            }
            var weather = input.ContextReplay != 0 && (input.Stage == 30 || input.Stage == 25 ||
                input.Stage == 29 || input.Stage == 36 || input.Stage == 37) ? input.ReturnWeather : input.Weather;
            var next = new Snapshot { used = (byte[])state.used.Clone(), parent_map = map };
            var hour = input.ScheduledHour;
            var band = hour < 5 ? 0 : hour < 8 ? 1 : hour < 12 ? 2 : hour < 15 ? 3 : hour < 18 ? 4 : hour < 21 ? 5 : 6;
            if (!PrepareProgramme(next, map, input, band))
            {
                if (map == 201 && band == 5)
                {
                    next.submaps[0] = 10707;
                    next.keys[0] = 21;
                }
                else
                {
                    var rows = FindRows(map);
                    if (rows == null) next.submaps[0] = map;
                    else
                        foreach (var row in rows)
                        {
                            if (row.Key == 0 || next.used[row.Key] != 0 || row.Map == 11104 && !specialAllowed ||
                                !row.WetWeatherAllowed && (weather == 2 || weather == 3)) continue;
                            next.submaps[next.count] = row.Map;
                            next.keys[next.count] = row.Key;
                            next.count++;
                        }
                }
            }
            state = next;
            var labels = new short[state.count];
            Array.Copy(state.submaps, labels, labels.Length);
            return new Preparation(state.count, cacheWrite, labels);
        }

        // Script replay is distinct from the Date context replay used by146.
        // Null is the original147 suppression; an invalid live choice returns -1.
        public Selection Select(uint oneBased, byte scriptReplay = 0)
        {
            if (scriptReplay != 0) return null;
            var map = state.count == 0 ? state.submaps[0] : oneBased < 1 || oneBased > state.count
                ? (short)-1 : state.submaps[oneBased - 1];
            if (state.count != 0 && oneBased >= 1 && oneBased <= state.count)
            {
                var key = state.keys[oneBased - 1];
                if (key >= 1 && key <= 41) state.used[key] = 1;
            }
            return new Selection(map, state.parent_map == 3 ? (bool?)(oneBased == 1) : null);
        }
    }
}
