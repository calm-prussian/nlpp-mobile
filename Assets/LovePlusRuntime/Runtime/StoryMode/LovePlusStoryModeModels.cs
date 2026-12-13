using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum LovePlusStoryModePhase
    {
        NewGameSetup = 0,
        Opening = 1,
        Planning = 2,
        ReadyToExecute = 3,
        ExecutingNormalAction = 4,
        PresentingNormalResult = 5,
        ExecutingScenario = 6,
        DayComplete = 7,
        Faulted = 8,
        FriendModeCompleted = 9,
        LoverHome = 10
    }

    public enum LovePlusScheduleCandidateSource
    {
        Normal = 0,
        ForcedSpecial = 1,
        SpecialDayFriend = 2,
        MemorialDayFriend = 3,
        PartQuest = 4,
        PartQuestNoIcon = 5,
        ResolvedActionEvent = 6
    }

    public enum LovePlusScheduleSlotState
    {
        Open = 0,
        Committed = 1,
        Executing = 2,
        Completed = 3
    }

    [Serializable]
    public sealed class LovePlusPlayerProfileSnapshot
    {
        public string family_name;
        public string given_name;
        public string family_name_reading;
        public string given_name_reading;
        public int family_name_reading_code = -1;
        public int given_name_reading_code = -1;
        public string handle_name;
        public int birth_month;
        public int birth_day;
        public int blood_type;
        public string birthplace;
    }

    [Serializable]
    public sealed class LovePlusEventStateSnapshot
    {
        public int type;
        public int subtype;
        public ulong token;
        public int heroine_index = -1;
        public int metadata_index = -1;
        public string stable_event_id;
        public long? native_clock;
        public int? schedule_preview_marker;
    }

    [Serializable]
    public sealed class LovePlusScheduleActionSnapshot
    {
        public int category;
        public int variant;
        public int extra;
    }

    [Serializable]
    public sealed class LovePlusScheduleCandidateSnapshot
    {
        public int source;
        public LovePlusScheduleActionSnapshot action;
        public LovePlusEventStateSnapshot event_state;
    }

    [Serializable]
    public sealed class LovePlusScheduleSlotSnapshot
    {
        public int slot;
        public int state;
        public int committed_index = -1;
        public int grade = LovePlusScheduleSlot.UnresolvedGrade;
        public LovePlusScheduleCandidateSnapshot[] candidates =
            Array.Empty<LovePlusScheduleCandidateSnapshot>();
        public LovePlusScheduleCandidateSnapshot committed_candidate;
    }

    [Serializable]
    public sealed class LovePlusDayScheduleSnapshot
    {
        public int game_day;
        public int day_kind;
        public int generation_revision;
        public bool confirmed;
        public LovePlusScheduleSlotSnapshot[] slots =
            Array.Empty<LovePlusScheduleSlotSnapshot>();
    }

    [Serializable]
    public sealed class LovePlusNormalActionResultSnapshot
    {
        // Absent in old saves: their abilities were already applied before presentation.
        public int settlement_stage;
        public string action_id;
        public string display_name;
        public int grade;
        public int[] ability_deltas = Array.Empty<int>();
        public int[] resulting_abilities = Array.Empty<int>();
        public int action_point;
        public int fatigue_point;
    }

    [Serializable]
    public sealed class LovePlusStoryModeSnapshot
    {
        public const string Schema = "loveplus-story-mode-state-v1";

        public string schema = Schema;
        public int phase;
        public bool opening_completed;
        public LovePlusPlayerProfileSnapshot profile;
        public LovePlusDayScheduleSnapshot current_day_schedule;
        public LovePlusLoverDaySnapshot lover_current_day;
        public LovePlusLoverDiaryDaySnapshot[] lover_diary;
        public LovePlusLoverTravelSnapshot lover_travel;
        public LovePlusLoverDiaryDaySnapshot lover_current_diary;
        public bool lover_diary_separated;
        public LovePlusNormalActionResultSnapshot last_normal_result;
        public LovePlusNormalActionResultSnapshot pending_lover_action_result;
        public LovePlusEventStateSnapshot pending_followup_event;
        public string fault;
    }

    public sealed class LovePlusPlayerProfile
    {
        public const int MaximumNameTextElements = 16;
        public const int MaximumHandleNameTextElements = 8;

        public LovePlusPlayerProfile(
            string familyName,
            string givenName,
            string familyNameReading,
            string givenNameReading,
            int birthMonth,
            int birthDay)
            : this(
                familyName,
                givenName,
                familyNameReading,
                givenNameReading,
                givenName,
                birthMonth,
                birthDay,
                LovePlusBloodType.A,
                "東京都")
        {
        }

        public LovePlusPlayerProfile(
            string familyName,
            string givenName,
            string familyNameReading,
            string givenNameReading,
            string handleName,
            int birthMonth,
            int birthDay,
            LovePlusBloodType bloodType,
            string birthplace,
            int familyNameReadingCode = -1,
            int givenNameReadingCode = -1)
            : this(familyName, givenName, familyNameReading, givenNameReading,
                handleName, birthMonth, birthDay, bloodType, birthplace,
                familyNameReadingCode, givenNameReadingCode, false)
        {
        }

        private LovePlusPlayerProfile(
            string familyName,
            string givenName,
            string familyNameReading,
            string givenNameReading,
            string handleName,
            int birthMonth,
            int birthDay,
            LovePlusBloodType bloodType,
            string birthplace,
            int familyNameReadingCode,
            int givenNameReadingCode,
            bool legacyHandleFallback)
        {
            FamilyName = ValidateText(
                familyName, MaximumNameTextElements, nameof(familyName));
            GivenName = ValidateText(
                givenName, MaximumNameTextElements, nameof(givenName));
            FamilyNameReading = ValidateText(
                familyNameReading, MaximumNameTextElements, nameof(familyNameReading));
            GivenNameReading = ValidateText(
                givenNameReading, MaximumNameTextElements, nameof(givenNameReading));
            HandleName = ValidateText(
                handleName, legacyHandleFallback ? MaximumNameTextElements : MaximumHandleNameTextElements,
                nameof(handleName));
            HasStoredHandleName = !legacyHandleFallback;
            ValidateBirthday(birthMonth, birthDay);
            if (!Enum.IsDefined(typeof(LovePlusBloodType), bloodType) ||
                bloodType == LovePlusBloodType.Unknown)
            {
                throw new ArgumentOutOfRangeException(nameof(bloodType));
            }
            Birthplace = LovePlusPlayerProfileCatalog.RequireBirthplace(birthplace);
            BirthMonth = birthMonth;
            BirthDay = birthDay;
            BloodType = bloodType;
            FamilyNameReadingCode = familyNameReadingCode;
            GivenNameReadingCode = givenNameReadingCode;
        }

        public string FamilyName { get; }
        public string GivenName { get; }
        public string FamilyNameReading { get; }
        public string GivenNameReading { get; }
        public int FamilyNameReadingCode { get; }
        public int GivenNameReadingCode { get; }
        public string HandleName { get; }
        public bool HasStoredHandleName { get; }
        public int BirthMonth { get; }
        public int BirthDay { get; }
        public LovePlusBloodType BloodType { get; }
        public string Birthplace { get; }
        public string DisplayName => FamilyName + " " + GivenName;

        public static LovePlusPlayerProfile CreateDefault() =>
            new LovePlusPlayerProfile(
                "Richard", "Richard", "りちゃーど", "りちゃーど", "Richard",
                1, 1, LovePlusBloodType.A, "東京都");

        internal LovePlusPlayerProfileSnapshot CaptureSnapshot() =>
            new LovePlusPlayerProfileSnapshot
            {
                family_name = FamilyName,
                given_name = GivenName,
                family_name_reading = FamilyNameReading,
                given_name_reading = GivenNameReading,
                family_name_reading_code = FamilyNameReadingCode,
                given_name_reading_code = GivenNameReadingCode,
                // A display fallback is not a recovered historical HN choice.
                handle_name = HasStoredHandleName ? HandleName : null,
                birth_month = BirthMonth,
                birth_day = BirthDay,
                blood_type = (int)BloodType,
                birthplace = Birthplace
            };

        internal static LovePlusPlayerProfile FromSnapshot(LovePlusPlayerProfileSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new FormatException("Story Mode profile is missing.");
            }
            return new LovePlusPlayerProfile(
                snapshot.family_name,
                snapshot.given_name,
                snapshot.family_name_reading,
                snapshot.given_name_reading,
                string.IsNullOrWhiteSpace(snapshot.handle_name)
                    ? snapshot.given_name
                    : snapshot.handle_name,
                snapshot.birth_month,
                snapshot.birth_day,
                snapshot.blood_type >= (int)LovePlusBloodType.A &&
                    snapshot.blood_type <= (int)LovePlusBloodType.AB
                    ? (LovePlusBloodType)snapshot.blood_type
                    : LovePlusBloodType.A,
                LovePlusPlayerProfileCatalog.IsBirthplace(snapshot.birthplace)
                    ? snapshot.birthplace
                    : "東京都",
                snapshot.family_name_reading_code,
                snapshot.given_name_reading_code,
                string.IsNullOrWhiteSpace(snapshot.handle_name));
        }

        private static string ValidateText(
            string value,
            int maximumTextElements,
            string parameter)
        {
            var trimmed = value?.Trim();
            if (string.IsNullOrWhiteSpace(trimmed) ||
                new StringInfo(trimmed).LengthInTextElements > maximumTextElements ||
                trimmed.Any(character =>
                {
                    var category = char.GetUnicodeCategory(character);
                    return char.IsControl(character) ||
                        category == UnicodeCategory.LineSeparator ||
                        category == UnicodeCategory.ParagraphSeparator;
                }))
            {
                throw new ArgumentException(
                    $"玩家资料必须为 1..{maximumTextElements} 个字符，且不能包含换行或控制字符。",
                    parameter);
            }
            return trimmed;
        }

        private static void ValidateBirthday(int month, int day)
        {
            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month));
            }
            var maximum = DateTime.DaysInMonth(2000, month);
            if (day < 1 || day > maximum)
            {
                throw new ArgumentOutOfRangeException(nameof(day));
            }
        }
    }

    public sealed class LovePlusEventState
    {
        public LovePlusEventState(
            byte type = 0,
            byte subtype = 0,
            ulong token = 0,
            int heroineIndex = -1,
            int metadataIndex = -1,
            string stableEventId = null,
            long? nativeClock = null,
            int? schedulePreviewMarker = null)
        {
            if (heroineIndex < -1 || heroineIndex >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(heroineIndex));
            }
            if (metadataIndex < -1 || metadataIndex >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(metadataIndex));
            }
            if (schedulePreviewMarker < -1 || schedulePreviewMarker > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(schedulePreviewMarker));
            }
            if (token == 0 && !string.IsNullOrEmpty(stableEventId))
            {
                throw new ArgumentException(
                    "A normal action cannot carry a stable event ID.", nameof(stableEventId));
            }
            if (token != 0 && string.IsNullOrWhiteSpace(stableEventId))
            {
                stableEventId = "token:" + token.ToString("x16");
            }

            Type = type;
            Subtype = subtype;
            Token = token;
            HeroineIndex = heroineIndex;
            MetadataIndex = metadataIndex;
            StableEventId = stableEventId;
            NativeClock = nativeClock;
            // 3b30c8's candidate+e8 is a presentation value independent of the
            // query's actual heroine. Most owners use 3e8ac8's token-bank map;
            // the appearance/cross-over owner explicitly supplies question=3.
            var tokenGirl = LovePlusFriendModeNativeRules.CommandTalkGirl(token);
            SchedulePreviewMarker = schedulePreviewMarker ??
                (tokenGirl < LovePlusProgressionState.GirlCount ? (int)tokenGirl : -1);
        }

        public byte Type { get; }
        public byte Subtype { get; }
        public ulong Token { get; }
        public int HeroineIndex { get; }
        public int MetadataIndex { get; }
        public string StableEventId { get; }
        //Event descriptor+10/+14. Independent of the later Process/Home clock;
        //missing old history remains unknown, including a known raw zero.
        public long? NativeClock { get; }
        public int SchedulePreviewMarker { get; }
        public bool IsEvent => Token != 0;

        public LovePlusEventState Copy() =>
            new LovePlusEventState(
                Type, Subtype, Token, HeroineIndex, MetadataIndex, StableEventId, NativeClock, SchedulePreviewMarker);

        public LovePlusEventState WithNativeClock(long clock) =>
            new LovePlusEventState(Type, Subtype, Token, HeroineIndex, MetadataIndex, StableEventId, clock, SchedulePreviewMarker);

        internal LovePlusEventStateSnapshot CaptureSnapshot() =>
            new LovePlusEventStateSnapshot
            {
                type = Type,
                subtype = Subtype,
                token = Token,
                heroine_index = HeroineIndex,
                metadata_index = MetadataIndex,
                stable_event_id = StableEventId,
                native_clock = NativeClock,
                schedule_preview_marker = SchedulePreviewMarker
            };

        internal static LovePlusEventState FromSnapshot(LovePlusEventStateSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return new LovePlusEventState();
            }
            if (snapshot.type < byte.MinValue || snapshot.type > byte.MaxValue ||
                snapshot.subtype < byte.MinValue || snapshot.subtype > byte.MaxValue)
            {
                throw new FormatException("EventState type or subtype is outside byte range.");
            }
            if (snapshot.schedule_preview_marker < -1 || snapshot.schedule_preview_marker > 3)
                throw new FormatException("Schedule preview marker is outside native range.");
            // Older saves retained the exact selecting owner in StableEventId,
            // but conflated its display marker with HeroineIndex. Recover that
            // owner's fixed Q without querying conditions or changing the token.
            var marker = snapshot.schedule_preview_marker;
            if (!marker.HasValue && snapshot.stable_event_id?.StartsWith(
                "friend-condition:before-heroine:", StringComparison.Ordinal) == true)
                marker = 3;
            return new LovePlusEventState(
                checked((byte)snapshot.type),
                checked((byte)snapshot.subtype),
                snapshot.token,
                snapshot.heroine_index,
                snapshot.metadata_index,
                snapshot.stable_event_id,
                snapshot.native_clock,
                marker);
        }
    }

    public sealed class LovePlusScheduleAction
    {
        public LovePlusScheduleAction(byte category, ushort variant = 0, ushort extra = 0)
        {
            Category = category;
            Variant = variant;
            Extra = extra;
        }

        public byte Category { get; }
        public ushort Variant { get; }
        public ushort Extra { get; }

        public LovePlusScheduleAction Copy() =>
            new LovePlusScheduleAction(Category, Variant, Extra);

        internal LovePlusScheduleActionSnapshot CaptureSnapshot() =>
            new LovePlusScheduleActionSnapshot
            {
                category = Category,
                variant = Variant,
                extra = Extra
            };

        internal static LovePlusScheduleAction FromSnapshot(
            LovePlusScheduleActionSnapshot snapshot)
        {
            if (snapshot == null || snapshot.category < byte.MinValue ||
                snapshot.category > byte.MaxValue || snapshot.variant < ushort.MinValue ||
                snapshot.variant > ushort.MaxValue || snapshot.extra < ushort.MinValue ||
                snapshot.extra > ushort.MaxValue)
            {
                throw new FormatException("Schedule action snapshot is invalid.");
            }
            return new LovePlusScheduleAction(
                checked((byte)snapshot.category),
                checked((ushort)snapshot.variant),
                checked((ushort)snapshot.extra));
        }
    }

    public sealed class LovePlusScheduleCandidate
    {
        public LovePlusScheduleCandidate(
            LovePlusScheduleCandidateSource source,
            LovePlusScheduleAction action,
            LovePlusEventState eventState = null)
        {
            if (!Enum.IsDefined(typeof(LovePlusScheduleCandidateSource), source))
            {
                throw new ArgumentOutOfRangeException(nameof(source));
            }
            Source = source;
            Action = action?.Copy() ?? throw new ArgumentNullException(nameof(action));
            EventState = (eventState ?? new LovePlusEventState()).Copy();
            if (source != LovePlusScheduleCandidateSource.Normal && !EventState.IsEvent &&
                source != LovePlusScheduleCandidateSource.ForcedSpecial)
            {
                throw new ArgumentException("An event candidate must carry a non-zero token.");
            }
        }

        public LovePlusScheduleCandidateSource Source { get; }
        public LovePlusScheduleAction Action { get; }
        public LovePlusEventState EventState { get; }

        public LovePlusScheduleCandidate Copy() =>
            new LovePlusScheduleCandidate(Source, Action, EventState);

        internal LovePlusScheduleCandidateSnapshot CaptureSnapshot() =>
            new LovePlusScheduleCandidateSnapshot
            {
                source = checked((int)Source),
                action = Action.CaptureSnapshot(),
                event_state = EventState.CaptureSnapshot()
            };

        internal static LovePlusScheduleCandidate FromSnapshot(
            LovePlusScheduleCandidateSnapshot snapshot)
        {
            if (snapshot == null ||
                !Enum.IsDefined(typeof(LovePlusScheduleCandidateSource), snapshot.source))
            {
                throw new FormatException("Schedule candidate snapshot is invalid.");
            }
            return new LovePlusScheduleCandidate(
                (LovePlusScheduleCandidateSource)snapshot.source,
                LovePlusScheduleAction.FromSnapshot(snapshot.action),
                LovePlusEventState.FromSnapshot(snapshot.event_state));
        }
    }

    public sealed class LovePlusScheduleSlot
    {
        public const int UnresolvedGrade = 5;

        private readonly LovePlusScheduleCandidate[] candidates;

        public LovePlusScheduleSlot(
            int slot,
            IEnumerable<LovePlusScheduleCandidate> candidates)
        {
            if (slot < 0 || slot >= LovePlusCalendarState.OriginalDayPartCount)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }
            this.candidates = (candidates ?? throw new ArgumentNullException(nameof(candidates)))
                .Select(value => value?.Copy() ??
                    throw new ArgumentException("Schedule candidates cannot contain null."))
                .ToArray();
            if (this.candidates.Length == 0)
            {
                throw new ArgumentException("Every schedule slot requires at least one candidate.");
            }
            Slot = slot;
            State = LovePlusScheduleSlotState.Open;
            Grade = UnresolvedGrade;
            CommittedIndex = -1;
        }

        private LovePlusScheduleSlot(
            int slot,
            LovePlusScheduleCandidate[] candidates,
            LovePlusScheduleSlotState state,
            int committedIndex,
            int grade,
            LovePlusScheduleCandidate committedCandidate)
        {
            Slot = slot;
            this.candidates = candidates;
            State = state;
            CommittedIndex = committedIndex;
            Grade = grade;
            CommittedCandidate = committedCandidate;
        }

        public int Slot { get; }
        public IReadOnlyList<LovePlusScheduleCandidate> Candidates =>
            Array.AsReadOnly(candidates);
        public LovePlusScheduleSlotState State { get; private set; }
        public int CommittedIndex { get; private set; }
        public int Grade { get; private set; }
        public LovePlusScheduleCandidate CommittedCandidate { get; private set; }

        public void Commit(int candidateIndex)
        {
            if (State == LovePlusScheduleSlotState.Executing ||
                State == LovePlusScheduleSlotState.Completed)
            {
                throw new InvalidOperationException("An executing or completed slot cannot be changed.");
            }
            if (candidateIndex < 0 || candidateIndex >= candidates.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(candidateIndex));
            }
            CommittedIndex = candidateIndex;
            CommittedCandidate = candidates[candidateIndex].Copy();
            Grade = UnresolvedGrade;
            State = LovePlusScheduleSlotState.Committed;
        }

        internal void ResetPlanningSelection()
        {
            if (State == LovePlusScheduleSlotState.Executing ||
                State == LovePlusScheduleSlotState.Completed)
            {
                throw new InvalidOperationException("An executing or completed slot cannot reset its selection.");
            }
            CommittedIndex = -1;
            CommittedCandidate = null;
            Grade = UnresolvedGrade;
            State = LovePlusScheduleSlotState.Open;
        }

        internal void ResolveCommittedAction(LovePlusScheduleAction action)
        {
            if ((State != LovePlusScheduleSlotState.Committed &&
                 State != LovePlusScheduleSlotState.Executing) ||
                CommittedCandidate == null ||
                (CommittedCandidate.Source != LovePlusScheduleCandidateSource.Normal &&
                 CommittedCandidate.Source != LovePlusScheduleCandidateSource.ResolvedActionEvent) ||
                action == null)
            {
                throw new InvalidOperationException(
                    "Only a committed normal action can resolve its native tuple.");
            }
            CommittedCandidate = new LovePlusScheduleCandidate(
                CommittedCandidate.Source,
                action,
                CommittedCandidate.EventState);
        }

        internal void BeginExecution()
        {
            if (State != LovePlusScheduleSlotState.Committed || CommittedCandidate == null)
            {
                throw new InvalidOperationException("Only a committed schedule slot can execute.");
            }
            State = LovePlusScheduleSlotState.Executing;
        }

        internal void ResolveCommittedActionEvent(LovePlusEventState eventState)
        {
            if (State != LovePlusScheduleSlotState.Executing ||
                CommittedCandidate == null ||
                (CommittedCandidate.Source != LovePlusScheduleCandidateSource.Normal &&
                 CommittedCandidate.Source != LovePlusScheduleCandidateSource.ForcedSpecial) ||
                CommittedCandidate.EventState.IsEvent ||
                eventState == null || !eventState.IsEvent)
            {
                throw new InvalidOperationException(
                    "Only an executing unresolved action can resolve to a story event.");
            }
            CommittedCandidate = new LovePlusScheduleCandidate(
                LovePlusScheduleCandidateSource.ResolvedActionEvent,
                CommittedCandidate.Action,
                eventState);
        }

        internal void PromoteCommittedActionEvent()
        {
            if (State != LovePlusScheduleSlotState.Executing ||
                CommittedCandidate == null ||
                CommittedCandidate.Source != LovePlusScheduleCandidateSource.Normal ||
                !CommittedCandidate.EventState.IsEvent)
            {
                throw new InvalidOperationException(
                    "Only an executing normal candidate with a previewed event can be promoted.");
            }
            CommittedCandidate = new LovePlusScheduleCandidate(
                LovePlusScheduleCandidateSource.ResolvedActionEvent,
                CommittedCandidate.Action,
                CommittedCandidate.EventState);
        }

        internal void Complete(int grade)
        {
            if (State != LovePlusScheduleSlotState.Executing)
            {
                throw new InvalidOperationException("Only an executing schedule slot can complete.");
            }
            if (grade < 0 || grade > UnresolvedGrade)
            {
                throw new ArgumentOutOfRangeException(nameof(grade));
            }
            if (CommittedCandidate.EventState.IsEvent && grade != UnresolvedGrade &&
                CommittedCandidate.Source != LovePlusScheduleCandidateSource.ResolvedActionEvent)
            {
                throw new InvalidOperationException(
                    "A story event must not receive a normal-action grade.");
            }
            if (!CommittedCandidate.EventState.IsEvent &&
                CommittedCandidate.Source !=
                    LovePlusScheduleCandidateSource.ForcedSpecial &&
                grade == UnresolvedGrade)
            {
                throw new InvalidOperationException(
                    "A normal action must resolve its grade before completion.");
            }
            Grade = grade;
            State = LovePlusScheduleSlotState.Completed;
        }

        internal void AbortExecution()
        {
            if (State != LovePlusScheduleSlotState.Executing)
            {
                throw new InvalidOperationException("Only an executing schedule slot can abort.");
            }
            State = LovePlusScheduleSlotState.Committed;
        }

        internal LovePlusScheduleSlotSnapshot CaptureSnapshot() =>
            new LovePlusScheduleSlotSnapshot
            {
                slot = Slot,
                state = checked((int)State),
                committed_index = CommittedIndex,
                grade = Grade,
                candidates = candidates.Select(value => value.CaptureSnapshot()).ToArray(),
                committed_candidate = CommittedCandidate?.CaptureSnapshot()
            };

        internal static LovePlusScheduleSlot FromSnapshot(LovePlusScheduleSlotSnapshot snapshot)
        {
            if (snapshot == null || snapshot.slot < 0 ||
                snapshot.slot >= LovePlusCalendarState.OriginalDayPartCount ||
                !Enum.IsDefined(typeof(LovePlusScheduleSlotState), snapshot.state))
            {
                throw new FormatException("Schedule slot snapshot identity is invalid.");
            }
            var candidates = (snapshot.candidates ??
                Array.Empty<LovePlusScheduleCandidateSnapshot>())
                .Select(LovePlusScheduleCandidate.FromSnapshot)
                .ToArray();
            if (candidates.Length == 0)
            {
                throw new FormatException("Schedule slot snapshot has no candidates.");
            }
            var state = (LovePlusScheduleSlotState)snapshot.state;
            var committed = snapshot.committed_candidate == null
                ? null
                : LovePlusScheduleCandidate.FromSnapshot(snapshot.committed_candidate);
            if (state == LovePlusScheduleSlotState.Open)
            {
                if (snapshot.committed_index != -1 || committed != null ||
                    snapshot.grade != UnresolvedGrade)
                {
                    throw new FormatException("Open schedule slot contains committed state.");
                }
            }
            else if (snapshot.committed_index < 0 ||
                     snapshot.committed_index >= candidates.Length || committed == null)
            {
                throw new FormatException("Committed schedule slot is incomplete.");
            }
            if (snapshot.grade < 0 || snapshot.grade > UnresolvedGrade ||
                (state != LovePlusScheduleSlotState.Completed &&
                 snapshot.grade != UnresolvedGrade))
            {
                throw new FormatException("Schedule slot grade is invalid.");
            }
            if (state == LovePlusScheduleSlotState.Completed && committed.EventState.IsEvent &&
                snapshot.grade != UnresolvedGrade &&
                committed.Source != LovePlusScheduleCandidateSource.ResolvedActionEvent)
            {
                throw new FormatException("Completed story event has a normal grade.");
            }
            if (state == LovePlusScheduleSlotState.Completed && !committed.EventState.IsEvent &&
                snapshot.grade == UnresolvedGrade &&
                committed.Source != LovePlusScheduleCandidateSource.ForcedSpecial)
            {
                throw new FormatException("Completed normal action has no grade.");
            }
            return new LovePlusScheduleSlot(
                snapshot.slot,
                candidates,
                state,
                snapshot.committed_index,
                snapshot.grade,
                committed);
        }
    }

    public sealed class LovePlusDaySchedule
    {
        private readonly LovePlusScheduleSlot[] slots;

        public LovePlusDaySchedule(
            int gameDay,
            int dayKind,
            int generationRevision,
            IEnumerable<LovePlusScheduleSlot> slots)
        {
            if (gameDay < 0 || dayKind < 0 || generationRevision < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gameDay));
            }
            this.slots = (slots ?? throw new ArgumentNullException(nameof(slots))).ToArray();
            ValidateSlots(this.slots);
            GameDay = gameDay;
            DayKind = dayKind;
            GenerationRevision = generationRevision;
        }

        private LovePlusDaySchedule(
            int gameDay,
            int dayKind,
            int generationRevision,
            LovePlusScheduleSlot[] slots,
            bool confirmed)
        {
            GameDay = gameDay;
            DayKind = dayKind;
            GenerationRevision = generationRevision;
            this.slots = slots;
            Confirmed = confirmed;
        }

        public int GameDay { get; }
        public int DayKind { get; }
        public int GenerationRevision { get; }
        public bool Confirmed { get; private set; }
        public IReadOnlyList<LovePlusScheduleSlot> Slots => Array.AsReadOnly(slots);
        public bool IsComplete => slots.All(value =>
            value.State == LovePlusScheduleSlotState.Completed);

        public void Commit(int slot, int candidateIndex)
        {
            if (Confirmed)
            {
                throw new InvalidOperationException("A confirmed day schedule cannot be edited.");
            }
            RequireSlot(slot).Commit(candidateIndex);
        }

        public void Confirm()
        {
            if (Confirmed)
            {
                return;
            }
            if (slots.Any(value => value.State != LovePlusScheduleSlotState.Committed))
            {
                throw new InvalidOperationException(
                    "All four schedule slots must be committed before confirmation.");
            }
            Confirmed = true;
        }

        public LovePlusScheduleSlot NextExecutableSlot()
        {
            if (!Confirmed)
            {
                throw new InvalidOperationException("The day schedule has not been confirmed.");
            }
            if (slots.Any(value => value.State == LovePlusScheduleSlotState.Executing))
            {
                throw new InvalidOperationException("A schedule slot is already executing.");
            }
            return slots.FirstOrDefault(value =>
                value.State == LovePlusScheduleSlotState.Committed);
        }

        internal LovePlusDayScheduleSnapshot CaptureSnapshot() =>
            new LovePlusDayScheduleSnapshot
            {
                game_day = GameDay,
                day_kind = DayKind,
                generation_revision = GenerationRevision,
                confirmed = Confirmed,
                slots = slots.Select(value => value.CaptureSnapshot()).ToArray()
            };

        internal static LovePlusDaySchedule FromSnapshot(LovePlusDayScheduleSnapshot snapshot)
        {
            if (snapshot == null || snapshot.game_day < 0 || snapshot.day_kind < 0 ||
                snapshot.generation_revision < 0)
            {
                throw new FormatException("Day schedule snapshot metadata is invalid.");
            }
            var slots = (snapshot.slots ?? Array.Empty<LovePlusScheduleSlotSnapshot>())
                .Select(LovePlusScheduleSlot.FromSnapshot)
                .ToArray();
            ValidateSlots(slots);
            if (snapshot.confirmed && slots.Any(value =>
                    value.State == LovePlusScheduleSlotState.Open))
            {
                throw new FormatException("Confirmed day schedule contains an open slot.");
            }
            if (!snapshot.confirmed && slots.Any(value =>
                    value.State == LovePlusScheduleSlotState.Executing ||
                    value.State == LovePlusScheduleSlotState.Completed))
            {
                throw new FormatException("Unconfirmed day schedule contains execution state.");
            }
            return new LovePlusDaySchedule(
                snapshot.game_day,
                snapshot.day_kind,
                snapshot.generation_revision,
                slots,
                snapshot.confirmed);
        }

        private LovePlusScheduleSlot RequireSlot(int slot)
        {
            if (slot < 0 || slot >= slots.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(slot));
            }
            return slots[slot];
        }

        private static void ValidateSlots(IReadOnlyList<LovePlusScheduleSlot> values)
        {
            if (values == null || values.Count != LovePlusCalendarState.OriginalDayPartCount ||
                values.Where((value, index) => value == null || value.Slot != index).Any())
            {
                throw new FormatException(
                    $"A day schedule must contain exactly {LovePlusCalendarState.OriginalDayPartCount} ordered slots.");
            }
        }
    }

    public sealed class LovePlusStoryModeState
    {
        public LovePlusStoryModeState(LovePlusPlayerProfile profile = null)
        {
            Profile = profile ?? LovePlusPlayerProfile.CreateDefault();
            Phase = LovePlusStoryModePhase.NewGameSetup;
        }

        private LovePlusStoryModeState(
            LovePlusStoryModePhase phase,
            bool openingCompleted,
            LovePlusPlayerProfile profile,
            LovePlusDaySchedule currentDaySchedule,
            LovePlusNormalActionResult lastNormalResult,
            LovePlusEventState pendingFollowupEvent,
            string fault)
        {
            Phase = phase;
            OpeningCompleted = openingCompleted;
            Profile = profile;
            CurrentDaySchedule = currentDaySchedule;
            LastNormalResult = lastNormalResult;
            PendingFollowupEvent = pendingFollowupEvent;
            Fault = fault;
        }

        public LovePlusStoryModePhase Phase { get; private set; }
        public bool OpeningCompleted { get; private set; }
        public LovePlusPlayerProfile Profile { get; private set; }
        public LovePlusDaySchedule CurrentDaySchedule { get; private set; }
        public LovePlusLoverDayState LoverCurrentDay { get; private set; }
        public LovePlusLoverDiaryArchive LoverDiary { get; private set; }
        public LovePlusLoverTravelState LoverTravel { get; private set; }
        internal LovePlusNormalActionResult PendingLoverActionResult { get; private set; }
        internal void CommitLoverTravel(LovePlusLoverTravelState value) => LoverTravel = value.Copy();
        internal void CommitLoverDiary(LovePlusLoverDiaryArchive value) =>
            LoverDiary = value.Copy();
        internal void CommitLoverDay(LovePlusLoverDayState value) =>
            LoverCurrentDay = LovePlusLoverDayState.Restore(value.CaptureSnapshot());

        internal void InitializeLoverDay(DateTime date, DateTime? calendarObservedAt = null, uint elapsedDays = 0)
        {
            LoverCurrentDay = LovePlusLoverDayState.CreateImportedClock(
                date, calendarObservedAt ?? date, elapsedDays);
            LoverDiary = new LovePlusLoverDiaryArchive();
            LoverDiary.BeginCurrentDay(date);
        }
        public LovePlusNormalActionResult LastNormalResult { get; private set; }
        public LovePlusEventState PendingFollowupEvent { get; private set; }
        public string Fault { get; private set; }

        public void SetProfile(LovePlusPlayerProfile profile)
        {
            if (Phase != LovePlusStoryModePhase.NewGameSetup)
            {
                throw new InvalidOperationException("Player profile is locked after new-game setup.");
            }
            Profile = profile ?? throw new ArgumentNullException(nameof(profile));
        }

        public void BeginOpening()
        {
            RequirePhase(LovePlusStoryModePhase.NewGameSetup);
            Phase = LovePlusStoryModePhase.Opening;
        }

        public void CompleteOpening()
        {
            RequirePhase(LovePlusStoryModePhase.Opening);
            OpeningCompleted = true;
            Phase = LovePlusStoryModePhase.Planning;
        }

        public void SetSchedule(LovePlusDaySchedule schedule)
        {
            if (!OpeningCompleted ||
                (Phase != LovePlusStoryModePhase.Planning &&
                 Phase != LovePlusStoryModePhase.DayComplete))
            {
                throw new InvalidOperationException("A schedule can only be created at a day boundary.");
            }
            CurrentDaySchedule = schedule ?? throw new ArgumentNullException(nameof(schedule));
            Fault = null;
            Phase = LovePlusStoryModePhase.Planning;
        }

        public void MarkReadyToExecute()
        {
            RequirePhase(LovePlusStoryModePhase.Planning);
            if (CurrentDaySchedule == null || !CurrentDaySchedule.Confirmed)
            {
                throw new InvalidOperationException("The current day schedule is not confirmed.");
            }
            Phase = LovePlusStoryModePhase.ReadyToExecute;
        }

        public void SetPhase(LovePlusStoryModePhase phase)
        {
            if (!Enum.IsDefined(typeof(LovePlusStoryModePhase), phase))
            {
                throw new ArgumentOutOfRangeException(nameof(phase));
            }
            Phase = phase;
        }

        public void SetNormalResult(LovePlusNormalActionResult result)
        {
            LastNormalResult = result ?? throw new ArgumentNullException(nameof(result));
        }

        public void ClearNormalResult()
        {
            LastNormalResult = null;
        }

        public void SetPendingFollowupEvent(LovePlusEventState eventState)
        {
            PendingFollowupEvent = eventState?.IsEvent == true ? eventState.Copy() : null;
        }

        public void ClearPendingFollowupEvent()
        {
            PendingFollowupEvent = null;
        }

        public void CompleteDay()
        {
            if (CurrentDaySchedule == null || !CurrentDaySchedule.IsComplete)
            {
                throw new InvalidOperationException("The current day schedule is incomplete.");
            }
            Phase = LovePlusStoryModePhase.DayComplete;
        }

        public void ClearCompletedDay()
        {
            RequirePhase(LovePlusStoryModePhase.DayComplete);
            CurrentDaySchedule = null;
            LastNormalResult = null;
            PendingFollowupEvent = null;
            Phase = LovePlusStoryModePhase.Planning;
        }

        public void BeginDayBoundaryEvent(LovePlusEventState eventState)
        {
            RequirePhase(LovePlusStoryModePhase.Planning);
            if (CurrentDaySchedule != null || eventState?.IsEvent != true)
            {
                throw new InvalidOperationException(
                    "A day-boundary event requires a cleared schedule and a script token.");
            }
            PendingFollowupEvent = eventState.Copy();
            Phase = LovePlusStoryModePhase.ExecutingScenario;
        }

        public void CompleteDayBoundaryEvent()
        {
            RequirePhase(LovePlusStoryModePhase.ExecutingScenario);
            if (CurrentDaySchedule != null || PendingFollowupEvent?.IsEvent != true)
            {
                throw new InvalidOperationException(
                    "Only a pending day-boundary event can be completed here.");
            }
            PendingFollowupEvent = null;
            Phase = LovePlusStoryModePhase.Planning;
        }

        public void CompleteFriendMode()
        {
            if (PendingFollowupEvent != null)
            {
                throw new InvalidOperationException(
                    "Friend Mode can only complete after its boundary script finishes.");
            }
            CurrentDaySchedule = null;
            LastNormalResult = null;
            Fault = null;
            Phase = LovePlusStoryModePhase.FriendModeCompleted;
        }

        internal void EnterLoverHome()
        {
            if (Phase != LovePlusStoryModePhase.FriendModeCompleted && Phase != LovePlusStoryModePhase.LoverHome)
                throw new InvalidOperationException("Lover home requires the completed Friend boundary.");
            if (CurrentDaySchedule != null || PendingFollowupEvent != null || LastNormalResult != null)
                throw new InvalidOperationException("A Friend event is still pending.");
            Phase = LovePlusStoryModePhase.LoverHome;
        }

        internal void BeginLoverScriptEvent(LovePlusEventState eventState, LovePlusNormalActionResult actionResult = null)
        {
            RequirePhase(LovePlusStoryModePhase.LoverHome);
            if (eventState?.IsEvent != true) throw new ArgumentException("Lover sleep event requires a token.");
            PendingFollowupEvent = eventState.Copy();
            PendingLoverActionResult = actionResult;
            Phase = LovePlusStoryModePhase.ExecutingScenario;
        }

        internal void CompleteLoverScriptEvent()
        {
            RequirePhase(LovePlusStoryModePhase.ExecutingScenario);
            if (CurrentDaySchedule != null || PendingFollowupEvent == null)
                throw new InvalidOperationException("Missing Lover sleep boundary.");
            PendingFollowupEvent = null;
            PendingLoverActionResult = null;
            Phase = LovePlusStoryModePhase.LoverHome;
        }

        public void SetFault(string fault)
        {
            if (string.IsNullOrWhiteSpace(fault))
            {
                throw new ArgumentException("Story Mode fault text is empty.", nameof(fault));
            }
            Fault = fault;
            Phase = LovePlusStoryModePhase.Faulted;
        }

        public void RecoverToPlanning()
        {
            RequirePhase(LovePlusStoryModePhase.Faulted);
            Fault = null;
            Phase = PendingFollowupEvent != null
                ? LovePlusStoryModePhase.ExecutingScenario
                : CurrentDaySchedule?.Confirmed == true
                ? LovePlusStoryModePhase.ReadyToExecute
                : LovePlusStoryModePhase.Planning;
        }

        internal void RecoverLoverHomeFromFault()
        {
            RequirePhase(LovePlusStoryModePhase.Faulted);
            if (CurrentDaySchedule != null)
                throw new InvalidOperationException("A Friend schedule is still active.");
            Fault = null;
            PendingFollowupEvent = null;
            PendingLoverActionResult = null;
            Phase = LovePlusStoryModePhase.LoverHome;
        }

        internal LovePlusStoryModeSnapshot CaptureSnapshot() =>
            new LovePlusStoryModeSnapshot
            {
                phase = checked((int)Phase),
                opening_completed = OpeningCompleted,
                profile = Profile.CaptureSnapshot(),
                current_day_schedule = CurrentDaySchedule?.CaptureSnapshot(),
                lover_current_day = LoverCurrentDay?.CaptureSnapshot(),
                lover_diary = LoverDiary?.CaptureArchivedSnapshot(),
                lover_travel = LoverTravel?.CaptureSnapshot(),
                lover_current_diary = LoverDiary?.CaptureCurrentSnapshot(),
                lover_diary_separated = LoverDiary != null,
                last_normal_result = LastNormalResult?.CaptureSnapshot(),
                pending_lover_action_result = PendingLoverActionResult?.CaptureSnapshot(),
                pending_followup_event = PendingFollowupEvent?.CaptureSnapshot(),
                fault = Fault
            };

        internal static LovePlusStoryModeState FromSnapshot(LovePlusStoryModeSnapshot snapshot)
        {
            if (snapshot == null || snapshot.schema != LovePlusStoryModeSnapshot.Schema ||
                !Enum.IsDefined(typeof(LovePlusStoryModePhase), snapshot.phase))
            {
                throw new FormatException("Story Mode snapshot is missing or unsupported.");
            }
            var phase = (LovePlusStoryModePhase)snapshot.phase;
            var profile = LovePlusPlayerProfile.FromSnapshot(snapshot.profile);
            var schedule = snapshot.current_day_schedule == null
                ? null
                : LovePlusDaySchedule.FromSnapshot(snapshot.current_day_schedule);
            var normalResult = snapshot.last_normal_result == null
                ? null
                : LovePlusNormalActionResult.FromSnapshot(snapshot.last_normal_result);
            var pendingFollowup = snapshot.pending_followup_event == null
                ? null
                : LovePlusEventState.FromSnapshot(snapshot.pending_followup_event);
            if (pendingFollowup != null && !pendingFollowup.IsEvent)
            {
                throw new FormatException("Story Mode follow-up event has no token.");
            }
            if (!snapshot.opening_completed && phase != LovePlusStoryModePhase.NewGameSetup &&
                phase != LovePlusStoryModePhase.Opening)
            {
                throw new FormatException("Story Mode entered daily play before opening completion.");
            }
            // SleepAndBuildNextDay clears the completed schedule before a dream
            // or ending runs. BeginDayBoundaryEvent retains that root in pending.
            var executingDayBoundary = phase == LovePlusStoryModePhase.ExecutingScenario &&
                schedule == null && pendingFollowup != null && normalResult == null;
            if (phase == LovePlusStoryModePhase.LoverHome && (schedule != null || pendingFollowup != null || normalResult != null))
                throw new FormatException("Lover home cannot contain a Friend schedule or pending event.");
            if ((phase == LovePlusStoryModePhase.ReadyToExecute ||
                 phase == LovePlusStoryModePhase.ExecutingNormalAction ||
                 phase == LovePlusStoryModePhase.PresentingNormalResult ||
                 phase == LovePlusStoryModePhase.ExecutingScenario ||
                 phase == LovePlusStoryModePhase.DayComplete) && schedule == null && !executingDayBoundary)
            {
                throw new FormatException("Story Mode phase requires a current day schedule.");
            }
            if (phase == LovePlusStoryModePhase.Faulted && string.IsNullOrWhiteSpace(snapshot.fault))
            {
                throw new FormatException("Faulted Story Mode snapshot has no fault detail.");
            }
            var awaitingEstimateAfterEvent = pendingFollowup != null && schedule != null &&
                normalResult?.NeedsSettlement == true &&
                (phase == LovePlusStoryModePhase.ExecutingScenario ||
                 phase == LovePlusStoryModePhase.Faulted);
            if ((phase == LovePlusStoryModePhase.PresentingNormalResult || awaitingEstimateAfterEvent) !=
                (normalResult != null))
            {
                throw new FormatException(
                    "Story Mode normal-result payload does not match its phase.");
            }
            if (pendingFollowup != null &&
                phase != LovePlusStoryModePhase.PresentingNormalResult &&
                phase != LovePlusStoryModePhase.ExecutingScenario &&
                phase != LovePlusStoryModePhase.Faulted)
            {
                throw new FormatException(
                    "Story Mode follow-up event does not match its phase.");
            }
            var restored = new LovePlusStoryModeState(
                phase,
                snapshot.opening_completed,
                profile,
                schedule,
                normalResult,
                pendingFollowup,
                snapshot.fault)
            {
                LoverCurrentDay = LovePlusLoverDayState.Restore(snapshot.lover_current_day),
                LoverTravel = LovePlusLoverTravelState.Restore(snapshot.lover_travel),
                PendingLoverActionResult = snapshot.pending_lover_action_result == null ? null :
                    LovePlusNormalActionResult.FromSnapshot(snapshot.pending_lover_action_result),
                LoverDiary = LovePlusLoverDiaryArchive.RestoreSaved(snapshot.lover_diary,
                    snapshot.lover_current_diary, snapshot.lover_diary_separated, snapshot.lover_current_day)
            };
            if (restored.PendingLoverActionResult is LovePlusNormalActionResult estimate)
            {
                if (!LovePlusStoryModeSession.IsLoverActionBoundary(restored))
                    throw new FormatException("RTM estimate has no matching pending action.");
                var plan = restored.LoverCurrentDay.Plan;
                var action = plan.Record(plan.ActiveSlot);
                if (!LovePlusNormalActionResult.HasLoverEstimate(action.Category, action.Grade) ||
                    estimate.ActionId != $"original-{action.Category:x2}" || estimate.Grade != action.Grade ||
                    estimate.SettlementStage != 0)
                    throw new FormatException("RTM estimate does not match the settled action.");
            }
            return restored;
        }

        internal static LovePlusStoryModeState MigrateFromV1(
            LovePlusProgressionState progression)
        {
            var openingCompleted = progression?.OpeningProfile.Character >= 0;
            return new LovePlusStoryModeState(
                openingCompleted
                    ? LovePlusStoryModePhase.Planning
                    : LovePlusStoryModePhase.NewGameSetup,
                openingCompleted,
                LovePlusPlayerProfile.CreateDefault(),
                null,
                null,
                null,
                null);
        }

        private void RequirePhase(LovePlusStoryModePhase expected)
        {
            if (Phase != expected)
            {
                throw new InvalidOperationException(
                    $"Story Mode phase is {Phase}; expected {expected}.");
            }
        }
    }
}
