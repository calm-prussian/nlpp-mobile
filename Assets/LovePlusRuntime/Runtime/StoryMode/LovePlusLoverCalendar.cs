using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>Original Today::Rtm calendar queries, including 5d2a94 weather gates.</summary>
    public sealed partial class LovePlusLoverCalendar
    {
        private readonly LovePlusTitleNativeDocument native;
        private readonly LovePlusPlayerProfile profile;
        private readonly DateTime? anniversary;
        private readonly int girl;
        [Serializable] private sealed class Supplement
        {
            public string schema;
            public LovePlusTitleNativeDocument.CalendarRow[] rows;
            public LovePlusTitleNativeDocument.DateDescriptor[] descriptors;
        }
        private static Supplement supplement;
        private static Dictionary<(int year, int query), LovePlusTitleNativeDocument.CalendarRow> supplementRowMap;
        private static Dictionary<uint, LovePlusTitleNativeDocument.DateDescriptor> supplementDescriptorMap;
        private static LovePlusTitleNativeDocument indexedNative;
        private static Dictionary<(int year, int query), LovePlusTitleNativeDocument.CalendarRow> nativeRowMap;
        private static Dictionary<uint, LovePlusTitleNativeDocument.DateDescriptor> nativeDescriptorMap;

        public LovePlusLoverCalendar(LovePlusPlayerProfile profile, DateTime? anniversary, int girl)
        {
            this.profile = profile;
            this.anniversary = anniversary;
            this.girl = girl;
            native = LovePlusTitleNativeDocument.Load();
            if (!ReferenceEquals(indexedNative, native))
            {
                var rows = new Dictionary<(int year, int query), LovePlusTitleNativeDocument.CalendarRow>();
                if (native.calendar != null)
                    foreach (var row in native.calendar)
                        rows[(row.year, row.query)] = row;
                var descriptors = new Dictionary<uint, LovePlusTitleNativeDocument.DateDescriptor>();
                if (native.date_descriptors != null)
                    foreach (var d in native.date_descriptors)
                        descriptors[d.argument] = d;
                nativeRowMap = rows;
                nativeDescriptorMap = descriptors;
                indexedNative = native;
            }
            if (supplement == null)
            {
                var resource = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/LoverCalendarNative");
                var loaded = resource == null ? null : JsonConvert.DeserializeObject<Supplement>(resource.text);
                if (loaded?.schema != "loveplus-lover-calendar-v1")
                    throw new InvalidOperationException("Original Lover calendar supplement is missing.");
                var rows = new Dictionary<(int year, int query), LovePlusTitleNativeDocument.CalendarRow>();
                if (loaded.rows != null)
                    foreach (var row in loaded.rows)
                        rows[(row.year, row.query)] = row;
                var descriptors = new Dictionary<uint, LovePlusTitleNativeDocument.DateDescriptor>();
                if (loaded.descriptors != null)
                    foreach (var d in loaded.descriptors)
                        descriptors[d.argument] = d;
                supplementRowMap = rows;
                supplementDescriptorMap = descriptors;
                supplement = loaded;
            }
        }

        //Today::Rtm vtable+14 (3ca580), shared by410304/native958.
        public bool IsSchoolHoliday(DateTime date)
        {
            var result = false;
            foreach (var query in new[] { 115, 121, 127, 111 })
            {
                if (!TryIsDay(date, query, out var holiday))
                    throw new InvalidOperationException("Original school calendar is unavailable for " + date.ToString("yyyy-MM-dd"));
                result |= holiday;
            }
            return result;
        }

        public bool TryIsDay(DateTime date, int query, out bool result)
        {
            result = false;
            if (query < 0 || query > 255) return false;
            if (query == 74 && profile == null || query == 75 && !anniversary.HasValue) return false;
            // 0x3ca8ec -> 0x602168: Today::Rtm::IsDay checks nn::fnd::DateTime
            // bounds (1900..2189) first and returns 0 for out-of-range years
            // (such as an accelerated Friend/Retrospect calendar advancing past
            // 2189-12-31 into 2190), while unknown query IDs remain unavailable.
            if (date.Year < 1900 || date.Year > 2189)
                return TryIsDay(new DateTime(2012, 1, 1), query, out _);
            if (TryTravelDay(date, query, out result)) return true;
            if (query == 148)
            {
                foreach (var holiday in new[] { 115, 121, 127, 111 })
                {
                    if (!TryIsDay(date, holiday, out var excluded)) return false;
                    if (excluded) return true;
                }
                result = date.Date >= Sunday(date.Year, 11, 2).AddDays(1) && date.Date < Sunday(date.Year, 11, 4);
                return true;
            }
            if (query == 123 || query == 129 || query == 130)
            {
                var july = new DateTime(date.Year, 7, 1);
                var secondSaturday = july.AddDays((6 - (int)july.DayOfWeek + 7) % 7 + 7);
                result = query == 123 ? date.Month == 10 || date.Month == 11 :
                    query == 130 ? date.Month == 1 || date.Month == 2 || date.Month == 12 :
                    date.Date >= secondSaturday && date.Date < new DateTime(date.Year, 9, 1);
                return true;
            }
            if (query >= 150 && query <= 152)
            {
                var months = query == 150 ? new[] { 3 } : query == 151 ? new[] { 7, 8 } : new[] { 12 };
                result = months.Any(month => Window(date.Date, Sunday(date.Year, month, 4).AddDays(1), 5));
                return true;
            }
            if (query == 74 || query == 75)
            {
                if (query == 74 && profile == null || query == 75 && !anniversary.HasValue) return false;
                var month = query == 74 ? profile.BirthMonth : anniversary.Value.Month;
                var day = query == 74 ? profile.BirthDay : anniversary.Value.Day;
                // 3cedbc moves a February 29 anniversary to February 28 in a non-leap year.
                result = date.Month == month && date.Day == Math.Min(day, DateTime.DaysInMonth(date.Year, month));
                return true;
            }
            if (query == 24 || query == 27 || query == 36 || query == 41 || query == 53 || query == 54 || query == 28 || query == 55 || query == 56 || query == 57 || query == 60 || query == 61 || query == 111 || query == 112 || query == 128 || query == 113 || query == 115 || query == 121 || query == 127 || query == 141 || query == 149)
            {
                if (!supplementRowMap.TryGetValue((date.Year, query), out var row) || row == null) return false;
                result = Array.BinarySearch(row.days, date.Month * 100 + date.Day) >= 0;
                return true;
            }
            if (!native.TryDate(date.Year, query, out var nativeRow)) return false;
            result = Array.BinarySearch(nativeRow.days, date.Month * 100 + date.Day) >= 0;
            return true;
        }

        private LovePlusTitleNativeDocument.DateDescriptor LookupDescriptor(uint argument)
        {
            if (nativeDescriptorMap != null && nativeDescriptorMap.TryGetValue(argument, out var nd)) return nd;
            if (supplementDescriptorMap != null && supplementDescriptorMap.TryGetValue(argument, out var sd)) return sd;
            return argument < OriginalDescriptors.Length ? OriginalDescriptors[argument] : null;
        }

        public bool TryMatches(DateTime date, uint argument, out bool result)
        {
            result = false;
            var descriptor = LookupDescriptor(argument);
            if (descriptor == null) return false;
            var available = true;
            foreach (var query in descriptor.queries)
            {
                if (!TryIsDay(date, query, out var match)) available = false;
                else if (match) { result = true; return true; }
            }
            return available;
        }

        // 72b000 shifts the calendar boundary to 05:00; 72ae30 compares the
        // next strictly future event, including on the anniversary itself.
        public bool TryEvaluateUpcoming(DateTime now, uint argument, uint days, short operand, out bool result, bool useFiveAmBoundary = true,
            bool preserveAnniversaryTime = false)
        {
            result = false;
            var descriptor = LookupDescriptor(argument);
            if (descriptor == null) return false;
            if (descriptor.queries.Length == 0 || descriptor.queries[0] == 0xf0) return true;
            var date = now.Date.AddDays(useFiveAmBoundary && now.Hour < 5 ? -1 : 0);
            result = operand == 2 || operand == 4;
            foreach (var query in descriptor.queries.Take(8))
            {
                if (!TryHistoryStartDate(date.Year, query, out var upcoming)) return false;
                //Retail3cedbc/75 retains Profile+38 time while changing its
                //year. Type0/49 compares that full timestamp with00:00 before
                //601e8c computes calendar days. Other existing callers retain
                //their independently verified contract until reviewed.
                if(preserveAnniversaryTime && query==75 && anniversary.HasValue)upcoming=upcoming.Date+anniversary.Value.TimeOfDay;
                if(date>=upcoming)
                {
                    if(!TryHistoryStartDate(date.Year+1,query,out upcoming))return false;
                    if(preserveAnniversaryTime && query==75 && anniversary.HasValue)upcoming=upcoming.Date+anniversary.Value.TimeOfDay;
                }
                var difference = unchecked((uint)(upcoming - date).Days);
                switch (operand)
                {
                    case 0: case 1:
                        if (difference == days) { result = operand == 0; return true; }
                        break;
                    case 2: if (difference < days) { result = false; return true; } break;
                    case 3: if ((int)difference > 0 && difference <= days) { result = true; return true; } break;
                    case 4: if (difference <= days) { result = false; return true; } break;
                    case 5: if ((int)difference > 0 && difference < days) { result = true; return true; } break;
                }
            }
            if (operand == 1) result = true;
            return true;
        }

        private bool TryEvent(int year, int query, out DateTime date)
        {
            date = default;
            // 0x3cedbc initializes *outDate to the 1900-01-01 lower-bound sentinel
            // and still returns true when year is outside nn::fnd::DateTime's
            // 1900..2189 range (e.g. an imported 2189-12-31 Retrospect save
            // advancing into 2190, or late-2189 TryEvaluateUpcoming probing year+1).
            if (year < 1900 || year > 2189)
            {
                if (!TryEvent(2012, query, out _)) return false;
                date = new DateTime(1900, 1, 1);
                return true;
            }
            if (query >= 93 && query <= 106) return TryTravelPoint(year, query, out date);
            int month, day;
            if (query == 74 || query == 75)
            {
                if (query == 74 && profile == null || query == 75 && !anniversary.HasValue) return false;
                month = query == 74 ? profile.BirthMonth : anniversary.Value.Month;
                day = query == 74 ? profile.BirthDay : anniversary.Value.Day;
                date = new DateTime(year, month, Math.Min(day, DateTime.DaysInMonth(year, month)));
                return true;
            }
            if (!supplementRowMap.TryGetValue((year, query), out var row))
                nativeRowMap.TryGetValue((year, query), out row);
            if (row == null) return false;
            var nativeEvent = row.@event;
            //The resource row exists but72b098/3cedbc returns the original
            //1900-01-01 lower bound (e.g. unsupported XDAY queries7/8).
            //Zero event is a known sentinel, not an unavailable calendar owner.
            if (nativeEvent == 0) { date = new DateTime(1900,1,1); return true; }
            date = new DateTime(year, nativeEvent / 100, nativeEvent % 100);
            return true;
        }

        public bool? ForcedSunny(DateTime date)
        {
            // 5d2a94 first tests event axes1..6, then 5d533c at all seven time bands.
            // With every band visited, its nonempty time ranges reduce to these original queries.
            var queries = new[] { 74, girl, 75, 10, 13, 40, 14, 60, 23, 122, 30, 32, 42, 3, 46, 91, 47 };
            var available = true;
            foreach (var query in queries)
            {
                if (query < 0 || !TryIsDay(date, query, out var match)) available = false;
                else if (match) return true;
            }
            return available ? false : (bool?)null;
        }
    }
}
