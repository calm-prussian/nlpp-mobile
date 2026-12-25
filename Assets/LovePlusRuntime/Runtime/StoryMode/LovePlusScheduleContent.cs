using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum LovePlusStoryContentStatus
    {
        Provisional = 0,
        Verified = 1
    }

    public enum LovePlusScheduleEventKind
    {
        ForcedSpecial = 0,
        SpecialDayFriend = 1,
        MemorialDayFriend = 2,
        PartQuest = 3
    }

    /// <summary>
    /// Chinese accessibility labels for the original icon-only schedule UI.
    /// Categories 0x03..0x0e are cross-checked against the icon table at
    /// code.bin 0x007c4c2c, Package_05246/Schedule, and the localized
    /// TextResource command strings. Special categories keep a descriptive
    /// label because the original screen identifies them by artwork/event.
    /// </summary>
    public static class LovePlusOriginalActionDisplayCatalog
    {
        public static string ForCategory(byte category)
        {
            switch (category)
            {
                case 0x02: return "外出";
                case 0x03: return "预习复习";
                case 0x04: return "运动";
                case 0x05: return "打扮";
                case 0x06: return "兴趣";
                case 0x07: return "理科课程";
                case 0x08: return "文科课程";
                case 0x09: return "美术课";
                case 0x0a: return "音乐课";
                case 0x0b: return "体育课";
                case 0x0c:
                case 0x0f:
                    return "社团活动";
                case 0x0d:
                case 0x10:
                    return "委员会";
                case 0x0e:
                case 0x11:
                    return "打工";
                case 0x12: return "游泳";
                case 0x13: return "教室自习";
                case 0x14: return "学习会";
                case 0x16: return "休养";
                case 0x17: return "探病";
                case 0x18:
                case 0x19:
                case 0x1a:
                    return "约会";
                case 0x1b: return "纪念日";
                case 0x1c: return "特别活动";
                case 0x1d: //Original fixed special-day EVENT icon; accessible single-screen label.
                case 0x1f:
                case 0x20:
                    return "特别日程";
                case 0x1e: return "学校活动";
                case 0x21: return "特别日程";
                case 0x22:
                case 0x23:
                case 0x24:
                case 0x25:
                    return "ToDo";
                case 0x26: return "移动";
                case 0x27: return "观光";
                case 0x28: return "酒店";
                default: return $"行动 0x{category:X2}";
            }
        }
    }

    public static class LovePlusNativeStateKeys
    {
        public const uint PlayerAbilityGetter = 96;
        public const uint PlayerAbilityAdder = 97;
        public const uint StoryActionPoint = 0xA5FE0001u;
        public const uint StoryFatiguePoint = 0xA5FE0002u;

        public static uint NativeCommandValue(uint functionId, uint selector = 0u) =>
            unchecked(0xA5000000u + functionId * 65537u + selector);

        public static uint PlayerAbility(uint selector) =>
            NativeCommandValue(PlayerAbilityGetter, selector);

        //Actual ability record+6. Kept separately from its current scalar and
        //from the growth-byte owner atA5FC0000. Missing old keys stay unknown.
        public static uint PlayerAbilityPrevious(uint selector)
        {
            if (selector >= 4) throw new ArgumentOutOfRangeException(nameof(selector));
            return 0xA5FB0000u + selector;
        }
    }

    public sealed class LovePlusScheduleAvailability
    {
        public LovePlusScheduleAvailability(int dayKind, int slot, int order)
        {
            if (dayKind < 0 || slot < 0 ||
                slot >= LovePlusCalendarState.OriginalDayPartCount || order < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(dayKind));
            }
            DayKind = dayKind;
            Slot = slot;
            Order = order;
        }

        public int DayKind { get; }
        public int Slot { get; }
        public int Order { get; }
        internal int Key => checked(DayKind * LovePlusCalendarState.OriginalDayPartCount + Slot);
    }

    public sealed class LovePlusPlayerAbilityState
    {
        public const int AbilityCount = 4;
        public const int OriginalMinimum = LovePlusStoryActionContract.PlayerAbilityMinimum;
        public const int OriginalMaximum = LovePlusStoryActionContract.PlayerAbilityMaximum;
        public const int OriginalInitialValue = LovePlusStoryActionContract.PlayerAbilityInitial;

        private readonly ScenarioGameState state;

        public LovePlusPlayerAbilityState(ScenarioGameState state)
        {
            this.state = state ?? throw new ArgumentNullException(nameof(state));
        }

        public int Get(int selector)
        {
            ValidateSelector(selector);
            var value = state.ReadNativeValue(
                LovePlusNativeStateKeys.PlayerAbility(checked((uint)selector)));
            return value > int.MaxValue ? int.MaxValue : checked((int)value);
        }

        public void Set(int selector, int value)
        {
            ValidateSelector(selector);
            if (value < OriginalMinimum || value > OriginalMaximum)
            {
                throw new ArgumentOutOfRangeException(nameof(value));
            }
            state.WriteNativeValue(
                LovePlusNativeStateKeys.PlayerAbility(checked((uint)selector)),
                checked((uint)value));
        }

        public bool TryReadPrevious(int selector, out int value)
        {
            ValidateSelector(selector);
            if (!state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)selector), out var raw))
            { value = 0; return false; }
            value = unchecked((short)raw);
            return true;
        }

        public int Add(int selector, int delta)
        {
            var current = Get(selector);
            var next = Math.Max(
                OriginalMinimum,
                Math.Min(OriginalMaximum, checked(current + delta)));
            return SetAndGet(selector, next);
        }

        public int SetAndGet(int selector, int value)
        {
            ValidateSelector(selector);
            var next = Math.Max(OriginalMinimum, Math.Min(OriginalMaximum, value));
            //This is the actual bounded scalar setter. Set alone supplies an
            //observed value during restore/projection and does not invent an
            //unobserved previous value for an old partial record.
            if (state.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)selector), out var current))
                state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)selector),
                    unchecked((uint)(short)current));
            Set(selector, next);
            return next;
        }

        /// <summary>The native ability record constructor default, before player initialization.</summary>
        public void InitializeOriginalDefaults()
        {
            for (var selector = 0; selector < AbilityCount; selector++)
            {
                Set(selector, OriginalInitialValue);
                state.WriteNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious((uint)selector),
                    (uint)OriginalInitialValue);
            }
        }

        /// <summary>
        /// New profile save mode 2 resets the player through 0x3e4910 ->
        /// 0x3e4818. The record constructor's 128 is not a new game's ability.
        /// </summary>
        public void InitializeNewGame()
        {
            //3e3530/3e0d14 construct128 first.3e4818 then calls the real
            //setter(0), retaining128 as previous in the serialized record.
            InitializeOriginalDefaults();
            for (var selector = 0; selector < AbilityCount; selector++)
            {
                SetAndGet(selector, 0);
            }
        }

        public int[] Snapshot() =>
            Enumerable.Range(0, AbilityCount).Select(Get).ToArray();

        // Native962 -> 3f2ae0 -> 728f28 reads four signed16 ability
        // scalars and sums their original grades, not their raw points.
        public int TotalGrade
        {
            get
            {
                var total = 0;
                for (var selector = 0; selector < AbilityCount; selector++)
                    total += LovePlusLoverDatePowerRules.Grade(unchecked((short)state.ReadNativeValue(
                        LovePlusNativeStateKeys.PlayerAbility((uint)selector))));
                return total;
            }
        }

        private static void ValidateSelector(int selector)
        {
            if (selector < 0 || selector >= AbilityCount)
            {
                throw new ArgumentOutOfRangeException(nameof(selector));
            }
        }
    }

    public sealed class LovePlusNormalActionDefinition
    {
        private readonly HashSet<int> dayKinds;
        private readonly HashSet<int> slots;
        private readonly Dictionary<int, int> availabilityOrder;
        private readonly int[] gradeWeights;
        private readonly int[][] abilityDeltasByGrade;

        public LovePlusNormalActionDefinition(
            string id,
            string displayName,
            LovePlusScheduleAction action,
            IEnumerable<int> availableDayKinds,
            IEnumerable<int> availableSlots,
            IReadOnlyList<int> gradeWeights,
            IReadOnlyList<IReadOnlyList<int>> abilityDeltasByGrade,
            LovePlusStoryContentStatus status,
            string evidence)
            : this(
                id,
                displayName,
                action,
                availableDayKinds,
                availableSlots,
                gradeWeights,
                abilityDeltasByGrade,
                0,
                0,
                status,
                evidence,
                null)
        {
        }

        public LovePlusNormalActionDefinition(
            string id,
            string displayName,
            LovePlusScheduleAction action,
            IEnumerable<int> availableDayKinds,
            IEnumerable<int> availableSlots,
            IReadOnlyList<int> gradeWeights,
            IReadOnlyList<IReadOnlyList<int>> abilityDeltasByGrade,
            int actionPoint,
            int fatiguePoint,
            LovePlusStoryContentStatus status,
            string evidence,
            IEnumerable<LovePlusScheduleAvailability> availability)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(displayName))
            {
                throw new ArgumentException("Normal action identity is incomplete.");
            }
            if (!Enum.IsDefined(typeof(LovePlusStoryContentStatus), status))
            {
                throw new ArgumentOutOfRangeException(nameof(status));
            }
            Id = id;
            DisplayName = displayName;
            Action = action?.Copy() ?? throw new ArgumentNullException(nameof(action));
            dayKinds = new HashSet<int>(availableDayKinds ?? Array.Empty<int>());
            slots = new HashSet<int>(availableSlots ?? Array.Empty<int>());
            if (dayKinds.Any(value => value < 0) || slots.Any(value =>
                    value < 0 || value >= LovePlusCalendarState.OriginalDayPartCount))
            {
                throw new ArgumentOutOfRangeException(nameof(availableSlots));
            }
            var exactAvailability = (availability ?? Array.Empty<LovePlusScheduleAvailability>())
                .ToArray();
            if (exactAvailability.Any(value => value == null) ||
                exactAvailability.GroupBy(value => value.Key).Any(group => group.Count() != 1))
            {
                throw new ArgumentException("Normal action availability is invalid.");
            }
            availabilityOrder = exactAvailability.ToDictionary(value => value.Key, value => value.Order);
            this.gradeWeights = (gradeWeights ?? throw new ArgumentNullException(nameof(gradeWeights)))
                .ToArray();
            if (this.gradeWeights.Length != LovePlusScheduleSlot.UnresolvedGrade ||
                this.gradeWeights.Any(value => value < 0) || this.gradeWeights.Sum() <= 0)
            {
                throw new ArgumentException("Normal action requires five non-negative grade weights.");
            }
            this.abilityDeltasByGrade =
                (abilityDeltasByGrade ?? throw new ArgumentNullException(nameof(abilityDeltasByGrade)))
                .Select(value => value?.ToArray() ?? Array.Empty<int>())
                .ToArray();
            if (this.abilityDeltasByGrade.Length != LovePlusScheduleSlot.UnresolvedGrade ||
                this.abilityDeltasByGrade.Any(value =>
                    value.Length != LovePlusPlayerAbilityState.AbilityCount))
            {
                throw new ArgumentException(
                    "Normal action requires one four-ability delta row for each grade 0..4.");
            }
            if (actionPoint < sbyte.MinValue || actionPoint > sbyte.MaxValue ||
                fatiguePoint < sbyte.MinValue || fatiguePoint > sbyte.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(actionPoint));
            }
            ActionPoint = actionPoint;
            FatiguePoint = fatiguePoint;
            Status = status;
            Evidence = evidence ?? string.Empty;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public LovePlusScheduleAction Action { get; }
        public LovePlusStoryContentStatus Status { get; }
        public string Evidence { get; }
        public int ActionPoint { get; }
        public int FatiguePoint { get; }
        public IReadOnlyList<int> GradeWeights => Array.AsReadOnly(gradeWeights);

        public bool IsAvailable(int dayKind, int slot) =>
            availabilityOrder.Count > 0
                ? availabilityOrder.ContainsKey(checked(
                    dayKind * LovePlusCalendarState.OriginalDayPartCount + slot))
                : (dayKinds.Count == 0 || dayKinds.Contains(dayKind)) &&
                  (slots.Count == 0 || slots.Contains(slot));

        internal int OrderFor(int dayKind, int slot) =>
            availabilityOrder.TryGetValue(checked(
                    dayKind * LovePlusCalendarState.OriginalDayPartCount + slot), out var order)
                ? order
                : int.MaxValue;

        public int[] AbilityDeltasForGrade(int grade)
        {
            if (grade < 0 || grade >= abilityDeltasByGrade.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(grade));
            }
            return (int[])abilityDeltasByGrade[grade].Clone();
        }
    }

    public sealed class LovePlusStoryEventCondition
    {
        private readonly HashSet<int> dayKinds;
        private readonly HashSet<int> slots;
        private readonly int[] minimumAbilities;
        private readonly LovePlusFlagRequirement[] requiredFlags;
        private readonly string[] requiredCompletedEventIds;

        public LovePlusStoryEventCondition(
            string id,
            LovePlusScheduleEventKind kind,
            LovePlusScheduleAction action,
            LovePlusEventState eventState,
            int notBeforeDay,
            int notAfterDay,
            IEnumerable<int> dayKinds,
            IEnumerable<int> slots,
            IReadOnlyList<int> minimumAbilities,
            int minimumFriendship,
            int minimumTokimeki,
            int priority,
            IEnumerable<LovePlusFlagRequirement> requiredFlags,
            LovePlusStoryContentStatus status,
            string evidence,
            IEnumerable<string> requiredCompletedEventIds = null,
            bool developmentFallbackOnly = false)
        {
            if (string.IsNullOrWhiteSpace(id) || !Enum.IsDefined(
                    typeof(LovePlusScheduleEventKind), kind))
            {
                throw new ArgumentException("Story event condition identity is invalid.");
            }
            if (notBeforeDay < 0 || notAfterDay < notBeforeDay ||
                minimumFriendship < -1 || minimumTokimeki < -1)
            {
                throw new ArgumentOutOfRangeException(nameof(notBeforeDay));
            }
            if (!Enum.IsDefined(typeof(LovePlusStoryContentStatus), status))
            {
                throw new ArgumentOutOfRangeException(nameof(status));
            }
            Id = id;
            Kind = kind;
            Action = action?.Copy() ?? throw new ArgumentNullException(nameof(action));
            EventState = eventState?.Copy() ?? throw new ArgumentNullException(nameof(eventState));
            if (kind != LovePlusScheduleEventKind.ForcedSpecial && !EventState.IsEvent)
            {
                throw new ArgumentException("A scheduled story condition requires an event token.");
            }
            NotBeforeDay = notBeforeDay;
            NotAfterDay = notAfterDay;
            this.dayKinds = new HashSet<int>(dayKinds ?? Array.Empty<int>());
            this.slots = new HashSet<int>(slots ?? Array.Empty<int>());
            if (this.dayKinds.Any(value => value < 0) || this.slots.Any(value =>
                    value < 0 || value >= LovePlusCalendarState.OriginalDayPartCount))
            {
                throw new ArgumentOutOfRangeException(nameof(slots));
            }
            this.minimumAbilities = (minimumAbilities ??
                Enumerable.Repeat(-1, LovePlusPlayerAbilityState.AbilityCount)).ToArray();
            if (this.minimumAbilities.Length != LovePlusPlayerAbilityState.AbilityCount ||
                this.minimumAbilities.Any(value => value < -1))
            {
                throw new ArgumentException("Story condition ability thresholds are invalid.");
            }
            MinimumFriendship = minimumFriendship;
            MinimumTokimeki = minimumTokimeki;
            Priority = priority;
            this.requiredFlags = (requiredFlags ?? Array.Empty<LovePlusFlagRequirement>())
                .Select(value => value ?? throw new ArgumentException(
                    "Story condition contains a null flag requirement."))
                .ToArray();
            if (this.requiredFlags.GroupBy(value => value.FlagId).Any(group => group.Count() > 1))
            {
                throw new ArgumentException("Story condition repeats a flag requirement.");
            }
            this.requiredCompletedEventIds = (
                    requiredCompletedEventIds ?? Array.Empty<string>())
                .Select(value => string.IsNullOrWhiteSpace(value)
                    ? throw new ArgumentException(
                        "Story condition contains an empty completed-event requirement.")
                    : value)
                .ToArray();
            if (this.requiredCompletedEventIds
                .Distinct(StringComparer.Ordinal)
                .Count() != this.requiredCompletedEventIds.Length)
            {
                throw new ArgumentException(
                    "Story condition repeats a completed-event requirement.");
            }
            Status = status;
            Evidence = evidence ?? string.Empty;
            DevelopmentFallbackOnly = developmentFallbackOnly;
        }

        public string Id { get; }
        public LovePlusScheduleEventKind Kind { get; }
        public LovePlusScheduleAction Action { get; }
        public LovePlusEventState EventState { get; }
        public int NotBeforeDay { get; }
        public int NotAfterDay { get; }
        public int MinimumFriendship { get; }
        public int MinimumTokimeki { get; }
        public int Priority { get; }
        public LovePlusStoryContentStatus Status { get; }
        public string Evidence { get; }
        /// <summary>
        /// Test/demo-only candidate used exclusively when a caller explicitly
        /// constructs a scheduler without the original condition database.
        /// The production scheduler never falls back to these records.
        /// </summary>
        public bool DevelopmentFallbackOnly { get; }

        public bool IsEligible(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            int metadataIndex)
        {
            if ((EventState.IsEvent &&
                 progression.HasCompletedEvent(EventState.StableEventId)) ||
                requiredCompletedEventIds.Any(value =>
                    !progression.HasCompletedEvent(value)) ||
                progression.Calendar.Day < NotBeforeDay ||
                progression.Calendar.Day > NotAfterDay ||
                (dayKinds.Count > 0 && !dayKinds.Contains(dayKind)) ||
                (slots.Count > 0 && !slots.Contains(slot)) ||
                EventState.MetadataIndex != metadataIndex)
            {
                return false;
            }
            for (var selector = 0; selector < minimumAbilities.Length; selector++)
            {
                if (minimumAbilities[selector] >= 0 &&
                    abilities.Get(selector) < minimumAbilities[selector])
                {
                    return false;
                }
            }
            if (EventState.HeroineIndex >= 0)
            {
                var relationship = progression.Relationship(
                    checked((uint)EventState.HeroineIndex));
                if ((MinimumFriendship >= 0 &&
                     relationship.Friendship < MinimumFriendship) ||
                    (MinimumTokimeki >= 0 &&
                     relationship.Tokimeki < MinimumTokimeki))
                {
                    return false;
                }
            }
            return requiredFlags.All(value =>
                scenarioState.ReadBitFlag(value.FlagId) == value.ExpectedValue);
        }
    }

    public sealed class LovePlusScheduleContent
    {
        private readonly LovePlusNormalActionDefinition[] normalActions;
        private readonly LovePlusStoryEventCondition[] eventConditions;

        public LovePlusScheduleContent(
            IEnumerable<LovePlusNormalActionDefinition> normalActions,
            IEnumerable<LovePlusStoryEventCondition> eventConditions)
        {
            this.normalActions = (normalActions ??
                throw new ArgumentNullException(nameof(normalActions))).ToArray();
            this.eventConditions = (eventConditions ??
                throw new ArgumentNullException(nameof(eventConditions))).ToArray();
            if (this.normalActions.Length == 0 || this.normalActions.Any(value => value == null) ||
                this.normalActions.GroupBy(value => value.Id, StringComparer.Ordinal)
                    .Any(group => group.Count() != 1))
            {
                throw new FormatException("Schedule content has no normal actions or repeats an ID.");
            }
            if (this.eventConditions.Any(value => value == null) ||
                this.eventConditions.GroupBy(value => value.Id, StringComparer.Ordinal)
                    .Any(group => group.Count() != 1))
            {
                throw new FormatException("Schedule content repeats an event condition ID.");
            }
        }

        public IReadOnlyList<LovePlusNormalActionDefinition> NormalActions =>
            Array.AsReadOnly(normalActions);
        public IReadOnlyList<LovePlusStoryEventCondition> EventConditions =>
            Array.AsReadOnly(eventConditions);
        public bool IsReleaseReady =>
            normalActions.All(value => value.Status == LovePlusStoryContentStatus.Verified) &&
            eventConditions.All(value =>
                value.Status == LovePlusStoryContentStatus.Verified ||
                value.DevelopmentFallbackOnly);

        public IReadOnlyList<LovePlusNormalActionDefinition> AvailableNormalActions(
            int dayKind,
            int slot) =>
            normalActions
                .Select((value, index) => new { value, index })
                .Where(row => row.value.IsAvailable(dayKind, slot))
                .OrderBy(row => row.value.OrderFor(dayKind, slot))
                .ThenBy(row => row.index)
                .Select(row => row.value)
                .ToArray();

        public LovePlusStoryEventCondition ResolveEvent(
            LovePlusScheduleEventKind kind,
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            int metadataIndex)
        {
            return eventConditions
                .Where(value => value.Kind == kind && value.IsEligible(
                    progression, scenarioState, abilities, dayKind, slot, metadataIndex))
                .OrderByDescending(value => NativeCandidateScore(value, progression))
                .ThenByDescending(value => NativeFeelingTieBreak(value, progression))
                .ThenByDescending(value => value.Priority)
                .ThenBy(value => value.Id, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        public LovePlusNormalActionDefinition RequireNormalAction(
            LovePlusScheduleAction action)
        {
            if (action == null)
            {
                throw new ArgumentNullException(nameof(action));
            }
            var result = normalActions.SingleOrDefault(value =>
                value.Action.Category == action.Category &&
                value.Action.Variant == action.Variant &&
                value.Action.Extra == action.Extra);
            return result ?? throw new KeyNotFoundException(
                $"No normal action definition exists for category {action.Category}, " +
                $"variant {action.Variant}, extra {action.Extra}.");
        }

        private static int NativeCandidateScore(
            LovePlusStoryEventCondition condition,
            LovePlusProgressionState progression)
        {
            if (condition.EventState.HeroineIndex < 0)
            {
                return int.MinValue;
            }
            var relationship = progression.Relationship(
                checked((uint)condition.EventState.HeroineIndex));
            return relationship.NativeCandidateScore;
        }

        private static int NativeFeelingTieBreak(
            LovePlusStoryEventCondition condition,
            LovePlusProgressionState progression)
        {
            if (condition.EventState.HeroineIndex < 0)
            {
                return int.MinValue;
            }
            return progression.Relationship(
                checked((uint)condition.EventState.HeroineIndex))
                .Feeling;
        }
    }
}
