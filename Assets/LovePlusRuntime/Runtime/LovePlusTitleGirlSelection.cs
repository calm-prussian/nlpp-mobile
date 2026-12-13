using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusTitleNativeDocument
    {
        public string schema;
        public Descriptor[] descriptors;
        public string[] fallback_tokens;
        public uint entry_motion, clothing_next_motion, repeat_next_motion, exit_motion;
        public int exit_timeout_ticks;
        public uint[] special_clothing_selectors;
        public DateDescriptor[] date_descriptors;
        public CalendarRow[] calendar;
        [Serializable] public sealed class Descriptor
        { public int story_axis; public string mode; public string[] queries; }
        [Serializable] public sealed class DateDescriptor
        { public uint argument; public int[] queries; public int day_kind; }
        [Serializable] public sealed class CalendarRow
        { public int year, query, @event; public int[] days; }
        private Dictionary<int, CalendarRow> dates;
        private static LovePlusTitleNativeDocument cached;
        public static LovePlusTitleNativeDocument Load()
        {
            if (cached != null) return cached;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/TitleNative");
            return PrepareResourceData(asset == null ? null : asset.text);
        }
        public static LovePlusTitleNativeDocument PrepareResourceData(string json)
        {
            if (cached != null) return cached;
            var document = json == null ? null : JsonConvert.DeserializeObject<LovePlusTitleNativeDocument>(json);
            if (document?.schema != "loveplus-title-native-v1")
                throw new InvalidOperationException("Verified Title native contract is missing.");
            document.dates = document.calendar.ToDictionary(row => row.year * 256 + row.query);
            return cached = document;
        }
        public bool TryDate(int year, int query, out CalendarRow row)
            => dates.TryGetValue(year * 256 + query, out row);

        public CalendarRow Date(int year, int query)
        {
            if (!TryDate(year, query, out var row))
                throw new ArgumentOutOfRangeException(nameof(year), "Date is outside the original Title calendar contract.");
            return row;
        }
        public ulong Fallback(int girl) => ulong.Parse(fallback_tokens[girl].Substring(2), NumberStyles.HexNumber);
    }

    /// <summary>405cc8: two original STAT descriptors, shared maximum priority, then 405d6c.</summary>
    public sealed class LovePlusTitleGirlSelection
    {
        public ulong Token { get; }
        public int Girl { get; }
        public bool FriendMode { get; }
        public int CandidateCount { get; }
        public bool UsedFallback { get; }
        public LovePlusTitleGirlSelection(LovePlusPersistentSession session, int girl, DateTime now,
            LovePlusFriendConditionDatabase database = null)
        {
            Girl = girl;
            FriendMode = session.Progression.FriendMode.LoverGirlId < 0;
            var native = LovePlusTitleNativeDocument.Load();
            var descriptor = native.descriptors.Single(row => row.story_axis == girl &&
                row.mode == (FriendMode ? "friend" : "lover"));
            var context = new LovePlusTitleConditionContext(session, now);
            var matches = LovePlusFriendConditionSelection.Collect(
                database ?? LovePlusFriendConditionDatabase.LoadFromResources(), descriptor.queries, context.Evaluate);
            CandidateCount = matches.Count;
            // 405d6c compares the collection's shared priority, not per-row
            // weights. Once 6f0908 has collected it, its choices match 729998.
            var selected = LovePlusFriendConditionSelection.Pick(matches, session.ScenarioState);
            UsedFallback = selected == null || selected.Result.Token == 0;
            Token = UsedFallback ? native.Fallback(girl) : selected.Result.Token;
        }
    }

    public sealed class LovePlusTitleConditionContext
    {
        private readonly LovePlusPersistentSession session;
        private readonly LovePlusFriendConditionContext friend;
        private readonly LovePlusTitleNativeDocument native;
        private readonly DateTime now;
        // 3c7db0 does not bind input+24 or input+58. After the +4 copy in
        // 40625c, backend+28/+5c remain null: selectors 53/15 read zero even
        // in the original Title host. They must not read schedule-history data.
        public DateTime? Anniversary { get; set; }
        public LovePlusTitleConditionContext(LovePlusPersistentSession session, DateTime now)
        {
            this.session = session;
            this.now = now.Date;
            native = LovePlusTitleNativeDocument.Load();
            if (session.Progression.ProfileConfessionDate.HasValue)
            {
                Anniversary = session.Progression.ProfileConfessionDate;
            }
            else if (session.Progression.LoverMode.RelationshipStartedDate.HasValue)
            {
                Anniversary = session.Progression.LoverMode.RelationshipStartedDate;
            }
            else if (session.Progression.FriendMode.IsCompleted)
            {
                // Legacy portable saves ended at confession and never advanced
                // their calendar afterwards. Retain that old Title-only fallback;
                // it must not initialize missing native Lover state.
                var date = session.Progression.Calendar.OriginalDate;
                Anniversary = new DateTime(date.Year, date.Month, date.Day);
            }
            friend = new LovePlusFriendConditionContext(session.Progression, session.ScenarioState,
                new LovePlusPlayerAbilityState(session.ScenarioState), 0, 0, 0,
                session.Progression.FriendMode.LoverGirlId);
        }
        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            switch (predicate.Selector)
            {
                case 15: return LovePlusFriendConditionContext.CompareSigned(0,
                    unchecked((short)predicate.Argument), predicate.Operand);
                case 53: return CompareUnsigned(0, predicate.Argument, predicate.Operand);
                case 117:
                    // 40628c: device date minus main-save+38 (relationship start).
                    // Title has no history owner at backend+28, so only clamp to zero.
                    var elapsedDays = Anniversary.HasValue ? Math.Max(0, (now - Anniversary.Value.Date).Days) : 0;
                    return CompareUnsigned((uint)elapsedDays, predicate.Argument, predicate.Operand);
                case 34:
                    var season = (now.Month % 12) / 3;
                    var value = predicate.Argument;
                    var seasonMatch = value < 4 ? value == season :
                        value == 4 ? season == 1 || season == 3 :
                        value == 5 ? season == 2 || season == 0 :
                        value == 6 ? season == 1 || season == 2 :
                        value == 7 ? season == 3 || season == 0 : false;
                    return seasonMatch != (predicate.Operand != 0);
                case 40:
                    return native.date_descriptors.Single(d => d.argument == predicate.Argument).queries
                        .Any(IsDay) != (predicate.Operand != 0);
                case 39:
                case 42:
                    var intervals = native.date_descriptors.Single(d => d.argument == predicate.Argument).queries
                        .Select(query => Distance(query, predicate.Selector == 39)).ToArray();
                    var threshold = predicate.AuxiliaryArgument;
                    switch (predicate.Operand)
                    {
                        case 0: return intervals.Any(d => d == threshold);
                        case 1: return !intervals.Any(d => d == threshold);
                        case 2: return intervals.All(d => d >= threshold);
                        case 3: return intervals.Any(d => d > 0 && d <= threshold);
                        case 4: return intervals.All(d => d > threshold);
                        case 5: return intervals.Any(d => d > 0 && d < threshold);
                        default: return false;
                    }
                case 44:
                    // Native weekday axis: 0 Monday .. 6 Sunday.
                    return DayAxis(predicate.Argument) != (predicate.Operand != 0);
                default: return friend.Evaluate(predicate);
            }
        }
        private bool DayAxis(uint argument)
        {
            var day = (int)now.DayOfWeek;
            var holiday = day == 0 || LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(now);
            return argument <= 6 ? (argument + 1) % 7 == day : argument == 7 ? !holiday && day != 6 :
                argument == 8 ? !holiday : argument == 9 ? holiday || day != 6 : argument == 10 && holiday;
        }
        private bool IsDay(int query)
        {
            if (query == 74 || query == 75) return Event(query, now.Year) == now;
            return Array.BinarySearch(native.Date(now.Year, query).days, now.Month * 100 + now.Day) >= 0;
        }
        private DateTime? Event(int query, int year)
        {
            if (query == 74)
            {
                var profile = session.StoryMode.Profile;
                // Original3cedbc query74/75 first changes a February29
                //source to28 in the target non-leap year, then writes year.
                return new DateTime(year, profile.BirthMonth,
                    Math.Min(profile.BirthDay, DateTime.DaysInMonth(year, profile.BirthMonth)));
            }
            if (query == 75) return Anniversary.HasValue ?
                new DateTime(year, Anniversary.Value.Month,
                    Math.Min(Anniversary.Value.Day, DateTime.DaysInMonth(year, Anniversary.Value.Month))) : (DateTime?)null;
            var value = native.Date(year, query).@event;
            return value == 0 ? (DateTime?)null : new DateTime(year, value / 100, value % 100);
        }
        private long Distance(int query, bool future)
        {
            var date = Event(query, now.Year);
            if (!date.HasValue) return long.MinValue;
            if (future && date <= now) date = Event(query, now.Year + 1);
            else if (!future && date > now) date = Event(query, now.Year - 1);
            return !date.HasValue ? long.MinValue : (future ? (date.Value - now).Days : (now - date.Value).Days);
        }
        private static bool CompareUnsigned(uint actual, uint expected, short operand)
        {
            switch (operand)
            {
                case 0: return actual == expected;
                case 1: return actual != expected;
                case 2: return actual >= expected;
                case 3: return actual <= expected;
                case 4: return actual > expected;
                case 5: return actual < expected;
                default: return false;
            }
        }
    }
}
