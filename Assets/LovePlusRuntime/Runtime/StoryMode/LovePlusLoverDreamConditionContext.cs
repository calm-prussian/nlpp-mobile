using System;
using System.Linq;

namespace LovePlus.Scenario
{
    // Values are original fields or explicitly identified original owner queries.
    // TryRead=false means unavailable evidence/state, never a native zero value.
    public enum LovePlusLoverDreamField
    {
        SelectedGirl, CurrentDateTicks, NativeClockTicks, CurrentHour, CurrentDayKind, CurrentGameDay, CurrentRtcElapsedDays,
        CompletedActionGrade, CompletedActionCategory, CurrentActionCategory, PreviousActionCategory, CurrentActionGrade, CurrentActionLocation,
        IsFriendContext, IsLiveCalendarContext, OtherGirlHistoryOnConditionDay,
        CalendarSpecialDayMatch, CalendarHolidayMatch, CalendarEnabled, GiftStatus1Count,
        PreviousDayActiveDateAppointment, DateStartedOnConditionDay,
        Owner28UIntA4, Owner28UIntB8, Owner44UIntB4, Owner24Child30UShort34,
        RelationshipType, RelationshipFeeling, NormalRelationshipScore, LoverFriendship, PlayerBiorhythmGrade, HasDateAppointment, HasStudyAppointment,
        Owner24Stat0Value, Owner20Date38Ticks, Owner28Counter38,
        Owner44UShort4c, Owner44UShort58, Owner44UIntAc, TransientCounter,
        Owner24Child30Byte4c, Owner48UInt14, Owner48UInt28,
        Anchor5aTicks, Owner68UIntA0, Owner68UInt104, Owner68UInt20,
        SpotCountsAvailable, BitFlagsAvailable, U8FlagsAvailable, WeatherAvailable,
        Owner28ClockTotal10, AppointmentSlot3Status, AppointmentSlot3DateTicks, PlayerBirthdayMonthDaySum,
        DownloadedSpotEventMatch, StorageTaskPresent, StorageTaskError,
        AppointmentOwnerPresent, AppointmentDraftDateTicks,
        PreviousYearStatus7GiftCategory,
        PlayerPersonalityKind, PlayerPersonalityChange, LoverDaysSinceCounterReset, PreviousSlot2AfterSchoolEncounterMatch
    }

    public interface ILovePlusLoverDreamConditionInput
    {
        bool TryRead(LovePlusLoverDreamField field, int index, out long value);
        bool TryWrite(LovePlusLoverDreamField field, int index, long value);
    }

    public interface ILovePlusLoverCalendarConditionInput
    {
        bool TryEvaluateUpcoming(uint argument, uint days, short operand, out bool result);
        bool TryEvaluateCalendarDayUpcoming(uint argument, uint days, short operand, out bool result);
    }

    public interface ILovePlusLoverMainCalendarConditionInput
    {
        bool TryEvaluateSchoolDay(uint argument, short operand, out bool result);
    }

    public interface ILovePlusLoverPlayerPersonalityConditionInput
    {
        bool TryReadPlayerPersonalityKind(out int personalityKind);
    }

    public interface ILovePlusLoverCompletedActionFallbackInput
    {
        bool TryReadDateMismatchedCompletedAction(LovePlusLoverDreamField field, int index, out long value);
    }

    public sealed partial class LovePlusLoverDreamProgressionInput :
        ILovePlusLoverPlayerPersonalityConditionInput,
        ILovePlusLoverCompletedActionFallbackInput
    {
        public int? PersonalityKind => progression.FriendMode?.MailCallbacks?.PersonalityKind;

        public bool TryReadPlayerPersonalityKind(out int personalityKind)
        {
            var kind = PersonalityKind;
            if (!kind.HasValue)
            {
                personalityKind = 0;
                return false;
            }
            personalityKind = kind.Value;
            return true;
        }

        // 0x3f1d9c -> 0x40d58c initializes backend+0x81..0x84 to 5 (UnresolvedGrade)
        // and backend+0x89..0x8c to 0 when the live clock (e.g. L+ hardware RTC or
        // 00:00 midnight rollover) differs from LoverCurrentDay.Date.
        public bool TryReadDateMismatchedCompletedAction(
            LovePlusLoverDreamField field,
            int index,
            out long value)
        {
            value = 0;
            if (index < 0 || index >= 4 || PreviousActionOwner != null || completedSlots != null ||
                currentDay == null || currentDay.Date == currentDate.Date)
            {
                return false;
            }
            if (field == LovePlusLoverDreamField.CompletedActionGrade)
            {
                value = LovePlusScheduleSlot.UnresolvedGrade;
                return true;
            }
            if (field == LovePlusLoverDreamField.CompletedActionCategory)
            {
                value = 0;
                return true;
            }
            return false;
        }
    }

