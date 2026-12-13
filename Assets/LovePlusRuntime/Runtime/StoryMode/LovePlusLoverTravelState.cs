using System;
using System.Globalization;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusLoverTravelEventSnapshot
    {
        public byte second_day, hour, minute, location_offset;
        public ushort script_index;
    }

    [Serializable]
    public sealed class LovePlusLoverTravelRecordSnapshot
    {
        public byte status, kind, flags;
        public byte? heroine_calling_name;
        public string started;
        // The original 3DS travel codec archives Profile and names, without the portable diary owner.
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)] public bool original_profile_only;
        public LovePlusLoverDiaryContextSnapshot context;
        public LovePlusPlayerCallingNameArchive calling_names;
        public LovePlusCoordinateAppearance primary;
        public LovePlusCoordinateAppearance[] outfits;
        public byte[] locations = Array.Empty<byte>();
        public LovePlusLoverTravelEventSnapshot[] events = Array.Empty<LovePlusLoverTravelEventSnapshot>();
    }

    [Serializable]
    public sealed class LovePlusLoverTravelSnapshot
    {
        public int schema = 1;
        [JsonProperty(DefaultValueHandling = DefaultValueHandling.Ignore)]
        public bool original_gallery_unlocked;
        public LovePlusLoverTravelRecordSnapshot[] records;
        public string current_started;
        public ulong current_token;
    }

    /// <summary>Profile's three six-record archives,43c954 start,5a05d0
    /// completed-event capture and49c808 current trip clock/token. A caller
    /// must supply transaction copies; this owner never publishes a save.</summary>
    public sealed class LovePlusLoverTravelState
    {
        private readonly LovePlusLoverTravelSnapshot snapshot;
        private LovePlusLoverTravelState(LovePlusLoverTravelSnapshot snapshot) { this.snapshot = snapshot; }
        public static LovePlusLoverTravelState CreateNew() => new LovePlusLoverTravelState(new LovePlusLoverTravelSnapshot
        { records = Enumerable.Range(0, 18).Select(_ => new LovePlusLoverTravelRecordSnapshot()).ToArray() });
        public LovePlusLoverTravelRecordSnapshot Record(int girl, int index) => Copy(snapshot.records[Index(girl, index)]);

        internal bool HasGalleryEvents(int girl, int index) =>
            LovePlusTravelGallery.HasEvents(snapshot.records[Index(girl, index)]);

        public IEnumerable<(int Slot, int Event, DateTime Clock)> ReplayEventsOnDate(int girl, DateTime date)
        {
            for (var slot = 0; slot < 6; slot++)
            {
                var record = snapshot.records[Index(girl, slot)];
                if (record.status == 0) continue;
                var tokens = LovePlusLoverTravelTables.LogIndex(girl, record.kind);
                for (var index = 0; index < record.events.Length; index++)
                {
                    var eventRecord = record.events[index];
                    var clock = ReplayClock(record, eventRecord);
                    if (clock.Date == date.Date && eventRecord.script_index < tokens.Length &&
                        tokens[eventRecord.script_index] != 0)
                        yield return (slot, index, clock);
                }
            }
        }

        internal static DateTime ReplayClock(LovePlusLoverTravelRecordSnapshot record, LovePlusLoverTravelEventSnapshot entry)
        {
            var departure = ReplayDeparture(record);
            //5a0364 replaces hour/minute only, keeping the seconds and milliseconds.
            return departure.AddDays(entry.second_day).AddHours(entry.hour - departure.Hour)
                .AddMinutes(entry.minute - departure.Minute);
        }

        internal static DateTime ReplayDeparture(LovePlusLoverTravelRecordSnapshot record) =>
            ParseOptional(record.started) ?? throw new FormatException("Travel departure time is missing.");
        public DateTime? CurrentStarted => ParseOptional(snapshot.current_started);
        public ulong CurrentToken => snapshot.current_token;
        public void SetCurrentToken(ulong value) => snapshot.current_token = value;
        public int Begin(int girl, int kind, DateTime clock, LovePlusLoverDiaryContextSnapshot context,
            LovePlusPlayerCallingNameArchive callingNames, LovePlusCoordinateAppearance first, LovePlusCoordinateAppearance second)
        {
            if (girl < 0 || girl >= 3 || kind < 1 || kind > 3) throw new ArgumentOutOfRangeException();
            if (context == null || context.girl != girl || first?.IsValid != true || second?.IsValid != true)
                throw new InvalidOperationException("Travel start requires both original outfits and the actual heroine context.");
            var records = snapshot.records.Skip(girl * 6).Take(6).ToArray();
            var slot = LovePlusLoverTravelStart.SelectRecord(records.Select(r => r.status).ToArray(), records.Select(r => r.flags).ToArray(),
                records.Select(r => ParseOptional(r.started)?.Ticks ?? 0).ToArray());
            //43cfec clears six header bytes, not the primary descriptor. The
            //two day outfits and name records are then explicitly replaced.
            var primary = records[slot].primary?.Copy();
            snapshot.records[Index(girl, slot)] = new LovePlusLoverTravelRecordSnapshot
            {
                status = 1, kind = (byte)kind,
                heroine_calling_name = context.record_50,
                flags = 2, started = Format(clock), context = Copy(context), calling_names = LovePlusLoverPlayerNameSession.CopyArchive(callingNames, records[slot].calling_names),
                primary = primary, outfits = new[] { first.Copy(), second.Copy() }
            };
            snapshot.current_started = Format(clock);
            snapshot.current_token = 0;
            return slot;
        }
        public void SetProtected(int girl, int index, bool value)
        {
            var row = snapshot.records[Index(girl, index)];
            row.flags = (byte)(value ? row.flags | 1 : row.flags & ~1); //43c9e4
        }
        internal void SetNew(int girl, int index, bool value)
        {
            var row = snapshot.records[Index(girl, index)];
            row.flags = (byte)(value ? row.flags | 2 : row.flags & ~2); //43c9cc
        }
        public void RecordLocation(int girl, int index, byte location)
        {
            var row = snapshot.records[Index(girl, index)];
            if (row.locations.Length < 36) row.locations = row.locations.Concat(new[] { location }).ToArray(); //43c9fc
        }
        public void RecordCompletedScript(int girl, int index, DateTime clock, ulong token,
            ulong[] originalScriptIndex, LovePlusCoordinateAppearance recordedSwimsuit, byte[] locations)
        {
            if (originalScriptIndex == null || locations == null) throw new ArgumentNullException();
            var row = snapshot.records[Index(girl, index)];
            if (row.status != 1) return; //5a05d0
            var scriptIndex = Array.IndexOf(originalScriptIndex, token);
            if (scriptIndex < 0) scriptIndex = 0; //Actual original fallback when absent from the log table.
            if (row.events.Length < 50)
            {
                row.events = row.events.Concat(new[] { new LovePlusLoverTravelEventSnapshot
                {
                    second_day = (byte)(ParseOptional(row.started).Value.Day == clock.Day ? 0 : 1),
                    hour = (byte)clock.Hour, minute = (byte)clock.Minute,
                    location_offset = (byte)row.locations.Length, script_index = checked((ushort)scriptIndex)
                }}).ToArray();
                row.flags |= 2;
            }
            //5a073c qualifies only the recorder's +d0 swimsuit descriptor.
            if (LovePlusVisibleFashion.IsRecordedSwimsuit((uint)girl, recordedSwimsuit)) row.primary = recordedSwimsuit.Copy();
            foreach (var location in locations) RecordLocation(girl, index, location);
        }
        public void MarkCompleted(int girl, int index) => snapshot.records[Index(girl, index)].status = 2; //43c9c0
        public LovePlusLoverTravelSnapshot CaptureSnapshot() => Copy(snapshot);
        public LovePlusLoverTravelState Copy() => Restore(CaptureSnapshot());
        public static LovePlusLoverTravelState Restore(LovePlusLoverTravelSnapshot value)
        {
            if (value == null) return null;
            if (value.schema != 1 || value.records?.Length != 18) throw new FormatException("Invalid travel archive.");
            ParseOptional(value.current_started);
            foreach (var row in value.records)
            {
                if (row == null || row.status > 2 || (row.flags & ~3) != 0 || row.locations == null || row.locations.Length > 36 ||
                    row.events == null || row.events.Length > 50 || row.events.Any(e => e == null || e.second_day > 1 || e.hour >= 24 || e.minute >= 60 || e.location_offset > 36))
                    throw new FormatException("Invalid travel record.");
                var clock = ParseOptional(row.started);
                if (row.status != 0 && (row.kind < 1 || row.kind > 3 || clock == null || row.context == null ||
                    row.outfits?.Length != 2 || row.outfits.Any(o => o?.IsValid != true)))
                    throw new FormatException("Occupied travel record has no original context/outfit.");
                if (row.original_profile_only && row.context?.profile == null)
                    throw new FormatException("Imported travel record has no archived player Profile.");
            }
            return new LovePlusLoverTravelState(Copy(value));
        }
        private static int Index(int girl, int index) => girl >= 0 && girl < 3 && index >= 0 && index < 6 ? girl * 6 + index : throw new ArgumentOutOfRangeException();
        private static string Format(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Unspecified).ToString("O", CultureInfo.InvariantCulture);
        private static DateTime? ParseOptional(string value)
        {
            if (value == null) return null;
            if (!DateTime.TryParseExact(value, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) throw new FormatException("Invalid travel clock.");
            return date;
        }
        internal static T Copy<T>(T value) => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(value));
    }
}
