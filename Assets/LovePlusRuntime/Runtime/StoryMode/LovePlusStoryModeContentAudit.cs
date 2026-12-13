using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed class LovePlusStoryModeAuditIssue
    {
        public LovePlusStoryModeAuditIssue(string code, string detail)
        {
            if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(detail))
            {
                throw new ArgumentException("Story Mode audit issue is incomplete.");
            }
            Code = code;
            Detail = detail;
        }

        public string Code { get; }
        public string Detail { get; }
        public override string ToString() => Code + ": " + Detail;
    }

    public sealed class LovePlusStoryModeOriginalEvidence
    {
        public LovePlusStoryModeOriginalEvidence(
            bool eventTokenRoutesRecovered,
            bool category02VariantRecovered,
            bool dynamicGradeInputRecovered,
            bool abilityWritebackFactorRecovered,
            bool specialDayKindCalendarRecovered,
            bool friendConditionDynamicInputsRecovered,
            bool originalDisplayLabelsRecovered,
            bool friendModeCommandSemanticsRecovered,
            bool contactQualificationRecovered,
            bool mailContentRoutesRecovered,
            bool telephoneSequenceRecovered,
            bool friendModeEndingTransitionRecovered)
        {
            EventTokenRoutesRecovered = eventTokenRoutesRecovered;
            Category02VariantRecovered = category02VariantRecovered;
            DynamicGradeInputRecovered = dynamicGradeInputRecovered;
            AbilityWritebackFactorRecovered = abilityWritebackFactorRecovered;
            SpecialDayKindCalendarRecovered = specialDayKindCalendarRecovered;
            FriendConditionDynamicInputsRecovered = friendConditionDynamicInputsRecovered;
            OriginalDisplayLabelsRecovered = originalDisplayLabelsRecovered;
            FriendModeCommandSemanticsRecovered = friendModeCommandSemanticsRecovered;
            ContactQualificationRecovered = contactQualificationRecovered;
            MailContentRoutesRecovered = mailContentRoutesRecovered;
            TelephoneSequenceRecovered = telephoneSequenceRecovered;
            FriendModeEndingTransitionRecovered = friendModeEndingTransitionRecovered;
        }

        public bool EventTokenRoutesRecovered { get; }
        public bool Category02VariantRecovered { get; }
        public bool DynamicGradeInputRecovered { get; }
        public bool AbilityWritebackFactorRecovered { get; }
        public bool SpecialDayKindCalendarRecovered { get; }
        public bool FriendConditionDynamicInputsRecovered { get; }
        public bool OriginalDisplayLabelsRecovered { get; }
        public bool FriendModeCommandSemanticsRecovered { get; }
        public bool ContactQualificationRecovered { get; }
        public bool MailContentRoutesRecovered { get; }
        public bool TelephoneSequenceRecovered { get; }
        public bool FriendModeEndingTransitionRecovered { get; }

        public static LovePlusStoryModeOriginalEvidence Current => new LovePlusStoryModeOriginalEvidence(
            eventTokenRoutesRecovered: true,
            category02VariantRecovered: true,
            dynamicGradeInputRecovered: true,
            abilityWritebackFactorRecovered: true,
            specialDayKindCalendarRecovered: true,
            // Selector 114's normal-Friend producer remains unresolved.
            friendConditionDynamicInputsRecovered: false,
            originalDisplayLabelsRecovered: true,
            friendModeCommandSemanticsRecovered: true,
            contactQualificationRecovered: true,
            // Receipt/menu gates are recovered; page-owner timing is not.
            mailContentRoutesRecovered: false,
            // Friend Home does not dispatch outgoing TelephoneSequence.
            // Its mode boundary is verified, not a claim to implement Lover.
            telephoneSequenceRecovered: true,
            friendModeEndingTransitionRecovered: true);
    }

    public sealed class LovePlusStoryModeContentAuditResult
    {
        internal LovePlusStoryModeContentAuditResult(
            IEnumerable<LovePlusStoryModeAuditIssue> developmentErrors,
            IEnumerable<LovePlusStoryModeAuditIssue> releaseBlockers)
        {
            DevelopmentErrors = Array.AsReadOnly(developmentErrors.ToArray());
            ReleaseBlockers = Array.AsReadOnly(releaseBlockers.ToArray());
        }

        public IReadOnlyList<LovePlusStoryModeAuditIssue> DevelopmentErrors { get; }
        public IReadOnlyList<LovePlusStoryModeAuditIssue> ReleaseBlockers { get; }
        public bool DevelopmentReady => DevelopmentErrors.Count == 0;
        public bool ReleaseReady => DevelopmentReady && ReleaseBlockers.Count == 0;
    }

    public static class LovePlusStoryModeContentAudit
    {
        public static LovePlusStoryModeContentAuditResult Run(
            LovePlusScheduleContent content,
            LovePlusStoryScenarioRouteCatalog routes,
            LovePlusStoryModeOriginalEvidence evidence)
        {
            if (content == null)
            {
                throw new ArgumentNullException(nameof(content));
            }
            if (routes == null)
            {
                throw new ArgumentNullException(nameof(routes));
            }
            if (evidence == null)
            {
                throw new ArgumentNullException(nameof(evidence));
            }

            var developmentErrors = new List<LovePlusStoryModeAuditIssue>();
            var releaseBlockers = new List<LovePlusStoryModeAuditIssue>();
            var actionTuples = content.NormalActions.GroupBy(value => new
            {
                value.Action.Category,
                value.Action.Variant,
                value.Action.Extra
            });
            if (actionTuples.Any(group => group.Count() != 1))
            {
                Add(developmentErrors, "NORMAL_ACTION_TUPLE_DUPLICATE",
                    "More than one normal action owns the same category/variant/extra tuple.");
            }

            foreach (var condition in content.EventConditions)
            {
                if (!routes.TryResolve(condition.EventState.Token, out var route))
                {
                    Add(developmentErrors, "EVENT_ROUTE_MISSING",
                        $"{condition.Id} has no route for token 0x{condition.EventState.Token:x16}.");
                    continue;
                }
                if (!string.Equals(
                        route.StableEventId,
                        condition.EventState.StableEventId,
                        StringComparison.Ordinal))
                {
                    Add(developmentErrors, "EVENT_ROUTE_ID_MISMATCH",
                        $"{condition.Id} does not match route {route.StableEventId}.");
                }
            }
            var generatedEvents = Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                // Packaged narration routes, NOT proof of a schedule producer.
                .Select(girl => new {
                    Token = LovePlusFriendModeContactExchangeResolver.TokenForGirl(girl),
                    StableEventId = LovePlusFriendModeContactExchangeResolver.EventIdForGirl(girl)
                })
                .ToArray();
            foreach (var generatedEvent in generatedEvents)
            {
                if (!routes.TryResolve(generatedEvent.Token, out var route))
                {
                    Add(developmentErrors, "EVENT_ROUTE_MISSING",
                        $"{generatedEvent.StableEventId} has no catalogued narration route " +
                        $"for token 0x{generatedEvent.Token:x16}.");
                }
                else if (!string.Equals(
                             route.StableEventId,
                             generatedEvent.StableEventId,
                             StringComparison.Ordinal))
                {
                    Add(developmentErrors, "EVENT_ROUTE_ID_MISMATCH",
                        $"{generatedEvent.StableEventId} does not match route " +
                        $"{route.StableEventId}.");
                }
            }
            var eventTokens = new HashSet<ulong>(content.EventConditions.Select(value =>
                value.EventState.Token).Concat(generatedEvents.Select(value => value.Token)));
            foreach (var route in routes.Routes.Where(value => !eventTokens.Contains(value.Token)))
            {
                Add(developmentErrors, "ORPHAN_ROUTE",
                    $"{route.StableEventId} is not generated by any event condition.");
            }
            var heroineCoverage = content.EventConditions
                .Select(value => value.EventState.HeroineIndex)
                .Where(value => value >= 0)
                .Distinct()
                .OrderBy(value => value)
                .ToArray();
            if (!heroineCoverage.SequenceEqual(new[] { 0, 1, 2 }))
            {
                Add(developmentErrors, "HEROINE_COVERAGE_INCOMPLETE",
                    "Scheduled development coverage must include heroine indices 0, 1 and 2.");
            }

            foreach (var action in content.NormalActions.Where(value =>
                         value.Status != LovePlusStoryContentStatus.Verified))
            {
                Add(releaseBlockers, "PROVISIONAL_NORMAL_ACTION", action.Id);
            }
            foreach (var condition in content.EventConditions.Where(value =>
                         value.Status != LovePlusStoryContentStatus.Verified &&
                         !value.DevelopmentFallbackOnly))
            {
                Add(releaseBlockers, "PROVISIONAL_EVENT_CONDITION", condition.Id);
            }
            foreach (var condition in content.EventConditions.Where(value =>
                         value.DevelopmentFallbackOnly &&
                         value.Kind == LovePlusScheduleEventKind.ForcedSpecial))
            {
                Add(developmentErrors, "DEVELOPMENT_FALLBACK_REACHABLE",
                    condition.Id + " is forced and would execute in the production scheduler.");
            }
            foreach (var route in routes.Routes.Where(value =>
                         value.Status != LovePlusStoryContentStatus.Verified))
            {
                Add(releaseBlockers, "PROVISIONAL_SCENARIO_ROUTE", route.StableEventId);
            }

            AddEvidenceBlocker(releaseBlockers, evidence.EventTokenRoutesRecovered,
                "ORIGINAL_EVENT_TOKEN_MAP_UNRESOLVED",
                "Original EventState tokens are not mapped to final script/object/entry identities.");
            AddEvidenceBlocker(releaseBlockers, evidence.Category02VariantRecovered,
                "CATEGORY_02_VARIANT_UNRESOLVED",
                "The category-0x02 variant/extra producer is not recovered.");
            AddEvidenceBlocker(releaseBlockers, evidence.DynamicGradeInputRecovered,
                "DYNAMIC_GRADE_INPUT_UNRESOLVED",
                "The signed state input for dynamic grade bias is unknown.");
            AddEvidenceBlocker(releaseBlockers, evidence.AbilityWritebackFactorRecovered,
                "ABILITY_WRITEBACK_FACTOR_UNRESOLVED",
                "The additional factor at code.bin 0x0048e430 is unknown.");
            AddEvidenceBlocker(releaseBlockers, evidence.SpecialDayKindCalendarRecovered,
                "SPECIAL_DAY_KIND_CALENDAR_UNRESOLVED",
                "Friend Mode special day-kind calendar rules are not fully recovered.");
            AddEvidenceBlocker(releaseBlockers, evidence.FriendConditionDynamicInputsRecovered,
                "FRIEND_MODE_CONDITION_DYNAMIC_INPUTS_UNRESOLVED",
                "Friend Mode selector 114 still has an unresolved normal-Friend state producer.");
            AddEvidenceBlocker(releaseBlockers, evidence.OriginalDisplayLabelsRecovered,
                "ORIGINAL_DISPLAY_LABELS_UNRESOLVED",
                "Original ability and action display labels are not fully cross-verified.");
            AddEvidenceBlocker(releaseBlockers, evidence.FriendModeCommandSemanticsRecovered,
                "FRIEND_MODE_COMMAND_SEMANTICS_UNRESOLVED",
                "Friend Mode relationship command semantics are not fully recovered from " +
                "their native handlers.");
            AddEvidenceBlocker(releaseBlockers, evidence.ContactQualificationRecovered,
                "FRIEND_MODE_CONTACT_QUALIFICATION_UNRESOLVED",
                "Friend contact qualification, mail delivery and telephone gates are not fully recovered.");
            AddEvidenceBlocker(releaseBlockers, evidence.MailContentRoutesRecovered,
                "FRIEND_MODE_MAIL_CONTENT_ROUTES_UNRESOLVED",
                "Friend-reachable mail condition, text, sendinfo, reply selection, " +
                "relationship effects and clock-probability routes are not fully recovered.");
            AddEvidenceBlocker(releaseBlockers, evidence.TelephoneSequenceRecovered,
                "FRIEND_MODE_TELEPHONE_SEQUENCE_UNRESOLVED",
                "Friend versus RealTime outgoing telephone boundary is not verified; " +
                "Lover/date telephone types remain out of scope.");
            AddEvidenceBlocker(releaseBlockers, evidence.FriendModeEndingTransitionRecovered,
                "FRIEND_MODE_ENDING_TRANSITION_UNRESOLVED",
                "friendModeSetGameOver result arguments and the FriendModeCompleted boundary " +
                "are not recovered.");

            foreach (var error in developmentErrors)
            {
                Add(releaseBlockers, error.Code, error.Detail);
            }
            return new LovePlusStoryModeContentAuditResult(
                developmentErrors,
                releaseBlockers);
        }

        private static void AddEvidenceBlocker(
            ICollection<LovePlusStoryModeAuditIssue> blockers,
            bool recovered,
            string code,
            string detail)
        {
            if (!recovered)
            {
                Add(blockers, code, detail);
            }
        }

        private static void Add(
            ICollection<LovePlusStoryModeAuditIssue> issues,
            string code,
            string detail)
        {
            issues.Add(new LovePlusStoryModeAuditIssue(code, detail));
        }
    }
}