    /// <summary>Original 40628c dream readers. No missing-owner success fallback.</summary>
    public sealed partial class LovePlusLoverDreamConditionContext
    {
        private readonly ScenarioGameState state;
        private readonly ILovePlusLoverDreamConditionInput input;
        private static readonly int[] SpotMap = { 1, 2, 3, 4, 101, 102, 201, 202, 203, 204, 301, 304, 305, 306, 303, 302, 401, 404, 402, 103, 405, 406, 205, 403, 10201, 10202, 10203, 10204, 10205, 10206, 10401, 10402, 10403, 10404, 10406, 10405, 10407, 11001, 11002, 11003, 11004, 11005, 11006, 1, 10704, 10705, 10706, 10707, 11401, 11402, 11403, 11404, 11201, 11202, 11101, 11102, 11103, 11104, 11501, 11502, 11701, 11702, 11703, 11601, 11602, 11603, 12001, 12002, 12003, 10501, 10502, 10503, 104, 10601, 10602, 10603, 604, 603, 11801, 11802, 11803, 11902, 11901, 11903, 10901, 10902, 10903 };
        private static readonly int[] SumSpots = { 613, 414, 310, 217, 115, 19 };
        private static readonly int[] SpecialDates = { 5,27,10,13,2,9,7,19,12,4,2,11,3,9 };
        private static readonly uint[] GirlFlags = { 0x0100001au, 0x0200001cu, 0x03000019u };
        // 40628c case 0x128 -> DAT_007c8f38..007c8f7c (3 girls x 3 groups x 3 SINF bitflags).
        private static readonly uint[][] ObentoTutorialFlags =
        {
            new[] { 0x940005c1u, 0x940005c2u, 0x940005c3u },
            new[] { 0x940005c7u, 0x940005c8u, 0x940005c9u },
            new[] { 0x940005cdu, 0x940005ceu, 0x940005cfu },
            new[] { 0x8b0005c1u, 0x8b0005c2u, 0x8b0005c3u },
            new[] { 0x8b0005c7u, 0x8b0005c8u, 0x8b0005c9u },
            new[] { 0x8b0005cdu, 0x8b0005ceu, 0x8b0005cfu },
            new[] { 0x810005c1u, 0x810005c2u, 0x810005c3u },
            new[] { 0x810005c7u, 0x810005c8u, 0x810005c9u },
            new[] { 0x810005cdu, 0x810005ceu, 0x810005cfu }
        };

        public LovePlusLoverDreamConditionContext(ScenarioGameState state,
            ILovePlusLoverDreamConditionInput input)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
            this.input = input ?? throw new ArgumentNullException(nameof(input));
        }

