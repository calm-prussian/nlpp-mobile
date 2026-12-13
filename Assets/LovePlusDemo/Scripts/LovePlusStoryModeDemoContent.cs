using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    /// <summary>
    /// Story Mode host content. Ordinary candidates and their base effects come
    /// from the hash-locked original action.btbl; scheduled event tokens remain
    /// evidence-gated separately.
    /// </summary>
    public static class LovePlusStoryModeDemoContent
    {
        // Exact SBN2 plaintext route identities plus entry selector zero. The
        // surrounding daily eligibility remains provisional, but EventState no
        // longer substitutes host-only 0x4c50534d... identifiers.
        public const ulong OriginalManakaTennisToken = 0x1400010000040000ul;
        public const ulong OriginalRinkoLibraryToken = 0x0b00000000040000ul;
        public const ulong OriginalNeneRestaurantToken = 0x0100000000040000ul;
        public const ulong OriginalManakaClubBurgerToken = 0x140001000a040000ul;
        public const ulong OriginalManakaRestaurantTalkToken = 0x1400010028040000ul;
        public const ulong OriginalManakaDoublesNoticeToken = 0x1400010032040000ul;
        public const ulong OriginalManakaDoublesDayToken = 0x140001005a040000ul;
        public const string ManakaContactExchangeEventId =
            LovePlusFriendModeContactExchangeResolver.ManakaEventId;
        public const string RinkoContactExchangeEventId =
            LovePlusFriendModeContactExchangeResolver.RinkoEventId;
        public const string NeneContactExchangeEventId =
            LovePlusFriendModeContactExchangeResolver.NeneEventId;
        public const string DevelopmentManakaTennisEventId =
            "story-mode-dev:manaka:t001-object0";
        public const string DevelopmentRinkoLibraryEventId =
            "story-mode-dev:rinko:k000-object0";
        public const string DevelopmentNeneRestaurantEventId =
            "story-mode-dev:nene:a000-object0";
        public const string DevelopmentManakaClubBurgerEventId =
            "story-mode-dev:manaka:t001-object1";
        public const string DevelopmentManakaRestaurantTalkEventId =
            "story-mode-dev:manaka:t001-object4";
        public const string DevelopmentManakaDoublesNoticeEventId =
            "story-mode-dev:manaka:t001-object5";
        public const string DevelopmentManakaDoublesDayEventId =
            "story-mode-dev:manaka:t001-object12";
        public static LovePlusScheduleContent Create() =>
            new LovePlusScheduleContent(
                CreateOriginalActions(),
                new[]
                {
                    new LovePlusStoryEventCondition(
                        DevelopmentManakaTennisEventId,
                        LovePlusScheduleEventKind.PartQuest,
                        new LovePlusScheduleAction(0x23),
                        new LovePlusEventState(
                            2,
                            0x20,
                            OriginalManakaTennisToken,
                            heroineIndex: 0,
                            metadataIndex: 0,
                            stableEventId: DevelopmentManakaTennisEventId),
                        notBeforeDay: 0,
                        notAfterDay: int.MaxValue,
                        dayKinds: Array.Empty<int>(),
                        slots: new[] { 0 },
                        minimumAbilities: null,
                        minimumFriendship: -1,
                        minimumTokimeki: -1,
                        priority: 100,
                        requiredFlags: null,
                        status: LovePlusStoryContentStatus.Provisional,
                        evidence:
                            "M5 development route remains eligible until completed; " +
                            "t001/object0 token identity is verified but the original " +
                            "eligibility is not recovered",
                        developmentFallbackOnly: true),
                    new LovePlusStoryEventCondition(
                        DevelopmentRinkoLibraryEventId,
                        LovePlusScheduleEventKind.PartQuest,
                        new LovePlusScheduleAction(0x23),
                        new LovePlusEventState(
                            2,
                            0x20,
                            OriginalRinkoLibraryToken,
                            heroineIndex: 1,
                            metadataIndex: 1,
                            stableEventId: DevelopmentRinkoLibraryEventId),
                        notBeforeDay: 0,
                        notAfterDay: int.MaxValue,
                        dayKinds: Array.Empty<int>(),
                        slots: new[] { 1 },
                        minimumAbilities: null,
                        minimumFriendship: -1,
                        minimumTokimeki: -1,
                        priority: 100,
                        requiredFlags: null,
                        status: LovePlusStoryContentStatus.Provisional,
                        evidence:
                            "M8 development coverage remains eligible until completed; " +
                            "k000/object0 identity is verified, but " +
                            "this introduction replay is not an original daily-event mapping",
                        developmentFallbackOnly: true),
                    new LovePlusStoryEventCondition(
                        DevelopmentNeneRestaurantEventId,
                        LovePlusScheduleEventKind.PartQuest,
                        new LovePlusScheduleAction(0x23),
                        new LovePlusEventState(
                            2,
                            0x20,
                            OriginalNeneRestaurantToken,
                            heroineIndex: 2,
                            metadataIndex: 2,
                            stableEventId: DevelopmentNeneRestaurantEventId),
                        notBeforeDay: 0,
                        notAfterDay: int.MaxValue,
                        dayKinds: Array.Empty<int>(),
                        slots: new[] { 2 },
                        minimumAbilities: null,
                        minimumFriendship: -1,
                        minimumTokimeki: -1,
                        priority: 100,
                        requiredFlags: null,
                        status: LovePlusStoryContentStatus.Provisional,
                        evidence:
                            "M8 development coverage remains eligible until completed; " +
                            "a000/object0 identity is verified, but " +
                            "this introduction replay is not an original daily-event mapping",
                        developmentFallbackOnly: true),
                    ManakaFollowup(
                        DevelopmentManakaClubBurgerEventId,
                        OriginalManakaClubBurgerToken,
                        DevelopmentManakaTennisEventId,
                        "t001/object1 follows object0 in the approved M10 demo graph"),
                    ManakaFollowup(
                        DevelopmentManakaRestaurantTalkEventId,
                        OriginalManakaRestaurantTalkToken,
                        DevelopmentManakaClubBurgerEventId,
                        "t001/object4 follows object1 in the approved M10 demo graph"),
                    ManakaFollowup(
                        DevelopmentManakaDoublesNoticeEventId,
                        OriginalManakaDoublesNoticeToken,
                        DevelopmentManakaRestaurantTalkEventId,
                        "t001/object5 follows object4 in the approved M10 demo graph"),
                    ManakaFollowup(
                        DevelopmentManakaDoublesDayEventId,
                        OriginalManakaDoublesDayToken,
                        DevelopmentManakaDoublesNoticeEventId,
                        "t001/object12 follows object5 in the approved M10 demo graph")
                });

        public static LovePlusStoryScenarioRouteCatalog CreateRouteCatalog() =>
            new LovePlusStoryScenarioRouteCatalog(new[]
            {
                new LovePlusStoryScenarioRoute(
                    OriginalManakaTennisToken,
                    DevelopmentManakaTennisEventId,
                    "lp2:NLP_01:t001",
                    objectIndex: 0,
                    entrySelector: 0,
                    scenarioIrFile: "NLP_01_t001_object0.scenario.json",
                    status: LovePlusStoryContentStatus.Verified,
                    evidence:
                        "SBN2 route 0x1400010000040000 resolves NLP_01/t001 object0, " +
                        "entry selector 0 through code.bin 0x006ef3c4"),
                new LovePlusStoryScenarioRoute(
                    OriginalRinkoLibraryToken,
                    DevelopmentRinkoLibraryEventId,
                    "lp2:script:k000",
                    objectIndex: 0,
                    entrySelector: 0,
                    scenarioIrFile: "script_k000.scenario.json",
                    status: LovePlusStoryContentStatus.Verified,
                    evidence:
                        "SBN2 route 0x0b00000000040000 resolves script/k000 object0, " +
                        "entry selector 0 through code.bin 0x006ef3c4"),
                new LovePlusStoryScenarioRoute(
                    OriginalNeneRestaurantToken,
                    DevelopmentNeneRestaurantEventId,
                    "lp2:script:a000",
                    objectIndex: 0,
                    entrySelector: 0,
                    scenarioIrFile: "script_a000.scenario.json",
                    status: LovePlusStoryContentStatus.Verified,
                    evidence:
                        "SBN2 route 0x0100000000040000 resolves script/a000 object0, " +
                        "entry selector 0 through code.bin 0x006ef3c4"),
                ContactExchangeRoute(0, ManakaContactExchangeEventId),
                ContactExchangeRoute(1, RinkoContactExchangeEventId),
                ContactExchangeRoute(2, NeneContactExchangeEventId),
                ManakaFollowupRoute(
                    OriginalManakaClubBurgerToken,
                    DevelopmentManakaClubBurgerEventId,
                    objectIndex: 1),
                ManakaFollowupRoute(
                    OriginalManakaRestaurantTalkToken,
                    DevelopmentManakaRestaurantTalkEventId,
                    objectIndex: 4),
                ManakaFollowupRoute(
                    OriginalManakaDoublesNoticeToken,
                    DevelopmentManakaDoublesNoticeEventId,
                    objectIndex: 5),
                ManakaFollowupRoute(
                    OriginalManakaDoublesDayToken,
                    DevelopmentManakaDoublesDayEventId,
                    objectIndex: 12)
            });

        private static LovePlusStoryScenarioRoute ContactExchangeRoute(
            int girlSelector,
            string eventId) =>
            new LovePlusStoryScenarioRoute(
                LovePlusFriendModeContactExchangeResolver.TokenForGirl(girlSelector),
                eventId,
                "lp2:script:p050",
                objectIndex: girlSelector,
                entrySelector: 0,
                scenarioIrFile: "script_p050.scenario.json",
                status: LovePlusStoryContentStatus.Verified,
                evidence:
                    $"SBN2 route token resolves script/p050 object{girlSelector}; " +
                    "host completion persists the matching heroine contact");

        private static LovePlusStoryEventCondition ManakaFollowup(
            string eventId,
            ulong token,
            string requiredEventId,
            string evidence) =>
            new LovePlusStoryEventCondition(
                eventId,
                LovePlusScheduleEventKind.PartQuest,
                new LovePlusScheduleAction(0x23),
                new LovePlusEventState(
                    2,
                    0x20,
                    token,
                    heroineIndex: 0,
                    metadataIndex: 0,
                    stableEventId: eventId),
                notBeforeDay: 0,
                notAfterDay: int.MaxValue,
                dayKinds: Array.Empty<int>(),
                slots: new[] { 0 },
                minimumAbilities: null,
                minimumFriendship: -1,
                minimumTokimeki: -1,
                priority: 100,
                requiredFlags: null,
                status: LovePlusStoryContentStatus.Provisional,
                evidence:
                    evidence + "; this is a curated demo sequence, not a recovered " +
                    "original scheduler condition",
                requiredCompletedEventIds: new[] { requiredEventId },
                developmentFallbackOnly: true);

        private static LovePlusStoryScenarioRoute ManakaFollowupRoute(
            ulong token,
            string eventId,
            int objectIndex) =>
            new LovePlusStoryScenarioRoute(
                token,
                eventId,
                "lp2:NLP_01:t001",
                objectIndex,
                entrySelector: 0,
                scenarioIrFile: $"NLP_01_t001_object{objectIndex}.scenario.json",
                status: LovePlusStoryContentStatus.Verified,
                evidence:
                    "SBN2 plaintext route and object identity resolve through code.bin " +
                    "0x006ef3c4; daily eligibility remains gated by the separate condition");

        private static IEnumerable<LovePlusNormalActionDefinition> CreateOriginalActions()
        {
            for (var row = 0;
                 row < LovePlusStoryActionContract.OrdinaryCategories.Length;
                 row++)
            {
                var category = LovePlusStoryActionContract.OrdinaryCategories[row];
                var packed = new int[LovePlusPlayerAbilityState.AbilityCount];
                for (var ability = 0; ability < packed.Length; ability++)
                {
                    packed[ability] = LovePlusStoryActionContract
                        .PackedAbilityParameters[row, ability];
                }
                yield return Action(
                    $"original-{category:x2}",
                    LovePlusOriginalActionDisplayCatalog.ForCategory(category),
                    category,
                    packed,
                    LovePlusStoryActionContract.ActionPoints[row],
                    LovePlusStoryActionContract.FatiguePoints[row],
                    LovePlusStoryContentStatus.Verified,
                    category == LovePlusCategory02ActionResolver.Category
                        ? "Generated action.btbl display row; FUN_004df22c resolves " +
                          "and persists its exact variant/extra tuple when committed"
                        : "Generated from hash-locked action.btbl LIST/PRAM/DATA; " +
                          "Friend low-byte lane and native grade/writeback are verified");
            }
        }

        private static LovePlusNormalActionDefinition Action(
            string id,
            string displayName,
            byte category,
            IReadOnlyList<int> baseDeltas,
            int actionPoint,
            int fatiguePoint,
            LovePlusStoryContentStatus status = LovePlusStoryContentStatus.Verified,
            string evidence = null)
        {
            var friendModeDeltas = baseDeltas
                .Select(LovePlusOriginalAbilityEffectResolver.DecodeFriendModeParameter)
                .ToArray();
            return new LovePlusNormalActionDefinition(
                id,
                displayName,
                new LovePlusScheduleAction(category),
                Array.Empty<int>(),
                Array.Empty<int>(),
                LovePlusStoryActionContract.GradeWeights,
                new IReadOnlyList<int>[]
                {
                    Scale(friendModeDeltas, LovePlusStoryActionContract.GradeMultipliers[0]),
                    Scale(friendModeDeltas, LovePlusStoryActionContract.GradeMultipliers[1]),
                    Scale(friendModeDeltas, LovePlusStoryActionContract.GradeMultipliers[2]),
                    Scale(friendModeDeltas, LovePlusStoryActionContract.GradeMultipliers[3]),
                    Scale(friendModeDeltas, LovePlusStoryActionContract.GradeMultipliers[4])
                },
                actionPoint,
                fatiguePoint,
                status,
                evidence ?? "action.btbl SHA-256 b366bdd; packed PRAM signed high-byte values through Friend vtable 0x008062d0 and ARM 0x001ffd30",
                CreateAvailability(category));
        }

        private static int[] Scale(IReadOnlyList<int> values, float scale)
        {
            var result = new int[LovePlusPlayerAbilityState.AbilityCount];
            for (var index = 0; index < result.Length; index++)
            {
                result[index] = values[index] > 0
                    ? checked((int)(values[index] * scale))
                    : values[index];
            }
            return result;
        }

        private static LovePlusScheduleAvailability[] CreateAvailability(byte category)
        {
            var result = new List<LovePlusScheduleAvailability>();
            var original = LovePlusStoryActionContract.DaySlotCategories;
            for (var dayKind = 0; dayKind < original.Length; dayKind++)
            {
                for (var slot = 0; slot < original[dayKind].Length; slot++)
                {
                    var categories = original[dayKind][slot];
                    for (var order = 0; order < categories.Length; order++)
                    {
                        if (categories[order] == category)
                        {
                            result.Add(new LovePlusScheduleAvailability(dayKind, slot, order));
                        }
                    }
                }
            }
            return result.ToArray();
        }

    }
}
