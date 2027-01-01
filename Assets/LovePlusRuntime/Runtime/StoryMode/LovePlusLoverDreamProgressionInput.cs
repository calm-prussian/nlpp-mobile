using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Bind only fields preserved by the live portable owners. Missing original
    /// statistics, relationship date owners, weather producers and legacy history stay unknown.
    /// </summary>
    public sealed partial class LovePlusLoverDreamProgressionInput : ILovePlusLoverDreamConditionInput, ILovePlusLoverCalendarConditionInput, ILovePlusLoverMainCalendarConditionInput
    {
        private readonly LovePlusProgressionState progression;
        private readonly DateTime currentDate;
        private readonly int? dayKind;
        private readonly IReadOnlyList<LovePlusScheduleSlot> completedSlots;
        private readonly bool bitFlagsAvailable;
        private readonly bool byteFlagsAvailable;
        private readonly bool spotCountsAvailable;
        private readonly ScenarioGameState scenarioState;
        private readonly LovePlusLoverCalendar calendar;
        private readonly bool weatherAvailable;
        private readonly bool? calendarEnabled;
        private readonly LovePlusLoverDayState currentDay;
        private readonly LovePlusPlayerProfile playerProfile;

        // 4cf754 explicitly binds these after rolling the selected action's grade.
        // They cannot be reconstructed from the current wall-clock slot.
        public byte? CurrentActionCategory { get; set; }
        public short? CurrentActionLocation { get; set; }
        //Skip task52 constructs its own5d5250; accepted RTM appointments stay separate.
        public LovePlusLoverAppointmentState AppointmentOwner { get; set; }
        //Backend+81/+89 belong to the previous completed plan in Skip4c17b4.
        public IReadOnlyList<LovePlusLoverSchedulePlanSlotSnapshot> PreviousActionOwner { get; set; }
        // 72c27c reads the native clock owner, independently of a past event's date.
        public DateTime? NativeClockTime { get; set; }
        public byte? PreviousActionCategory { get; set; }
        public byte? CurrentActionGrade { get; set; }
        public bool? IsFriendContext { get; set; } // backend+b8; RTM callers bind false.

        public LovePlusLoverDreamProgressionInput(LovePlusProgressionState progression,
            DateTime currentDate, int? dayKind = null,
            IReadOnlyList<LovePlusScheduleSlot> completedSlots = null,
            bool bitFlagsAvailable = false, bool byteFlagsAvailable = false,
            bool spotCountsAvailable = false, ScenarioGameState scenarioState = null,
            LovePlusPlayerProfile playerProfile = null, bool weatherAvailable = false,
            LovePlusLoverDayState currentDay = null, bool? calendarEnabled = null)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.currentDate = currentDate;
            this.dayKind = dayKind ?? (int)currentDate.DayOfWeek;
            if (completedSlots != null && completedSlots.Count != 4)
                throw new ArgumentException("Original completed-action owner requires four slots.", nameof(completedSlots));
            this.completedSlots = completedSlots;
            this.bitFlagsAvailable = bitFlagsAvailable;
            this.byteFlagsAvailable = byteFlagsAvailable;
            this.spotCountsAvailable = spotCountsAvailable;
            this.scenarioState = scenarioState;
            this.weatherAvailable = weatherAvailable;
            this.currentDay = currentDay;
            this.calendarEnabled = calendarEnabled;
            this.playerProfile = playerProfile;
            calendar = new LovePlusLoverCalendar(playerProfile, progression.ProfileConfessionDate,
                progression.LoverMode.IsActive ? progression.LoverMode.GirlId : -1);
        }

        public bool TryRead(LovePlusLoverDreamField field, int index, out long value)
        {
            if (TryReadRtc(field, index, out value)) return true;
            var lover = progression.LoverMode;
            var appointments = AppointmentOwner ?? lover.Appointments;
            if (scenarioState != null)
            {
                uint selector = 0, argument = 0;
                switch (field)
                {
                    case LovePlusLoverDreamField.Owner28UIntA4: selector = 53; break;
                    case LovePlusLoverDreamField.Owner28UIntB8: selector = 160; break;
                    case LovePlusLoverDreamField.Owner44UIntB4: selector = 159; break;
                    case LovePlusLoverDreamField.Owner24Child30UShort34: selector = 183; break;
                    case LovePlusLoverDreamField.Owner44UShort4c: selector = 150; break;
                    case LovePlusLoverDreamField.Owner44UShort58: selector = 151; break;
                    case LovePlusLoverDreamField.Owner44UIntAc: selector = 171; break;
                    case LovePlusLoverDreamField.Owner24Child30Byte4c: selector = 186; argument = unchecked((uint)index); break;
                    case LovePlusLoverDreamField.Owner48UInt14: selector = 203; break;
                    case LovePlusLoverDreamField.Owner48UInt28: selector = 204; break;
                    case LovePlusLoverDreamField.Owner68UIntA0: selector = 220; break;
                    case LovePlusLoverDreamField.Owner68UInt104: selector = 220; argument = 1; break;
                    case LovePlusLoverDreamField.Owner68UInt20: selector = 220; argument = 2; break;
                }
                if (selector != 0)
                {
                    if (!new LovePlusLoverStatisticsState(scenarioState).TryRead(selector, argument, out var statistic)) return false;
                    value = statistic;
                    return true;
                }
            }
            switch (field)
            {
                case LovePlusLoverDreamField.CurrentActionLocation:
                    if (!CurrentActionLocation.HasValue) return false;
                    value = CurrentActionLocation.Value; return true;
                case LovePlusLoverDreamField.CurrentActionCategory:
                    if (!CurrentActionCategory.HasValue) return false;
                    value = CurrentActionCategory.Value; return true;
                case LovePlusLoverDreamField.PreviousActionCategory:
                    if (!PreviousActionCategory.HasValue) return false;
                    value = PreviousActionCategory.Value; return true;
                case LovePlusLoverDreamField.CurrentActionGrade:
                    if (!CurrentActionGrade.HasValue) return false;
                    value = CurrentActionGrade.Value; return true;
                case LovePlusLoverDreamField.IsFriendContext:
                    if (!IsFriendContext.HasValue) return false;
                    value = IsFriendContext.Value ? 1 : 0; return true;
                case LovePlusLoverDreamField.IsLiveCalendarContext:
                    if (!IgnoreFixedStudySessionCapacity.HasValue) return false;
                    value = IgnoreFixedStudySessionCapacity.Value ? 1 : 0; return true;
                case LovePlusLoverDreamField.OtherGirlHistoryOnConditionDay:
                    if (scenarioState == null || !lover.HasNativeRecord ||
                        !new LovePlusLoverEventDateHistory(scenarioState).TryHasOtherGirlOn(
                            currentDate, lover.IsActive ? lover.GirlId : -1, out var otherGirl)) return false;
                    value = otherGirl ? 1 : 0; return true;
                case LovePlusLoverDreamField.SelectedGirl:
                    if (!lover.HasNativeRecord) return false;
                    value = lover.IsActive ? lover.GirlId : -1;
                    return true;
                case LovePlusLoverDreamField.Anchor5aTicks:
                    // 75b50c calls 6022d0(2000,1,1), then 75b54c stores
                    // the result at 8a73a8/ac. This is a static epoch.
                    value = new DateTime(2000, 1, 1).Ticks;
                    return true;
                case LovePlusLoverDreamField.NativeClockTicks: value = (NativeClockTime ?? currentDate).Ticks; return true;
                case LovePlusLoverDreamField.CurrentDateTicks: value = currentDate.Ticks; return true;
                case LovePlusLoverDreamField.Owner20Date38Ticks:
                    if (!progression.ProfileConfessionDate.HasValue) return false;
                    value = progression.ProfileConfessionDate.Value.Ticks;
                    return true;
                case LovePlusLoverDreamField.Owner28Counter38:
                    if (!progression.LoginDayCounter.IsAvailable) return false;
                    value = progression.LoginDayCounter.Value;
                    return true;
                case LovePlusLoverDreamField.CalendarEnabled:
                    if (!calendarEnabled.HasValue) return false;
                    value = calendarEnabled.Value ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.CurrentRtcElapsedDays:
                    if (currentDay?.HasClockOwner != true) return false;
                    value = currentDay.ElapsedDays;
                    return true;
                case LovePlusLoverDreamField.CurrentGameDay:
                    // Legacy quest deadlines store only a Friend day ordinal.
                    // They have no epoch with which to migrate an independent RTC.
                    var friendDate = progression.Calendar.OriginalDate;
                    if (currentDate.Date != new DateTime(friendDate.Year, friendDate.Month, friendDate.Day))
                        return false;
                    value = progression.Calendar.Day;
                    return true;
                case LovePlusLoverDreamField.CurrentHour: value = currentDate.Hour; return true;
                case LovePlusLoverDreamField.CalendarHolidayMatch:
                    value = LovePlusOriginalSchoolHolidayResolver.IsSchoolHoliday(currentDate) ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.CalendarSpecialDayMatch:
                    if (!calendar.TryMatches(currentDate, (uint)index, out var match)) return false;
                    value = match ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.DateStartedOnConditionDay:
                    if (scenarioState == null || !new LovePlusLoverStatisticsState(scenarioState)
                        .TryWasDateStartedOn(currentDate, out var startedOnDay)) return false;
                    value = startedOnDay ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.PreviousDayActiveDateAppointment:
                    if (appointments == null) return false;
                    var appointment = appointments.MainDate;
                    var conditionDate = currentDate.Hour < 5 ? currentDate.Date.AddDays(-1) : currentDate.Date;
                    value = appointment?.Date.HasValue == true &&
                        (conditionDate - appointment.Date.Value.Date).Days == 1 ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.GiftStatus1Count:
                    if (lover.Inventory == null) return false;
                    value = lover.Inventory.CountStatus(1);
                    return true;
                case LovePlusLoverDreamField.PreviousYearStatus7GiftCategory:
                    value = ResolvePreviousYearStatus7GiftCategory(lover.Inventory, currentDate.Year);
                    return true;
                case LovePlusLoverDreamField.LoverFriendship:
                    if (!lover.Friendship.HasValue || !lover.IsActive) return false;
                    value = lover.Friendship.Value;
                    return true;
                case LovePlusLoverDreamField.HasDateAppointment:
                    if (appointments == null) return false;
                    value = appointments.HasDate ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.HasStudyAppointment:
                    //297 shares298's original Context+40 pointer. Explicit
                    //NULL must not borrow an otherwise available fallback.
                    if (AppointmentOwnerPresent == false) return true;
                    if (appointments == null || !appointments.Record(3).TryReadNativeStatus(out var tripStatus)) return false;
                    value = tripStatus >= 1 && tripStatus <= 3 ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.PlayerBiorhythmGrade:
                    if (playerProfile == null || !progression.ProfileConfessionDate.HasValue || index < 0 || index >= 4) return false;
                    value = LovePlusLoverBiorhythm.Grade(LovePlusLoverBiorhythm.Value(playerProfile.BirthMonth,
                        playerProfile.BirthDay, progression.ProfileConfessionDate.Value, currentDate, index));
                    return true;
                case LovePlusLoverDreamField.Owner24Stat0Value:
                    if (scenarioState == null || index < 0 || index >= 4) return false;
                    value = new LovePlusPlayerAbilityState(scenarioState).Get(index);
                    return true;
                case LovePlusLoverDreamField.WeatherAvailable:
                    value = weatherAvailable ? 1 : 0;
                    return true;
                case LovePlusLoverDreamField.CurrentDayKind:
                    if (!dayKind.HasValue) return false;
                    value = dayKind.Value;
                    return true;
                case LovePlusLoverDreamField.BitFlagsAvailable: value = bitFlagsAvailable ? 1 : 0; return true;
                case LovePlusLoverDreamField.U8FlagsAvailable: value = byteFlagsAvailable ? 1 : 0; return true;
                case LovePlusLoverDreamField.SpotCountsAvailable: value = spotCountsAvailable ? 1 : 0; return true;
                case LovePlusLoverDreamField.CompletedActionGrade:
                case LovePlusLoverDreamField.CompletedActionCategory:
                    if (PreviousActionOwner != null)
                    {
                        if (PreviousActionOwner.Count != 4 || index < 0 || index >= 4) return false;
                        value = field == LovePlusLoverDreamField.CompletedActionGrade
                            ? PreviousActionOwner[index].grade : PreviousActionOwner[index].category;
                        return true;
                    }
                    if (currentDay != null && currentDay.Date == currentDate.Date && index >= 0 && index < 4)
                    {
                        value = field == LovePlusLoverDreamField.CompletedActionGrade
                            ? currentDay.Grade(index) : currentDay.Category(index);
                        return true;
                    }
                    if (completedSlots == null || index < 0 || index >= 4 || completedSlots[index] == null)
                        return false;
                    var slot = completedSlots[index];
                    var completed = slot.State == LovePlusScheduleSlotState.Completed;
                    if (field == LovePlusLoverDreamField.CompletedActionGrade)
                        value = completed ? slot.Grade : LovePlusScheduleSlot.UnresolvedGrade;
                    else
                    {
                        if (completed && slot.CommittedCandidate == null) return false;
                        value = completed ? slot.CommittedCandidate.Action.Category : 0;
                    }
                    return true;
                case LovePlusLoverDreamField.RelationshipType:
                case LovePlusLoverDreamField.RelationshipFeeling:
                    if (index < 0 || index >= 3 || !lover.HasNativeRecord) return false;
                    // 268d84 chooses the independent Lover record only in mode2.
                    if (lover.NativeMode == 2 && lover.GirlId == index)
                    {
                        var entry = field == LovePlusLoverDreamField.RelationshipType ? lover.CharacterType : lover.Feeling;
                        if (!entry.HasValue) return false;
                        value = entry.Value;
                    }
                    else
                    {
                        var normal = progression.Relationship((uint)index);
                        value = field == LovePlusLoverDreamField.RelationshipType ? normal.CharacterType : normal.Feeling;
                    }
                    return true;
                case LovePlusLoverDreamField.NormalRelationshipScore:
                    if (index < 0 || index >= 3) return false;
                    value = progression.Relationship((uint)index).NativeCandidateScore;
                    return true;
                case LovePlusLoverDreamField.TransientCounter:
                    if (!lover.HasNativeRecord || (lover.NativeMode != 2 && lover.NativeMode != 3) ||
                        index < 0 || !lover.TryReadCounter((uint)index, out var counter)) return false;
                    value = counter;
                    return true;
                case LovePlusLoverDreamField.PlayerPersonalityChange:
                    var personalityChange = progression.FriendMode?.MailCallbacks?.PersonalityChange;
                    if (!personalityChange.HasValue) return false;
                    value = personalityChange.Value;
                    return true;
                case LovePlusLoverDreamField.LoverDaysSinceCounterReset:
                    if (!lover.HasNativeRecord) return false;
                    if (!lover.IsActive) { value = 0; return true; }
                    if (!lover.DaysSinceCounterReset.HasValue) return false;
                    value = lover.DaysSinceCounterReset.Value;
                    return true;
                case LovePlusLoverDreamField.PreviousSlot2AfterSchoolEncounterMatch:
                    if (!IgnoreFixedStudySessionCapacity.HasValue) return false;
                    if (!IgnoreFixedStudySessionCapacity.Value)
                    {
                        if (PreviousActionOwner == null) { value = 0; return true; }
                        if (PreviousActionOwner.Count != 4) return false;
                        value = PreviousActionOwner[2]?.event_state?.subtype == 13 ? 1 : 0;
                        return true;
                    }
                    // 4e15ac / 4cf754 leaves Context+91 at 0 for Schedule RTM.
                    value = 0;
                    return true;
                default: return false;
            }
        }

        public bool TryEvaluateCalendarDayUpcoming(uint argument, uint days, short operand, out bool result) =>
            calendar.TryEvaluateUpcoming(currentDate, argument, days, operand, out result, useFiveAmBoundary: false);

        public bool TryEvaluateUpcoming(uint argument, uint days, short operand, out bool result) =>
            calendar.TryEvaluateUpcoming(currentDate, argument, days, operand, out result);

        public bool TryEvaluateSchoolDay(uint argument, short operand, out bool result)
        {
            result = false;
            if (!IgnoreFixedStudySessionCapacity.HasValue) return false;
            if (!IgnoreFixedStudySessionCapacity.Value || IsFriendContext == true)
            {
                if (!dayKind.HasValue) return false;
                // 406050 fallback: arg0 non-Sunday, arg2 Sunday, other args false.
                result = argument == 0 ? dayKind.Value != 0 : argument == 2 && dayKind.Value == 0;
            }
            else
            {
                if (!IsFriendContext.HasValue) return false;
                bool holiday = false, special = false;
                foreach (var query in new int[] { 115, 121, 127, 111 })
                {
                    if (!calendar.TryIsDay(currentDate, query, out var match)) return false;
                    holiday |= match;
                }
                foreach (var query in new int[] { 32, 47, 61, 150, 151, 152 })
                {
                    if (!calendar.TryIsDay(currentDate, query, out var match)) return false;
                    special |= match;
                }
                result = argument == 0 ? !holiday : argument == 1 ? special : argument == 2 && holiday && !special;
            }
            result ^= operand != 0;
            return true;
        }

        public bool TryWrite(LovePlusLoverDreamField field, int index, long value) =>
            field == LovePlusLoverDreamField.Owner28Counter38 && index == 0 && value == 7 &&
            progression.LoginDayCounter.TryRaiseRollbackFloor();

        // 40628c case 0xef: scans items 0..512 for status==7 whose givenRecord year byte
        // matches currentYear - 1 ((*pbVar8 - currentYear) == -2001), then maps FUN_004cac6c(6, id)
        // category 0 -> 3, category 1 -> 1, otherwise 0. Missing inventory yields 0.
        private static int ResolvePreviousYearStatus7GiftCategory(LovePlusLoverItemInventory inventory, int currentYear)
        {
            if (inventory == null) return 0;
            var targetYear = currentYear - 1;
            for (var id = 0; id < 513; id++)
            {
                if (inventory.GetStatus((uint)id) != 7 ||
                    !inventory.TryReadGivenDate(id, out var givenDate) ||
                    !givenDate.HasValue ||
                    givenDate.Value.Year != targetYear)
                {
                    continue;
                }
                var kind = Category6ItemKind((uint)id);
                return kind == 0 ? 3 : kind == 1 ? 1 : 0;
            }
            return 0;
        }

        // FUN_004cac6c(6, itemId)
        private static int Category6ItemKind(uint itemId)
        {
            if (itemId < 0x24u) return 1;
            if (itemId - 0x24u <= 0xfu) return 0;
            if (itemId - 0x34u < 0xb7u) return 1;
            if (itemId - 0xebu < 0xcu) return 9;
            if (itemId - 0xf7u <= 0x8cu) return 0;
            if (itemId - 0x184u < 0xfu) return 9;
            if (itemId - 0x193u < 0xfu) return 7;
            if (itemId - 0x1a2u <= 0xbu) return 2;
            if (itemId - 0x1aeu <= 0x22u) return 9;
            return 0;
        }
    }
}
