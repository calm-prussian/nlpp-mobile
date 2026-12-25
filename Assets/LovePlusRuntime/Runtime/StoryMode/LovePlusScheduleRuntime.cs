using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed class LovePlusScheduleCandidateBuilder
    {
        private static readonly int[] PartQuestMetadata = { -1, 0, 1, 2 };
        private readonly LovePlusScheduleContent content;
        private readonly LovePlusFriendScheduleEventResolver originalEvents;
        private readonly bool useContentEventFallback;

        public LovePlusScheduleCandidateBuilder(LovePlusScheduleContent content)
            : this(
                content,
                LovePlusFriendScheduleEventResolver.TryLoadFromResources(),
                false)
        {
        }

        public LovePlusScheduleCandidateBuilder(
            LovePlusScheduleContent content,
            LovePlusFriendScheduleEventResolver originalEvents)
            : this(content, originalEvents, true)
        {
        }

        internal LovePlusScheduleCandidateBuilder(
            LovePlusScheduleContent content,
            LovePlusFriendScheduleEventResolver originalEvents,
            bool allowExplicitContentFallback)
        {
            this.content = content ?? throw new ArgumentNullException(nameof(content));
            this.originalEvents = originalEvents;
            useContentEventFallback = allowExplicitContentFallback && originalEvents == null;
        }

        public LovePlusDaySchedule Build(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            int dayKind,
            int generationRevision)
        {
            if (progression == null)
            {
                throw new ArgumentNullException(nameof(progression));
            }
            if (scenarioState == null)
            {
                throw new ArgumentNullException(nameof(scenarioState));
            }
            if (dayKind < 0 || generationRevision < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(dayKind));
            }

            var abilities = new LovePlusPlayerAbilityState(scenarioState);
            var usedTokens = new HashSet<ulong>();
            var slots = new List<LovePlusScheduleSlot>();
            for (var slot = 0; slot < LovePlusCalendarState.OriginalDayPartCount; slot++)
            {
                slots.Add(new LovePlusScheduleSlot(
                    slot,
                    BuildSlot(
                        progression,
                        scenarioState,
                        abilities,
                        dayKind,
                        slot,
                        usedTokens)));
            }
            if (originalEvents != null)
            {
                // 547c00 first fills the directory (including PartQuest and
                // calendar records). 547a7c then visits every empty event in
                // slot/option order. Its 547b74..547bec scan compares ALL
                // candidates in earlier slots, not just selected actions.
                var previousTokens = new HashSet<ulong>();
                var unresolvedGrades = Enumerable.Repeat(LovePlusScheduleSlot.UnresolvedGrade,
                    LovePlusCalendarState.OriginalDayPartCount).ToArray();
                for (var slot = 0; slot < slots.Count; slot++)
                {
                    var resolved = new List<LovePlusScheduleCandidate>();
                    foreach (var candidate in slots[slot].Candidates)
                    {
                        // 547aec..547af4 skips already-filled records. In
                        // particular, duplicate PartQuest tokens are legal.
                        if (candidate.EventState.Token != 0)
                        {
                            resolved.Add(candidate);
                            continue;
                        }
                        var ev = originalEvents.ResolveBeforeActionEvent(progression, scenarioState,
                            abilities, dayKind, slot, candidate.Action, unresolvedGrades,
                            previousActionCategory: 0);
                        if (ev != null && previousTokens.Contains(ev.Token))
                        {
                            // 547ba8..547bc4 resets the event, then asks the
                            // planning virtual again with category0. Do not
                            // rerun conditions during action execution.
                            ev = originalEvents.ResolveBeforeActionEvent(progression, scenarioState,
                                abilities, dayKind, slot, new LovePlusScheduleAction(0),
                                unresolvedGrades, previousActionCategory: 0);
                        }
                        resolved.Add(new LovePlusScheduleCandidate(candidate.Source, candidate.Action,
                            ev ?? new LovePlusEventState(3, 0x0a)));
                    }
                    // Same-slot aliases remain visible; only earlier slots
                    // participate in the original comparison.
                    foreach (var candidate in resolved) AddToken(candidate.EventState.Token, previousTokens);
                    slots[slot] = new LovePlusScheduleSlot(slot, resolved);
                }
            }
            return new LovePlusDaySchedule(
                progression.Calendar.Day,
                dayKind,
                generationRevision,
                slots);
        }

        private IReadOnlyList<LovePlusScheduleCandidate> BuildSlot(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusPlayerAbilityState abilities,
            int dayKind,
            int slot,
            ISet<ulong> usedTokens)
        {
            // code.bin FUN_00547c00: on dayKind 0, FUN_0025bfa4 scans the
            // three date-pending flags and replaces each of slots 0..2 with
            // category 0x18. The separate 547a7c pass above subsequently
            // resolves its empty event, just like an ordinary candidate.
            if (dayKind == 0 && slot <= 2 &&
                LovePlusFriendModeNativeContract.ForcedDateFlags.Any(flag =>
                    scenarioState.ReadBitFlag(flag) != 0))
            {
                var forcedAction = new LovePlusScheduleAction(0x18);
                return new[]
                {
                    new LovePlusScheduleCandidate(
                        LovePlusScheduleCandidateSource.ForcedSpecial,
                        forcedAction,
                        new LovePlusEventState(3, 0x0a))
                };
            }
            var forced = content.ResolveEvent(
                LovePlusScheduleEventKind.ForcedSpecial,
                progression,
                scenarioState,
                abilities,
                dayKind,
                slot,
                -1);
            if (forced != null)
            {
                AddToken(forced.EventState.Token, usedTokens);
                return new[]
                {
                    CandidateFromCondition(
                        LovePlusScheduleCandidateSource.ForcedSpecial,
                        forced)
                };
            }

            LovePlusScheduleCandidate replacement;
            if (originalEvents != null)
            {
                // code.bin FUN_00547c00 -> FUN_003b365c -> FUN_003b48c4 (and FUN_003b2cc4):
                // Subtypes 0x07 (SpecialDayFriend, cat 0x1c) and 0x08 (MemorialDayFriend,
                // cat 0x1b) construct their query owners via the default constructors
                // FUN_0040527c / FUN_00405458, which zero +0x1c (RelationshipOwner*) and
                // +0x20 (FlagOwner*). Base SetInput (FUN_00405b50) never populates those
                // derived fields, and the parameterized constructors FUN_004051ec /
                // FUN_004053c8 have zero callers in retail code.bin. Consequently
                // FUN_0040517c / FUN_00405358 always invoke FUN_0040ef18(NULL, NULL) == -1
                // and return token 0, never replacing Friend or Retrospect schedule slots
                // with prototype Lover events (such as condition_037*_memorial_day_friend).
                replacement = null;
            }
            else if (useContentEventFallback)
            {
                var legacyReplacement = content.ResolveEvent(
                        LovePlusScheduleEventKind.SpecialDayFriend,
                        progression,
                        scenarioState,
                        abilities,
                        dayKind,
                        slot,
                        -1) ??
                    content.ResolveEvent(
                        LovePlusScheduleEventKind.MemorialDayFriend,
                        progression,
                        scenarioState,
                        abilities,
                        dayKind,
                        slot,
                        -1);
                replacement = legacyReplacement == null
                    ? null
                    : CandidateFromCondition(
                        legacyReplacement.Kind == LovePlusScheduleEventKind.SpecialDayFriend
                            ? LovePlusScheduleCandidateSource.SpecialDayFriend
                            : LovePlusScheduleCandidateSource.MemorialDayFriend,
                        legacyReplacement);
            }
            else
            {
                replacement = null;
            }
            if (replacement != null && replacement.EventState.Token != 0 &&
                !usedTokens.Contains(replacement.EventState.Token))
            {
                usedTokens.Add(replacement.EventState.Token);
                return new[] { replacement };
            }

            // 547c00 builds empty ordinary records. The second pass in Build
            // resolves +18/+e8 (route/marker) before the carousel is rendered.
            var result = content.AvailableNormalActions(dayKind, slot)
                .Select(value => new LovePlusScheduleCandidate(
                    LovePlusScheduleCandidateSource.Normal,
                    value.Action))
                .ToList();
            foreach (var metadataIndex in PartQuestMetadata)
            {
                LovePlusScheduleCandidate partQuest;
                if (originalEvents != null)
                {
                    partQuest = originalEvents.ResolvePartQuest(
                        progression,
                        scenarioState,
                        abilities,
                        dayKind,
                        slot,
                        metadataIndex);
                }
                else if (useContentEventFallback)
                {
                    var legacy = content.ResolveEvent(
                        LovePlusScheduleEventKind.PartQuest,
                        progression,
                        scenarioState,
                        abilities,
                        dayKind,
                        slot,
                        metadataIndex);
                    partQuest = legacy == null
                        ? null
                        : CandidateFromCondition(
                            LovePlusScheduleCandidateSource.PartQuest, legacy);
                }
                else
                {
                    partQuest = null;
                }
                if (partQuest == null || partQuest.EventState.Token == 0)
                {
                    continue;
                }
                // FUN_00547c00 constructs all four subtype-0x20 records for
                // every slot and appends each non-zero result. Its earlier
                // token scan only guards the special/memorial replacement;
                // it does not deduplicate part quests either within a slot or
                // against another slot. In particular, 0x22 and a heroine-
                // specific 0x23..0x25 candidate may intentionally carry the
                // same script token while presenting different face markers.
                result.Add(partQuest);
            }
            if (result.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Schedule content produced no candidates for day kind {dayKind}, slot {slot}.");
            }
            return result;
        }

        private static LovePlusScheduleCandidate CandidateFromCondition(
            LovePlusScheduleCandidateSource source,
            LovePlusStoryEventCondition condition) =>
            new LovePlusScheduleCandidate(source, condition.Action, condition.EventState);

        private static void AddToken(ulong token, ISet<ulong> usedTokens)
        {
            if (token != 0)
            {
                usedTokens.Add(token);
            }
        }
    }

    public sealed class LovePlusNormalActionResult
    {
        internal LovePlusNormalActionResult(string actionId, string displayName, int grade,
            int[] abilityDeltas, int[] resultingAbilities, int actionPoint, int fatiguePoint)
            : this(actionId, displayName, grade, abilityDeltas, resultingAbilities,
                actionPoint, fatiguePoint, 0)
        {
        }

        internal LovePlusNormalActionResult(
            string actionId,
            string displayName,
            int grade,
            int[] abilityDeltas,
            int[] resultingAbilities,
            int actionPoint,
            int fatiguePoint,
            int settlementStage)
        {
            ActionId = actionId;
            DisplayName = displayName;
            Grade = grade;
            AbilityDeltas = Array.AsReadOnly(abilityDeltas);
            ResultingAbilities = Array.AsReadOnly(resultingAbilities);
            ActionPoint = actionPoint;
            FatiguePoint = fatiguePoint;
            SettlementStage = settlementStage;
        }

        public string ActionId { get; }
        public string DisplayName { get; }
        public int Grade { get; }
        public IReadOnlyList<int> AbilityDeltas { get; }
        public IReadOnlyList<int> ResultingAbilities { get; }
        public int ActionPoint { get; }
        public int FatiguePoint { get; }
        // Host persistence protocol, not numeric native process states:
        // 0 = legacy, already applied; 1 = waiting for resources/UI; 2 = settled.
        public int SettlementStage { get; }
        public bool NeedsSettlement => SettlementStage == 1;

        internal static bool HasLoverEstimate(byte category, int grade) =>
            category >= 2 && category <= 19 && grade >= 0 && grade < LovePlusScheduleSlot.UnresolvedGrade;

        internal static LovePlusNormalActionResult ForLover(byte category, LovePlusLoverActionResult result) =>
            new LovePlusNormalActionResult($"original-{category:x2}", LovePlusOriginalActionDisplayCatalog.ForCategory(category),
                result.Grade, result.AbilityDeltas.ToArray(), result.ResultingAbilities.ToArray(), 0, 0);

        internal LovePlusNormalActionResultSnapshot CaptureSnapshot() =>
            new LovePlusNormalActionResultSnapshot
            {
                action_id = ActionId,
                settlement_stage = SettlementStage,
                display_name = DisplayName,
                grade = Grade,
                ability_deltas = AbilityDeltas.ToArray(),
                resulting_abilities = ResultingAbilities.ToArray(),
                action_point = ActionPoint,
                fatigue_point = FatiguePoint
            };

        internal static LovePlusNormalActionResult FromSnapshot(
            LovePlusNormalActionResultSnapshot snapshot)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(snapshot.action_id) ||
                string.IsNullOrWhiteSpace(snapshot.display_name) || snapshot.grade < 0 ||
                snapshot.grade >= LovePlusScheduleSlot.UnresolvedGrade ||
                snapshot.ability_deltas == null ||
                snapshot.ability_deltas.Length != LovePlusPlayerAbilityState.AbilityCount ||
                snapshot.resulting_abilities == null ||
                snapshot.resulting_abilities.Length != LovePlusPlayerAbilityState.AbilityCount ||
                snapshot.resulting_abilities.Any(value => value < 0) ||
                snapshot.settlement_stage < 0 || snapshot.settlement_stage > 2)
            {
                throw new FormatException("Normal-action result snapshot is invalid.");
            }
            return new LovePlusNormalActionResult(
                snapshot.action_id,
                snapshot.display_name,
                snapshot.grade,
                (int[])snapshot.ability_deltas.Clone(),
                (int[])snapshot.resulting_abilities.Clone(),
                snapshot.action_point,
                snapshot.fatigue_point,
                snapshot.settlement_stage);
        }
    }

    public sealed class LovePlusNormalActionResolver
    {
        private readonly LovePlusScheduleContent content;

        public LovePlusNormalActionResolver(LovePlusScheduleContent content)
        {
            this.content = content ?? throw new ArgumentNullException(nameof(content));
        }

        public LovePlusNormalActionResult ResolveAndApply(
            LovePlusScheduleAction action,
            ScenarioGameState scenarioState) =>
            ApplyResolved(action, scenarioState, ResolveChecked(action, scenarioState));

        private LovePlusNormalActionResult ResolveChecked(LovePlusScheduleAction action, ScenarioGameState state)
        {
            LovePlusFriendSpotHistory.PrepareActionVisit(state, action);
            return Resolve(action, state);
        }

        public LovePlusNormalActionResult Resolve(
            LovePlusScheduleAction action,
            ScenarioGameState scenarioState)
        {
            if (scenarioState == null)
            {
                throw new ArgumentNullException(nameof(scenarioState));
            }
            var definition = action.Category == LovePlusCategory02ActionResolver.Category
                ? LovePlusCategory02ActionResolver.DefinitionFor(action)
                : content.RequireNormalAction(action);
            var totalWeight = definition.GradeWeights.Sum();
            // 54a880 -> 1ff8b8 -> 200678 uses 6ebbf0's float sampler,
            // not integer modulo. Compare cumulative bounds as native does.
            var roll = scenarioState.NextRandomUnitFloat() * totalWeight;
            var cumulativeWeight = 0f;
            var grade = 0;
            for (; grade < definition.GradeWeights.Count - 1; grade++)
            {
                cumulativeWeight += definition.GradeWeights[grade];
                if (roll < cumulativeWeight)
                {
                    break;
                }
            }

            // Schedule rolls the grade; Estimate phase 8 applies the effects.
            return new LovePlusNormalActionResult(definition.Id, definition.DisplayName,
                grade, new int[LovePlusPlayerAbilityState.AbilityCount],
                new LovePlusPlayerAbilityState(scenarioState).Snapshot(),
                definition.ActionPoint, definition.FatiguePoint, settlementStage: 1);
        }

        public LovePlusNormalActionResult ApplyResolved(LovePlusScheduleAction action,
            ScenarioGameState scenarioState, LovePlusNormalActionResult result,
            int outingEffectIndex = -1) =>
            ApplyResolved(action, scenarioState, result, outingEffectIndex, allowMissingVisitHistory: false);

        internal LovePlusNormalActionResult ApplyResolved(LovePlusScheduleAction action,
            ScenarioGameState scenarioState, LovePlusNormalActionResult result,
            int outingEffectIndex, bool allowMissingVisitHistory)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (!result.NeedsSettlement) return result;
            var visitIndex = LovePlusFriendSpotHistory.PrepareActionVisit(
                scenarioState, action, allowMissingVisitHistory);
            var definition = action.Category == LovePlusCategory02ActionResolver.Category
                ? LovePlusCategory02ActionResolver.DefinitionFor(action)
                : content.RequireNormalAction(action);
            if (definition.Id != result.ActionId)
                throw new InvalidOperationException("Pending result does not belong to this action.");
            var grade = result.Grade;
            // Grade 2 is the neutral (1.0) source row. Native Estimate
            // multiplies grade and modifier before the base value and only
            // then truncates; consuming a pregraded integer loses precision.
            // Friend category 2 bypasses PRAM: schedule virtual +18 ->
            // 0x54a09c -> 0x1ff7f4 uses the birthday/day-seeded slot index.
            var baseDeltas = action.Category == LovePlusCategory02ActionResolver.Category
                ? LovePlusFriendOutingAbility.EffectsForIndex(outingEffectIndex)
                : definition.AbilityDeltasForGrade(2);
            var deltas = new int[LovePlusPlayerAbilityState.AbilityCount];
            for (var selector = 0; selector < deltas.Length; selector++)
            {
                deltas[selector] = LovePlusOriginalAbilityEffectResolver.ResolveDelta(
                    baseDeltas[selector],
                    grade,
                    selector,
                    action,
                    scenarioState);
            }
            var abilities = new LovePlusPlayerAbilityState(scenarioState);
            for (var selector = 0; selector < deltas.Length; selector++)
            {
                deltas[selector] = LovePlusOriginalAbilityEffectResolver.ApplyEffect(
                    abilities,
                    scenarioState,
                    selector,
                    deltas[selector]);
            }
            AddSignedState(
                scenarioState,
                LovePlusNativeStateKeys.StoryActionPoint,
                definition.ActionPoint);
            AddSignedState(
                scenarioState,
                LovePlusNativeStateKeys.StoryFatiguePoint,
                definition.FatiguePoint);
            // Native 4d2324 mutates a stack copy of player+38, then destroys
            // that copy at 3e5a74 without writing it back. Do not apply those
            // temporary axis deltas to FriendMode.MailCallbacks here.
            // 4cdcd0 calls 36530c after ability effects, before advancing the
            // slot. A zero-effect action still records its outing visit.
            LovePlusFriendSpotHistory.CompleteAction(scenarioState, visitIndex);
            return new LovePlusNormalActionResult(
                definition.Id,
                definition.DisplayName,
                grade,
                deltas,
                abilities.Snapshot(),
                definition.ActionPoint,
                definition.FatiguePoint,
                settlementStage: 2);
        }

        private static void AddSignedState(
            ScenarioGameState scenarioState,
            uint key,
            int delta)
        {
            var current = scenarioState.ReadNativeValue(key);
            var signedCurrent = current > int.MaxValue ? int.MaxValue : checked((int)current);
            var next = Math.Max(0, checked(signedCurrent + delta));
            scenarioState.WriteNativeValue(key, checked((uint)next));
        }
    }

    /// <summary>
    /// Exact category-0x02 tuple producer from InputScheduleFriendmode
    /// FUN_004df22c and action.btbl LIST/PRAM/DATA. The original selects the
    /// tuple when the player commits the schedule choice, before execution.
    /// </summary>
    public static class LovePlusCategory02ActionResolver
    {
        public const byte Category = 0x02;

        private static readonly ushort[] Variants = LovePlusStoryActionContract.OutingVariants;

        private static readonly int[] GradeWeights = LovePlusStoryActionContract.GradeWeights;
        private static readonly float[] GradeMultipliers = LovePlusStoryActionContract.GradeMultipliers;

        public static LovePlusScheduleAction Resolve(ScenarioGameState scenarioState)
        {
            if (scenarioState == null)
            {
                throw new ArgumentNullException(nameof(scenarioState));
            }
            var index = checked((int)scenarioState.NextRandom((uint)Variants.Length));
            var variant = Variants[index];
            var extraCount = LovePlusStoryActionContract.OutingExtraCounts[index];
            var extra = extraCount == 1
                ? (ushort)0
                : checked((ushort)scenarioState.NextRandom(extraCount));
            return new LovePlusScheduleAction(Category, variant, extra);
        }

        public static LovePlusNormalActionDefinition DefinitionFor(
            LovePlusScheduleAction action)
        {
            if (action == null || action.Category != Category)
            {
                throw new ArgumentException("Action is not category 0x02.", nameof(action));
            }

            var rows = LovePlusStoryActionContract.OutingRows;
            var selected = -1;
            for (var row = 0; row < rows.GetLength(0); row++)
            {
                if (rows[row, 0] == action.Variant && rows[row, 1] == action.Extra)
                {
                    selected = row;
                    break;
                }
            }
            if (selected < 0)
                throw new KeyNotFoundException($"Unknown category 0x02 tuple {action.Variant}/{action.Extra}.");
            // This is the raw location resource definition. Friend settlement
            // and preview replace its ability row with the seeded slot effect;
            // PRAM still supplies the resource's other metadata here.
            var baseDeltas = new int[LovePlusPlayerAbilityState.AbilityCount];
            for (var ability = 0; ability < baseDeltas.Length; ability++)
                baseDeltas[ability] = LovePlusOriginalAbilityEffectResolver.DecodeFriendModeParameter(
                    rows[selected, 2 + ability]);

            var gradeDeltas = GradeMultipliers
                .Select(multiplier => (IReadOnlyList<int>)baseDeltas
                    .Select(value => value > 0 ? checked((int)(value * multiplier)) : value)
                    .ToArray())
                .ToArray();
            return new LovePlusNormalActionDefinition(
                $"original-02-{action.Variant}-{action.Extra}",
                LovePlusOriginalActionDisplayCatalog.ForCategory(Category),
                action,
                Array.Empty<int>(),
                Array.Empty<int>(),
                GradeWeights,
                gradeDeltas,
                rows[selected, 6],
                rows[selected, 7],
                LovePlusStoryContentStatus.Verified,
                "code.bin FUN_004df22c tuple producer and action.btbl LIST/PRAM/DATA",
                null);
        }

    }

    public sealed class LovePlusScheduleExecution
    {
        internal LovePlusScheduleExecution(
            int slot,
            LovePlusNormalActionResult normalResult,
            LovePlusEventState eventState,
            bool isSilentSpecial = false)
        {
            Slot = slot;
            NormalResult = normalResult;
            EventState = eventState?.Copy();
            IsSilentSpecial = isSilentSpecial;
        }

        public int Slot { get; }
        public LovePlusNormalActionResult NormalResult { get; }
        public LovePlusEventState EventState { get; }
        public bool IsStoryEvent => EventState?.IsEvent == true;
        public bool IsSilentSpecial { get; }
    }

    public sealed partial class LovePlusStoryModeSession
    {
        private readonly LovePlusProgressionState progression;
        private readonly ScenarioGameState scenarioState;
        private readonly LovePlusScheduleCandidateBuilder candidateBuilder;
        private readonly LovePlusNormalActionResolver normalActionResolver;
        private readonly LovePlusFriendScheduleEventResolver originalEvents;
        private int generationRevision;

        public LovePlusStoryModeSession(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusStoryModeState storyMode,
            LovePlusScheduleContent content)
            : this(
                progression,
                scenarioState,
                storyMode,
                content,
                LovePlusFriendScheduleEventResolver.TryLoadFromResources(),
                false)
        {
        }

        public LovePlusStoryModeSession(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusStoryModeState storyMode,
            LovePlusScheduleContent content,
            LovePlusFriendScheduleEventResolver originalEvents)
            : this(
                progression,
                scenarioState,
                storyMode,
                content,
                originalEvents,
                true)
        {
        }

        private LovePlusStoryModeSession(
            LovePlusProgressionState progression,
            ScenarioGameState scenarioState,
            LovePlusStoryModeState storyMode,
            LovePlusScheduleContent content,
            LovePlusFriendScheduleEventResolver originalEvents,
            bool allowExplicitContentFallback)
        {
            this.progression = progression ?? throw new ArgumentNullException(nameof(progression));
            this.scenarioState = scenarioState ?? throw new ArgumentNullException(nameof(scenarioState));
            StoryMode = storyMode ?? throw new ArgumentNullException(nameof(storyMode));
            var checkedContent = content ?? throw new ArgumentNullException(nameof(content));
            this.originalEvents = originalEvents;
            candidateBuilder = new LovePlusScheduleCandidateBuilder(
                checkedContent,
                originalEvents,
                allowExplicitContentFallback);
            normalActionResolver = new LovePlusNormalActionResolver(content);
            generationRevision = StoryMode.CurrentDaySchedule?.GenerationRevision ?? 0;
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, scenarioState, MailOwnerSlot);
            new LovePlusLoverReceivedGiftState(scenarioState).BindSharedLoverOwner(progression.LoverMode);
        }

        public LovePlusStoryModeState StoryMode { get; }
        public Func<DateTime> CurrentNativeTime { get; set; } = () => DateTime.Now;
        public LovePlusProgressionState Progression => progression;
        public ScenarioGameState ScenarioState => scenarioState;

        public LovePlusFriendSpotVisitContext CreateSpotVisitContext()
        {
            // 4b26f8 captures the current calendar and schedule grade into
            // input +04/+95; +99 (extra) is explicitly zero for Friend.
            var slot = MailOwnerSlot;
            var schedule = StoryMode.CurrentDaySchedule;
            var grade = schedule != null && slot >= 0 && slot < LovePlusCalendarState.OriginalDayPartCount
                ? schedule.Slots[slot].Grade : LovePlusScheduleSlot.UnresolvedGrade;
            return new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate, checked((byte)grade));
        }

        public Func<ulong> CreateCommandTalkSearch()
        {
            var schedule = StoryMode.CurrentDaySchedule;
            var ownerSlot = MailOwnerSlot;
            // No live schedule input exists in isolated scene replay or after
            // owner slot 4. Never fabricate it from the displayed heroine.
            if (originalEvents == null || schedule == null || ownerSlot < 0 ||
                ownerSlot >= LovePlusCalendarState.OriginalDayPartCount)
                return null;
            var candidate = schedule.Slots[ownerSlot].CommittedCandidate;
            if (candidate == null) return null;
            return originalEvents.CreateCommandTalkSearch(progression, scenarioState,
                schedule.DayKind, ownerSlot, candidate.Action.Category,
                schedule.Slots.Select(slot => slot.Grade).ToArray());
        }

        public void BindFriendTalk(ScenarioRuntime runtime, Action validate = null)
        {
            var schedule = StoryMode.CurrentDaySchedule;
            var slot = MailOwnerSlot;
            if (runtime == null || !ReferenceEquals(runtime.GameState, scenarioState) ||
                progression.LoverMode.IsActive && !progression.IsRetrospectActive ||
                originalEvents == null || schedule == null || slot < 0 ||
                slot >= LovePlusCalendarState.OriginalDayPartCount)
                return;
            var candidate = schedule.Slots[slot].CommittedCandidate;
            if (candidate == null) return;
            var grades = schedule.Slots.Select(item => item.Grade).ToArray();
            var clock = runtime.ScriptInputClock ?? throw new InvalidOperationException(
                "Friend talk requires the script's captured clock.");
            LovePlusStoryTalkCommands.BindFriend(runtime,
                originalEvents.CreateCommandTalkSearch(progression, scenarioState,
                    schedule.DayKind, slot, candidate.Action.Category, grades),
                originalEvents.CreateWalkingTalkSearch(progression, scenarioState,
                    schedule.DayKind, slot, candidate.Action.Category, grades),
                new LovePlusOutingEncounterQuery(clock, progression), validate);
        }

        public int MailOwnerSlot => LovePlusFriendQuestMailResolver.ObservedOwnerSlot(scenarioState,
            StoryMode.Phase == LovePlusStoryModePhase.DayComplete
                ? LovePlusCalendarState.OriginalDayPartCount : progression.Calendar.DayPart);

        public void BeginOpening() => StoryMode.BeginOpening();

        public LovePlusDaySchedule CompleteOpeningAndBuildSchedule(int dayKind)
        {
            StoryMode.CompleteOpening();
            return BuildSchedule(dayKind);
        }

        public LovePlusDaySchedule BuildSchedule(int dayKind)
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.Planning)
            {
                throw new InvalidOperationException(
                    $"Cannot build a schedule during {StoryMode.Phase}.");
            }
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(
                progression, scenarioState, progression.Calendar.DayPart);
            var schedule = candidateBuilder.Build(
                progression,
                scenarioState,
                dayKind,
                checked(++generationRevision));
            StoryMode.SetSchedule(schedule);
            return schedule;
        }

        public LovePlusDaySchedule SleepAndBuildNextDay()
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.DayComplete)
            {
                throw new InvalidOperationException(
                    $"Cannot sleep during {StoryMode.Phase}.");
            }

            // SleepHome asks its subtype-3 EventState for a condition_042
            // dream before the native day owner advances (code.bin
            // 0x004cc8e4 -> 0x003b48c4). Preserve that ordering: the dream
            // script itself writes the flag consumed by 037_after_dream.
            var completedDayKind = StoryMode.CurrentDaySchedule.DayKind;
            var dream = originalEvents?.ResolveSleepDream(
                progression,
                scenarioState,
                new LovePlusPlayerAbilityState(scenarioState),
                completedDayKind);

            // Preserve current ScheduleData while Unity releases its planning
            // model for the dream. Native 4cdf24 publishes this copy only after
            // the dream returns, immediately before the new day begins.
            progression.FriendScheduleHistory.StageCompletedDay(progression.Calendar.Day,
                StoryMode.CurrentDaySchedule.Slots.Select(slot => slot.Grade).ToArray());
            if (dream != null)
            {
                // SleepDream returns before 4ccba0 invokes 4cdf24's day owner.
                // Persist the selected root but leave the sleep day unchanged
                // until the dream completes. Older saves have no deferred marker.
                LovePlusNaturalDreamTransaction.DeferDayAdvance(scenarioState, progression.Calendar.Day);
                StoryMode.ClearCompletedDay();
                StoryMode.BeginDayBoundaryEvent(dream);
                return null;
            }
            LovePlusFriendModeDayKindResolver.AdvanceDay(progression.Calendar, scenarioState, progression.IsRetrospectActive);
            progression.FriendScheduleHistory.CommitDayAdvance(progression.Calendar.Day);
            // The saved Friend owner is authoritative, including forced-date
            // Sunday resets. Do not import an RTC day kind from a caller.
            var nextDayKind = LovePlusFriendModeDayKindResolver.Resolve(progression.Calendar);
            LovePlusFriendQuestState.ApplyOriginalDayAdvance(
                scenarioState, progression.Calendar.Day);
            // 4ce234 -> 48e1dc: Friend day-end decrements active ability modifier durations by 1 day.
            LovePlusOriginalAbilityEffectResolver.AdvanceModifierCounters(scenarioState, 1);
            StoryMode.ClearCompletedDay();
            if (progression.FriendMode.IsActive &&
                LovePlusFriendModeNativeRules.IsNoConfessionEndingForProgression(
                    progression, scenarioState))
            {
                StoryMode.BeginDayBoundaryEvent(
                    LovePlusFriendModeNativeRules.NoConfessionEndingEvent());
                return null;
            }
            return BuildSchedule(nextDayKind);
        }

        public bool ResetPlanningInputSelections()
        {
            var schedule = StoryMode.CurrentDaySchedule;
            if (StoryMode.Phase != LovePlusStoryModePhase.Planning ||
                schedule == null || schedule.Confirmed)
            {
                return false;
            }
            // 4debec creates fresh zeroed carousel indices for each Input page,
            // while the Home-owned candidate directory and RNG are retained.
            foreach (var slot in schedule.Slots) slot.ResetPlanningSelection();
            return true;
        }

        /// <summary>
        /// Re-entering native FriendModeHome after a real save load constructs
        /// an ephemeral directory. Confirmed ScheduleData remains authoritative.
        /// This must not run on ordinary room/page return or transaction retry.
        /// </summary>
        public bool RebuildHomeDirectoryAfterLoad(int dayKind)
        {
            var schedule = StoryMode.CurrentDaySchedule;
            if (!progression.FriendMode.IsActive || schedule == null ||
                schedule.Slots[LovePlusCalendarState.OriginalDayPartCount - 1].State ==
                    LovePlusScheduleSlotState.Completed)
            {
                return false;
            }
            switch (StoryMode.Phase)
            {
                case LovePlusStoryModePhase.Planning:
                    // Input init 4debec explicitly zeroes all four selection
                    // indices. No unconfirmed carousel selection is restored.
                    StoryMode.SetSchedule(candidateBuilder.Build(progression, scenarioState,
                        dayKind, checked(++generationRevision)));
                    return true;
                case LovePlusStoryModePhase.ReadyToExecute:
                case LovePlusStoryModePhase.PresentingNormalResult:
                case LovePlusStoryModePhase.ExecutingScenario:
                    // 4b22e0/4bbf4c rebuild the Home-owned directory even when
                    // saved choices already exist. Advance live RNG exactly
                    // through the builder, without replacing confirmed pairs,
                    // grades, completion markers or the generation revision.
                    candidateBuilder.Build(progression, scenarioState, dayKind,
                        checked(generationRevision + 1));
                    return true;
                default:
                    return false;
            }
        }

        public bool RefreshPlanningScheduleIfEventSetChanged(int dayKind)
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.Planning ||
                StoryMode.CurrentDaySchedule == null)
            {
                return false;
            }

            var nextRevision = checked(generationRevision + 1);
            var refreshed = candidateBuilder.Build(
                progression,
                scenarioState,
                dayKind,
                nextRevision);
            // A token can remain in the directory but move to another slot,
            // or lose stale duplicate previews restored from an older save.
            // Comparing only the set of event IDs misses both changes.
            if (SamePlanningDirectory(StoryMode.CurrentDaySchedule, refreshed))
            {
                return false;
            }

            generationRevision = nextRevision;
            StoryMode.SetSchedule(refreshed);
            return true;
        }

        public void CommitCandidate(int slot, int candidateIndex)
        {
            var scheduleSlot = RequireSchedule().Slots[slot];
            scheduleSlot.Commit(candidateIndex);
            if (scheduleSlot.CommittedCandidate.Action.Category ==
                    LovePlusCategory02ActionResolver.Category &&
                scheduleSlot.CommittedCandidate.Action.Variant == 0)
            {
                scheduleSlot.ResolveCommittedAction(
                    LovePlusCategory02ActionResolver.Resolve(scenarioState));
            }
        }

        public void ConfirmSchedule()
        {
            var schedule = RequireSchedule();
            schedule.Confirm();
            StoryMode.MarkReadyToExecute();
        }

        public LovePlusScheduleExecution ExecuteNextSlot()
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.ReadyToExecute)
            {
                throw new InvalidOperationException(
                    $"Cannot execute a slot during {StoryMode.Phase}.");
            }
            var slot = RequireSchedule().NextExecutableSlot();
            if (slot == null)
            {
                throw new InvalidOperationException("The confirmed schedule has no pending slot.");
            }
            if (slot.CommittedCandidate.Action.Category ==
                    LovePlusCategory02ActionResolver.Category &&
                slot.CommittedCandidate.Action.Variant == 0)
            {
                // Snapshot migration for schedules committed before the exact
                // category-0x02 producer was restored.
                slot.ResolveCommittedAction(
                    LovePlusCategory02ActionResolver.Resolve(scenarioState));
            }
            slot.BeginExecution();
            var committed = slot.CommittedCandidate;
            if (committed.Source == LovePlusScheduleCandidateSource.Normal &&
                committed.EventState.IsEvent)
            {
                // The original record remains a normal schedule choice while
                // it is presented, then executes its pre-resolved +0x18 route
                // before settling the ordinary action.
                slot.PromoteCommittedActionEvent();
                committed = slot.CommittedCandidate;
            }
            var schedule = RequireSchedule();
            var previousActionCategory = slot.Slot == 0
                ? (byte)0
                : schedule.Slots[slot.Slot - 1].CommittedCandidate.Action.Category;
            if (committed.EventState.IsEvent &&
                committed.Source != LovePlusScheduleCandidateSource.ResolvedActionEvent)
            {
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    committed.EventState,
                    scenarioState,
                    progression.Calendar.Day);
                StoryMode.SetPhase(LovePlusStoryModePhase.ExecutingScenario);
                return new LovePlusScheduleExecution(
                    slot.Slot,
                    null,
                    committed.EventState);
            }

            if (committed.Source == LovePlusScheduleCandidateSource.ForcedSpecial &&
                committed.Action.Category == LovePlusFriendModeNativeContract.DateOwnerAdvanceCategory)
            {
                // 4cdcd0 advances a date directly to the native destination;
                // its remaining day placeholders are not separate actions.
                // Empty dates still have no ordinary ability/grade effects.
                slot.Complete(LovePlusScheduleSlot.UnresolvedGrade);
                AdvanceCalendarWithinCurrentDay(slot);
                AdvanceAfterCompletedSlot();
                return new LovePlusScheduleExecution(
                    slot.Slot, null, null, isSilentSpecial: true);
            }

            StoryMode.SetPhase(LovePlusStoryModePhase.ExecutingNormalAction);
            var beforeQuery = scenarioState.CaptureSnapshot();
            LovePlusNormalActionResult result;
            LovePlusEventState executionEvent;
            try
            {
                result = normalActionResolver.Resolve(
                    committed.Action,
                    scenarioState);
                var grades = schedule.Slots.Select(value => value.Grade).ToArray();
                grades[slot.Slot] = result.Grade;
                // 4ddd54 marks/grades the action before EventState.vt+20
                // (3b3074 -> 3b33e4). Estimate 5d has not applied effects or
                // advanced its owner yet. Never repeat the planning query here.
                // The other 4ddd54 branch copies an existing token, then
                // calls the same 54a880 grade guard. A preview is not an
                // instruction to suppress this ordinary action's Estimate.
                executionEvent = committed.EventState.IsEvent
                    ? committed.EventState.Copy()
                    : originalEvents?.ResolvePostActionEvent(
                    progression, scenarioState, new LovePlusPlayerAbilityState(scenarioState),
                    schedule.DayKind, slot.Slot, committed.Action,
                    grades, previousActionCategory);
                if (executionEvent != null)
                {
                    LovePlusFriendScheduleEventResolver.PrepareForExecution(
                        executionEvent, scenarioState, progression.Calendar.Day);
                }
            }
            catch
            {
                // Keep query/grade preparation atomic if content loading or
                // condition evaluation fails. Do not mask the actual error
                // by trying to abort an already-completed slot.
                scenarioState.RestoreSnapshot(beforeQuery);
                slot.AbortExecution();
                StoryMode.SetFault("Normal action execution failed.");
                throw;
            }
            slot.Complete(result.Grade);
            StoryMode.SetNormalResult(result);
            StoryMode.SetPendingFollowupEvent(executionEvent);
            if (executionEvent != null)
            {
                StoryMode.SetPhase(LovePlusStoryModePhase.ExecutingScenario);
                return new LovePlusScheduleExecution(slot.Slot, null, executionEvent);
            }
            StoryMode.SetPhase(LovePlusStoryModePhase.PresentingNormalResult);
            return new LovePlusScheduleExecution(slot.Slot, result, null);
        }

        // code.bin 4e2be4 -> 4cdcd0, AFTER resource/UI readiness, BEFORE
        // 4e35bc starts SD playback and the capability display timer. No RNG reroll.
        public LovePlusNormalActionResult SettleNormalResult()
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.PresentingNormalResult ||
                StoryMode.LastNormalResult == null)
                throw new InvalidOperationException("No normal-action result is awaiting settlement.");
            if (!StoryMode.LastNormalResult.NeedsSettlement) return StoryMode.LastNormalResult;
            var schedule = RequireSchedule();
            var slot = schedule.Slots.Last(value => value.State == LovePlusScheduleSlotState.Completed);
            // Legacy saves can lack the packed location record. The visit bit
            // is independent of the action's ability effects and slot advance.
            var result = normalActionResolver.ApplyResolved(slot.CommittedCandidate.Action,
                scenarioState, StoryMode.LastNormalResult,
                slot.CommittedCandidate.Action.Category == LovePlusCategory02ActionResolver.Category
                    ? LovePlusFriendOutingAbility.EffectIndex(
                        progression.IsRetrospectActive ? Math.Max(0, schedule.GameDay - 1) : schedule.GameDay,
                        StoryMode.Profile.BirthMonth, StoryMode.Profile.BirthDay, slot.Slot)
                    : -1,
                allowMissingVisitHistory: true);
            StoryMode.SetNormalResult(result);
            if (slot.Slot + 1 < progression.Calendar.DayPartsPerDay)
                progression.Calendar.AdvanceDayPart();
            // 4cdcd0 qualifies contacts after advancing; Mail then observes that byte.
            var ownerSlot = slot.Slot + 1;
            LovePlusFriendContactMailResolver.CompleteAction(progression, scenarioState, ownerSlot);
            LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, scenarioState, ownerSlot);
            return result;
        }

        public LovePlusEventState AcknowledgeNormalResult()
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.PresentingNormalResult)
            {
                throw new InvalidOperationException("No normal-action result is awaiting acknowledgement.");
            }
            if (StoryMode.LastNormalResult?.NeedsSettlement == true)
                throw new InvalidOperationException("Estimate resources/UI must be ready before acknowledging its result.");
            StoryMode.ClearNormalResult();
            if (StoryMode.PendingFollowupEvent != null)
            {
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    StoryMode.PendingFollowupEvent,
                    scenarioState,
                    progression.Calendar.Day);
                StoryMode.SetPhase(LovePlusStoryModePhase.ExecutingScenario);
                return StoryMode.PendingFollowupEvent.Copy();
            }
            AdvanceAfterCompletedSlot(effectsAlreadyCommitted: true);
            return null;
        }

        public void CompleteScheduledEvent()
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.ExecutingScenario)
            {
                throw new InvalidOperationException("No scheduled story event is executing.");
            }
            if (TryCompleteLoverSleepEvent()) return;
            if (TryCompleteLoverHomeInterrupt()) return;
            if (TryCompleteLoverHomeSecondary()) return;
            if (TryCompleteLoverAction()) return;
            RecordOrdinaryConfessionDate();
            if (StoryMode.PendingFollowupEvent != null)
            {
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                    StoryMode.PendingFollowupEvent,
                    scenarioState);
                if (StoryMode.CurrentDaySchedule == null)
                {
                    if (progression.FriendMode.IsEnding ||
                        progression.FriendMode.IsCompleted)
                    {
                        StoryMode.ClearPendingFollowupEvent();
                        CompleteFriendModeAfterEndingScript();
                        return;
                    }

                    // Publish dream completion before advancing the deferred
                    // sleep day. Legacy boundary saves already advanced it.
                    if (LovePlusNaturalDreamTransaction.CompleteDeferredDayAdvance(scenarioState, progression))
                        progression.FriendScheduleHistory.CommitDayAdvance(progression.Calendar.Day);
                    StoryMode.CompleteDayBoundaryEvent();
                    if (progression.FriendMode.IsActive &&
                        LovePlusFriendModeNativeRules.IsNoConfessionEndingForProgression(
                            progression, scenarioState))
                    {
                        StoryMode.BeginDayBoundaryEvent(
                            LovePlusFriendModeNativeRules.NoConfessionEndingEvent());
                        return;
                    }
                    BuildSchedule(LovePlusFriendModeDayKindResolver.Resolve(
                        progression.Calendar));
                    return;
                }
                StoryMode.ClearPendingFollowupEvent();
                if (progression.FriendMode.IsEnding ||
                    progression.FriendMode.IsCompleted)
                {
                    CompleteFriendModeAfterEndingScript();
                    return;
                }
                if (StoryMode.LastNormalResult?.NeedsSettlement == true)
                {
                    // ExecEventCommand 4e537c returns to the process stored at
                    // +6c (Friend Home sets 5d). Keep the current slot until
                    // Estimate resource readiness permits settlement.
                    StoryMode.SetPhase(LovePlusStoryModePhase.PresentingNormalResult);
                    return;
                }
                // Older saves can still contain an already-settled follow-up.
                AdvanceAfterCompletedSlot();
                return;
            }
            var slot = RequireExecutingSlot();
            if (!slot.CommittedCandidate.EventState.IsEvent)
            {
                throw new InvalidOperationException("Executing slot does not contain a story event.");
            }
            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                slot.CommittedCandidate.EventState,
                scenarioState);
            slot.Complete(LovePlusScheduleSlot.UnresolvedGrade);
            if (progression.FriendMode.IsEnding ||
                progression.FriendMode.IsCompleted)
            {
                CompleteFriendModeAfterEndingScript();
                return;
            }
            AdvanceCalendarWithinCurrentDay(slot);
            AdvanceAfterCompletedSlot();
        }

        private void RecordOrdinaryConfessionDate()
        {
            var ev = CurrentExecutingEvent;
            //4b13fc belongs to ordinary FriendModeHome (820d2c +58). Retrospect
            //uses820f7c +58 ->4bb170 and must neither overwrite its copied
            //Profile+34/+38 nor reset shared Lover cooking skills via263be8.
            if (ev == null || progression.IsRetrospectActive || (ev.Type == 2 && ev.Subtype == 0x22)) return;
            var coda = LovePlusFriendModeDayEndMailResolver.Resolve(scenarioState);
            if (coda.HasPendingMail)
            {
                progression.RecordProfileConfessionDate(checked((uint)coda.GirlSelector), CurrentNativeTime());
                //Ordinary FriendModeHome virtual+58, 4b15e0..4b1648:
                //  263be8 (initial cooking), 361360 (Map+53d reset),
                //  3c4b48 (active Friend quest/outing flags), 496480 (item 142/143).
                //The special ending/301 transition above is a different path.
                LovePlusLoverCookingInitialization.ApplyAcceptedCoda(scenarioState, scenarioState,
                    checked((uint)coda.GirlSelector));
                new LovePlusLoverClockRecoveryState(scenarioState).ObserveQuestTimeBits(0);
                LovePlusRetrospectReset.ApplyNativeCompletionFlagCleanup(scenarioState);
                var progressDay = new LovePlusProgressDayCounterState(scenarioState).ReadForFriend(progression);
                if (progressDay.HasValue)
                    LovePlusRetrospectReset.AwardFriendClearSpecialItem(scenarioState, progressDay.Value);
            }
        }

        private void CompleteFriendModeAfterEndingScript()
        {
            if (!progression.FriendMode.IsCompleted)
            {
                var raw = progression.FriendMode.RawGameOverValue;
                progression.FriendMode.Complete(
                    raw < LovePlusProgressionState.GirlCount
                        ? checked((int)raw)
                        : -1);
            }
            // 4bb218..4bb230 invokes 268e74 after the ending script has
            // finished. Native 301 alone must not initialize the Lover owner.
            // Existing legacy saves have no recoverable owner history and
            // deliberately remain unavailable rather than being reset here.
            var loverGirl = progression.FriendMode.LoverGirlId;
            var createdLover = false;
            var observedNow = CurrentNativeTime();
            // 4b594c..4b5954 clears the Retrospect coda/personality marker on ordinary Friend confession.
            if (loverGirl >= 0 && !progression.IsRetrospectActive)
                scenarioState.WriteBitFlag(0x040003a5u, 0);
            if (loverGirl >= 0 && progression.LoverMode.Availability ==
                LovePlusLoverStateAvailability.NotStarted)
            {
                LovePlusFirstRelationshipCompatibility.InitializeMissingOwners(progression, scenarioState);
                var transition = LovePlusLoverTransitionSource.FromFriend(progression.Relationship((uint)loverGirl));
                //268e74 follows26b7f0 with26abd0 from the actual ordinary
                //record+50. The portable scalar lives with the Scenario owner.
                if (LovePlusLoverHerNameSession.TryReadName(scenarioState, progression.LoverMode, loverGirl, out var callingName))
                    transition.byte_50 = callingName;
                //4b5960..4b5984 writes current RTC into Clock+38; confession start date is real RTC, not simulated Friend Calendar.
                progression.LoverMode.CompleteConfession(loverGirl,
                    progression.Relationship((uint)loverGirl),
                    LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(observedNow), transition);
                createdLover = true;
                LovePlusLoverActivityStatistics.InitializeNewRelationship(scenarioState);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(scenarioState, progression.LoverMode.GirlId);
                scenarioState.WriteSavedAppearance((uint)loverGirl, progression.LoverMode.Appearance.ToSavedAppearance());
            }
            StoryMode.CompleteFriendMode();
            if (createdLover) InitializeLoverHome(enterHome: false, observedTime: observedNow);
        }

        public void AbortScheduledEvent(string fault)
        {
            if (StoryMode.Phase != LovePlusStoryModePhase.ExecutingScenario)
            {
                throw new InvalidOperationException("No scheduled story event is executing.");
            }
            if (IsExecutingLoverSleepEvent)
                progression.LoverMode.CurrentSleep.RecordInterruption(fault);
            if (StoryMode.PendingFollowupEvent == null)
            {
                RequireExecutingSlot().AbortExecution();
            }
            StoryMode.SetFault(fault);
        }

        public void RecoverFromFault() => StoryMode.RecoverToPlanning();

        public void RecoverLoverHomeFromFault()
        {
            if (!progression.LoverMode.IsActive)
                throw new InvalidOperationException("Lover home fault recovery requires an active relationship.");
            StoryMode.RecoverLoverHomeFromFault();
        }

        public LovePlusEventState CurrentExecutingEvent
        {
            get
            {
                if (StoryMode.PendingFollowupEvent != null)
                {
                    return StoryMode.PendingFollowupEvent.Copy();
                }
                var slot = RequireSchedule().Slots.SingleOrDefault(value =>
                    value.State == LovePlusScheduleSlotState.Executing);
                return slot?.CommittedCandidate.EventState.Copy();
            }
        }

        private void AdvanceCalendarWithinCurrentDay(LovePlusScheduleSlot completedSlot)
        {
            var nextSlot = completedSlot.CommittedCandidate.Action.Category ==
                LovePlusFriendModeNativeContract.DateOwnerAdvanceCategory
                ? LovePlusFriendModeNativeContract.DateOwnerDestinationSlot
                : completedSlot.Slot + 1;
            // Original 4cdcd0 assigns owner=3 for category18, bypassing the
            // intervening rows. Completed/grade5 here is portable save-state
            // bookkeeping, NOT execution of those scripts or their effects.
            var schedule = RequireSchedule();
            for (var index = completedSlot.Slot + 1; index < nextSlot; index++)
            {
                var skipped = schedule.Slots[index];
                if (skipped.State != LovePlusScheduleSlotState.Committed ||
                    skipped.CommittedCandidate.Source != LovePlusScheduleCandidateSource.ForcedSpecial ||
                    skipped.CommittedCandidate.Action.Category !=
                        LovePlusFriendModeNativeContract.DateOwnerAdvanceCategory)
                    throw new InvalidOperationException("Date continuation is not a committed date placeholder.");
            }
            for (var index = completedSlot.Slot + 1; index < nextSlot; index++)
            {
                var skipped = schedule.Slots[index];
                skipped.BeginExecution();
                skipped.Complete(LovePlusScheduleSlot.UnresolvedGrade);
            }
            if (nextSlot < progression.Calendar.DayPartsPerDay)
            {
                while (progression.Calendar.DayPart < nextSlot)
                    progression.Calendar.AdvanceDayPart();
            }
        }

        private void AdvanceAfterCompletedSlot(bool effectsAlreadyCommitted = false)
        {
            var schedule = RequireSchedule();
            if (!effectsAlreadyCommitted)
            {
                var ownerSlot = schedule.IsComplete
                    ? LovePlusCalendarState.OriginalDayPartCount : progression.Calendar.DayPart;
                // 4cdcd0 qualifies after advancing. Mail then observes the final
                // owner once; date placeholders are not intermediate actions.
                LovePlusFriendContactMailResolver.CompleteAction(progression, scenarioState, ownerSlot);
                LovePlusFriendQuestMailResolver.ObserveOwnerSlot(progression, scenarioState, ownerSlot);
            }
            if (schedule.IsComplete)
            {
                StoryMode.CompleteDay();
                return;
            }
            StoryMode.SetPhase(LovePlusStoryModePhase.ReadyToExecute);
        }

        private LovePlusDaySchedule RequireSchedule() =>
            StoryMode.CurrentDaySchedule ??
            throw new InvalidOperationException("Story Mode has no current day schedule.");

        private static bool SamePlanningDirectory(LovePlusDaySchedule left, LovePlusDaySchedule right)
        {
            if (left.DayKind != right.DayKind || left.Slots.Count != right.Slots.Count) return false;
            for (var slot = 0; slot < left.Slots.Count; slot++)
            {
                var a = left.Slots[slot];
                var b = right.Slots[slot];
                if (a.Slot != b.Slot || a.Candidates.Count != b.Candidates.Count) return false;
                for (var index = 0; index < a.Candidates.Count; index++)
                {
                    var x = a.Candidates[index];
                    var y = b.Candidates[index];
                    if (x.Source != y.Source || x.Action.Category != y.Action.Category ||
                        x.Action.Variant != y.Action.Variant || x.Action.Extra != y.Action.Extra ||
                        x.EventState.Type != y.EventState.Type || x.EventState.Subtype != y.EventState.Subtype ||
                        x.EventState.Token != y.EventState.Token || x.EventState.HeroineIndex != y.EventState.HeroineIndex ||
                        x.EventState.SchedulePreviewMarker != y.EventState.SchedulePreviewMarker ||
                        x.EventState.MetadataIndex != y.EventState.MetadataIndex ||
                        x.EventState.StableEventId != y.EventState.StableEventId) return false;
                }
            }
            return true;
        }

        private LovePlusScheduleSlot RequireExecutingSlot()
        {
            var executing = RequireSchedule().Slots.SingleOrDefault(value =>
                value.State == LovePlusScheduleSlotState.Executing);
            return executing ?? throw new InvalidOperationException(
                "Story Mode has no executing schedule slot.");
        }
    }
}
