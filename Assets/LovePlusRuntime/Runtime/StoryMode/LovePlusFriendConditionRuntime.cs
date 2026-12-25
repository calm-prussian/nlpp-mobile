using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Friend Mode values consumed by the original condition callback at
    /// code.bin 0x0040628c. Unknown selectors deliberately fail closed.
    /// </summary>
    public sealed class LovePlusFriendConditionContext
    {
        private static readonly HashSet<short> GlobalFlagSelectors = new HashSet<short>
        {
            18, 19, 22, 23, 26, 27
        };
        private readonly LovePlusProgressionState progression;
        private readonly ScenarioGameState scenarioState;
        private readonly LovePlusPlayerAbilityState abilities;
        private readonly int[] scheduleGrades;
        private readonly int[] previousScheduleGrades;
        private readonly uint weather;

        public LovePlusFriendConditionContext(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            byte actionCategory,
            int selectedGirl,
            IReadOnlyList<int> scheduleGrades = null,
            byte previousActionCategory = 0,
            bool? meetCheck = null,
            int activeRelationshipGirl = -1,
            int relationshipPreviewMode = 0,
            int relationshipPreviewGirl = -1,
            int normalRelationshipType = 0,
            int transientRelationshipType = 0)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.scenarioState = scenarioState ?? throw new ArgumentNullException(nameof(scenarioState));
            this.abilities = abilities ?? throw new ArgumentNullException(nameof(abilities));
            weather = scenarioState.NativeWeather.weather;
            if (dayKind < 0 || dayKind > LovePlusLoverModeDayKindResolver.LastSpecialDayKind)
            {
                throw new ArgumentOutOfRangeException(nameof(dayKind));
            }
            if (slot < 0 || slot >= LovePlusCalendarState.OriginalDayPartCount)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }
            if (selectedGirl < -1 || selectedGirl >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(selectedGirl));
            }
            if (activeRelationshipGirl < -1 ||
                activeRelationshipGirl >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(activeRelationshipGirl));
            }
            if (relationshipPreviewMode < 0 || relationshipPreviewMode > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(relationshipPreviewMode));
            }
            if (relationshipPreviewGirl < -1 ||
                relationshipPreviewGirl >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(relationshipPreviewGirl));
            }
            DayKind = dayKind;
            Slot = slot;
            ActionCategory = actionCategory;
            PreviousActionCategory = previousActionCategory;
            SelectedGirl = selectedGirl;
            // 4096b8 reads a persistent save byte; task identity alone is
            // insufficient after a mode save/load. Explicit inputs remain for
            // isolated original-condition fixtures.
            retrospectProgressByte = meetCheck.HasValue ? (meetCheck.Value ? 1 : 0) :
                new LovePlusRetrospectProgress(scenarioState).TryRead(out var retrospectActive, out _)
                    ? unchecked((sbyte)retrospectActive) : 0;
            MeetCheck = retrospectProgressByte != 0;
            ActiveRelationshipGirl = activeRelationshipGirl;
            RelationshipPreviewMode = relationshipPreviewMode;
            RelationshipPreviewGirl = relationshipPreviewGirl;
            NormalRelationshipType = normalRelationshipType;
            TransientRelationshipType = transientRelationshipType;
            // 4b2964 writes current grades at source +7d and the previous
            // ScheduleData owner at +81. 40625c copies it four bytes later:
            // selector 5 reads backend +85, whereas 4/206 read current grades.
            previousScheduleGrades = progression.FriendScheduleHistory
                .ReadPreviousGrades(progression.Calendar.Day)?.ToArray();
            this.scheduleGrades = scheduleGrades == null
                ? Enumerable.Repeat(
                    LovePlusScheduleSlot.UnresolvedGrade,
                    LovePlusCalendarState.OriginalDayPartCount).ToArray()
                : scheduleGrades.ToArray();
            if (this.scheduleGrades.Length != LovePlusCalendarState.OriginalDayPartCount ||
                this.scheduleGrades.Any(value =>
                    value < 0 || value > LovePlusScheduleSlot.UnresolvedGrade))
            {
                throw new ArgumentException(
                    "Friend condition context requires four schedule grades.",
                    nameof(scheduleGrades));
            }
        }

        public int DayKind { get; }
        public int Slot { get; }
        public byte ActionCategory { get; }
        public byte PreviousActionCategory { get; }
        public int SelectedGirl { get; }
        private readonly int retrospectProgressByte;
        public bool MeetCheck { get; }
        public int ActiveRelationshipGirl { get; }
        public int RelationshipPreviewMode { get; }
        public int RelationshipPreviewGirl { get; }
        public int NormalRelationshipType { get; }
        public int TransientRelationshipType { get; }

        public static bool SupportsSelector(short selector)
        {
            if (selector == 0 || selector == 13 || GlobalFlagSelectors.Contains(selector))
            {
                return true;
            }
            switch (selector)
            {
                case 21:
                case 25:
                case 29:
                case 33:
                    return true;
                case 1:
                case 2:
                case 4:
                case 5:
                case 6:
                case 20:
                case 24:
                case 28:
                case 32:
                case 34:
                case 35:
                case 40:
                case 44:
                case 55:
                case 77:
                case 78:
                case 79:
                case 187:
                case 188:
                case 59:
                case 60:
                case 61:
                case 68:
                case 69:
                case 70:
                case 85:
                case 86:
                case 87:
                case 88:
                case 101:
                case 102:
                case 104:
                case 105:
                case 106:
                case 107:
                case 108:
                case 109:
                case 110:
                case 111:
                case 112:
                case 113:
                case 114:
                case 115:
                case 116:
                case 117:
                case 194:
                case 206:
                case 241:
                case 243:
                case 250:
                    return true;
                default:
                    return false;
            }
        }

        public bool Evaluate(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate == null) throw new ArgumentNullException(nameof(predicate));
            if (predicate.Selector == 0 || predicate.Selector == 13)
            {
                // Selector 13 is intentionally unsupported by both native Friend
                // backends: each returns true while clearing the support marker.
                return true;
            }
            if (GlobalFlagSelectors.Contains(predicate.Selector))
            {
                var actual = scenarioState.ReadBitFlag(predicate.Argument) != 0;
                return actual == (predicate.AuxiliaryArgument == 1);
            }

            switch (predicate.Selector)
            {
                case 21:
                case 25:
                case 29:
                case 33:
                    // 0x00406a44 -> 0x007264e4 reads the separate time bank,
                    // mode1, actual statistics+24 (one-based Friend progress)
                    // and candidate hour, then bool-compares.
                    return LovePlusFriendTimeFlags.IsEnabledWithProgressDay(scenarioState, predicate.Argument,
                        new LovePlusProgressDayCounterState(scenarioState).ReadForFriend(progression),
                        LovePlusFriendTimeFlags.HourForOwnerSlot(Slot)) ==
                        (predicate.AuxiliaryArgument == 1);
                case 1:
                    return CalendarAxis(predicate.Argument, ActionCategory, predicate.Operand);
                case 2:
                    // During candidate execution, FUN_00547a7c writes the
                    // selected category to schedule context +0x71 and the
                    // preceding slot's category (or zero for slot zero) to
                    // +0x72. friendConditionContextRefresh shifts those bytes
                    // to backend +0x75/+0x76, which selectors 1/2 read.
                    return CalendarAxis(
                        predicate.Argument,
                        PreviousActionCategory,
                        predicate.Operand);
                case 4:
                {
                    var grade = scheduleGrades[Slot];
                    var mapped = grade >= 1 && grade <= 4 ? grade : 0;
                    return CompareSigned(
                        mapped,
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                }
                case 5:
                    return ScheduleGradeAxis(predicate.Argument);
                case 6:
                    return CompareSigned(
                        SelectedGirl,
                        unchecked((short)predicate.Argument) - 1,
                        predicate.Operand);
                case 20:
                case 24:
                case 28:
                case 32:
                    // 40628c uses backend +0x34 (byte owner), independently
                    // of +0x30 (bit owner). 726288/7261e4 return zero for an
                    // unknown bank or out-of-range low-24-bit index.
                    return CompareSigned(
                        LovePlusFriendByteFlagTable.Contains(predicate.Argument)
                            ? checked((int)scenarioState.ReadU8Flag(predicate.Argument)) : 0,
                        unchecked((byte)predicate.AuxiliaryArgument),
                        predicate.Operand);
                case 35:
                    return RelationshipAxis(
                        Slot + 2,
                        predicate.Argument,
                        predicate.Operand);
                case 34:
                    return SeasonAxis(predicate.Argument, predicate.Operand);
                case 40:
                    return SpecialDayAxis(predicate.Argument, predicate.Operand);
                case 44:
                    return DayAxis(predicate.Argument, predicate.Operand);
                case 55:
                {
                    // 40628c: weather groups 4=0/1, 5=2/3; ANY nonzero
                    // operand inverts, unlike the usual comparison callback.
                    var matches = predicate.Argument == 4 ? weather <= 1 :
                        predicate.Argument == 5 ? weather == 2 || weather == 3 :
                        weather == predicate.Argument;
                    return matches != (predicate.Operand != 0);
                }
                case 77:
                case 78:
                case 79:
                case 188:
                    // Original 40628c callback, Friend input mode +b8=1
                    // (4b291c). These selectors ignore the comparison operand.
                    return predicate.Argument == 0;
                case 187:
                    return (predicate.Argument == 0) != (predicate.Operand == 1);
                case 59:
                case 60:
                case 61:
                    return CompareSigned(
                        FriendRelationshipMode(predicate.Selector - 59),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 68:
                case 69:
                case 70:
                {
                    var girl = checked((uint)(predicate.Selector - 68));
                    // Original CMP uses the full uint32 argument (no SXTH),
                    // with unsigned branches for the relational operands.
                    return CompareUnsigned(
                        (uint)FriendFeelingLevel(girl),
                        predicate.Argument,
                        predicate.Operand);
                }
                case 85:
                case 86:
                case 87:
                case 88:
                    return CompareSigned(
                        abilities.Get(predicate.Selector - 85),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 101:
                    // 40628c reads statistics owner +24, initialized to 1 by
                    // 4a31a4 -> 499d44, not Calendar.Day's zero-based index.
                    // This is also the counter read by the day-end >100 gate.
                    var progressDay = new LovePlusProgressDayCounterState(scenarioState)
                        .ReadForFriend(progression) ?? checked((uint)(progression.IsRetrospectActive
                            ? progression.Calendar.Day
                            : LovePlusFriendModeNativeRules.FriendProgressDayCounter(progression.Calendar.Day)));
                    return CompareSigned(
                        checked((int)progressDay),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 102:
                    // FUN_0040628c case 0x66 counts the three heroines for
                    // which FUN_00253388 finds a t000/k000/a000 introduction
                    // flag.
                    return CompareSigned(
                        Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Count(girl =>
                                LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                                    checked((uint)girl), scenarioState)),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 104:
                case 105:
                case 106:
                {
                    var girl = checked((uint)(predicate.Selector - 104));
                    return CompareSigned(
                        LovePlusFriendModeNativeRules.ConditionRelationshipStage(
                            girl,
                            progression.Relationship(girl).NativeCandidateScore,
                            scenarioState),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                }
                case 107:
                case 108:
                case 109:
                {
                    var girl = checked((uint)(predicate.Selector - 107));
                    return CompareSigned(
                        progression.Relationship(girl).NativeCandidateScore,
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                }
                case 110:
                    // code.bin 0x00408ef0 passes fixed expected=0 and
                    // operand=2 here. The COND row's auxiliary/operand fields
                    // are intentionally ignored for selector 110.
                    return CompareRelationshipDifference(
                        predicate.Argument, 0, 2);
                case 111:
                    return CompareRelationshipDifference(
                        predicate.Argument,
                        unchecked((int)predicate.AuxiliaryArgument),
                        predicate.Operand);
                case 112:
                    return CharacterTypeChangeAxis(predicate);
                case 113:
                    return EncounterSituationAxis(predicate.Argument);
                case 114:
                    // 4096b8 reads *(condition+1c)+10, NOT the calendar
                    // object built by 3cf844. 4b2964 -> 40625c wires the
                    // shared calendar/save owner here. Only argument 1 is true.
                    // Its live producer is audited separately; do not infer
                    // this byte from merely encountering a heroine.
                    return LovePlusRetrospectProgress.EvaluateSavedByte(
                        retrospectProgressByte,
                        predicate.Argument == 1 ? 1 : 0,
                        predicate.Operand);
                case 115:
                    return CompareSigned(
                        ActiveRelationshipGirlAxis(),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 116:
                    return RelationshipPreviewAxis(predicate);
                case 117:
                {
                    if (progression.ProfileConfessionDate.HasValue && progression.LoginDayCounter.IsAvailable)
                    {
                        var origDate = progression.Calendar.OriginalDate;
                        var current = new DateTime(origDate.Year, origDate.Month, origDate.Day);
                        var elapsed = (current - progression.ProfileConfessionDate.Value.Date).Days;
                        if (elapsed < 0 && progression.LoginDayCounter.Value < 7)
                            progression.LoginDayCounter.TryRaiseRollbackFloor();
                        var floor = unchecked((int)progression.LoginDayCounter.Value);
                        return CompareSigned(
                            Math.Max(elapsed, floor),
                            unchecked((short)predicate.Argument),
                            predicate.Operand);
                    }
                    return CompareSigned(
                        progression.IsRetrospectActive
                            ? Math.Max(0, progression.Calendar.Day - 1)
                            : progression.Calendar.Day,
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                }
                case 194:
                    return RandomPercentAxis(predicate);
                case 206:
                    return CompareSigned(
                        CompletedSchoolActionGradeAxis(),
                        unchecked((short)predicate.Argument),
                        predicate.Operand);
                case 241:
                    return LovePlusFriendConditionContext.CompareSigned(
                        LovePlusFriendQuestState.IsEligibleForArrangement(
                            scenarioState, checked((int)predicate.Argument)) ? 1 : 0,
                        1,
                        predicate.Operand);
                case 243:
                    return LovePlusFriendConditionContext.CompareSigned(
                        LovePlusFriendQuestState.AnyActive(
                            scenarioState, checked((int)predicate.Argument)) ? 1 : 0,
                        1,
                        predicate.Operand);
                case 250:
                    return LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                               scenarioState,
                               checked((int)predicate.Argument),
                               progression.Calendar.Day,
                               out var deadlineDifference) &&
                           CompareSigned(
                               deadlineDifference,
                               unchecked((short)predicate.AuxiliaryArgument),
                               predicate.Operand);
                default:
                    return false;
            }
        }

        private bool ScheduleGradeAxis(uint requested)
        {
            if (previousScheduleGrades == null) return false;
            var atLeastTwo = previousScheduleGrades.Count(value => value >= 2 && value <= 4);
            var atLeastThree = previousScheduleGrades.Count(value => value >= 3 && value <= 4);
            var gradeFour = previousScheduleGrades.Count(value => value == 4);
            switch (requested)
            {
                case 0:
                    return atLeastTwo >= 3;
                case 1:
                    return gradeFour >= 1 || atLeastThree >= 2;
                default:
                    return false;
            }
        }

        private int CompletedSchoolActionGradeAxis()
        {
            // FUN_0040628c case 0xce scans the first three grade bytes. One
            // grade-4 result, or a grade >=3 among at least two grade >=2
            // results, maps to 2; otherwise two grade >=2 results map to 1.
            var completed = scheduleGrades.Take(3).ToArray();
            var atLeastTwo = completed.Count(value => value >= 2 && value <= 4);
            var atLeastThree = completed.Count(value => value >= 3 && value <= 4);
            var gradeFour = completed.Count(value => value == 4);
            if (gradeFour >= 1 || atLeastThree >= 1 && atLeastTwo >= 2)
            {
                return 2;
            }
            return atLeastTwo >= 2 ? 1 : 0;
        }

        private int FriendFeelingLevel(uint girl)
        {
            // 40628c selectors 68..70 -> 268d84 -> 726a30. The original
            // record +0x48 is Feeling, and +0x30 selects a CHARACTER TYPE
            // threshold row, not a Friend/Lover mode. Share native 85's
            // generated table and signed-16 conversion; Friendship is unrelated.
            var relation = progression.Relationship(girl);
            return LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(
                relation.CharacterType, relation.Feeling);
        }

        private bool SeasonAxis(uint requested, short operand)
        {
            // FUN_0040628c selector 34 reads the calendar month at backend
            // +0x0c, maps it through FUN_0070d52c (spring=0, summer=1,
            // autumn=2, winter=3), then dispatches FUN_00729c04. Arguments
            // 4..7 are the four native two-season unions.
            var season = LovePlusFriendModeHomeRoomResolver.SeasonIndexForMonth(
                progression.Calendar.OriginalDate.Month);
            bool value;
            switch (requested)
            {
                case 0: value = season == 3; break;
                case 1: value = season == 0; break;
                case 2: value = season == 1; break;
                case 3: value = season == 2; break;
                case 4: value = season == 0 || season == 2; break;
                case 5: value = season == 1 || season == 3; break;
                case 6: value = season == 0 || season == 1; break;
                case 7: value = season == 2 || season == 3; break;
                default: value = false; break;
            }
            return operand == 0 ? value : operand == 1 && !value;
        }

        private int ActiveRelationshipGirlAxis()
        {
            // FUN_0072be98 returns -1 unless the temporary schedule context
            // exists and its +0x10 checkMeet byte is set. With checkMeet set,
            // backend +0x20/+0x34 supplies the active candidate heroine.
            return MeetCheck ? ActiveRelationshipGirl : -1;
        }

        private bool RelationshipPreviewAxis(
            LovePlusFriendConditionPredicate predicate)
        {
            // Selector 116 first invokes the exact selector-115 comparison.
            // It then requires both FUN_00268fa8's normal record and
            // FUN_00268f5c's transient record and compares their +0x30 type.
            // Both records can coexist only in manager mode 3, for the
            // transient record's selected heroine. Operand 1 finally inverts
            // the resulting equality at 0x00409778..0x0040a1d0.
            var preliminary = CompareSigned(
                ActiveRelationshipGirlAxis(),
                unchecked((short)predicate.Argument),
                predicate.Operand);
            var equal = preliminary &&
                RelationshipPreviewMode == 3 &&
                RelationshipPreviewGirl == unchecked((short)predicate.Argument) &&
                NormalRelationshipType == TransientRelationshipType;
            return predicate.Operand == 1 ? !equal : equal;
        }

        private bool CharacterTypeChangeAxis(LovePlusFriendConditionPredicate predicate)
        {
            // 409594..409604 compares the full argument by equality, ignoring
            // operand. A missing Friend record maps to 3, not false/phase 0.
            uint mapped;
            if (predicate.AuxiliaryArgument >= LovePlusProgressionState.GirlCount)
            {
                mapped = LovePlusFriendRivalryConditionTable.MissingRecordPhase;
            }
            else
            {
                var state = progression.Relationship(predicate.AuxiliaryArgument).CharacterTypeChangeState;
                var phases = LovePlusFriendRivalryConditionTable.CharacterTypePhases;
                mapped = state >= 0 && state < phases.Length
                    ? phases[state] : LovePlusFriendRivalryConditionTable.InvalidStatePhase;
            }
            return mapped == predicate.Argument;
        }

        private bool RandomPercentAxis(LovePlusFriendConditionPredicate predicate)
        {
            if (predicate.Argument != 0)
            {
                return false;
            }
            return scenarioState.NextRandom(100) < predicate.AuxiliaryArgument;
        }

        private bool EncounterSituationAxis(uint girl)
        {
            if (girl >= LovePlusProgressionState.GirlCount)
            {
                return false;
            }
            var girlIndex = checked((int)girl);
            var route = ResolveEncounterSituationRoute(girlIndex);
            // 4b2964 copies the save-owner day kind (+58) into source+0a;
            // 40625c moves it to backend+0e, which selector113 passes to
            // 40590c. Holidays/special days must not become Gregorian weekdays.
            var expectedCategory = LovePlusFriendEncounterSituationTable.Lookup(
                route, girlIndex, DayKind, Slot);
            return expectedCategory != 0 && expectedCategory == ActionCategory;
        }

        private int ResolveEncounterSituationRoute(int girl)
        {
            return LovePlusFriendModeNativeRules.ResolveQuestResultRoute((uint)girl, scenarioState);
        }

        private bool DayAxis(uint requested, short operand)
        {
            // 40bcd4 bypasses Today when Friend context +0xb8 is set.
            var isHoliday = DayKind == 0;
            bool value;
            switch (requested)
            {
                case 0: value = DayKind == 1; break;
                case 1: value = DayKind == 2; break;
                case 2: value = DayKind == 3; break;
                case 3: value = DayKind == 4; break;
                case 4: value = DayKind == 5; break;
                case 5: value = DayKind == 6; break;
                case 6: value = DayKind == 0; break;
                case 7: value = !isHoliday && DayKind != 6; break;
                case 8: value = !isHoliday; break;
                case 9: value = isHoliday || DayKind != 6; break;
                case 10: value = isHoliday; break;
                default: value = false; break;
            }
            return operand == 0 ? value : operand == 1 && !value;
        }

        private bool SpecialDayAxis(uint requested, short operand)
        {
            // The Friend Mode special-day queries only reference arguments 57
            // and 61. code.bin 0x0040ce68 maps those values to Today queries
            // 10 and 13; original today.btbl rows 10/13 are fixed 2/14 and
            // 3/14 dates respectively.
            var date = progression.Calendar.OriginalDate;
            bool value;
            switch (requested)
            {
                case 57:
                    value = date.Month == 2 && date.Day == 14;
                    break;
                case 61:
                    value = date.Month == 3 && date.Day == 14;
                    break;
                default:
                    value = false;
                    break;
            }
            return operand == 0 ? value : operand == 1 && !value;
        }

        private int FriendRelationshipMode(int girl)
        {
            if (girl < 0 || girl >= LovePlusProgressionState.GirlCount)
            {
                return -1;
            }
            var selector = checked((uint)girl);
            return LovePlusFriendModeNativeRules.ConditionRelationshipMode(
                selector,
                progression.Relationship(selector).CharacterType);
        }

        private bool CompareRelationshipDifference(
            uint pairIndex,
            int expected,
            short operand)
        {
            var pairs = LovePlusFriendRivalryConditionTable.Pairs;
            if (pairIndex >= pairs.GetLength(0))
            {
                return false;
            }
            var difference = progression.Relationship(checked((uint)pairs[pairIndex, 0])).NativeCandidateScore -
                progression.Relationship(checked((uint)pairs[pairIndex, 1])).NativeCandidateScore;
            // 72b2c0 rejects a negative difference before 78b5a8. In particular
            // selector111's native "<= 20" is not satisfied by the lower score.
            return difference >= 0 && CompareSigned(difference, expected, operand);
        }

        private static bool CalendarAxis(uint requested, int actual, short operand)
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
            return operand == 0 ? value : operand == 1 && !value;
        }

        private static bool RelationshipAxis(int actual, uint requested, short operand)
        {
            bool value;
            switch (requested)
            {
                case 0: value = actual == 1; break;
                case 1: value = actual == 2; break;
                case 2: value = actual == 3; break;
                case 3: value = actual == 4; break;
                case 4: value = actual == 5; break;
                case 5: value = actual == 0 || actual == 6; break;
                case 6: value = actual < 2; break;
                case 9: value = actual == 1 || actual == 2; break;
                case 11: value = actual < 3; break;
                case 13: value = actual == 2 || actual == 4; break;
                case 14: value = actual >= 2 && actual <= 4; break;
                case 15: value = actual == 3 || actual == 4; break;
                case 16: value = actual >= 2 && actual <= 5; break;
                case 17: value = actual == 2 || actual == 3; break;
                case 18: value = actual == 5 || (actual >= 0x15 && actual <= 0x17); break;
                case 19: value = actual == 4 || actual == 5 ||
                    (actual >= 0x15 && actual <= 0x17); break;
                default: value = false; break;
            }
            return operand == 0 ? value : operand == 1 && !value;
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

        internal static bool CompareSigned(int actual, int expected, short operand)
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

    public static class LovePlusFriendQuestState
    {
        private const uint NativeKeyBase = 0xa5f20000u;
        private const uint ScenarioTransitionKeyBase = 0xa5f21000u;
        private const uint OriginalScriptObservationKey = 0xa5f21400u;
        private const uint DeadlineKeyBase = 0xa5f22000u;
        private const uint DeadlinePresentKeyBase = 0xa5f23000u;
        private const uint PendingArrangementDayKeyBase = 0xa5f24000u;
        private const uint PendingArrangementPresentKeyBase = 0xa5f25000u;
        private const uint RecordFormatKeyBase = 0xa5f26000u;
        private const uint LastFailureKeyBase = 0xa5f27000u;
        private const uint LegacyDateAndSeenKeyBase = 0xa5f28000u;
        private const uint CompletionDateKeyBase = 0xa5f2a000u;
        private const uint SeenStateKeyBase = 0xa5f2b000u;
        private const uint DeadlineDateKeyBase = 0xa5f2c000u;
        private const uint CancellationDateKeyBase = 0xa5f2e000u;
        private const uint CompletionProgressDayKeyBase = 0xa5f2f000u;
        private const uint CancellationProgressDayKeyBase = 0xa5f2f100u;
        private const int NativeDayCycle = 20000;
        private const int NativeWrapWindow = 2000;

        // Portable storage for original questGetCount (native ID 615).
        // Keep its key shared with the command handler and debug projection.
        public static uint ActionCountKey(uint questId) =>
            unchecked(0xA5000000u + 615u * 65537u + questId);

        public static int ReadActionCount(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            // code.bin: 0x003c2f40 ldrh owner+0x02, then 0x003c2f44
            // stores the zero-extended value in query result+0x34.
            return checked((int)(state.ReadNativeValue(
                ActionCountKey((uint)questId)) & 0xffffu));
        }
        public static bool IsUnarranged(ScenarioGameState state, int questId) =>
            (ReadRecordBits(state, questId) & (LovePlusFriendQuestNativeTable.ActiveMask |
                LovePlusFriendQuestNativeTable.FinishedMask |
                LovePlusFriendQuestNativeTable.CancelledMask)) == 0;

        public static bool IsActive(ScenarioGameState state, int questId) =>
            (ReadRecordBits(state, questId) & LovePlusFriendQuestNativeTable.ActiveMask) != 0;

        public static bool IsFinished(ScenarioGameState state, int questId) =>
            (ReadRecordBits(state, questId) & LovePlusFriendQuestNativeTable.FinishedMask) != 0;

        // Diagnostic history only: the original record has no "failed" bit.
        // Never use this value in native condition or arrangement eligibility.
        public static bool IsFailed(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            return state.ReadNativeValue(LastFailureKeyBase + checked((uint)questId)) != 0 ||
                (state.ReadNativeValue(RecordFormatKeyBase + checked((uint)questId)) == 0 &&
                 state.ReadNativeValue(NativeKeyBase + checked((uint)questId)) == 4);
        }

        public static bool IsCancelled(ScenarioGameState state, int questId) =>
            (ReadRecordBits(state, questId) & LovePlusFriendQuestNativeTable.CancelledMask) != 0;

        public static bool IsEligibleForArrangement(
            ScenarioGameState state,
            int questId)
        {
            if (!IsUnarranged(state, questId))
            {
                return false;
            }
            var group = LovePlusFriendQuestNativeTable.ArrangementGroup(questId);
            return group != null && group.All(value => !IsActive(state, value));
        }

        public static bool AnyActive(ScenarioGameState state, int questOrSet)
        {
            var set = LovePlusFriendQuestNativeTable.ActiveSet(questOrSet);
            return set != null ? set.Any(value => IsActive(state, value)) :
                IsActive(state, questOrSet);
        }

        public static void Activate(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            if (IsActive(state, questId)) return;
            WriteRecordBits(state, questId,
                ReadRecordBits(state, questId) | LovePlusFriendQuestNativeTable.ActiveMask);
            state.WriteNativeValue(LastFailureKeyBase + checked((uint)questId), 0);
            // FUN_00743700 only enters FUN_003c5520 for inactive records.
            // Every such entry writes a fresh arrangement date, not the old one.
            state.WriteNativeValue(DeadlinePresentKeyBase + checked((uint)questId), 0);
            var dateKey = DeadlineDateKeyBase + (uint)questId;
            if (state.TryReadNativeValue(dateKey, out _)) state.WriteNativeValue(dateKey, 0);
        }

        public static void Complete(ScenarioGameState state, int questId, DateTime? date = null, uint? progressDay = null)
        {
            Validate(state, questId);
            if (!IsActive(state, questId)) return;
            WriteRecordBits(state, questId,
                (ReadRecordBits(state, questId) & ~LovePlusFriendQuestNativeTable.ActiveMask) |
                LovePlusFriendQuestNativeTable.FinishedMask);
            state.WriteNativeValue(LastFailureKeyBase + checked((uint)questId), 0);
            // 743750 ->3c54f0 stores the completion date, independently of
            // arrangement/deadline counters. An absent legacy date stays unknown.
            state.WriteNativeValue(CompletionDateKeyBase + (uint)questId, PackDate(date));
            CaptureResultDay(state, CompletionProgressDayKeyBase + (uint)questId, progressDay);
            if (ReadSeenState(state, questId) != 0) MarkSeen(state, questId, 0);
        }

        public static bool TryGetCompletionDate(ScenarioGameState state, int questId, out DateTime date)
        {
            Validate(state, questId);
            var index = (uint)questId;
            if (!state.TryReadNativeValue(CompletionDateKeyBase + index, out var packed))
                packed = state.ReadNativeValue(LegacyDateAndSeenKeyBase + index);
            return TryDecodeDate(packed, out date);
        }

        internal static uint ReadSeenState(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            var index = (uint)questId;
            if (state.TryReadNativeValue(SeenStateKeyBase + index, out var signature)) return signature;
            var legacy = state.ReadNativeValue(LegacyDateAndSeenKeyBase + index);
            return legacy is >= 1 and <= 4 ? legacy : 0;
        }

        internal static void MarkSeen(ScenarioGameState state, int questId, uint signature)
        {
            Validate(state, questId);
            state.WriteNativeValue(SeenStateKeyBase + (uint)questId, signature);
        }

        internal static uint SeenProgressSignature(uint lifecycle, int actionCount) =>
            0x80000000u | lifecycle | ((uint)actionCount << 3);

        // Legacy saves used one key for two incompatible representations.
        // Only a value still present in that key can be recovered.
        public static void MigrateLegacyDatesAndSeen(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (uint index = 0; index < LovePlusFriendQuestNativeTable.RecordCount; index++)
            {
                var legacy = state.ReadNativeValue(LegacyDateAndSeenKeyBase + index);
                if (!state.TryReadNativeValue(SeenStateKeyBase + index, out var signature))
                    signature = legacy;
                if (signature is >= 1 and <= 4)
                    state.WriteNativeValue(SeenStateKeyBase + index,
                        SeenProgressSignature(signature, ReadActionCount(state, (int)index)));
                if (TryDecodeDate(legacy, out _) && !state.TryReadNativeValue(CompletionDateKeyBase + index, out _))
                    state.WriteNativeValue(CompletionDateKeyBase + index, legacy);
            }
        }

        internal static bool TryGetDeadlineDate(ScenarioGameState state, int questId, out DateTime date)
        {
            Validate(state, questId);
            return TryDecodeDate(state.ReadNativeValue(DeadlineDateKeyBase + (uint)questId), out date);
        }

        private static bool TryDecodeDate(uint packed, out DateTime date)
        {
            date = default;
            if (packed < 10101 || packed > 99991231) return false;
            try { date = new DateTime((int)(packed / 10000), (int)(packed / 100 % 100), (int)(packed % 100)); }
            catch (ArgumentOutOfRangeException) { return false; }
            return true;
        }

        private static uint PackDate(DateTime? date) => date is DateTime value
            ? checked((uint)(value.Year * 10000 + value.Month * 100 + value.Day)) : 0;

        private static void CaptureResultDay(ScenarioGameState state, uint key, uint? progressDay)
        {
            if (progressDay is uint raw)
            {
                // 3c4558 applies signed 32-bit arithmetic before taking the cycle remainder.
                var day = unchecked((int)raw);
                var untilWrap = unchecked(NativeDayCycle - 1 - day);
                if (untilWrap >= NativeDayCycle)
                    day = unchecked(day + untilWrap / NativeDayCycle * NativeDayCycle);
                state.WriteNativeValue(key, unchecked((uint)(day % NativeDayCycle)));
            }
            else if (state.TryReadNativeValue(key, out _))
                state.WriteNativeValue(key, uint.MaxValue);
        }

        public static void Fail(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            if (!IsActive(state, questId)) return;
            WriteRecordBits(state, questId,
                ReadRecordBits(state, questId) & ~LovePlusFriendQuestNativeTable.ActiveMask);
            state.WriteNativeValue(LastFailureKeyBase + checked((uint)questId), 1);
        }

        public static void Cancel(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            WriteRecordBits(state, questId,
                ReadRecordBits(state, questId) | LovePlusFriendQuestNativeTable.CancelledMask);
        }

        internal static void ImportNativeRecord(
            ScenarioGameState state,
            int questId,
            uint recordBits,
            ushort actionCount,
            uint? deadlineDay,
            DateTime? deadlineDate,
            DateTime? completionDate,
            uint? completionDay,
            DateTime? cancellationDate,
            uint? cancellationDay)
        {
            Validate(state, questId);
            var id = checked((uint)questId);
            WriteRecordBits(state, questId, recordBits &
                (LovePlusFriendQuestNativeTable.ActiveMask |
                 LovePlusFriendQuestNativeTable.FinishedMask |
                 LovePlusFriendQuestNativeTable.CancelledMask));
            state.WriteNativeValue(LastFailureKeyBase + id, 0);
            state.WriteNativeValue(ActionCountKey(id), actionCount);
            if (deadlineDay.HasValue)
            {
                state.WriteNativeValue(DeadlineKeyBase + id, checked((uint)NormalizeNativeDay(unchecked((int)deadlineDay.Value))));
                state.WriteNativeValue(DeadlinePresentKeyBase + id, 1);
            }
            if (deadlineDate.HasValue)
                state.WriteNativeValue(DeadlineDateKeyBase + id, PackDate(deadlineDate));
            if (completionDate.HasValue)
                state.WriteNativeValue(CompletionDateKeyBase + id, PackDate(completionDate));
            if (completionDay.HasValue)
                CaptureResultDay(state, CompletionProgressDayKeyBase + id, completionDay);
            if (cancellationDate.HasValue)
                state.WriteNativeValue(CancellationDateKeyBase + id, PackDate(cancellationDate));
            if (cancellationDay.HasValue)
                CaptureResultDay(state, CancellationProgressDayKeyBase + id, cancellationDay);
        }

        /// <summary>
        /// Captures the original quest arrangement deadline generated by
        /// code.bin FUN_003c5520. The absolute epoch of the native counter is
        /// irrelevant: both operands use the same 20,000-day cycle, so the
        /// Unity game-day counter preserves every relative comparison.
        /// </summary>
        public static void Arrange(
            ScenarioGameState state,
            int questId,
            int currentGameDay)
        {
            Validate(state, questId);
            if (currentGameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentGameDay));
            }
            if (state.ReadNativeValue(
                    DeadlinePresentKeyBase + checked((uint)questId)) != 0)
            {
                return;
            }
            LovePlusFriendQuestNativeTable.ReadDeadlineEntry(questId, out _, out var delay);
            state.WriteNativeValue(
                DeadlineKeyBase + checked((uint)questId),
                checked((uint)NormalizeNativeDay(currentGameDay + delay)));
            state.WriteNativeValue(
                DeadlinePresentKeyBase + checked((uint)questId),
                1);
        }

        public static bool TryGetNativeDeadlineDifference(
            ScenarioGameState state,
            int questId,
            int currentGameDay,
            out int difference)
        {
            Validate(state, questId);
            if (currentGameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentGameDay));
            }
            if (state.ReadNativeValue(
                    DeadlinePresentKeyBase + checked((uint)questId)) == 0)
            {
                difference = 0;
                return false;
            }
            difference = NativeCyclicDayDifference(
                checked((int)state.ReadNativeValue(
                    DeadlineKeyBase + checked((uint)questId))),
                currentGameDay);
            return true;
        }

        internal static int NativeCyclicDayDifference(int deadline, int current)
        {
            var normalizedDeadline = NormalizeNativeDay(deadline);
            var normalizedCurrent = NormalizeNativeDay(current);
            var upperWrapBoundary = NativeDayCycle - NativeWrapWindow;
            if (normalizedDeadline < NativeWrapWindow &&
                normalizedCurrent > upperWrapBoundary)
            {
                return normalizedDeadline - normalizedCurrent + NativeDayCycle;
            }
            if (normalizedDeadline > upperWrapBoundary &&
                normalizedCurrent < NativeWrapWindow)
            {
                return normalizedDeadline - normalizedCurrent - NativeDayCycle;
            }
            return normalizedDeadline - normalizedCurrent;
        }

        public static void StartFromScenario(ScenarioGameState state, int questId, int? day = null,
            DateTime? dueDate = null, int extensionDays = 0)
        {
            if (IsActive(state, questId))
            {
                MarkScenarioTransition(state, questId);
                return;
            }
            Activate(state, questId);
            if (state.ReadNativeValue(
                    PendingArrangementPresentKeyBase + checked((uint)questId)) != 0)
            {
                day = checked((int)state.ReadNativeValue(PendingArrangementDayKeyBase + checked((uint)questId)));
            }
            if (day.HasValue) Arrange(state, questId, checked(day.Value + extensionDays));
            if (dueDate.HasValue)
                state.WriteNativeValue(DeadlineDateKeyBase + (uint)questId, PackDate(dueDate));
            MarkScenarioTransition(state, questId);
        }

        public static void StageArrangementDay(
            ScenarioGameState state, int questId, int currentGameDay)
        {
            Validate(state, questId);
            if (currentGameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentGameDay));
            }
            state.WriteNativeValue(
                PendingArrangementDayKeyBase + checked((uint)questId),
                checked((uint)currentGameDay));
            state.WriteNativeValue(
                PendingArrangementPresentKeyBase + checked((uint)questId), 1);
        }

        public static void ClearStagedArrangementDay(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            state.WriteNativeValue(
                PendingArrangementPresentKeyBase + checked((uint)questId), 0);
        }

        public static void ApplyOriginalDayAdvance(ScenarioGameState state, int currentGameDay)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (currentGameDay < 0) throw new ArgumentOutOfRangeException(nameof(currentGameDay));
            // FUN_004cdf24 calls this after advancing the native day owner.
            // 0x69/0x6a enumerate active records (FUN_003c51d4/003c5204).
            // FUN_003c3cec tests strictly elapsed dates, unlike selector 250's
            // inclusive comparison. Scripts/result mail decide success vs failure.
            for (var questId = 0; questId < LovePlusFriendQuestNativeTable.RecordCount; questId++)
            {
                if (IsActive(state, questId) &&
                    TryGetNativeDeadlineDifference(state, questId, currentGameDay,
                        out var difference) && difference < 0)
                {
                    LovePlusFriendQuestNativeTable.MarkElapsedDeadline(state, questId);
                }
            }
        }

        public static void CompleteFromScenario(ScenarioGameState state, int questId, DateTime? date = null,
            uint? progressDay = null)
        {
            // native 577 -> request 0x74 -> FUN_00743750 -> FUN_003c302c.
            // The owner checks the old record's active bit before touching
            // the heroine's shared quest flags; inactive replays must not
            // erase progress owned by a later quest.
            ResolveFromOwner(state, questId, true, date, progressDay);
            MarkScenarioTransition(state, questId);
        }

        public static void FailFromScenario(ScenarioGameState state, int questId)
        {
            // native 578 -> request 0x75 -> FUN_007437f4. Unlike 577,
            // this clears shared flags without setting the completion bit.
            // Native 598 / request 0x76 does NOT run this cleanup.
            ResolveFromOwner(state, questId, false);
            MarkScenarioTransition(state, questId);
        }

        public static void ResolveFromOwner(ScenarioGameState state, int questId, bool passed, DateTime? date = null,
            uint? progressDay = null)
        {
            if (!IsActive(state, questId)) return;
            if (passed) Complete(state, questId, date, progressDay);
            else Fail(state, questId);
            LovePlusFriendQuestNativeTable.ApplyOwnerCleanup(state, questId, passed);
        }

        public static int ReadQuestPoints(ScenarioGameState state) =>
            unchecked((int)state.ReadNativeValue(0xA5000000u + 749u * 65537u));

        public static void AddQuestPoints(ScenarioGameState state, int delta)
        {
            var retrospect = new LovePlusRetrospectProgress(state).TryRead(out var active, out _) && active != 0;
            new LovePlusPlayerEventCounterState(state).AddOriginal(delta, true, retrospect);
        }

        public static void CancelFromScenario(ScenarioGameState state, int questId, DateTime? date = null,
            uint? progressDay = null)
        {
            Cancel(state, questId);
            var key = CancellationDateKeyBase + (uint)questId;
            if (date.HasValue || state.TryReadNativeValue(key, out _)) state.WriteNativeValue(key, PackDate(date));
            CaptureResultDay(state, CancellationProgressDayKeyBase + (uint)questId, progressDay);
            MarkScenarioTransition(state, questId);
        }

        public static bool ConsumeScenarioTransition(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            var key = ScenarioTransitionKeyBase + checked((uint)questId);
            var value = state.ReadNativeValue(key) != 0;
            state.WriteNativeValue(key, 0);
            return value;
        }

        public static void BeginOriginalScriptObservation(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            state.WriteNativeValue(OriginalScriptObservationKey, 1);
        }

        public static bool ConsumeOriginalScriptObservation(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var present = state.ReadNativeValue(OriginalScriptObservationKey) != 0;
            state.WriteNativeValue(OriginalScriptObservationKey, 0);
            return present;
        }

        //4d10b8 explicit synchronization clears only bit0 of the179
        //records in shared+30 (49db5c). Completion/cancellation, count,
        //arrangement/deadline and diagnostic failure history remain intact.
        public static void ClearActiveForClockSynchronization(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (var quest = 0; quest < 179; ++quest)
            {
                var bits = ReadRecordBits(state, quest);
                if ((bits & 1u) != 0) WriteRecordBits(state, quest, bits & ~1u);
            }
        }

        public static uint ReadRecordBits(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            var bits = state.ReadNativeValue(NativeKeyBase + checked((uint)questId));
            // Old portable saves used 4 for failure, while ARM uses bit 2 for
            // cancellation. Interpret only that known legacy encoding; old
            // cancelled saves erased their history and cannot be reconstructed.
            return state.ReadNativeValue(RecordFormatKeyBase + checked((uint)questId)) == 0 &&
                bits == 4 ? 0u : bits & 0xffffu;
        }

        private static void WriteRecordBits(ScenarioGameState state, int questId, uint bits)
        {
            var id = checked((uint)questId);
            if (IsFailed(state, questId)) state.WriteNativeValue(LastFailureKeyBase + id, 1);
            state.WriteNativeValue(NativeKeyBase + id, bits & 0xffffu);
            state.WriteNativeValue(RecordFormatKeyBase + id, 1);
        }

        private static int NormalizeNativeDay(int value)
        {
            var normalized = value % NativeDayCycle;
            return normalized < 0 ? normalized + NativeDayCycle : normalized;
        }

        private static void MarkScenarioTransition(ScenarioGameState state, int questId)
        {
            Validate(state, questId);
            state.WriteNativeValue(
                ScenarioTransitionKeyBase + checked((uint)questId),
                1);
        }

        private static void Validate(ScenarioGameState state, int questId)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (questId < 0 || questId > 999)
            {
                throw new ArgumentOutOfRangeException(nameof(questId));
            }
        }
    }

    /// <summary>
    /// Original condition query names and first-result selection used by the
    /// Friend Mode schedule owners at 0x00404bd0..0x00405358.
    /// </summary>
    public sealed class LovePlusFriendScheduleEventResolver
    {
        private static readonly string[] GirlCodes = { "tkn", "kby", "ang" };
        private static readonly string[] EncounterQuerySuffixes =
            LovePlusFriendModeNativeContract.EncounterQueryPatterns;
        private static readonly string[] BeforeActionPrimaryQuerySuffixes =
        {
            "condition_050{0}_chara_type_event"
        };
        private static readonly string[] BeforeActionHeroineQuerySuffixes =
        {
            "condition_000{0}_appearance_00",
            "condition_050{0}_adv_append_cross_over"
        };
        private static readonly string[] BeforeActionTertiaryQuerySuffixes =
        {
            "condition_001{0}_adv_00",
            "condition_002{0}_declaration_00",
            "condition_143{0}_friend_retrospect_declaration",
            "condition_050{0}_chara_type_event",
            "condition_037{0}_after_dream_friend"
        };
        private static readonly string[] GoSchoolQuerySuffixes =
        {
            "condition_051{0}_go_school_friend"
        };
        private static readonly string[] LeaveSchoolQuerySuffixes =
        {
            "condition_051{0}_leave_school_friend"
        };
        private static readonly string[] FallbackActionQuerySuffixes =
        {
            "condition_011ply_action_command_friend"
        };
        private static readonly string[] SleepDreamQuerySuffixes =
        {
            "condition_042{0}_dream_friend"
        };
        private const string StablePrefix = "friend-condition:";
        private readonly LovePlusFriendConditionDatabase database;

        public LovePlusFriendScheduleEventResolver(LovePlusFriendConditionDatabase database)
        {
            this.database = database ?? throw new ArgumentNullException(nameof(database));
        }

        public Func<ulong> CreateCommandTalkSearch(LovePlusProgressionState progression,
            ScenarioGameState state, int dayKind, int slot, byte action, IReadOnlyList<int> grades)
        {
            var abilities = new LovePlusPlayerAbilityState(state);
            // 4b26f8 -> ScriptProcess input +94/+95/+98: action, grade,
            // Friend mode. 40ca44 does not install a lover in this mode.
            var context = new LovePlusFriendConditionContext(progression, state, abilities,
                dayKind, slot, action, -1, grades);
            var query = new LovePlusFriendCommandTalkResolver(database);
            return () => query.Resolve(state, abilities, context);
        }

        // 75a36c initializes the four descriptors per heroine at 7c8ac8.
        private static IEnumerable<string> WalkingTalkQueries(string girl)
        {
            yield return $"condition_028{girl}_love_affair_friend";
            yield return $"condition_029{girl}_girls_favorite_friend";
            yield return $"condition_030{girl}_players_favorite_friend";
            yield return $"condition_142{girl}_friend_going_school";
        }

        public Func<uint, ulong> CreateWalkingTalkSearch(LovePlusProgressionState progression,
            ScenarioGameState state, int dayKind, int slot, byte action, IReadOnlyList<int> grades)
        {
            var abilities = new LovePlusPlayerAbilityState(state);
            return girl =>
            {
                if (girl >= GirlCodes.Length) return 0;
                // 40c918 writes the request to query+14 and callback+c0. Selector 6
                // (406830) reads Relationship only for callback+b8==0, so the
                // Friend input compares against -1 regardless of the descriptor's girl.
                var context = new LovePlusFriendConditionContext(progression, state, abilities,
                    dayKind, slot, action, -1, grades);
                var matches = LovePlusFriendConditionSelection.Collect(database,
                    WalkingTalkQueries(GirlCodes[girl]), context.Evaluate, state.ReadBitFlag);
                return LovePlusFriendConditionSelection.Pick(matches, state)?.Result.Token
                    ?? LovePlusLoverCallingTalkResolver.Fallback("walking", (int)girl);
            };
        }

        public static LovePlusFriendScheduleEventResolver TryLoadFromResources()
        {
            try
            {
                return new LovePlusFriendScheduleEventResolver(
                    LovePlusFriendConditionDatabase.LoadFromResources());
            }
            catch (System.IO.FileNotFoundException)
            {
                return null;
            }
        }

        /// <summary>
        /// Complete condition-query surface reached by the Friend Mode
        /// schedule builders and action-time/post-action event owners. This is
        /// kept public so content staging can prove that every native result
        /// token has an executable script route before a build is shipped.
        /// </summary>
        public static IReadOnlyList<string> ReachableQueryNames =>
            ExpandQueries(EncounterQuerySuffixes)
                .Concat(ExpandQueries(BeforeActionPrimaryQuerySuffixes))
                .Concat(ExpandQueries(BeforeActionHeroineQuerySuffixes))
                .Concat(ExpandQueries(BeforeActionTertiaryQuerySuffixes))
                .Concat(ExpandQueries(GoSchoolQuerySuffixes))
                .Concat(ExpandQueries(LeaveSchoolQuerySuffixes))
                .Concat(GirlCodes.SelectMany(WalkingTalkQueries))
                .Concat(ExpandQueries(FallbackActionQuerySuffixes))
                .Concat(ExpandQueries(SleepDreamQuerySuffixes))
                .Concat(GirlCodes.Select(value =>
                    $"condition_142{value}_friend_part_quest"))
                .Concat(GirlCodes.SelectMany(value => new[]
                {
                    $"condition_037{value}_special_day_friend",
                    $"condition_037{value}_memorial_day_friend"
                }))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();

        /// <summary>
        /// Resolves the Friend Mode dream selected while sleeping. The native
        /// path is SleepHome (0x004cc8e4) -> EventState subtype 3
        /// (0x003b48c4) -> the three condition_042*_dream_friend descriptors
        /// at 0x007ca224. Girl ordering is the same ability-priority ordering
        /// used by the shared encounter owner at 0x004054b4.
        /// </summary>
        public LovePlusEventState ResolveSleepDream(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            if (abilities == null) throw new ArgumentNullException(nameof(abilities));

            foreach (var girl in EncounterGirlOrder(scenarioState, abilities))
            {
                var context = new LovePlusFriendConditionContext(
                    progression,
                    scenarioState,
                    abilities,
                    dayKind,
                    LovePlusCalendarState.OriginalDayPartCount - 1,
                    0,
                    -1);
                var query = string.Format(SleepDreamQuerySuffixes[0], GirlCodes[girl]);
                // 404b50 -> 4056d8: shared collector and mode-1 picker.
                var result = LovePlusFriendConditionSelection.Pick(
                    LovePlusFriendConditionSelection.Collect(database, new[] { query }, context.Evaluate, scenarioState.ReadBitFlag),
                    scenarioState)?.Result;
                if (result == null)
                {
                    continue;
                }
                return new LovePlusEventState(
                    type: 2,
                    subtype: 3,
                    token: result.Token,
                    heroineIndex: girl,
                    metadataIndex: -1,
                    stableEventId: StablePrefix + "dream:-1:" + result.Index);
            }
            return null;
        }

        private static IEnumerable<string> ExpandQueries(
            IEnumerable<string> templates) =>
            templates.SelectMany(template => template.Contains("{0}")
                ? GirlCodes.Select(code => string.Format(template, code))
                : new[] { template });

        public LovePlusScheduleCandidate ResolveNoIcon(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot)
        {
            foreach (var girl in GirlOrder(progression))
            {
                var candidate = ResolveQuery(
                    $"condition_142{GirlCodes[girl]}_friend_part_quest_noicon",
                    progression,
                    scenarioState,
                    abilities,
                    dayKind,
                    slot,
                    0x02,
                    girl,
                    LovePlusScheduleCandidateSource.PartQuestNoIcon,
                    new LovePlusScheduleAction(0x02, checked((ushort)(girl + 1))),
                    metadataIndex: -1,
                    phase: "noicon");
                if (candidate != null)
                {
                    return candidate;
                }
            }
            return null;
        }

        /// <summary>
        /// Resolves the planning-preview layer owned by code.bin 3b30c8,
        /// entered from 547a7c -> 3b3020 (including forced date candidates).
        /// It includes the three first-
        /// appearance queries which enter p000 objects 7/9/11.
        /// </summary>
        public LovePlusEventState ResolveBeforeActionEvent(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            LovePlusScheduleAction action,
            IReadOnlyList<int> scheduleGrades = null,
            byte previousActionCategory = 0)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            if (abilities == null) throw new ArgumentNullException(nameof(abilities));
            if (action == null) throw new ArgumentNullException(nameof(action));

            // Exact outer switch in FUN_003b30c8. Related categories
            // 0x0f..0x11 are understood by selector 1, but are not dispatched
            // through this owner.
            if (action.Category != 0x02 && action.Category != 0x0c &&
                action.Category != 0x0d && action.Category != 0x0e &&
                action.Category != 0x18)
            {
                return null;
            }

            var allGirls = Enumerable.Range(0, LovePlusProgressionState.GirlCount).ToArray();
            var primary = ResolvePostActionGroup(
                BeforeActionPrimaryQuerySuffixes,
                -1,
                "before-primary",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                EncounterGirlOrder(scenarioState, abilities));
            if (primary != null)
            {
                return primary;
            }
            var heroine = ResolveFirstActionGroup(
                BeforeActionHeroineQuerySuffixes,
                "before-heroine",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                allGirls);
            if (heroine != null)
            {
                return heroine;
            }
            return ResolveFirstActionGroup(
                BeforeActionTertiaryQuerySuffixes,
                "before-tertiary",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                allGirls);
        }

        private LovePlusEventState ResolveFirstActionGroup(
            IReadOnlyList<string> queryTemplates,
            string phase,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            LovePlusScheduleAction action,
            IReadOnlyList<int> scheduleGrades,
            byte previousActionCategory,
            IReadOnlyList<int> girlOrder)
        {
            foreach (var girl in girlOrder)
            {
                var context = new LovePlusFriendConditionContext(
                    progression,
                    scenarioState,
                    abilities,
                    dayKind,
                    slot,
                    action.Category,
                    -1,
                    scheduleGrades,
                    previousActionCategory);
                // 405028 / 404d54 call 405a20 once per girl (all named
                // descriptors), then read result[0] through 742f20. They do
                // not call 729998, so NativeFlag does not filter this result.
                var selected = LovePlusFriendConditionSelection.Collect(database,
                    queryTemplates.Select(query => string.Format(query, GirlCodes[girl])), context.Evaluate)
                    .FirstOrDefault();
                if (selected == null) continue;
                return new LovePlusEventState(
                    type: 3,
                    subtype: 0,
                    token: selected.Result.Token,
                    heroineIndex: girl,
                    metadataIndex: -1,
                    stableEventId: StablePrefix + phase + ":-1:" + selected.Result.Index,
                    // 3b30c8 writes candidate+e8=3 after 405028, including
                    // first appearances and cross-over results for known girls.
                    schedulePreviewMarker: phase == "before-heroine" ? 3 : (int?)null);
            }
            return null;
        }

        /// <summary>
        /// Resolves the type-3 execution event after grading, before Estimate.
        /// The historical PostAction name does not mean after settlement. This is
        /// the native FUN_003b33e4 -> 0x00404ea8 -> 0x004056d8 path: rank
        /// eligible girls by signed packed ability scores (three repeats zero
        /// the score, not eligibility), collect the highest-priority results
        /// across the seven descriptors, then pick using the native flag.
        /// </summary>
        public LovePlusEventState ResolvePostActionEvent(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            LovePlusScheduleAction action,
            IReadOnlyList<int> scheduleGrades = null,
            byte previousActionCategory = 0)
        {
            if (progression == null) throw new ArgumentNullException(nameof(progression));
            if (scenarioState == null) throw new ArgumentNullException(nameof(scenarioState));
            if (abilities == null) throw new ArgumentNullException(nameof(abilities));
            if (action == null) throw new ArgumentNullException(nameof(action));

            var girlOrder = EncounterGirlOrder(scenarioState, abilities);
            var primary = ResolvePostActionGroup(
                EncounterQuerySuffixes,
                LovePlusFriendModeNativeContract.EncounterNoIconQueryIndex,
                "post",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                girlOrder);
            if (primary != null)
            {
                return primary;
            }
            // 404ea8 tries the separate 7ca51c descriptor after 4056d8.
            // Its count is generated from code.bin (zero in this build).
            var singletonFallback = ResolvePostActionGroup(
                LovePlusFriendModeNativeContract.EncounterFallbackQueries, -1, "post-singleton",
                progression, scenarioState, abilities, dayKind, slot, action, scheduleGrades,
                previousActionCategory, new[] { 0 }, randomize: false);
            if (singletonFallback != null) return singletonFallback;
            var goSchool = ResolvePostActionGroup(
                GoSchoolQuerySuffixes,
                -1,
                "post-go-school",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                girlOrder);
            if (goSchool != null)
            {
                return goSchool;
            }
            var leaveSchool = ResolvePostActionGroup(
                LeaveSchoolQuerySuffixes,
                -1,
                "post-leave-school",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                girlOrder);
            return leaveSchool ?? ResolvePostActionGroup(
                FallbackActionQuerySuffixes,
                -1,
                "post-fallback",
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                action,
                scheduleGrades,
                previousActionCategory,
                new[] { 0 });
        }

        private LovePlusEventState ResolvePostActionGroup(
            IReadOnlyList<string> queryTemplates,
            int noIconQueryIndex,
            string phase,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            LovePlusScheduleAction action,
            IReadOnlyList<int> scheduleGrades,
            byte previousActionCategory,
            IReadOnlyList<int> girlOrder,
            bool randomize = true)
        {
            foreach (var girl in girlOrder)
            {
                var context = new LovePlusFriendConditionContext(
                    progression,
                    scenarioState,
                    abilities,
                    dayKind,
                    slot,
                    action.Category,
                    -1,
                    scheduleGrades,
                    previousActionCategory);
                var matches = LovePlusFriendConditionSelection.Collect(database,
                    queryTemplates.Select(query => string.Format(query, GirlCodes[girl])), context.Evaluate, scenarioState.ReadBitFlag);
                var selected = LovePlusFriendConditionSelection.Pick(matches, scenarioState, randomize);
                if (selected == null || selected.Result.Token == 0)
                {
                    continue;
                }

                var isNoIconQuest = selected.QueryIndex == noIconQueryIndex;
                var questId = isNoIconQuest
                    ? QuestIdFromToken(selected.Result.Token)
                    : -1;
                var stablePhase = isNoIconQuest ? "noicon" : phase;
                var heroineIndex = queryTemplates[selected.QueryIndex]
                    .Contains("{0}") ? girl : -1;
                return new LovePlusEventState(
                    type: 3,
                    subtype: 0,
                    token: selected.Result.Token,
                    heroineIndex: heroineIndex,
                    metadataIndex: -1,
                    stableEventId: StablePrefix + stablePhase + ":" + questId + ":" +
                        selected.Result.Index);
            }
            return null;
        }

        public LovePlusScheduleCandidate ResolvePartQuest(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            int metadataIndex)
        {
            if (metadataIndex < -1 || metadataIndex >= GirlCodes.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(metadataIndex));
            }
            var category = checked((byte)(0x23 + metadataIndex));
            // 404bd0 chooses 7ca9e4 for -1, never scans the three girl tables.
            var queries = metadataIndex < 0
                ? LovePlusFriendModeNativeContract.PartQuestUnspecifiedQueries
                : new[] { $"condition_142{GirlCodes[metadataIndex]}_friend_part_quest" };
            return ResolveOwnerQuery(queries, progression, scenarioState, abilities, dayKind,
                slot, category, metadataIndex, LovePlusScheduleCandidateSource.PartQuest,
                new LovePlusScheduleAction(category), metadataIndex, "part", directFirst: true);
        }

        public LovePlusScheduleCandidate ResolveCalendarEvent(
            LovePlusScheduleEventKind kind,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot)
        {
            if (kind != LovePlusScheduleEventKind.SpecialDayFriend &&
                kind != LovePlusScheduleEventKind.MemorialDayFriend)
            {
                throw new ArgumentOutOfRangeException(nameof(kind));
            }
            var suffix = kind == LovePlusScheduleEventKind.SpecialDayFriend
                ? "special_day_friend"
                : "memorial_day_friend";
            var source = kind == LovePlusScheduleEventKind.SpecialDayFriend
                ? LovePlusScheduleCandidateSource.SpecialDayFriend
                : LovePlusScheduleCandidateSource.MemorialDayFriend;
            // 40517c / 405358 call 40ef18 once; an empty selected girl's
            // descriptor does not permit falling back to another heroine.
            foreach (var girl in RelationshipGirlOrder(progression, scenarioState).Take(1))
            {
                var candidate = ResolveOwnerQuery(
                    new[] { $"condition_037{GirlCodes[girl]}_{suffix}" },
                    progression,
                    scenarioState,
                    abilities,
                    dayKind,
                    slot,
                    kind == LovePlusScheduleEventKind.SpecialDayFriend
                        ? (byte)0x1c
                        : (byte)0x1b,
                    girl,
                    source,
                    new LovePlusScheduleAction(
                        kind == LovePlusScheduleEventKind.SpecialDayFriend
                            ? (byte)0x1c
                            : (byte)0x1b),
                    -1,
                    kind == LovePlusScheduleEventKind.SpecialDayFriend
                        ? "special"
                        : "memorial");
                if (candidate != null)
                {
                    return candidate;
                }
            }
            return null;
        }

        public static void RecordSuccessfulCompletion(
            LovePlusEventState eventState,
            ScenarioGameState scenarioState)
        {
            if (eventState == null || scenarioState == null ||
                string.IsNullOrEmpty(eventState.StableEventId) ||
                !eventState.StableEventId.StartsWith(StablePrefix, StringComparison.Ordinal))
            {
                return;
            }
            if (!TryReadQuestEvent(
                    eventState, scenarioState, out var phase, out var questId) ||
                (phase != "noicon" && phase != "part"))
            {
                return;
            }
            var observed = LovePlusFriendQuestState
                .ConsumeOriginalScriptObservation(scenarioState);
            var exactTransition = LovePlusFriendQuestState.ConsumeScenarioTransition(
                scenarioState, questId);
            if (phase == "noicon")
            {
                LovePlusFriendQuestState.ClearStagedArrangementDay(
                    scenarioState, questId);
            }
            // Scheduled original scripts own their state. An offer may cancel,
            // an in-progress action may only add a count, and k971/141 may
            // change quest 140. Never infer a status from the candidate ID.
            // The fallback remains solely for unobserved headless callers.
            if (observed || exactTransition)
            {
                return;
            }
            if (string.Equals(phase, "noicon", StringComparison.Ordinal))
            {
                LovePlusFriendQuestState.Activate(scenarioState, questId);
            }
            else if (string.Equals(phase, "part", StringComparison.Ordinal))
            {
                LovePlusFriendQuestState.Complete(scenarioState, questId);
            }
        }

        public static void PrepareForExecution(
            LovePlusEventState eventState,
            ScenarioGameState scenarioState,
            int currentGameDay)
        {
            LovePlusFriendTimeFlags.SetDay(scenarioState, currentGameDay);
            if (!TryReadQuestEvent(eventState, scenarioState, out var phase, out var questId) ||
                (phase != "noicon" && phase != "part"))
            {
                return;
            }
            LovePlusFriendQuestState.BeginOriginalScriptObservation(scenarioState);
            if (!string.Equals(phase, "noicon", StringComparison.Ordinal))
            {
                return;
            }
            LovePlusFriendQuestState.StageArrangementDay(
                scenarioState,
                questId,
                currentGameDay);
        }

        public static int QuestIdFromToken(ulong token)
        {
            return LovePlusFriendQuestNativeTable.QuestIdFromScriptToken(token);
        }

        private static bool TryReadQuestEvent(
            LovePlusEventState eventState,
            ScenarioGameState scenarioState,
            out string phase,
            out int questId)
        {
            phase = null;
            questId = -1;
            if (eventState == null || scenarioState == null ||
                string.IsNullOrEmpty(eventState.StableEventId) ||
                !eventState.StableEventId.StartsWith(StablePrefix, StringComparison.Ordinal))
            {
                return false;
            }
            var fields = eventState.StableEventId.Split(':');
            if (fields.Length != 4 || !int.TryParse(fields[2], out questId) ||
                questId < 0 || questId > 178)
            {
                return false;
            }
            phase = fields[1];
            return true;
        }

        private LovePlusScheduleCandidate ResolveOwnerQuery(
            IEnumerable<string> queries,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            byte actionCategory,
            int girl,
            LovePlusScheduleCandidateSource source,
            LovePlusScheduleAction action,
            int metadataIndex,
            string phase,
            bool directFirst = false)
        {
            // 405a9c's query girl (+c0) is NOT selector 6's partner. The
            // callback's Friend mode (+b8=1) makes that selector compare -1.
            var context = new LovePlusFriendConditionContext(progression, scenarioState,
                abilities, dayKind, slot, actionCategory, -1);
            var matches = LovePlusFriendConditionSelection.Collect(database, queries, context.Evaluate, scenarioState.ReadBitFlag);
            // 404bd0 reads the array directly; calendar owners call mode 0.
            var result = (directFirst ? matches.FirstOrDefault() :
                LovePlusFriendConditionSelection.Pick(matches, scenarioState, randomize: false))?.Result;
            if (result == null) return null;
            // Original condition predicates own repeat eligibility. Portable
            // completed-event bookkeeping must not veto an eligible STAT row.
            return new LovePlusScheduleCandidate(source, action, new LovePlusEventState(
                2,
                source == LovePlusScheduleCandidateSource.SpecialDayFriend ? (byte)0x07 :
                source == LovePlusScheduleCandidateSource.MemorialDayFriend ? (byte)0x08 : (byte)0x20,
                result.Token, girl, metadataIndex,
                StablePrefix + phase + ":" + QuestIdFromToken(result.Token) + ":" + result.Index));
        }

        private LovePlusScheduleCandidate ResolveQuery(
            string query,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            byte actionCategory,
            int girl,
            LovePlusScheduleCandidateSource source,
            LovePlusScheduleAction action,
            int metadataIndex,
            string phase)
        {
            var context = new LovePlusFriendConditionContext(
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                actionCategory,
                girl);
            foreach (var result in database.Evaluate(query, context.Evaluate))
            {
                var questId = QuestIdFromToken(result.Token);
                var stableId = StablePrefix + phase + ":" + questId + ":" + result.Index;
                if (result.Token == 0 || progression.HasCompletedEvent(stableId))
                {
                    continue;
                }
                return new LovePlusScheduleCandidate(
                    source,
                    action,
                    new LovePlusEventState(
                        2,
                        source == LovePlusScheduleCandidateSource.SpecialDayFriend
                            ? (byte)0x07
                            : source == LovePlusScheduleCandidateSource.MemorialDayFriend
                                ? (byte)0x08
                                : (byte)0x20,
                        result.Token,
                        girl,
                        metadataIndex,
                        stableId));
            }
            return null;
        }

        private static int[] GirlOrder(LovePlusProgressionState progression) =>
            Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                .OrderByDescending(girl => progression.Relationship(
                    checked((uint)girl)).NativeCandidateScore)
                .ThenByDescending(girl => progression.Relationship(
                    checked((uint)girl)).Feeling)
                .ThenBy(girl => girl)
                .ToArray();

        private static int[] RelationshipGirlOrder(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState) =>
            GirlOrder(progression)
                // FUN_0040ef18 starts the +0x5c score and +0x48 Feeling
                // comparison values at zero and
                // returns -1 when no candidate is strictly better. The
                // portable progression materializes three zeroed records, so
                // preserve the native "no candidate" state explicitly.
                .Where(girl =>
                {
                    var relationship = progression.Relationship(
                        checked((uint)girl));
                    return (relationship.NativeCandidateScore > 0 ||
                            relationship.NativeCandidateScore == 0 &&
                            relationship.Feeling > 0) &&
                        LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)girl), scenarioState);
                })
                .ToArray();

        private static IReadOnlyList<int> EncounterGirlOrder(
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities)
            => LovePlusFriendConditionSelection.RankGirls(scenarioState, abilities);
    }
}