        public bool TryEvaluate(LovePlusFriendConditionPredicate predicate, out bool result,
            out string diagnostic)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return TryEvaluate(predicate.Selector, predicate.Argument,
                predicate.AuxiliaryArgument, predicate.Operand, out result, out diagnostic);
        }

        public bool TryEvaluate(short selector, uint argument, uint auxiliary, short operand,
            out bool result, out string diagnostic)
        {
            try
            {
                result = Evaluate(selector, argument, auxiliary, operand);
                diagnostic = null;
                return true;
            }
            catch (NotSupportedException exception)
            {
                result = false;
                diagnostic = "Dream selector " + selector + ": " + exception.Message;
                return false;
            }
        }

        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            return Evaluate(predicate.Selector, predicate.Argument,
                predicate.AuxiliaryArgument, predicate.Operand);
        }

        public bool Evaluate(short selector, uint argument, uint auxiliary, short operand)
        {
            int actual;
            var expected = unchecked((short)argument);
            switch (selector)
            {
                case 118: case 191: case 193: case 209: case 210: case 211: case 218: case 291: case 295: case 298:
                    return EvaluateRtc(selector, argument, auxiliary, operand);
                case 0: return true;
                // 40628c case 0x0c -> 78b438(flag, 1, operand): arg==1 reads 0x04000681 when bit flags exist;
                // arg==0 reads the 3DS StreetPass/SpotPass runtime byte (0 offline).
                case 12:
                {
                    var flag = 0;
                    if (argument == 1)
                    {
                        Available(LovePlusLoverDreamField.BitFlagsAvailable);
                        flag = state.ReadBitFlag(0x04000681u) != 0 ? 1 : 0;
                    }
                    return Compare(flag, 1, operand);
                }
                // 4061ec tries both dispatchers; neither handles13 and the
                // original extension dispatcher40b7c0 returns true unchanged.
                case 13: return true;
                case 1: case 2:
                    return ActionMatches(argument, (int)Read(selector == 1 ?
                        LovePlusLoverDreamField.CurrentActionCategory : LovePlusLoverDreamField.PreviousActionCategory)) != (operand != 0);
                case 4:
                    var grade = Read(LovePlusLoverDreamField.CurrentActionGrade);
                    return Compare(grade >= 1 && grade <= 4 ? grade : 0, unchecked((byte)argument), operand);
                case 3:
                    for (var slot = 0; slot < 4; slot++)
                        if (Read(LovePlusLoverDreamField.CompletedActionGrade, slot) != 5 &&
                            ActionMatches(argument, (int)Read(LovePlusLoverDreamField.CompletedActionCategory, slot)))
                            return true;
                    return false; // Original ignores operand.
                case 6:
                    return Compare(Read(LovePlusLoverDreamField.SelectedGirl), expected - 1, operand);
                case 18: case 19: case 22: case 23: case 26: case 27: case 30: case 31:
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    return (state.ReadBitFlag(argument) != 0) == (auxiliary == 1);
                case 20: case 24: case 28: case 32:
                    return Compare(ByteFlag(argument), unchecked((byte)auxiliary), operand);
                case 21: case 25: case 29: case 33:
                    //40628c reads backend+28 -> statistics+24. The RTC elapsed
                    //field remains independent for every other predicate.
                    return LovePlusFriendTimeFlags.IsEnabledWithProgressDay(state, argument,
                        new LovePlusProgressDayCounterState(state).ReadNullable(),
                        checked((int)Read(LovePlusLoverDreamField.CurrentHour)), 0) == (auxiliary == 1);
                case 59: case 60: case 61:
                    return Compare(LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)(selector - 59),
                        (int)Read(LovePlusLoverDreamField.RelationshipType, selector - 59)), argument, operand);
                case 34:
                    var month = Date(LovePlusLoverDreamField.CurrentDateTicks).Month;
                    var season = month < 3 || month == 12 ? 3 : month < 6 ? 0 : month < 9 ? 1 : 2;
                    bool seasonal;
                    switch (argument)
                    {
                        case 0: seasonal = season == 3; break;
                        case 1: seasonal = season == 0; break;
                        case 2: seasonal = season == 1; break;
                        case 3: seasonal = season == 2; break;
                        case 4: seasonal = season == 0 || season == 2; break;
                        case 5: seasonal = season == 1 || season == 3; break;
                        case 6: seasonal = season == 0 || season == 1; break;
                        case 7: seasonal = season == 2 || season == 3; break;
                        default: seasonal = false; break;
                    }
                    return Invert(seasonal, operand);
                case 35: return Invert(TimeMatches(argument), operand);
                case 38:
                    if (CalendarDisabled()) return false;
                    if (!(input is ILovePlusLoverCalendarWeekConditionInput weekCalendar) ||
                        !weekCalendar.TryEvaluateUpcomingWeeks(argument, auxiliary, operand, out var upcomingWeek))
                        throw new NotSupportedException("Original upcoming week calendar query is unavailable.");
                    return upcomingWeek;
                case 39:
                    if (CalendarDisabled()) return false;
                    if (!(input is ILovePlusLoverCalendarConditionInput dayCalendar) ||
                        !dayCalendar.TryEvaluateCalendarDayUpcoming(argument, auxiliary, operand, out var calendarUpcoming))
                        throw new NotSupportedException("Unavailable original calendar-day upcoming query.");
                    return calendarUpcoming;
                case 40:
                    if (CalendarDisabled()) return false;
                    return Invert(Read(LovePlusLoverDreamField.CalendarSpecialDayMatch,
                        checked((int)argument)) != 0, operand);
                case 41:
                    if (CalendarDisabled()) return true;
                    return !Invert(Read(LovePlusLoverDreamField.CalendarSpecialDayMatch,
                        checked((int)argument)) != 0, operand);
                case 42:
                    if (CalendarDisabled()) return false;
                    if (!(input is ILovePlusLoverCalendarWeekConditionInput previousCalendar) ||
                        !previousCalendar.TryEvaluateDaysSince(argument, auxiliary, operand, out var previousDays))
                        throw new NotSupportedException("Original days-since calendar query is unavailable.");
                    return previousDays;
                case 43:
                    var date = Date(LovePlusLoverDreamField.CurrentDateTicks);
                    for (var i = 0; i < SpecialDates.Length; i += 2)
                        if (date.Month == SpecialDates[i] && date.Day == SpecialDates[i + 1]) return true;
                    return false; // Original ignores argument/operand.
                case 44: return Invert(DayMatches(argument), operand);
                //40628c case0x30: live RTC hour*100+minute, not scenario hour.
                case 48:
                    var rtc = Date(LovePlusLoverDreamField.NativeClockTicks);
                    return Compare(rtc.Hour * 100 + rtc.Minute, argument, operand);
                case 51:
                    //40628c/7333d0: profile+38 year vs this query's year.
                    //The argument is a boolean request; aux/operand are ignored.
                    return (Date(LovePlusLoverDreamField.Owner20Date38Ticks).Year ==
                        Date(LovePlusLoverDreamField.CurrentDateTicks).Year) == (argument != 0);
                case 52:
                    if (CalendarDisabled()) return false;
                    if (!(input is ILovePlusLoverCalendarConditionInput calendar) ||
                        !calendar.TryEvaluateUpcoming(argument, auxiliary, operand, out var upcoming))
                        throw new NotSupportedException("Unavailable original upcoming calendar query.");
                    return upcoming;
                case 54:
                    if (!(input is ILovePlusLoverMainCalendarConditionInput schoolCalendar) ||
                        !schoolCalendar.TryEvaluateSchoolDay(argument, operand, out var schoolDay))
                        throw new NotSupportedException("Original school-day calendar context is unavailable.");
                    return schoolDay;
                case 55:
                    Available(LovePlusLoverDreamField.WeatherAvailable);
                    var weather = state.NativeWeather.weather;
                    return Invert(argument == 4 ? weather <= 1 : argument == 5 ?
                        weather == 2 || weather == 3 : weather == argument, operand);
                case 68: case 69: case 70:
                    actual = LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(
                        (int)Read(LovePlusLoverDreamField.RelationshipType, selector - 68),
                        (int)Read(LovePlusLoverDreamField.RelationshipFeeling, selector - 68));
                    return Compare((uint)actual, argument, operand);
                case 77: case 98: return argument == 0; // Original fixed axes ignore operand.
                case 81: case 82: case 83: case 84:
                    var stat = unchecked((short)Read(LovePlusLoverDreamField.Owner24Stat0Value, selector - 81));
                    actual = 0;
                    while (actual < 6 && stat >= (actual + 1) * 42) actual++;
                    return Compare(actual, argument, operand);
                case 85: case 86: case 87: case 88:
                    return Compare(unchecked((short)Read(LovePlusLoverDreamField.Owner24Stat0Value, selector - 85)), expected, operand);
                case 107: case 108: case 109:
                    return Compare(Read(LovePlusLoverDreamField.IsFriendContext) == 0 &&
                        Read(LovePlusLoverDreamField.SelectedGirl) == selector - 107 ? 255 :
                        unchecked((short)Read(LovePlusLoverDreamField.NormalRelationshipScore, selector - 107)), expected, operand);
                case 104: case 105: case 106:
                    var girl = selector - 104;
                    actual = Read(LovePlusLoverDreamField.SelectedGirl) == girl ? 18 :
                        RelationshipStage(girl);
                    return Compare(actual, expected, operand);
                case 117:
                    var elapsed = (Date(LovePlusLoverDreamField.CurrentDateTicks).Date -
                        Date(LovePlusLoverDreamField.Owner20Date38Ticks).Date).Days;
                    var floor = unchecked((int)Read(LovePlusLoverDreamField.Owner28Counter38));
                    if (elapsed < 0 && floor < 7)
                    {
                        if (!input.TryWrite(LovePlusLoverDreamField.Owner28Counter38, 0, 7))
                            throw Missing(LovePlusLoverDreamField.Owner28Counter38, 0, "write");
                        floor = 7;
                    }
                    return Compare(Math.Max(elapsed, floor), expected, operand);
                case 119:
                    return Compare(LovePlusLoverFeelingTick.FriendshipLevel(
                        checked((uint)Read(LovePlusLoverDreamField.LoverFriendship))), expected, operand);
                case 90: case 91: case 92: case 93:
                    return Compare(Read(LovePlusLoverDreamField.PlayerBiorhythmGrade, selector - 90), argument, operand);
                case 99:
                {
                    // 40628c case 0x63: *(*(Player+0x38)+0x24) personality kind 0..3; inverts on operand != 0 (0x0040a1d0).
                    var personalityKind = Read(LovePlusLoverDreamField.PlayerPersonalityKind);
                    bool personalityMatches;
                    switch (argument)
                    {
                        case 0: case 1: case 2: case 3:
                            personalityMatches = personalityKind == (long)argument;
                            break;
                        case 4:
                            personalityMatches = personalityKind == 0 || personalityKind == 1;
                            break;
                        case 5:
                            personalityMatches = personalityKind == 2 || personalityKind == 3;
                            break;
                        case 6:
                            personalityMatches = personalityKind == 0 || personalityKind == 2;
                            break;
                        case 7:
                            personalityMatches = personalityKind == 1 || personalityKind == 3;
                            break;
                        default:
                            personalityMatches = false;
                            break;
                    }
                    return Invert(personalityMatches, operand);
                }
                case 100:
                    // 40628c case 0x64: *(Player+38)+28 personality-change code 1..4 (3e59e4); ignores operand.
                    var personalityChange = Read(LovePlusLoverDreamField.PlayerPersonalityChange);
                    return argument < 4 && personalityChange == (long)argument + 1;
                case 206:
                {
                    var good = 0; var great = 0; var best = 0;
                    for (var slot = 0; slot < 3; slot++)
                    {
                        var previousGrade = Read(LovePlusLoverDreamField.CompletedActionGrade, slot);
                        if (previousGrade == 4) { best++; great++; good++; }
                        else if (previousGrade == 3) { great++; good++; }
                        else if (previousGrade == 2) good++;
                    }
                    return Compare(best > 0 || great > 0 && good > 1 ? 2 : good > 1 ? 1 : 0, argument, operand);
                }
                case 165:
                    return (Read(LovePlusLoverDreamField.HasDateAppointment) != 0) != (argument == 0) != (operand == 1);
                case 246:
                    return Compare(LovePlusLoverQuestPredicates.AnyFinished(state, argument) ? 1 : 0, 1, operand);
                case 214:
                    if (argument >= 18) return unchecked((int)auxiliary) < 0;
                    if (!new LovePlusLoverEventDateHistory(state).TryRead(argument % 3, argument / 3, out var recordedDay))
                        throw new NotSupportedException("Original event date history is unavailable.");
                    var historyDate = Date(LovePlusLoverDreamField.CurrentDateTicks).Date;
                    var age = historyDate.Year < 2000 || !recordedDay.HasValue ? -1 : (historyDate - recordedDay.Value).Days;
                    return age < 0 || age > unchecked((int)auxiliary); // Operand is ignored by72c10c.
                case 297:
                    var studyMatch = false;
                    if (Read(LovePlusLoverDreamField.HasStudyAppointment) != 0)
                    {
                        var studyKind = ByteFlag(0x04000885);
                        studyMatch = auxiliary == 0 ? studyKind != 0 :
                            auxiliary == 1 || auxiliary == 4 ? studyKind == 1 :
                            auxiliary == 2 ? studyKind == 2 : auxiliary == 3 && studyKind == 3;
                    }
                    return studyMatch != (argument == 0) != (operand == 1);
                case 36:
                    return Compare(Date(LovePlusLoverDreamField.CurrentDateTicks).Month, unchecked((int)argument), operand);
                case 37:
                    var weekDate = Date(LovePlusLoverDreamField.CurrentDateTicks);
                    var sunday = weekDate.Date.AddDays(-(int)weekDate.DayOfWeek);
                    var first = new DateTime(sunday.Year, sunday.Month, 1);
                    var firstSunday = first.AddDays((7 - (int)first.DayOfWeek) % 7);
                    var week = (sunday - firstSunday).Days / 7 + 1;
                    var weekArgument = argument > 59 ? unchecked((int)(argument + (uint)sunday.Month * 5 - 65)) : (int)argument;
                    return Compare(sunday.Month * 5 + week - 6, weekArgument, operand);
                case 292:
                    return Compare(Date(LovePlusLoverDreamField.CurrentDateTicks).Year, unchecked((int)argument), operand);
                case 78: case 79: return argument == 0;
                case 187: return (argument == 0) != (operand == 1);
                case 188: return Read(LovePlusLoverDreamField.IsFriendContext) != 0
                    ? argument == 0 : (argument == 0) != (operand == 1);
                case 120:
                    var liveCalendarContext = input.TryRead(LovePlusLoverDreamField.IsLiveCalendarContext, 0, out var isLive)
                        ? isLive != 0 : Read(LovePlusLoverDreamField.CalendarEnabled) != 0;
                    return (liveCalendarContext != (argument == 0)) != (operand == 1);
                case 170:
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    return (state.ReadBitFlag(0x04000611u) != 0) != (argument == 0);
                case 171: return Compare(unchecked((uint)Read(LovePlusLoverDreamField.Owner44UIntAc)), argument, operand);
                case 174:
                {
                    Available(LovePlusLoverDreamField.SpotCountsAvailable);
                    var mappedSpot = argument < SpotMap.Length ? SpotMap[argument] : -1;
                    if (mappedSpot != 201) return false;
                    var cooldown = unchecked((sbyte)LovePlusFriendSpotCounts.ReadDateCooldown(state));
                    return cooldown >= 0 && Compare(cooldown, auxiliary, operand);
                }
                case 181: case 182: case 225: case 274: return false; // Original dispatcher returns false unconditionally.
                case 146: case 147: case 148:
                    if (argument == 87) return true;
                    var spot = argument < SpotMap.Length ? SpotMap[argument] : -1;
                    return Compare(Spot(selector - 144, spot), unchecked((short)auxiliary), operand);
                case 150: case 151:
                    return Compare(unchecked((ushort)Read(selector == 150 ?
                        LovePlusLoverDreamField.Owner44UShort4c : LovePlusLoverDreamField.Owner44UShort58)), expected, operand);
                case 53: return Compare(unchecked((uint)Read(LovePlusLoverDreamField.Owner28UIntA4)), argument, operand);
                case 159: return Compare(unchecked((uint)Read(LovePlusLoverDreamField.Owner44UIntB4)), argument, operand);
                case 160: return Compare(unchecked((uint)Read(LovePlusLoverDreamField.Owner28UIntB8)), argument, operand);
                case 183: return Compare(unchecked((ushort)Read(LovePlusLoverDreamField.Owner24Child30UShort34)), unchecked((int)argument), operand);
                case 184:
                    return Compare(unchecked((ushort)Read(LovePlusLoverDreamField.LoverDaysSinceCounterReset)),
                        unchecked((int)argument), operand);
                case 194:
                    // 40628c draws once even for unconditional/unsupported modes;
                    // operand is ignored. The caller rolls back RNG on failure.
                    var roll = state.NextRandom(100);
                    switch (argument)
                    {
                        case 0: case 5: return roll < auxiliary;
                        case 1: case 4: return Read(LovePlusLoverDreamField.IsFriendContext) == 0 && roll < 10;
                        case 2: return Read(LovePlusLoverDreamField.IsFriendContext) == 0 && roll < 35;
                        case 3: return (Read(LovePlusLoverDreamField.IsFriendContext) == 0 &&
                            Read(LovePlusLoverDreamField.IsLiveCalendarContext) != 0) || roll < 70;
                        case 6: return roll < 70;
                        case 7: return true;
                        case 8: return roll < 10;
                        default: return false;
                    }
                case 155:
                    return ((Read(LovePlusLoverDreamField.DateStartedOnConditionDay) != 0) != (argument == 0)) != (operand == 1);
                case 156: case 157: case 158:
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    return Compare(state.ReadBitFlag(0x0400060cu + (uint)(selector - 156)) != 0 ? 1 : 0,
                        argument != 0 ? 1 : 0, operand);
                case 154:
                    // 40628c case9a: 731240 selects active slot0 then slot1;
                    // 72b000 uses the previous calendar day before 05:00.
                    // The native branch ignores operand and auxiliary.
                    return (Read(LovePlusLoverDreamField.PreviousDayActiveDateAppointment) != 0) != (argument == 0);
                case 185:
                    return Compare(unchecked((byte)Read(LovePlusLoverDreamField.TransientCounter,
                        checked((int)argument))), unchecked((int)auxiliary), operand);
                case 186:
                    return Compare(unchecked((byte)Read(LovePlusLoverDreamField.Owner24Child30Byte4c,
                        checked((int)argument))), unchecked((int)auxiliary), operand);
                case 197:
                    return LovePlusOriginalLocationPredicate.Matches(argument,
                        unchecked((short)Read(LovePlusLoverDreamField.CurrentActionLocation)), operand);
                case 199:
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    var outingFlag = argument >= 1 && argument <= 4 && state.ReadBitFlag(0x04000011u + argument) != 0;
                    if (argument == 0) outingFlag = Enumerable.Range(0, 4).All(index => state.ReadBitFlag(0x04000012u + (uint)index) == 0);
                    return outingFlag != (operand == 1);
                case 195: case 196:
                    return Compare(Spot(selector - 195, expected), unchecked((short)auxiliary), operand);
                case 203: case 204:
                    return Compare(unchecked((uint)Read(selector == 203 ?
                        LovePlusLoverDreamField.Owner48UInt14 : LovePlusLoverDreamField.Owner48UInt28)), argument, operand);
                // 40628c -> 409574 -> 726288: shared byte-owner queries.
                case 205: return Compare(ByteFlag(0x0400081bu), unchecked((byte)argument), operand);
                case 207: return Compare(ByteFlag(0x040001ebu), unchecked((byte)argument), operand);
                case 208: return Compare(ByteFlag(0x040001ecu), unchecked((byte)argument), operand);
                case 215:
                    return new LovePlusLoverEventTotalDays(state).Evaluate(argument, auxiliary,
                        checked((uint)Read(LovePlusLoverDreamField.CurrentRtcElapsedDays)));
                case 216: return Compare(ByteFlag(0x04000206u), expected, operand);
                case 217:
                    var days = (Date(LovePlusLoverDreamField.CurrentDateTicks) -
                        Date(LovePlusLoverDreamField.Anchor5aTicks)).TotalDays;
                    return days >= 0 && Compare((uint)days, argument, operand);
                case 220:
                    if (argument > 2) return Compare(0, auxiliary, operand);
                    var field = argument == 0 ? LovePlusLoverDreamField.Owner68UIntA0 :
                        argument == 1 ? LovePlusLoverDreamField.Owner68UInt104 : LovePlusLoverDreamField.Owner68UInt20;
                    return Compare(unchecked((uint)Read(field)), auxiliary, operand);
                case 221:
                    Available(LovePlusLoverDreamField.SpotCountsAvailable);
                    return Compare(argument < 3 ? LovePlusFriendSpotCounts.ReadAggregate(state, 0, (int)argument + 3) : 0,
                        unchecked((short)auxiliary), operand);
                case 222:
                    // 40628c case 0xde -> 78b438(match, arg != 0, operand).
                    return Compare(Read(LovePlusLoverDreamField.PreviousSlot2AfterSchoolEncounterMatch) != 0 ? 1 : 0,
                        argument != 0 ? 1 : 0, operand);
                case 223:
                    if (!(input is ILovePlusLoverStudySessionConditionInput study) ||
                        !study.TryHasStudySession(out var hasStudy))
                        throw new NotSupportedException("Original study-session time bank or context+b9 is unavailable.");
                    return hasStudy; // 40b7c0 ignores argument, auxiliary and operand.
                case 224:
                    return Compare(Read(LovePlusLoverDreamField.OtherGirlHistoryOnConditionDay), argument == 0 ? 0 : 1, operand);
                case 229:
                    if (auxiliary > 2) throw new NotSupportedException("Original girl flag index outside verified range");
                    return Compare(ByteFlag(GirlFlags[auxiliary]), unchecked((byte)argument), operand);
                case 230:
                    // 40628c case 0xe6: 726288(u8Flags, 0x03000016) == 1.
                    return ((ByteFlag(0x03000016u) == 1) != (argument == 0)) != (operand == 1);
                case 233:
                    var evenGiftCheck = argument == 0 || argument == 2 || argument == 4 || argument == 6;
                    return Invert(((Read(LovePlusLoverDreamField.GiftStatus1Count) > 0) ^ evenGiftCheck) != true, operand);
                case 243:
                    return Compare(LovePlusLoverQuestPredicates.AnyActive(state, argument) ? 1 : 0, 1, operand);
                case 248:
                    return Compare(LovePlusLoverQuestPredicates.MinimumFinishedAge(state, argument,
                        Date(LovePlusLoverDreamField.NativeClockTicks)), unchecked((int)auxiliary), operand);
                case 251:
                    if (!LovePlusLoverQuestPredicates.AnyActive(state, argument < 179 ? argument : 0))
                        return false;
                    if (!LovePlusLoverQuestPredicates.TryEvaluateDeadline(state, argument,
                        Date(LovePlusLoverDreamField.CurrentDateTicks),
                        () => checked((int)Read(LovePlusLoverDreamField.CurrentGameDay)), auxiliary, operand, out var deadline))
                        throw new NotSupportedException("Active quest has no recorded native deadline.");
                    return deadline;
                case 237: case 238:
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    return Compare(state.ReadBitFlag(selector == 237 ? 0x0400060bu : 0x0400060au) != 0 ? 1 : 0,
                        argument != 0 ? 1 : 0, operand);
                case 239:
                {
                    var giftCategory = (uint)Read(LovePlusLoverDreamField.PreviousYearStatus7GiftCategory);
                    return Invert(argument == giftCategory, operand);
                }
                case 240: return Compare(ByteFlag(0x0400081au), unchecked((byte)argument), operand);
                case 254:
                {
                    // 40628c case 0xfe -> 2616c8(selectedGirl, genre, u8Flags) -> 78b5a8(rating, aux, operand).
                    if (argument >= 5) throw new NotSupportedException("Cooking genre outside verified native range: " + argument);
                    Available(LovePlusLoverDreamField.U8FlagsAvailable);
                    var cookingGirl = Read(LovePlusLoverDreamField.SelectedGirl);
                    var rating = LovePlusLoverFoodSession.CookingRating(state,
                        cookingGirl >= 0 ? (uint)cookingGirl : uint.MaxValue, (int)argument, debugOverride: false);
                    return Compare(rating, unchecked((int)auxiliary), operand);
                }
                case 267: return Compare(ByteFlag(unchecked(0x0400020au + argument)), unchecked((int)auxiliary), operand);
                case 268: return Compare(Spot(2, 606), unchecked((int)argument), operand);
                case 271: return Compare(Spot(2, 11301), unchecked((int)argument), operand);
                case 272:
                    actual = 0;
                    foreach (var sumSpot in SumSpots) actual += Spot(2, sumSpot);
                    return Compare(actual, unchecked((int)argument), operand);
                case 273: return Compare(Spot(2, 607), unchecked((int)argument), operand);
                case 296:
                {
                    // 40628c case 0x128: DAT_007c8f38 obento tutorial SINF bitflag lookup.
                    Available(LovePlusLoverDreamField.BitFlagsAvailable);
                    var anyObentoSeen = false;
                    if (argument < 3)
                    {
                        for (var sub = 0; sub < 3 && !anyObentoSeen; sub++)
                            foreach (var obentoFlag in ObentoTutorialFlags[argument * 3 + sub])
                                if (state.ReadBitFlag(obentoFlag) != 0) { anyObentoSeen = true; break; }
                    }
                    else if (argument < 12)
                    {
                        foreach (var obentoFlag in ObentoTutorialFlags[argument - 3])
                            if (state.ReadBitFlag(obentoFlag) != 0) { anyObentoSeen = true; break; }
                    }
                    return (anyObentoSeen != (auxiliary == 0)) != (operand == 1);
                }
                case 299:
                    Available(LovePlusLoverDreamField.U8FlagsAvailable);
                    return LovePlusTravelTicketValidity.Evaluate(state,
                        Date(LovePlusLoverDreamField.CurrentDateTicks), argument, operand);
                default: throw new NotSupportedException("Original selector reader is not implemented: " + selector);
            }
        }

        private int RelationshipStage(int girl)
        {
            Available(LovePlusLoverDreamField.BitFlagsAvailable);
            return LovePlusFriendModeNativeRules.ConditionRelationshipStage((uint)girl,
                (int)Read(LovePlusLoverDreamField.NormalRelationshipScore, girl), state);
        }

        private int Spot(int group, int spot)
        {
            Available(LovePlusLoverDreamField.SpotCountsAvailable);
            return LovePlusFriendSpotCounts.Read(state, (uint)group, spot);
        }

        private int ByteFlag(uint flag)
        {
            Available(LovePlusLoverDreamField.U8FlagsAvailable);
            return LovePlusFriendByteFlagTable.Contains(flag) ? (int)state.ReadU8Flag(flag) : 0;
        }

        private void Available(LovePlusLoverDreamField field)
        {
            if (Read(field) == 0) throw Missing(field, 0, "owner");
        }

        private long Read(LovePlusLoverDreamField field, int index = 0)
        {
            if (input.TryRead(field, index, out var value)) return value;
            if (field == LovePlusLoverDreamField.PlayerPersonalityKind &&
                input is ILovePlusLoverPlayerPersonalityConditionInput personality &&
                personality.TryReadPlayerPersonalityKind(out var personalityKind))
                return personalityKind;
            if ((field == LovePlusLoverDreamField.CompletedActionGrade ||
                 field == LovePlusLoverDreamField.CompletedActionCategory) &&
                input is ILovePlusLoverCompletedActionFallbackInput actionFallback &&
                actionFallback.TryReadDateMismatchedCompletedAction(field, index, out var fallbackValue))
                return fallbackValue;
            throw Missing(field, index, "read");
        }

        private static NotSupportedException Missing(LovePlusLoverDreamField field, int index, string operation) =>
            new NotSupportedException("Unavailable original " + field + "[" + index + "] " + operation);
        private DateTime Date(LovePlusLoverDreamField field) => new DateTime(Read(field));
        private static bool Invert(bool value, short operand) => value != (operand != 0);
        private static bool Compare(long actual, long expected, short operand)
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

        private bool CalendarDisabled() =>
            input.TryRead(LovePlusLoverDreamField.CalendarEnabled, 0, out var calendarEnabled) && calendarEnabled == 0;

        private bool DayMatches(uint argument)
        {
            var day = (int)Read(LovePlusLoverDreamField.CurrentDayKind);
            if (argument < 7) return day == (argument == 6 ? 0 : argument + 1);
            if (argument > 10) return false;
            // 40bcd4 queries Calendar->IsSchoolHoliday only when Context+b8 == 0,
            // Context+b9 != 0 and Context+04 (Calendar) != NULL; otherwise only Sunday is holiday.
            var useSchoolCalendar =
                (!input.TryRead(LovePlusLoverDreamField.IsFriendContext, 0, out var isFriend) || isFriend == 0) &&
                (!input.TryRead(LovePlusLoverDreamField.IsLiveCalendarContext, 0, out var isLive) || isLive != 0) &&
                !CalendarDisabled();
            var holiday = day == 0 || (useSchoolCalendar && Read(LovePlusLoverDreamField.CalendarHolidayMatch) != 0);
            return argument == 7 ? !holiday && day != 6 : argument == 8 ? !holiday :
                argument == 9 ? holiday || day != 6 : holiday;
        }

        private bool TimeMatches(uint requested)
        {
            var hour = unchecked((sbyte)Read(LovePlusLoverDreamField.CurrentHour));
            var actual = hour < 5 ? 0 : hour < 8 ? 1 : hour < 12 ? 2 : hour < 15 ? 3 :
                hour < 18 ? 4 : hour < 21 ? 5 : 6;
            switch (requested)
            {
                case 0: return actual == 1;
                case 1: return actual == 2;
                case 2: return actual == 3;
                case 3: return actual == 4;
                case 4: return actual == 5;
                case 5: return actual == 0 || actual == 6;
                case 6: return actual < 2;
                case 7: return hour >= 3 && hour < 8;
                case 8: return hour >= 6 && hour < 8;
                case 9: return actual == 1 || actual == 2;
                case 10: return hour >= 21 && hour <= 23;
                case 11: return (byte)hour < 3;
                case 12: return hour >= 3 && hour < 5;
                case 13: return actual == 2 || actual == 4;
                case 14: return actual >= 2 && actual <= 4;
                case 15: return actual == 3 || actual == 4;
                case 16: return actual >= 2 && actual <= 5;
                case 17: return actual == 2 || actual == 3;
                case 18: return actual == 5 || hour >= 21 && hour <= 23;
                case 19: return actual == 4 || actual == 5 || hour >= 21 && hour <= 23;
                default: return false;
            }
        }

        private static bool ActionMatches(uint requested, int actual)
        {
            bool value;
            switch (requested)
            {
                case 0:
                    value = actual == 0x13 || (actual >= 7 && actual <= 11) ||
                        actual == 0x1f || actual == 0x20 || actual == 0x21 ||
                        actual == 0x2b || actual == 0x2d;
                    break;
                case 1: value = actual >= 7 && actual <= 10; break;
                case 2: value = actual == 7 || actual == 0x13; break;
                case 3: value = actual == 8 || actual == 0x13; break;
                case 4: value = actual == 0x0b || actual == 0x12 || actual == 0x2a; break;
                case 5: value = actual >= 0x0c && actual <= 0x11; break;
                case 6: value = actual == 0x0c || actual == 0x0f; break;
                case 7: value = actual == 0x0d || actual == 0x10; break;
                case 8: value = actual == 0x0e || actual == 0x11; break;
                case 9: value = actual == 2; break;
                case 10: value = (actual >= 3 && actual <= 6) || actual == 0x16; break;
                case 11: value = actual == 7 || actual == 8 || actual == 0x13; break;
                case 12: value = actual == 9 || actual == 10; break;
                case 13: value = actual == 9; break;
                case 14: value = actual == 10; break;
                case 15: value = actual == 0x0b; break;
                case 16: value = actual == 0x12; break;
                case 17: value = actual == 3; break;
                case 18: value = actual == 4; break;
                case 19: value = actual == 5; break;
                case 20: value = actual == 6; break;
                case 21: value = actual == 0x20; break;
                case 22: value = actual == 0x1f; break;
                case 23: value = actual == 0x21; break;
                case 24: value = actual == 0x13; break;
                case 25: value = actual == 0x2d; break;
                case 26: value = actual == 0x2a; break;
                case 27: value = actual == 0x2b; break;
                case 28: value = actual == 0x16; break;
                case 29: value = actual == 0x18; break;
                case 30:
                case 31:
                case 32:
                    // Native 72aacc -> 405948 normalizes holiday variants,
                    // then searches the heroine's original byte-list table.
                    var normalized = actual;
                    var aliases = LovePlusFriendModeNativeContract.EncounterActionAliases;
                    for (var index = 0; index < aliases.GetLength(0); index++)
                    {
                        if (actual != aliases[index, 0]) continue;
                        normalized = aliases[index, 1];
                        break;
                    }
                    value = LovePlusFriendModeNativeContract.EncounterActionGroups[requested - 30]
                        .Any(category => category == normalized);
                    break;
                case 33: value = actual >= 0x22 && actual <= 0x25; break;
                case 34: value = actual == 0x14; break;
                case 35: value = actual >= 0x0f && actual <= 0x11; break;
                case 36: value = actual == 0x0f; break;
                case 37: value = actual == 0x10; break;
                case 38: value = actual == 0x11; break;
                default: value = false; break;
            }
            return value;
        }


    }
}
