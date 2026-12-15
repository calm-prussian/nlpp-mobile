using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusCalendarSnapshot
    {
        public int day;
        public int day_part;
        public int day_parts_per_day;
        public int original_date_schema;
        public int original_year;
        public int original_month;
        public int original_day;
        public string original_date_seed;
        // Zero is a legacy save without this field; 1..7 encode Sunday..Saturday.
        public int friend_day_kind_plus_one;
    }

    [Serializable]
    public sealed class LovePlusRelationshipSnapshot
    {
        public const int CurrentSchema = 3;

        [JsonIgnore] public int schema = CurrentSchema;
        private bool hasSerializedSchema;
        internal bool HasAmbiguousMissingSchema { get; private set; }

        [JsonProperty("schema")]
        private int? SerializedSchema
        {
            get => schema;
            set
            {
                schema = value ?? -1;
                hasSerializedSchema = true;
            }
        }
        public uint girl_selector;
        public int friendship;
        public int tokimeki;
        [JsonIgnore] public int? tokimeki_previous;
        public int feeling;
        //Transient record+4a. Original26924c/268c48 do not serialize it.
        //Keep RAM transaction copies exact without inventing old-save history.
        [JsonIgnore] public int? feeling_previous;
        public int evaluation;
        public bool contact_unlocked;
        public int character_type = -1;
        public int[] character_type_points = Array.Empty<int>();
        [JsonIgnore] public int?[] character_type_points_previous;
        public int native_candidate_score;
        public int native_tie_break_score;
        public int mail_read_count;
        public int telephone_call_count;
        public int encounter_count;
        [JsonIgnore] public int? encounter_count_previous;
        public int character_type_change_state;
        public LovePlusNativePersonalityState native_personality;
        public byte? native_relationship_40;

        // Earliest portable records predate this discriminator. Keep the
        // existing schema0 migration reachable instead of applying today's
        // field initializer to their missing member.
        [OnDeserializing]
        private void BeforeDeserialize(StreamingContext context)
        {
            schema = 0;
            hasSerializedSchema = false;
            HasAmbiguousMissingSchema = false;
        }

        [OnDeserialized]
        private void AfterDeserialize(StreamingContext context)
        {
            // Without a discriminator, only the original six-field shape is
            // unambiguous. Later non-default fields cannot establish whether
            // feeling is an old delta or an absolute value, and schema0 would
            // discard some of those known fields during construction.
            HasAmbiguousMissingSchema = !hasSerializedSchema && (character_type != -1 ||
                character_type_points != null && character_type_points.Length != 0 ||
                native_candidate_score != 0 || native_tie_break_score != 0 ||
                mail_read_count != 0 || telephone_call_count != 0 || encounter_count != 0 ||
                character_type_change_state != 0 || native_personality != null || native_relationship_40 != null);
        }
    }

    [Serializable]
    public sealed class LovePlusProgressionSnapshot
    {
        public const int CurrentSchema = 3;

        public int schema = CurrentSchema;
        public LovePlusCalendarSnapshot calendar;
        public LovePlusOpeningProfileSnapshot opening_profile;
        public LovePlusRelationshipSnapshot[] relationships =
            Array.Empty<LovePlusRelationshipSnapshot>();
        public string[] completed_event_ids = Array.Empty<string>();
        public LovePlusFriendModeSnapshot friend_mode;
        public LovePlusLoverModeSnapshot lover_mode;
        public LovePlusPlayerActiveSnapshot player_active;
        public LovePlusLoginDayCounterSnapshot login_day_counter;
        public string profile_confession_date;
        //Original Profile+38 is also present before a confession. Null in an
        //old save is unknown; it must not silently acquire a constructor date.
        public string profile_native_date;
        public uint? profile_girl;
        public LovePlusFriendScheduleHistorySnapshot friend_schedule_history;
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)]
        public LovePlusGameJournal[] casual_games;

        internal LovePlusProgressionSnapshot WithoutGames()
        {
            var copy = (LovePlusProgressionSnapshot)MemberwiseClone();
            copy.casual_games = null;
            return copy;
        }
        public LovePlusRetrospectSnapshot retrospect;
    }

    [Serializable]
    public sealed class LovePlusOpeningProfileSnapshot
    {
        public int room_style = -1;
        [Newtonsoft.Json.JsonProperty(NullValueHandling = Newtonsoft.Json.NullValueHandling.Ignore)]
        public uint? raw_room_style;
        public int first_person_style = -1;
        public int character = -1;
        public int initial_season;
    }

    /// <summary>
    /// Minimal Android-host state selected by the original p000 control flow.
    /// Values preserve the constants passed by the script; -1 means that the
    /// corresponding opening choice has not been made yet.
    /// </summary>
    public sealed class LovePlusOpeningProfileState
    {
        public int RoomStyle { get; private set; } = -1;
        public uint? NativeRoomStyle { get; private set; }
        public int FirstPersonStyle { get; private set; } = -1;
        public int Character { get; private set; } = -1;
        public int InitialSeason { get; private set; }

        public void SetInitialSeason(int value)
        {
            if (value < 0 || value > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            InitialSeason = value;
        }

        public void SetRoomStyle(uint value)
        {
            if (value > 2)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            SetNativeRoomStyle(value);
        }

        public void SetNativeRoomStyle(uint value)
        {
            NativeRoomStyle = value;
            RoomStyle = value <= 2 ? (int)value : -1;
        }

        public ScenarioCommandResult WriteNativeRoomStyle(NativeCommandContext command, byte replay, Action<int> present = null)
        {
            var count = (uint)command.Arguments.Count;
            if (count != 0 && replay == 0)
            {
                SetNativeRoomStyle(command.RequireLastArgument());
                present?.Invoke(RoomStyle);
            }
            return ScenarioCommandResult.Completed(count);
        }

        public static uint SelectOpeningCharacter(ScenarioGameState state, LovePlusLoverModeState relationship)
        {
            if (relationship != null && (relationship.NativeMode == 2 || relationship.NativeMode == 3) &&
                relationship.GirlId != -1)
                return unchecked((uint)relationship.GirlId);
            return state.NextRandom(3);
        }

        public void SetFirstPersonStyle(uint value)
        {
            if (value > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            FirstPersonStyle = checked((int)value);
        }

        public void SetCharacter(int value)
        {
            if (value < 0 || value >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            Character = value;
        }

        internal LovePlusOpeningProfileSnapshot CaptureSnapshot() =>
            new LovePlusOpeningProfileSnapshot
            {
                room_style = RoomStyle,
                raw_room_style = RoomStyle == -1 ? NativeRoomStyle : null,
                first_person_style = FirstPersonStyle,
                character = Character,
                initial_season = InitialSeason
            };

        internal static LovePlusOpeningProfileState FromSnapshot(
            LovePlusOpeningProfileSnapshot snapshot)
        {
            var result = new LovePlusOpeningProfileState();
            if (snapshot == null)
            {
                return result;
            }
            if (snapshot.room_style < -1 || snapshot.room_style > 2 ||
                snapshot.first_person_style < -1 || snapshot.first_person_style > 1 ||
                snapshot.character < -1 ||
                snapshot.character >= LovePlusProgressionState.GirlCount ||
                snapshot.initial_season < 0 || snapshot.initial_season > 3)
            {
                throw new FormatException("Opening profile snapshot contains an invalid selection.");
            }
            if (snapshot.raw_room_style.HasValue)
            {
                if (snapshot.room_style != -1 || snapshot.raw_room_style.Value <= 2)
                    throw new FormatException("Opening profile contains conflicting room styles.");
                result.SetNativeRoomStyle(snapshot.raw_room_style.Value);
            }
            else if (snapshot.room_style >= 0) result.SetRoomStyle((uint)snapshot.room_style);
            result.FirstPersonStyle = snapshot.first_person_style;
            result.Character = snapshot.character;
            result.InitialSeason = snapshot.initial_season;
            return result;
        }
    }

    public sealed class LovePlusOriginalCalendarDate
    {
        public const int SnapshotSchema = 1;

        public LovePlusOriginalCalendarDate(
            int year,
            int month,
            int day,
            string seedId)
        {
            if (year < DateTime.MinValue.Year || year > DateTime.MaxValue.Year)
            {
                throw new ArgumentOutOfRangeException(nameof(year));
            }
            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month));
            }
            if (day < 1 || day > DateTime.DaysInMonth(year, month))
            {
                throw new ArgumentOutOfRangeException(nameof(day));
            }
            if (string.IsNullOrWhiteSpace(seedId))
            {
                throw new ArgumentException("Original calendar seed ID is empty.", nameof(seedId));
            }

            Year = year;
            Month = month;
            Day = day;
            SeedId = seedId;
        }

        public int Year { get; }
        public int Month { get; }
        public int Day { get; }
        public string SeedId { get; }
        public int SeasonIndex => LovePlusOriginalCalendarDateSeed.SeasonIndexForMonth(Month);

        public LovePlusOriginalCalendarDate AddDays(int days)
        {
            var date = new DateTime(Year, Month, Day).AddDays(days);
            return new LovePlusOriginalCalendarDate(
                date.Year,
                date.Month,
                date.Day,
                SeedId);
        }

        public bool HasSameDate(LovePlusOriginalCalendarDate other) =>
            other != null &&
            Year == other.Year &&
            Month == other.Month &&
            Day == other.Day;
    }

    /// <summary>
    /// Original Friend Mode calendar anchor. code.bin's calendar source falls
    /// back to the device RTC, and p000 selects its opening branch with getSeason;
    /// therefore a new save captures the device-local date once and advances that
    /// date with the accelerated Friend Mode day loop.
    /// </summary>
    public static class LovePlusOriginalCalendarDateSeed
    {
        public const string Id = "original-device-local-calendar-v1";
        public const bool IsVerified = true;
        private const string DeviceLocalIdPrefix = Id + ":";
        private const string LegacyId = "provisional-friend-mode-2012-04-01-v1";
        private const string LegacySeasonalIdPrefix =
            "provisional-friend-mode-initial-season-";
        public const int Year = 2012;
        public const int Month = 4;
        public const int Day = 1;

        public static LovePlusOriginalCalendarDate ForDeviceLocalDate(
            DateTime localDate,
            int gameDay = 0)
        {
            if (gameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gameDay));
            }

            var startDate = localDate.Date;
            var date = startDate.AddDays(gameDay);
            return new LovePlusOriginalCalendarDate(
                date.Year,
                date.Month,
                date.Day,
                DeviceLocalIdPrefix + startDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }

        public static LovePlusOriginalCalendarDate ForDeviceLocalToday(int gameDay = 0)
        {
            var today = DateTime.Now.Date;
            return ForDeviceLocalDate(today.AddDays(-gameDay), gameDay);
        }

        public static int SeasonIndexForMonth(int month)
        {
            if (month < 1 || month > 12)
            {
                throw new ArgumentOutOfRangeException(nameof(month));
            }
            if (month <= 2 || month == 12)
            {
                return 3;
            }
            return (month - 3) / 3;
        }

        public static LovePlusOriginalCalendarDate ForGameDay(int gameDay)
        {
            if (gameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gameDay));
            }
            return new LovePlusOriginalCalendarDate(Year, Month, Day, LegacyId)
                .AddDays(gameDay);
        }

        public static LovePlusOriginalCalendarDate ForInitialSeason(
            int initialSeason,
            int gameDay)
        {
            if (initialSeason < 0 || initialSeason > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(initialSeason));
            }
            if (gameDay < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gameDay));
            }

            var date = new DateTime(Year, Month, Day)
                .AddMonths(initialSeason * 3)
                .AddDays(gameDay);
            var seedId = initialSeason == 0
                ? LegacyId
                : LegacySeasonalIdPrefix + initialSeason;
            return new LovePlusOriginalCalendarDate(
                date.Year,
                date.Month,
                date.Day,
                seedId);
        }

        public static bool TryInitialSeason(string seedId, out int initialSeason)
        {
            if (string.Equals(seedId, LegacyId, StringComparison.Ordinal))
            {
                initialSeason = 0;
                return true;
            }
            if (seedId != null &&
                seedId.StartsWith(LegacySeasonalIdPrefix, StringComparison.Ordinal) &&
                int.TryParse(
                    seedId.Substring(LegacySeasonalIdPrefix.Length),
                    out initialSeason) &&
                initialSeason >= 1 &&
                initialSeason <= 3)
            {
                return true;
            }
            initialSeason = 0;
            return false;
        }

        public static bool TryDeviceLocalStartDate(string seedId, out DateTime startDate)
        {
            startDate = default;
            return seedId != null &&
                seedId.StartsWith(DeviceLocalIdPrefix, StringComparison.Ordinal) &&
                DateTime.TryParseExact(
                    seedId.Substring(DeviceLocalIdPrefix.Length),
                    "yyyyMMdd",
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out startDate);
        }
    }

    public sealed class LovePlusCalendarState
    {
        public const int OriginalDayPartCount = 4;

        public LovePlusCalendarState(
            int day = 0,
            int dayPart = 0,
            int dayPartsPerDay = 4,
            LovePlusOriginalCalendarDate originalDate = null,
            int friendDayKind = -1)
        {
            if (day < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(day));
            }
            if (dayPartsPerDay <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(dayPartsPerDay));
            }
            if (dayPart < 0 || dayPart >= dayPartsPerDay)
            {
                throw new ArgumentOutOfRangeException(nameof(dayPart));
            }

            Day = day;
            if (friendDayKind < -1 || friendDayKind > 6)
                throw new ArgumentOutOfRangeException(nameof(friendDayKind));
            // 495230 initializes Monday. Legacy saves did not preserve the
            // logical weekday, so recover the ordinary Monday-based cycle.
            FriendDayKind = friendDayKind < 0 ? (day % 7 + 1) % 7 : friendDayKind;
            DayPart = dayPart;
            DayPartsPerDay = dayPartsPerDay;
            OriginalDate = originalDate ??
                LovePlusOriginalCalendarDateSeed.ForDeviceLocalToday(day);
        }

        public int Day { get; private set; }
        public int FriendDayKind { get; private set; }
        public int DayPart { get; private set; }
        public int DayPartsPerDay { get; }
        public LovePlusOriginalCalendarDate OriginalDate { get; private set; }

        public void AdvanceDayPart()
        {
            if (DayPart + 1 < DayPartsPerDay)
            {
                DayPart++;
                return;
            }

            Day = checked(Day + 1);
            FriendDayKind = (FriendDayKind + 1) % 7;
            DayPart = 0;
            OriginalDate = OriginalDate.AddDays(1);
        }

        public void AdvanceDay(int? friendDayKind = null)
        {
            if (friendDayKind.HasValue && (friendDayKind.Value < 0 || friendDayKind.Value > 6))
                throw new ArgumentOutOfRangeException(nameof(friendDayKind));
            Day = checked(Day + 1);
            FriendDayKind = friendDayKind ?? (FriendDayKind + 1) % 7;
            DayPart = 0;
            OriginalDate = OriginalDate.AddDays(1);
        }

        public void SetDebugCalendar(
            int day,
            int dayPart,
            LovePlusOriginalCalendarDate originalDate,
            int friendDayKind)
        {
            if (day < 0) throw new ArgumentOutOfRangeException(nameof(day));
            if (dayPart < 0 || dayPart >= DayPartsPerDay) throw new ArgumentOutOfRangeException(nameof(dayPart));
            if (friendDayKind < 0 || friendDayKind > 6) throw new ArgumentOutOfRangeException(nameof(friendDayKind));
            OriginalDate = originalDate ?? throw new ArgumentNullException(nameof(originalDate));
            Day = day;
            DayPart = dayPart;
            FriendDayKind = friendDayKind;
        }

        internal LovePlusCalendarSnapshot CaptureSnapshot()
        {
            return new LovePlusCalendarSnapshot
            {
                day = Day,
                day_part = DayPart,
                day_parts_per_day = DayPartsPerDay,
                original_date_schema = LovePlusOriginalCalendarDate.SnapshotSchema,
                original_year = OriginalDate.Year,
                original_month = OriginalDate.Month,
                original_day = OriginalDate.Day,
                original_date_seed = OriginalDate.SeedId,
                friend_day_kind_plus_one = FriendDayKind + 1
            };
        }

        internal static LovePlusCalendarState FromSnapshot(LovePlusCalendarSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new FormatException("Progression snapshot has no calendar.");
            }

            LovePlusOriginalCalendarDate originalDate;
            switch (snapshot.original_date_schema)
            {
                case 0:
                    originalDate = LovePlusOriginalCalendarDateSeed.ForGameDay(snapshot.day);
                    break;
                case LovePlusOriginalCalendarDate.SnapshotSchema:
                    try
                    {
                        originalDate = new LovePlusOriginalCalendarDate(
                            snapshot.original_year,
                            snapshot.original_month,
                            snapshot.original_day,
                            snapshot.original_date_seed);
                    }
                    catch (ArgumentException exception)
                    {
                        throw new FormatException(
                            "Progression snapshot contains an invalid original calendar date.",
                            exception);
                    }
                    break;
                default:
                    throw new FormatException(
                        $"Unsupported original calendar schema {snapshot.original_date_schema}.");
            }

            if (LovePlusOriginalCalendarDateSeed.TryInitialSeason(
                    originalDate.SeedId,
                    out var initialSeason) &&
                !originalDate.HasSameDate(
                    LovePlusOriginalCalendarDateSeed.ForInitialSeason(
                        initialSeason,
                        snapshot.day)))
            {
                throw new FormatException(
                    "Progression snapshot original date does not match its game day and seed.");
            }
            var isDeviceLocalSeed = originalDate.SeedId.StartsWith(
                LovePlusOriginalCalendarDateSeed.Id + ":",
                StringComparison.Ordinal);
            if (isDeviceLocalSeed &&
                (!LovePlusOriginalCalendarDateSeed.TryDeviceLocalStartDate(
                     originalDate.SeedId,
                     out var localStartDate) ||
                 !originalDate.HasSameDate(
                     LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(
                         localStartDate,
                         snapshot.day))))
            {
                throw new FormatException(
                    "Progression snapshot device-local date does not match its game day and seed.");
            }

            return new LovePlusCalendarState(
                snapshot.day,
                snapshot.day_part,
                snapshot.day_parts_per_day,
                originalDate,
                snapshot.friend_day_kind_plus_one - 1);
        }
    }

    public sealed class LovePlusRelationshipState
    {
        internal LovePlusRelationshipState(
            uint girlSelector,
            int friendship = 0,
            int tokimeki = 0,
            int feeling = LovePlusFriendModeNativeContract.InitialGirlFeeling,
            int evaluation = 0,
            bool contactUnlocked = false,
            int characterType = -1,
            int[] characterTypePoints = null,
            int nativeCandidateScore = 0,
            int nativeTieBreakScore = 0,
            int mailReadCount = 0,
            int telephoneCallCount = 0,
            int encounterCount = 0,
            int characterTypeChangeState = 0,
            LovePlusNativePersonalityState nativePersonality = null, bool initializePersonality = true, byte? nativeRelationship40 = null,
            int? previousFeeling = null, int? previousTokimeki = null,
            int? previousEncounterCount = null, int?[] previousCharacterTypePoints = null)
        {
            if (characterType < -1 || characterType > 3 ||
                mailReadCount < 0 || telephoneCallCount < 0 ||
                encounterCount < 0 ||
                encounterCount > LovePlusFriendModeNativeRules.MaximumEncounterCount ||
                characterTypeChangeState < 0 || characterTypeChangeState > 7 ||
                previousFeeling < short.MinValue || previousFeeling > short.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(characterType));
            }
            var restoredTypePoints = characterTypePoints ?? new int[4];
            if (restoredTypePoints.Length != 4 || restoredTypePoints.Any(value =>
                    value < 0 || value > LovePlusFriendModeNativeRules.MaximumCharacterTypePoint))
            {
                throw new ArgumentException(
                    "Friend Mode character type points require four non-negative entries.",
                    nameof(characterTypePoints));
            }
            GirlSelector = girlSelector;
            Friendship = friendship;
            Tokimeki = tokimeki;
            PreviousTokimeki = previousTokimeki ?? (initializePersonality ? (int?)0 : null);
            Feeling = feeling;
            PreviousFeeling = previousFeeling ?? (initializePersonality ? (int?)LovePlusFriendModeNativeContract.InitialGirlFeeling : null);
            Evaluation = evaluation;
            ContactUnlocked = contactUnlocked;
            CharacterType = characterType < 0
                ? LovePlusFriendModeNativeRules.NaturalCharacterType(girlSelector)
                : characterType;
            CharacterTypePoints = (int[])restoredTypePoints.Clone();
            if (previousCharacterTypePoints != null && previousCharacterTypePoints.Length != 4)
                throw new FormatException("Friend point history requires four entries.");
            PreviousCharacterTypePoints = previousCharacterTypePoints != null
                ? (int?[])previousCharacterTypePoints.Clone() : initializePersonality ? new int?[] { 0, 0, 0, 0 } : new int?[4];
            NativeCandidateScore = nativeCandidateScore;
            NativeTieBreakScore = nativeTieBreakScore;
            MailReadCount = mailReadCount;
            TelephoneCallCount = telephoneCallCount;
            EncounterCount = encounterCount;
            PreviousEncounterCount = previousEncounterCount ?? (initializePersonality ? (int?)0 : null);
            CharacterTypeChangeState = characterTypeChangeState;
            NativeRelationship40 = nativeRelationship40 ?? (initializePersonality ? (byte?)0 : null); //26bb08/record+40.
            NativePersonality = nativePersonality?.Copy() ?? (initializePersonality ? LovePlusNativePersonalityState.CreateFriend(girlSelector) : null);
        }

        public uint GirlSelector { get; }
        public int Friendship { get; private set; }
        public int Tokimeki { get; private set; }
        public int? PreviousTokimeki { get; private set; }
        public int? PreviousEncounterCount { get; private set; }
        public int?[] PreviousCharacterTypePoints { get; }
        public int Feeling { get; private set; }
        public int? PreviousFeeling { get; private set; }
        public int Evaluation { get; private set; }
        public bool ContactUnlocked { get; private set; }
        public int CharacterType { get; private set; }
        public int[] CharacterTypePoints { get; }
        public int NativeCandidateScore { get; private set; }
        public int NativeTieBreakScore { get; private set; }
        public int MailReadCount { get; private set; }
        public int TelephoneCallCount { get; private set; }
        public int EncounterCount { get; private set; }
        public int CharacterTypeChangeState { get; private set; }
        public LovePlusNativePersonalityState NativePersonality { get; private set; }
        public byte? NativeRelationship40 { get; private set; }

        public void AddFriendship(int delta) => Friendship = checked(Friendship + delta);
        public void AddTokimeki(int delta)
        {
            Tokimeki = checked(Tokimeki + delta);
            NativeCandidateScore = checked(NativeCandidateScore + delta);
        }
        public void SetTokimeki(int value)
        {
            PreviousTokimeki = Tokimeki;
            Tokimeki = value;
            NativeCandidateScore = value;
        }
        public void SetFriendship(int value) => Friendship = value;
        public void AddFeeling(int delta)
        {
            var next = LovePlusFriendModeNativeRules.ApplyGirlFeelingDelta(Feeling, delta);
            PreviousFeeling = Feeling;
            Feeling = next;
        }

        public void SetFeelingDebug(int value)
        {
            var clamped = Math.Max(0, Math.Min(LovePlusFriendModeNativeContract.MaximumGirlFeeling, value));
            PreviousFeeling = Feeling;
            Feeling = clamped;
        }

        internal LovePlusNativePersonalityState PrepareParameterAxes(LovePlusRelationshipState other, bool personalityWritten = false)
        {
            if (other == null || other.GirlSelector != GirlSelector)
                throw new InvalidOperationException("Parameter transaction changed its Friend identity.");
            if (other.Feeling < short.MinValue || other.Feeling > short.MaxValue ||
                other.PreviousFeeling < short.MinValue || other.PreviousFeeling > short.MaxValue)
                throw new FormatException("Parameter transaction has invalid Friend feeling scalars.");
            return personalityWritten ? other.NativePersonality?.Copy() :
                LovePlusRelationshipParameterCommands.CopyParameterAxes(NativePersonality, other.NativePersonality);
        }
        internal void CommitParameterFieldsFrom(LovePlusRelationshipState other, bool personalityWritten = false)
        {
            var preparedAxes = PrepareParameterAxes(other, personalityWritten);
            Feeling = other.Feeling;
            PreviousFeeling = other.PreviousFeeling;
            NativePersonality = preparedAxes;
        }
        public void AddEvaluation(int delta) => Evaluation = checked(Evaluation + delta);
        public void UnlockContact() => ContactUnlocked = true;
        public void SetCharacterType(int value)
        {
            if (value < 0 || value > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            CharacterType = value;
            NativePersonality?.SetObservedType(value);
        }
        internal void SynchronizeNativeCharacterType()
        {
            if (NativePersonality == null) throw new InvalidOperationException("Friend personality owner is unavailable.");
            CharacterType = NativePersonality.kind;
        }

        internal void CommitFriendStateFieldsFrom(LovePlusRelationshipState other, LovePlusFriendStateCommands.Changes fields)
        {
            if (other == null || other.GirlSelector != GirlSelector) throw new InvalidOperationException("Friend owner changed.");
            if ((fields & LovePlusFriendStateCommands.Changes.Affection) != 0)
            { Tokimeki = other.Tokimeki; PreviousTokimeki = other.PreviousTokimeki; NativeCandidateScore = other.NativeCandidateScore; }
            if ((fields & LovePlusFriendStateCommands.Changes.Encounter) != 0)
            { EncounterCount = other.EncounterCount; PreviousEncounterCount = other.PreviousEncounterCount; }
            for (var axis = 0; axis < 4; axis++)
                if (((int)fields & (4 << axis)) != 0)
                { CharacterTypePoints[axis] = other.CharacterTypePoints[axis]; PreviousCharacterTypePoints[axis] = other.PreviousCharacterTypePoints[axis]; }
            if ((fields & LovePlusFriendStateCommands.Changes.Personality) != 0)
            { NativePersonality = other.NativePersonality?.Copy(); CharacterType = other.CharacterType; }
            if ((fields & LovePlusFriendStateCommands.Changes.Phase) != 0) CharacterTypeChangeState = other.CharacterTypeChangeState;
        }
        public void AddCharacterTypePoint(int selector, int delta)
        {
            if (selector < 0 || selector >= CharacterTypePoints.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(selector));
            }
            PreviousCharacterTypePoints[selector] = CharacterTypePoints[selector];
            CharacterTypePoints[selector] = Math.Max(0, Math.Min(
                LovePlusFriendModeNativeRules.MaximumCharacterTypePoint,
                checked(CharacterTypePoints[selector] + delta)));
        }
        public void SetEncounterCount(int value)
        {
            if (value < 0 || value > LovePlusFriendModeNativeRules.MaximumEncounterCount)
                throw new ArgumentOutOfRangeException(nameof(value));
            PreviousEncounterCount = EncounterCount;
            EncounterCount = value;
        }
        public void SetCharacterTypeChangeState(int value)
        {
            if (value < 0 || value > 7) throw new ArgumentOutOfRangeException(nameof(value));
            CharacterTypeChangeState = value;
        }
        public void SetNativeCandidateScores(int primary, int tieBreak)
        {
            Tokimeki = primary;
            NativeCandidateScore = primary;
            NativeTieBreakScore = tieBreak;
        }
        public void AddNativeTieBreakScore(int delta)
        {
            NativeTieBreakScore = unchecked((short)(
                NativeTieBreakScore + unchecked((short)delta)));
        }
        public void RecordMailRead() => MailReadCount = checked(MailReadCount + 1);
        public void RecordTelephoneCall() =>
            TelephoneCallCount = checked(TelephoneCallCount + 1);

        internal LovePlusRelationshipSnapshot CaptureSnapshot()
        {
            return new LovePlusRelationshipSnapshot
            {
                girl_selector = GirlSelector,
                friendship = Friendship,
                tokimeki = Tokimeki,
                tokimeki_previous = PreviousTokimeki,
                feeling = Feeling,
                feeling_previous = PreviousFeeling,
                evaluation = Evaluation,
                contact_unlocked = ContactUnlocked,
                character_type = CharacterType,
                character_type_points = (int[])CharacterTypePoints.Clone(),
                character_type_points_previous = (int?[])PreviousCharacterTypePoints.Clone(),
                native_candidate_score = NativeCandidateScore,
                native_tie_break_score = NativeTieBreakScore,
                mail_read_count = MailReadCount,
                telephone_call_count = TelephoneCallCount,
                encounter_count = EncounterCount,
                encounter_count_previous = PreviousEncounterCount,
                character_type_change_state = CharacterTypeChangeState,
                native_personality = NativePersonality?.Copy(), native_relationship_40 = NativeRelationship40
            };
        }
    }

    public sealed class LovePlusProgressionState
    {
        public const int GirlCount = 3;

        private readonly Dictionary<uint, LovePlusRelationshipState> relationships =
            new Dictionary<uint, LovePlusRelationshipState>();
        private readonly HashSet<string> completedEventIds =
            new HashSet<string>(StringComparer.Ordinal);

        public LovePlusProgressionState(
            int day = 0,
            int dayPart = 0,
            int dayPartsPerDay = 4,
            LovePlusOriginalCalendarDate originalDate = null,
            DateTime? observedDate = null,
            int friendDayKind = -1)
        {
            Calendar = new LovePlusCalendarState(
                day,
                dayPart,
                dayPartsPerDay,
                originalDate,
                friendDayKind);
            OpeningProfile = new LovePlusOpeningProfileState();
            FriendMode = new LovePlusFriendModeState();
            LoverMode = new LovePlusLoverModeState();
            PlayerActive = LovePlusPlayerActiveState.CreateNew();
            LoginDayCounter = LovePlusLoginDayCounterState.CreateNewSave(observedDate ?? DateTime.Now);
            ProfileGirl = uint.MaxValue; //actual3e3fd8 Profile+34 constructor, distinct from Relationship.
            //750290/75b50c initializes DAT8aabf8 before3e3fd8 copies it.
            ProfileNativeDate = new DateTime(1900, 1, 1);
            for (uint selector = 0; selector < GirlCount; selector++)
            {
                relationships.Add(selector, new LovePlusRelationshipState(selector));
            }
        }

        private LovePlusProgressionState(
            LovePlusCalendarState calendar,
            LovePlusOpeningProfileState openingProfile,
            LovePlusFriendModeState friendMode,
            LovePlusLoverModeState loverMode,
            LovePlusLoginDayCounterState loginDayCounter,
            DateTime? profileConfessionDate,
            IEnumerable<LovePlusRelationshipState> restoredRelationships,
            IEnumerable<string> restoredCompletedEvents)
        {
            Calendar = calendar ?? throw new ArgumentNullException(nameof(calendar));
            OpeningProfile = openingProfile ?? throw new ArgumentNullException(nameof(openingProfile));
            FriendMode = friendMode ?? throw new ArgumentNullException(nameof(friendMode));
            LoverMode = loverMode ?? throw new ArgumentNullException(nameof(loverMode));
            LoginDayCounter = loginDayCounter ?? throw new ArgumentNullException(nameof(loginDayCounter));
            ProfileConfessionDate = profileConfessionDate;
            foreach (var relationship in restoredRelationships)
            {
                if (relationship == null || relationships.ContainsKey(relationship.GirlSelector))
                {
                    throw new FormatException("Progression snapshot repeats or omits a relationship entry.");
                }
                relationships.Add(relationship.GirlSelector, relationship);
            }
            if (relationships.Count != GirlCount ||
                Enumerable.Range(0, GirlCount).Any(value => !relationships.ContainsKey((uint)value)))
            {
                throw new FormatException($"Progression snapshot must contain girl selectors 0..{GirlCount - 1}.");
            }

            foreach (var eventId in restoredCompletedEvents)
            {
                ValidateEventId(eventId);
                if (!completedEventIds.Add(eventId))
                {
                    throw new FormatException($"Progression snapshot repeats completed event {eventId}.");
                }
            }
        }

        private LovePlusRetrospectSnapshot retrospect;
        public LovePlusRetrospectSnapshot Retrospect
        {
            get => retrospect;
            internal set
            {
                retrospect = value;
                if (value != null && !value.active)
                    LoverMode.RestoreNormalModeFromReplay();
                else if (value != null && value.active)
                    LoverMode.EnterReplayMode();
                LoverMode.SetNormalBankDuringReplay(value != null && !value.active);
            }
        }
        public bool IsRetrospectActive => Retrospect?.active == true;
        public LovePlusCalendarState Calendar { get; }
        private LovePlusGameJournal[] journals = new LovePlusGameJournal[3];

        public LovePlusGameJournal GameJournal(int girl)
        {
            if ((uint)girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            return journals[girl] ??= new LovePlusGameJournal();
        }

        public LovePlusFriendScheduleHistoryState FriendScheduleHistory { get; private set; } =
            LovePlusFriendScheduleHistoryState.CreateNew();
        public LovePlusOpeningProfileState OpeningProfile { get; }
        public LovePlusFriendModeState FriendMode { get; private set; }
        public LovePlusLoverModeState LoverMode { get; private set; }
        internal void CommitLoverClockState(LovePlusLoverModeState value, LovePlusFriendModeState dailyShared = null)
        {
            var lover = LovePlusLoverModeState.FromSnapshot(value.CaptureSnapshot());
            var friend = dailyShared == null ? null : LovePlusFriendModeState.FromSnapshot(dailyShared.CaptureSnapshot());
            LoverMode = lover;
            if (Retrospect != null && !IsRetrospectActive)
                LoverMode.RestoreNormalModeFromReplay();
            else if (IsRetrospectActive)
                LoverMode.EnterReplayMode();
            LoverMode.SetNormalBankDuringReplay(Retrospect != null && !IsRetrospectActive);
            if (friend != null) FriendMode = friend;
        }

        internal LovePlusProgressionState CopyWithGalleryLover(LovePlusLoverModeState galleryLover)
        {
            var copy = FromSnapshot(CaptureSnapshot());
            // The gallery relationship is a runtime projection with no relationship dates.
            copy.LoverMode = galleryLover;
            return copy;
        }

        public LovePlusPlayerActiveState PlayerActive { get; private set; }

        public void CommitPlayerActive(LovePlusPlayerActiveState active)
        {
            if (PlayerActive == null || active == null)
                throw new InvalidOperationException("Player Active owner is unavailable.");
            PlayerActive = active.Copy();
        }
        public LovePlusLoginDayCounterState LoginDayCounter { get; }
        public DateTime? ProfileConfessionDate { get; private set; }
        public DateTime? ProfileNativeDate { get; private set; }
        public uint? ProfileGirl { get; private set; }

        // 4b13fc -> 3e39f4 writes profile+38 on accepted ordinary-event coda.
        // Ending's 4bb170 migration is a separate boundary and must not set it.
        internal void RecordProfileConfessionDate(uint girl, DateTime date)
        {
            if (girl >= GirlCount) throw new ArgumentOutOfRangeException(nameof(girl));
            //4b155c precedes3e39f4. Do not infer this owner from Ending/native301.
            ProfileGirl = girl;
            ProfileConfessionDate = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
            ProfileNativeDate = ProfileConfessionDate;
            LoginDayCounter.ResetObservedDateAtConfession(date);
        }
        public string ActiveEventId { get; private set; }
        public IReadOnlyCollection<string> CompletedEventIds =>
            completedEventIds.OrderBy(value => value, StringComparer.Ordinal).ToArray();
        public bool IsAtEventBoundary => ActiveEventId == null;

        public LovePlusRelationshipState Relationship(uint girlSelector)
        {
            if (!relationships.TryGetValue(girlSelector, out var result))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(girlSelector),
                    $"Girl selector {girlSelector} is outside 0..{GirlCount - 1}.");
            }
            return result;
        }

        public bool HasCompletedEvent(string eventId)
        {
            ValidateEventId(eventId);
            return completedEventIds.Contains(eventId);
        }

        internal void BeginEvent(string eventId)
        {
            ValidateEventId(eventId);
            if (ActiveEventId != null)
            {
                throw new InvalidOperationException(
                    $"Cannot start event {eventId}; event {ActiveEventId} is already active.");
            }
            ActiveEventId = eventId;
        }

        internal void CompleteActiveEvent(bool recordCompletion)
        {
            if (ActiveEventId == null)
            {
                throw new InvalidOperationException("No LovePlus event is active.");
            }
            if (recordCompletion)
            {
                completedEventIds.Add(ActiveEventId);
            }
            ActiveEventId = null;
        }

        internal void AbortActiveEvent()
        {
            ActiveEventId = null;
        }

        internal LovePlusProgressionSnapshot CaptureSnapshot()
        {
            if (!IsAtEventBoundary)
            {
                throw new InvalidOperationException(
                    "Progression v1 can only be saved at an event boundary; suspended ScenarioRuntime continuation is not serializable yet.");
            }

            return CaptureMailPulseSnapshot();
        }

        // Both observers copy shared data without serializing VM continuation.
        // CaptureSnapshot above remains the authoritative disk-save boundary.
        internal LovePlusProgressionSnapshot CaptureMailPulseSnapshot() => CaptureDiagnosticSnapshot();

        internal LovePlusProgressionSnapshot CaptureDiagnosticSnapshot() =>
            new LovePlusProgressionSnapshot
            {
                retrospect = LovePlusRetrospectState.Copy(Retrospect),
                calendar = Calendar.CaptureSnapshot(),
                casual_games = journals.Select(j => j?.Copy()).ToArray(),
                friend_schedule_history = FriendScheduleHistory.CaptureSnapshot(),
                opening_profile = OpeningProfile.CaptureSnapshot(),
                friend_mode = FriendMode.CaptureSnapshot(),
                lover_mode = LoverMode.CaptureSnapshot(),
                player_active = PlayerActive?.CaptureSnapshot(),
                login_day_counter = LoginDayCounter.Capture(),
                profile_confession_date = ProfileConfessionDate?.ToString("O", CultureInfo.InvariantCulture),
                profile_native_date = ProfileNativeDate?.ToString("O", CultureInfo.InvariantCulture),
                profile_girl = ProfileGirl,
                relationships = relationships.Values
                    .OrderBy(value => value.GirlSelector)
                    .Select(value => value.CaptureSnapshot())
                    .ToArray(),
                completed_event_ids = completedEventIds
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray()
            };

        internal LovePlusProgressionState CreateDiagnosticCopy()
        {
            var copy = FromSnapshot(CaptureDiagnosticSnapshot());
            copy.ActiveEventId = ActiveEventId;
            return copy;
        }

        internal static LovePlusProgressionState FromSnapshot(LovePlusProgressionSnapshot snapshot)
        {
            if (snapshot?.calendar == null)
            {
                throw new FormatException("Progression snapshot has no calendar.");
            }

            if (snapshot.schema != 0 && snapshot.schema != 2 &&
                snapshot.schema != LovePlusProgressionSnapshot.CurrentSchema)
            {
                throw new FormatException(
                    $"Unsupported progression snapshot schema {snapshot.schema}.");
            }
            var calendar = LovePlusCalendarState.FromSnapshot(snapshot.calendar);
            var restoredRelationships = (snapshot.relationships ??
                Array.Empty<LovePlusRelationshipSnapshot>())
                .Select(value => value == null
                    ? null
                    : value.HasAmbiguousMissingSchema
                        ? throw new FormatException("Relationship without schema contains ambiguous later records.")
                    : value.schema != 0 &&
                      value.schema != 1 &&
                      value.schema != 2 &&
                      value.schema != LovePlusRelationshipSnapshot.CurrentSchema
                        ? throw new FormatException(
                            $"Unsupported relationship snapshot schema {value.schema}.")
                        : new LovePlusRelationshipState(
                        value.girl_selector,
                        value.friendship,
                        value.tokimeki,
                        value.schema < 3
                            ? LovePlusFriendModeNativeRules.ApplyGirlFeelingDelta(
                                LovePlusFriendModeNativeContract.InitialGirlFeeling,
                                value.feeling)
                            : value.feeling,
                        value.evaluation,
                        value.contact_unlocked,
                        value.schema == 0 ? -1 : value.character_type,
                        value.schema == 0 ? null : value.character_type_points,
                        value.native_candidate_score,
                        value.native_tie_break_score,
                        value.mail_read_count,
                        value.telephone_call_count,
                        value.schema < 2 ? 0 : value.encounter_count,
                        value.schema < 2 ? 0 : value.character_type_change_state, value.native_personality, false, value.native_relationship_40,
                        value.feeling_previous, value.tokimeki_previous, value.encounter_count_previous,
                        value.character_type_points_previous));
            DateTime? profileDate = null;
            if (snapshot.profile_confession_date != null)
            {
                if (!DateTime.TryParseExact(snapshot.profile_confession_date, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsedDate) || parsedDate.Kind != DateTimeKind.Unspecified)
                    throw new FormatException("Invalid saved profile confession date.");
                profileDate = parsedDate;
            }
            DateTime? nativeDate = profileDate;
            if (snapshot.profile_native_date != null)
            {
                if (!DateTime.TryParseExact(snapshot.profile_native_date, "O", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var parsedNativeDate) || parsedNativeDate.Kind != DateTimeKind.Unspecified)
                    throw new FormatException("Invalid saved native Profile date.");
                nativeDate = parsedNativeDate;
            }
            return new LovePlusProgressionState(
                calendar,
                LovePlusOpeningProfileState.FromSnapshot(snapshot.opening_profile),
                LovePlusFriendModeState.FromSnapshot(snapshot.friend_mode),
                LovePlusLoverModeState.FromSnapshot(snapshot.lover_mode,
                    LovePlusFriendModeState.FromSnapshot(snapshot.friend_mode).LoverGirlId),
                LovePlusLoginDayCounterState.Restore(snapshot.login_day_counter),
                profileDate,
                restoredRelationships,
                snapshot.completed_event_ids ?? Array.Empty<string>())
            {
                Retrospect = LovePlusRetrospectState.Copy(snapshot.retrospect),
                ProfileGirl = snapshot.profile_girl,
                ProfileNativeDate = nativeDate,
                PlayerActive = LovePlusPlayerActiveState.Restore(snapshot.player_active),
                journals = Enumerable.Range(0,3).Select(i => snapshot.casual_games != null &&
                    i < snapshot.casual_games.Length ? snapshot.casual_games[i]?.Copy() : null).ToArray(),
                FriendScheduleHistory = LovePlusFriendScheduleHistoryState.FromSnapshot(snapshot.friend_schedule_history)
            };
        }

        private static void ValidateEventId(string eventId)
        {
            if (string.IsNullOrWhiteSpace(eventId))
            {
                throw new ArgumentException("LovePlus event ID is empty.", nameof(eventId));
            }
        }
    }

    public sealed class LovePlusFlagRequirement
    {
        public LovePlusFlagRequirement(uint flagId, uint expectedValue)
        {
            if (expectedValue > 1)
            {
                throw new ArgumentOutOfRangeException(nameof(expectedValue));
            }
            FlagId = flagId;
            ExpectedValue = expectedValue;
        }

        public uint FlagId { get; }
        public uint ExpectedValue { get; }
    }

    public sealed class LovePlusEventDefinition
    {
        public LovePlusEventDefinition(
            string eventId,
            string sceneId,
            int objectIndex,
            int entrySelector = 0,
            int notBeforeDay = 0,
            int notAfterDay = int.MaxValue,
            int dayPart = -1,
            int girlSelector = -1,
            int minimumFriendship = -1,
            int minimumTokimeki = -1,
            int priority = 0,
            bool repeatable = false,
            IReadOnlyList<LovePlusFlagRequirement> requiredBitFlags = null,
            string scenarioIr = null)
        {
            if (string.IsNullOrWhiteSpace(eventId))
            {
                throw new ArgumentException("Event ID is empty.", nameof(eventId));
            }
            if (string.IsNullOrWhiteSpace(sceneId))
            {
                throw new ArgumentException("Scene ID is empty.", nameof(sceneId));
            }
            if (objectIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(objectIndex));
            }
            if (notBeforeDay < 0 || notAfterDay < notBeforeDay)
            {
                throw new ArgumentOutOfRangeException(nameof(notBeforeDay));
            }
            if (dayPart < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(dayPart));
            }
            if (girlSelector < -1 || girlSelector >= LovePlusProgressionState.GirlCount)
            {
                throw new ArgumentOutOfRangeException(nameof(girlSelector));
            }
            if (minimumFriendship < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(minimumFriendship));
            }
            if (minimumTokimeki < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(minimumTokimeki));
            }

            EventId = eventId;
            SceneId = sceneId;
            ObjectIndex = objectIndex;
            EntrySelector = entrySelector;
            NotBeforeDay = notBeforeDay;
            NotAfterDay = notAfterDay;
            DayPart = dayPart;
            GirlSelector = girlSelector;
            MinimumFriendship = minimumFriendship;
            MinimumTokimeki = minimumTokimeki;
            Priority = priority;
            Repeatable = repeatable;
            var requirements = (requiredBitFlags ?? Array.Empty<LovePlusFlagRequirement>()).ToArray();
            if (requirements.Any(value => value == null) ||
                requirements.GroupBy(value => value.FlagId).Any(group => group.Count() != 1))
            {
                throw new FormatException("Event definition contains a null or repeated bit-flag requirement.");
            }
            RequiredBitFlags = requirements;
            ScenarioIr = scenarioIr;
        }

        public string EventId { get; }
        public string SceneId { get; }
        public int ObjectIndex { get; }
        public int EntrySelector { get; }
        public int NotBeforeDay { get; }
        public int NotAfterDay { get; }
        public int DayPart { get; }
        public int GirlSelector { get; }
        public int MinimumFriendship { get; }
        public int MinimumTokimeki { get; }
        public int Priority { get; }
        public bool Repeatable { get; }
        public IReadOnlyList<LovePlusFlagRequirement> RequiredBitFlags { get; }
        public string ScenarioIr { get; }
    }

    public sealed class LovePlusEventCatalog
    {
        private readonly LovePlusEventDefinition[] events;

        public LovePlusEventCatalog(IEnumerable<LovePlusEventDefinition> events)
        {
            this.events = (events ?? throw new ArgumentNullException(nameof(events))).ToArray();
            var repeatedId = this.events
                .GroupBy(value => value?.EventId, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Key == null || group.Count() != 1);
            if (repeatedId != null)
            {
                throw new FormatException(
                    $"Event catalog contains a null or repeated ID: {repeatedId.Key ?? "<null>"}.");
            }
        }

        public IReadOnlyList<LovePlusEventDefinition> Definitions =>
            Array.AsReadOnly(events);

        public LovePlusEventDefinition SelectNext(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }
            if (scenarioState == null)
            {
                throw new ArgumentNullException(nameof(scenarioState));
            }
            if (!progression.IsAtEventBoundary)
            {
                throw new InvalidOperationException("Cannot select another event while one is active.");
            }

            return events
                .Where(value => IsEligible(value, progression, scenarioState))
                .OrderByDescending(value => value.Priority)
                .ThenBy(value => value.EventId, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        private static bool IsEligible(
            LovePlusEventDefinition definition,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState)
        {
            if (!definition.Repeatable && progression.HasCompletedEvent(definition.EventId))
            {
                return false;
            }
            if (progression.Calendar.Day < definition.NotBeforeDay ||
                progression.Calendar.Day > definition.NotAfterDay)
            {
                return false;
            }
            if (definition.DayPart >= 0 && progression.Calendar.DayPart != definition.DayPart)
            {
                return false;
            }
            if (definition.GirlSelector >= 0)
            {
                var relationship = progression.Relationship((uint)definition.GirlSelector);
                if (definition.MinimumFriendship >= 0 &&
                    relationship.Friendship < definition.MinimumFriendship)
                {
                    return false;
                }
                if (definition.MinimumTokimeki >= 0 &&
                    relationship.Tokimeki < definition.MinimumTokimeki)
                {
                    return false;
                }
            }

            return definition.RequiredBitFlags.All(
                requirement => scenarioState.ReadBitFlag(requirement.FlagId) ==
                               requirement.ExpectedValue);
        }
    }
}
