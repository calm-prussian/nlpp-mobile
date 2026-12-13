using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendConditionDatabaseSmokeTest
    {
        [MenuItem("LovePlus/Tests/Run Friend Condition Database Smoke Test")]
        public static void RunFromMenu() => Run();

        public static void RunFromCommandLine()
        {
            Run();
            Debug.Log("LOVEPLUS_FRIEND_CONDITION_DATABASE_OK");
        }

        private static void Run()
        {
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            Require(ReferenceEquals(database, LovePlusFriendConditionDatabase.LoadFromResources()),
                "Navigation reparses the same immutable condition asset.");
            Require(
                database.Results.Count == LovePlusFriendConditionDatabase.OriginalResultCount &&
                database.Predicates.Count == LovePlusFriendConditionDatabase.OriginalPredicateCount &&
                database.QueryCount == LovePlusFriendConditionDatabase.OriginalQueryCount &&
                database.NodeCount == LovePlusFriendConditionDatabase.OriginalNodeCount,
                "Original STAT chunk counts changed.");
            Require(
                LovePlusFriendConditionDatabase.NameHash(
                    "condition_142tkn_friend_part_quest_noicon") == 0x6dc584f8u &&
                database.ContainsQuery("condition_037tkn_special_day_friend") &&
                !database.ContainsQuery("condition_missing"),
                "Original FNV-1 name lookup changed.");

            var noIcon = database.AllPossibleResults(
                "condition_142tkn_friend_part_quest_noicon");
            var timeState = new ScenarioGameState();
            var timeProgression = new LovePlusProgressionState(day: 5);
            var timeContext = new LovePlusFriendConditionContext(timeProgression, timeState,
                new LovePlusPlayerAbilityState(timeState), 1, 0, 0x22, 0);
            var noCooldown = database.Predicates.Single(value => value.Index == 736);
            timeState.WriteBitFlag(noCooldown.Argument, 1);
            Require(timeContext.Evaluate(noCooldown), "time predicate must not read same-ID bit flag");
            LovePlusFriendTimeFlags.SetClock(timeState, 5, 8);
            //Original TIME reads statistics+24, not the saved zero-based clock.
            LovePlusFriendTimeFlags.Add(timeState, noCooldown.Argument, 0,
                checked((uint)LovePlusFriendModeNativeRules.FriendProgressDayCounter(timeProgression.Calendar.Day)), 1);
            Require(!timeContext.Evaluate(noCooldown), "time predicate reads native inclusive deadline");
            timeProgression.Calendar.AdvanceDay();
            Require(timeContext.Evaluate(noCooldown), "time predicate expires with current day, not saved clock");
            Require(
                noIcon.Count == 15 &&
                noIcon.Any(value =>
                    value.Index == 9157 && value.Token == 0x1403cb04b0000002ul) &&
                noIcon.Any(value =>
                    value.Index == 9171 && value.Token == 0x1403cb053c000002ul),
                "Original no-icon part-quest result closure changed.");

            var interrupt = database.AllPossibleResults(
                "condition_920tkn_friend_interrupt_encounter");
            Require(
                interrupt.Select(value => value.Token).Distinct().Count() == 8 &&
                interrupt.Any(value => value.Token == 0x1403980000040000ul) &&
                interrupt.Any(value => value.Token == 0x140398000d040000ul),
                "Original interrupt-encounter route closure changed.");
            Require(
                database.Evaluate(
                    "condition_922tkn_friend_go_school_encounter", _ => false).Count == 0,
                "A failed root predicate still emitted a result.");

            TestOriginalScheduleQueries(database);
            TestQuestProposalRequiresIntroducedGirls(database);
            TestOriginalQuestRouteOwnerArrangement();
            TestOriginalQuestMutualExclusionGroups();
            TestOriginalQuestDeadline(database);
            TestOriginalSpecialDayQueries(database);
            TestOriginalFirstAppearance(database);
            TestOriginalPreviousActionAxis(database);
            TestOriginalPostActionEncounter(database);
            TestPostActionNoIconDescriptor(database);
            TestHeroineActionCategories(database);
            TestFriendQuerySelectorClosure(database);
            TestOriginalMeetCheck(database);
            TestOriginalSeasonAndRelationshipPreviewAxes(database);
            TestOriginalSleepDream(database);
        }

        private static void TestOriginalSleepDream(
            LovePlusFriendConditionDatabase database)
        {
            var dreamTokens = new[]
            {
                0x14002a0000000000ul,
                0x0b002a0000000000ul,
                0x01002a0000000000ul
            };
            var dreamFlags = new[]
            {
                0x940008adu,
                0x8b00089fu,
                0x8100089fu
            };
            var introductionFlags = new[]
            {
                0x94000002u,
                0x8b000002u,
                0x81000002u
            };
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
            {
                var progression = new LovePlusProgressionState(
                    originalDate: new LovePlusOriginalCalendarDate(
                        2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                var resolver = new LovePlusFriendScheduleEventResolver(database);
                var abilities = new LovePlusPlayerAbilityState(state);

                state.WriteBitFlag(introductionFlags[girl], 1);
                progression.Relationship(checked((uint)girl))
                    .SetNativeCandidateScores(249, 0);
                Require(
                    resolver.ResolveSleepDream(
                        progression, state, abilities, dayKind: 1) == null,
                    $"condition_042 girl {girl} passed below native relationship stage 18.");

                progression.Relationship(checked((uint)girl))
                    .SetNativeCandidateScores(250, 0);
                var dream = resolver.ResolveSleepDream(
                    progression, state, abilities, dayKind: 1);
                Require(
                    dream != null &&
                    dream.Type == 2 &&
                    dream.Subtype == 3 &&
                    dream.HeroineIndex == girl &&
                    dream.Token == dreamTokens[girl],
                    $"SleepHome did not select girl {girl}'s original condition_042 route.");

                // Each t042/k042/a042 script writes its own code.bin identity.
                // The matching selector-18/22/26 row suppresses repetition.
                state.WriteBitFlag(dreamFlags[girl], 1);
                Require(
                    resolver.ResolveSleepDream(
                        progression, state, abilities, dayKind: 1) == null,
                    $"condition_042 girl {girl} repeated after its original script flag.");
            }
        }

        private static void TestOriginalPreviousActionAxis(
            LovePlusFriendConditionDatabase database)
        {
            var predicate = database.Predicates.First(value =>
                value.Selector == 2 && value.Argument == 0 && value.Operand == 0);
            var progression = new LovePlusProgressionState(day: 1);
            var state = new ScenarioGameState();
            var schoolPrevious = new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 1,
                actionCategory: 0x0c,
                selectedGirl: -1,
                previousActionCategory: 0x07);
            var noPrevious = new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 0,
                actionCategory: 0x0c,
                selectedGirl: -1,
                previousActionCategory: 0x00);
            Require(
                LovePlusFriendConditionContext.SupportsSelector(2) &&
                schoolPrevious.Evaluate(predicate) &&
                !noPrevious.Evaluate(predicate),
                "Original selector-2 previous-action category axis changed.");
        }

        private static void TestOriginalFirstAppearance(
            LovePlusFriendConditionDatabase database)
        {
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(state);
            var resolver = new LovePlusFriendScheduleEventResolver(database);

            // p000 introduced Manaka only. In the original, performing the
            // library/rest action (0x0d) now enters p000 object 9, which wraps
            // k000 and introduces Rinko before any ordinary action result.
            state.WriteBitFlag(0x94000002u, 1);
            var rinko = resolver.ResolveBeforeActionEvent(
                progression,
                state,
                abilities,
                dayKind: 1,
                slot: 0,
                action: new LovePlusScheduleAction(0x0d));
            Require(
                rinko != null &&
                rinko.Type == 3 &&
                rinko.HeroineIndex == 1 &&
                rinko.Token == 0x10000000d3000000ul,
                "Rinko's original first-appearance action did not resolve to p000 object 9.");

            state.WriteBitFlag(0x8b000002u, 1);
            Require(
                resolver.ResolveBeforeActionEvent(
                    progression,
                    state,
                    abilities,
                    dayKind: 1,
                    slot: 0,
                    action: new LovePlusScheduleAction(0x0d)) == null,
                "Rinko's first-appearance route repeated after k000 set an introduction flag.");

            var nene = resolver.ResolveBeforeActionEvent(
                progression,
                state,
                abilities,
                dayKind: 1,
                slot: 1,
                action: new LovePlusScheduleAction(0x0e));
            Require(
                nene != null &&
                nene.Type == 3 &&
                nene.HeroineIndex == 2 &&
                nene.Token == 0x10000000dd000000ul,
                "Nene's original first-appearance action did not resolve to p000 object 11.");
        }

        private static void TestOriginalQuestDeadline(
            LovePlusFriendConditionDatabase database)
        {
            var predicate160 = database.Predicates.Single(value =>
                value.Selector == 250 && value.Argument == 160);
            var predicate169 = database.Predicates.Single(value =>
                value.Selector == 250 && value.Argument == 169);
            Require(
                predicate160.Operand == 3 && predicate160.AuxiliaryArgument == 0 &&
                predicate169.Operand == 3 && predicate169.AuxiliaryArgument == 0,
                "Original selector-250 predicate shape changed.");

            var state = new ScenarioGameState();
            LovePlusFriendScheduleEventResolver.PrepareForExecution(
                new LovePlusEventState(
                    type: 3,
                    token: 1,
                    heroineIndex: 2,
                    stableEventId: "friend-condition:noicon:160:0"),
                state,
                currentGameDay: 19998);
            LovePlusFriendQuestState.StartFromScenario(state, 160);
            LovePlusFriendQuestState.Arrange(state, 169, 19998);
            var beforeDeadline = new LovePlusProgressionState(day: 19999);
            var atDeadline160 = new LovePlusProgressionState(day: 20004);
            var atDeadline169 = new LovePlusProgressionState(day: 20002);
            Require(
                !CreateContext(beforeDeadline, state).Evaluate(predicate160) &&
                !CreateContext(beforeDeadline, state).Evaluate(predicate169) &&
                CreateContext(atDeadline160, state).Evaluate(predicate160) &&
                CreateContext(atDeadline169, state).Evaluate(predicate169),
                "Original selector-250 20,000-day wrap comparison changed.");

            // Preparing a retried scenario must retain the original deadline.
            LovePlusFriendQuestState.Arrange(state, 160, 5);
            Require(
                CreateContext(atDeadline160, state).Evaluate(predicate160),
                "A scenario retry moved the original quest deadline.");
            LovePlusFriendQuestState.Cancel(state, 160);
            LovePlusFriendQuestState.Arrange(state, 160, 5);
            Require(
                CreateContext(atDeadline160, state).Evaluate(predicate160),
                "Setting the native cancel bit must not erase the arrangement date.");

            // FUN_003c5908 reads QDAT for every arranged Friend quest, even
            // though selector 250 only references IDs 160 and 169 today.
            foreach (var pair in new[]
                     {
                         (Id: 120, Days: 4),
                         (Id: 140, Days: 6),
                         (Id: 175, Days: 7)
                     })
            {
                var other = new ScenarioGameState();
                LovePlusFriendQuestState.Arrange(other, pair.Id, 19998);
                Require(LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                        other, pair.Id, 19998, out var difference) &&
                        difference == pair.Days,
                    $"QDAT quest {pair.Id} did not store its original date offset.");
            }
        }

        private static LovePlusFriendConditionContext CreateContext(
            LovePlusProgressionState progression,
            ScenarioGameState state) =>
            new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 0,
                actionCategory: 0x02,
                selectedGirl: 2);

        private static void TestOriginalQuestMutualExclusionGroups()
        {
            var state = new ScenarioGameState();
            Require(
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 120) &&
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 140) &&
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 160) &&
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 119) &&
                !LovePlusFriendQuestState.IsEligibleForArrangement(state, 139),
                "Original quest.btbl arrangement groups changed.");

            LovePlusFriendQuestState.Activate(state, 120);
            Require(
                !LovePlusFriendQuestState.IsEligibleForArrangement(state, 121) &&
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 140) &&
                LovePlusFriendQuestState.AnyActive(state, 120) &&
                !LovePlusFriendQuestState.AnyActive(state, 1002),
                "Quest group 120..134 no longer owns an independent active bit.");

            LovePlusFriendQuestState.Complete(state, 120);
            Require(
                LovePlusFriendQuestState.IsEligibleForArrangement(state, 121) &&
                !LovePlusFriendQuestState.AnyActive(state, 120),
                "Completing a quest did not release its original arrangement group.");

            LovePlusFriendQuestState.Activate(state, 116);
            Require(
                !LovePlusFriendQuestState.IsEligibleForArrangement(state, 135) &&
                LovePlusFriendQuestState.AnyActive(state, 1000) &&
                LovePlusFriendQuestState.AnyActive(state, 1002),
                "Original mixed quest group or selector-243 aggregate changed.");
        }

        private static void TestOriginalSpecialDayQueries(
            LovePlusFriendConditionDatabase database)
        {
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 2, 14, "friend-condition-special-day-smoke"));
            var state = new ScenarioGameState();
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            Require(
                resolver.ResolveCalendarEvent(
                    LovePlusScheduleEventKind.SpecialDayFriend,
                    progression,
                    state,
                    new LovePlusPlayerAbilityState(state),
                    dayKind: 2,
                    slot: 0) == null,
                "A special-day event selected heroine zero from three absent zero-score candidates.");
            state.WriteBitFlag(0x94000002u, 1);
            progression.Relationship(0).SetNativeCandidateScores(1, 0);
            var candidate = resolver.ResolveCalendarEvent(
                LovePlusScheduleEventKind.SpecialDayFriend,
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 2,
                slot: 0);
            // The original graph's root is selector6 == 1 (partner=Manaka).
            // Query owner girl selection does not change the partner. Native
            // Friend EventState +dc=1 -> callback +b8=1 keeps partner=-1.
            // The old expectation forced query girl 0 into selector6 and
            // thereby manufactured a calendar match absent in this context.
            var partnerRoot = database.Predicates.Single(value => value.Index == 28);
            Require(partnerRoot.Selector == 6 && partnerRoot.Argument == 1 &&
                partnerRoot.Operand == 0 && candidate == null,
                "Friend 2/14 query must retain its original partner predicate.");

            var ordinaryDay = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 2, 15, "friend-condition-special-day-smoke"));
            Require(
                resolver.ResolveCalendarEvent(
                    LovePlusScheduleEventKind.SpecialDayFriend,
                    ordinaryDay,
                    state,
                    new LovePlusPlayerAbilityState(state),
                    dayKind: 3,
                    slot: 0) == null,
                "Friend Mode special-day route leaked onto an ordinary date.");
        }

        private static void TestOriginalScheduleQueries(
            LovePlusFriendConditionDatabase database)
        {
            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(state);
            for (var selector = 0; selector < LovePlusPlayerAbilityState.AbilityCount; selector++)
            {
                abilities.Set(selector, 200);
            }
            state.WriteBitFlag(0x94000005u, 1);
            // Original q120 proposal path includes all three stage>=1 gates
            // (COND734/1587/1599), not only the task owner's introduction.
            for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                FriendOriginalComponentFixture.Introduce(state, girl);
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var noIcon = resolver.ResolveNoIcon(
                progression, state, abilities, dayKind: 1, slot: 1);
            Require(
                noIcon != null &&
                noIcon.Source == LovePlusScheduleCandidateSource.PartQuestNoIcon &&
                noIcon.EventState.Token == 0x1403cb04b0000002ul &&
                LovePlusFriendScheduleEventResolver.QuestIdFromToken(
                    noIcon.EventState.Token) == 120 &&
                LovePlusFriendScheduleEventResolver.QuestIdFromToken(
                    0x0b03cb04b0000002ul) == 140 &&
                LovePlusFriendScheduleEventResolver.QuestIdFromToken(
                    0x0103cb04b0000002ul) == 160 &&
                noIcon.Action.Category == 0x02,
                "Original 971 route owners did not retain distinct heroine quest IDs. actual=" +
                (noIcon == null ? "null" : noIcon.Source + "/" + noIcon.EventState.Token.ToString("x16") +
                    "/" + noIcon.Action.Category));

            LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                noIcon.EventState, state);
            Require(
                LovePlusFriendQuestState.IsActive(state, 120),
                "Completing the no-icon route did not activate quest 120.");
            var question = resolver.ResolvePartQuest(
                progression,
                state,
                abilities,
                dayKind: 1,
                slot: 1,
                metadataIndex: 0);
            Require(
                question != null &&
                question.Source == LovePlusScheduleCandidateSource.PartQuest &&
                question.EventState.Token == 0x1403cb04b0000005ul &&
                question.Action.Category == 0x23 &&
                LovePlusStoryScheduleIconPlayer.IconIdFor(question) == 36,
                "Activated quest 120 did not select the original question route.");
        }

        private static void TestQuestProposalRequiresIntroducedGirls(
            LovePlusFriendConditionDatabase database)
        {
            // Follow the actual q120 path: COND734/1587/1599 all require
            // stage >= 1. Do not encode this as a new scheduler-wide rule.
            for (var metMask = 0; metMask < 8; metMask++)
            {
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < LovePlusPlayerAbilityState.AbilityCount; axis++)
                    abilities.Set(axis, 200);
                state.WriteBitFlag(0x94000005u, 1);
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                    if ((metMask & (1 << girl)) != 0)
                        FriendOriginalComponentFixture.Introduce(state, girl);
                var context = new LovePlusFriendConditionContext(progression, state, abilities,
                    dayKind: 1, slot: 1, actionCategory: 0x02, selectedGirl: 0);
                var available = database.Evaluate("condition_142tkn_friend_part_quest_noicon",
                    context.Evaluate).Any(row => row.Token == 0x1403cb04b0000002ul);
                Require(available == (metMask == 7),
                    "Original q120 introduction gates changed for met mask " + metMask);
            }
        }

        private static void TestOriginalQuestRouteOwnerArrangement()
        {
            foreach (var route in new[]
            {
                new { Token = 0x1403cb04b0000002ul, QuestId = 120, Girl = 0 },
                new { Token = 0x0b03cb04b0000002ul, QuestId = 140, Girl = 1 },
                new { Token = 0x0103cb04b0000002ul, QuestId = 160, Girl = 2 }
            })
            {
                var state = new ScenarioGameState();
                var actualQuestId = LovePlusFriendScheduleEventResolver
                    .QuestIdFromToken(route.Token);
                Require(actualQuestId == route.QuestId,
                    "original 971 route resolved the wrong quest owner");
                var eventState = new LovePlusEventState(
                    3, 0, route.Token, route.Girl, -1,
                    "friend-condition:noicon:" + actualQuestId + ":0");
                LovePlusFriendScheduleEventResolver.PrepareForExecution(
                    eventState, state, 9);
                LovePlusFriendQuestState.StartFromScenario(
                    state, actualQuestId);
                Require(LovePlusFriendQuestState.TryGetNativeDeadlineDifference(
                            state, actualQuestId, 9, out var daysLeft) &&
                        LovePlusFriendQuestNativeTable.TryGet(
                            actualQuestId, out _, out var nativeDays) &&
                        daysLeft == nativeDays,
                    "original 971 questStart lost its own arrangement deadline");
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(
                    eventState, state);
            }
        }

        private static void TestHeroineActionCategories(LovePlusFriendConditionDatabase database)
        {
            // Independently checked against native 72aacc -> 405948 / 7cabe4.
            var groups = new[] { new[] { 7, 8, 11, 12, 2 }, new[] { 8, 11, 13, 2 },
                new[] { 9, 10, 11, 14, 2 } };
            var state = new ScenarioGameState();
            var progression = new LovePlusProgressionState();
            for (var girl = 0; girl < groups.Length; girl++)
            {
                var predicate = database.Predicates.First(value => value.Selector == 1 &&
                    value.Argument == 30 + girl && value.Operand == 0);
                for (var category = 0; category < 256; category++)
                {
                    var context = new LovePlusFriendConditionContext(progression, state,
                        new LovePlusPlayerAbilityState(state), 1, 0, (byte)category, -1);
                    var normalized = category >= 15 && category <= 17 ? category - 3 : category;
                    Require(context.Evaluate(predicate) == groups[girl].Contains(normalized),
                        $"Original heroine action category mismatch: girl={girl} category={category}");
                }
            }
        }

        private static void TestPostActionNoIconDescriptor(LovePlusFriendConditionDatabase database)
        {
            // The native initializer puts quest_noicon at descriptor zero.
            // Exercise the action-after path, not only ResolveNoIcon, so an
            // outdated classification index cannot silently lose quest setup.
            var resolver = new LovePlusFriendScheduleEventResolver(database);
            for (var sample = 0; sample < 64; sample++)
            {
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                for (var draw = 0; draw < sample; draw++) state.NextRandom(uint.MaxValue);
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                    FriendOriginalComponentFixture.Introduce(state, girl);
                state.WriteBitFlag(0x94000005u, 1);
                var abilities = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < LovePlusPlayerAbilityState.AbilityCount; axis++)
                    abilities.Set(axis, 200);
                var result = resolver.ResolvePostActionEvent(progression, state, abilities,
                    1, 1, new LovePlusScheduleAction(0x02));
                if (result == null || result.Token != 0x1403cb04b0000002ul) continue;
                Require(result.StableEventId.Contains(":noicon:120:"),
                    "Post-action no-icon descriptor lost its quest identity after reordering");
                LovePlusFriendScheduleEventResolver.RecordSuccessfulCompletion(result, state);
                Require(LovePlusFriendQuestState.IsActive(state, 120),
                    "Post-action no-icon result did not retain quest completion handling");
                return;
            }
            throw new InvalidOperationException("Original no-icon fixture did not produce a post-action candidate");
        }

        private static void TestOriginalPostActionEncounter(
            LovePlusFriendConditionDatabase database)
        {
            var savedProgression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2026, 9, 15, LovePlusOriginalCalendarDateSeed.Id));
            var state = new ScenarioGameState();
            var abilities = new LovePlusPlayerAbilityState(state);
            var savedAbilityValues = new[] { 150, 160, 224, 175 };
            for (var selector = 0; selector < savedAbilityValues.Length; selector++)
            {
                abilities.Set(selector, savedAbilityValues[selector]);
            }

            var resolver = new LovePlusFriendScheduleEventResolver(database);
            var beforeMeeting = resolver.ResolvePostActionEvent(
                savedProgression,
                state,
                abilities,
                dayKind: 2,
                slot: 0,
                action: new LovePlusScheduleAction(0x0b),
                scheduleGrades: new[] { 1, 5, 5, 5 });
            Require(
                beforeMeeting == null || beforeMeeting.HeroineIndex == -1,
                "A heroine encounter resolved before any original introduction flag was set.");

            state.WriteBitFlag(0x94000002u, 1);
            Require(
                LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(0, state) &&
                !LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(1, state) &&
                !LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(2, state),
                "Original introduction flags do not isolate the encountered heroine.");
            var actions = new byte[] { 0x0b, 0x08, 0x0e, 0x02 };
            for (var slot = 0; slot < actions.Length; slot++)
            {
                var encounter = resolver.ResolvePostActionEvent(
                    savedProgression,
                    state,
                    abilities,
                    dayKind: 2,
                    slot: slot,
                    action: new LovePlusScheduleAction(actions[slot]),
                    scheduleGrades: new[] { 1, 2, 2, 2 });
                Require(
                    encounter == null || encounter.HeroineIndex == -1 ||
                    encounter.HeroineIndex == 0,
                    $"Post-action slot {slot} selected an unintroduced heroine " +
                    $"{encounter?.HeroineIndex}.");
            }

            var progression = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var situation = database.Predicates.First(value =>
                value.Selector == 113 && value.Argument == 0);
            state.WriteBitFlag(0x94000008u, 1);
            Require(
                EvaluateSituation(progression, state, situation, slot: 2, category: 0x0c) &&
                !EvaluateSituation(progression, state, situation, slot: 1, category: 0x07),
                "Selector 113 did not switch to Manaka encounter route one.");
            state.WriteBitFlag(0x94000012u, 1);
            Require(
                EvaluateSituation(progression, state, situation, slot: 0, category: 0x07) &&
                !EvaluateSituation(progression, state, situation, slot: 2, category: 0x0c),
                "Selector 113 route two did not take precedence over route one.");
            state.WriteBitFlag(0x01000020u, 1);
            Require(
                EvaluateSituation(progression, state, situation, slot: 1, category: 0x07) &&
                !EvaluateSituation(progression, state, situation, slot: 0, category: 0x07),
                "Selector 113 default-route override no longer matches FUN_00253118.");
        }

        private static void TestFriendQuerySelectorClosure(
            LovePlusFriendConditionDatabase database)
        {
            var queryNames = new List<string>
            {
                "condition_011ply_action_command_friend"
            };
            foreach (var girlCode in new[] { "tkn", "kby", "ang" })
            {
                queryNames.Add($"condition_037{girlCode}_special_day_friend");
                queryNames.Add($"condition_037{girlCode}_memorial_day_friend");
                queryNames.Add($"condition_142{girlCode}_friend_part_quest");
                foreach (var template in new[]
                {
                    "condition_055{0}_rencounter_00",
                    "condition_142{0}_friend_part",
                    "condition_142{0}_friend_part_quest_noicon",
                    "condition_143{0}_friend_jealousy",
                    "condition_920{0}_friend_interrupt_encounter",
                    "condition_921{0}_friend_encounter",
                    "condition_922{0}_friend_go_school_encounter",
                    "condition_000{0}_appearance_00",
                    "condition_001{0}_adv_00",
                    "condition_002{0}_declaration_00",
                    "condition_050{0}_chara_type_event",
                    "condition_050{0}_adv_append_cross_over",
                    "condition_051{0}_go_school_friend"
                })
                {
                    queryNames.Add(string.Format(template, girlCode));
                }
            }

            var selectors = new HashSet<short>();
            foreach (var queryName in queryNames)
            {
                Require(database.ContainsQuery(queryName),
                    "Original Friend query is missing: " + queryName);
                database.Evaluate(
                    queryName,
                    predicate =>
                    {
                        selectors.Add(predicate.Selector);
                        return true;
                    });
            }
            var expected = new short[]
            {
                1, 4, 5, 6, 13, 18, 19, 21, 22, 23, 24, 25, 26, 27, 28, 29,
                34, 35, 40, 44, 59, 60, 61, 68, 69, 70, 85, 86, 87, 88, 104, 105,
                101, 102, 106, 107, 108, 109, 110, 111, 112, 113, 114, 117,
                115, 116, 194, 241, 243, 250
            };
            Require(
                selectors.SetEquals(expected) &&
                selectors.All(LovePlusFriendConditionContext.SupportsSelector),
                "A Friend Mode query reaches an unsupported original selector: " +
                string.Join(",", selectors
                    .Where(value => !LovePlusFriendConditionContext.SupportsSelector(value))
                    .OrderBy(value => value)));
        }

        private static void TestOriginalMeetCheck(
            LovePlusFriendConditionDatabase database)
        {
            var expectedFalse = database.Predicates.Single(value =>
                value.Selector == 114 && value.Argument == 0);
            var expectedTrue = database.Predicates.Single(value =>
                value.Selector == 114 && value.Argument == 1);
            var progression = new LovePlusProgressionState(day: 1);
            var state = new ScenarioGameState();
            var ordinary = new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 0,
                actionCategory: 0x02,
                selectedGirl: -1);
            var meeting = new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 0,
                actionCategory: 0x02,
                selectedGirl: -1,
                meetCheck: true);
            Require(
                ordinary.Evaluate(expectedFalse) && !ordinary.Evaluate(expectedTrue) &&
                !meeting.Evaluate(expectedFalse) && meeting.Evaluate(expectedTrue),
                "Original selector-114 checkMeet boolean comparison changed.");
        }

        private static void TestOriginalSeasonAndRelationshipPreviewAxes(
            LovePlusFriendConditionDatabase database)
        {
            var state = new ScenarioGameState();
            var spring = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var winter = new LovePlusProgressionState(
                originalDate: new LovePlusOriginalCalendarDate(
                    2012, 12, 9, LovePlusOriginalCalendarDateSeed.Id));
            var springOnly = database.Predicates.Single(value => value.Index == 485);
            var springOrSummer = database.Predicates.Single(value => value.Index == 6511);
            Require(
                CreateConditionContext(spring, state).Evaluate(springOnly) &&
                CreateConditionContext(spring, state).Evaluate(springOrSummer) &&
                !CreateConditionContext(winter, state).Evaluate(springOnly) &&
                !CreateConditionContext(winter, state).Evaluate(springOrSummer),
                "Original selector-34 season mapping changed.");

            var activeManaka = database.Predicates.Single(value => value.Index == 824);
            var samePreviewManaka = database.Predicates.Single(value => value.Index == 825);
            var inversePreviewManaka = database.Predicates.Single(value => value.Index == 3068);
            var ordinary = CreateConditionContext(spring, state, selectedGirl: 0);
            var matchingPreview = CreateConditionContext(
                spring,
                state,
                selectedGirl: 0,
                meetCheck: true,
                activeRelationshipGirl: 0,
                relationshipPreviewMode: 3,
                relationshipPreviewGirl: 0,
                normalRelationshipType: 2,
                transientRelationshipType: 2);
            var changedPreview = CreateConditionContext(
                spring,
                state,
                selectedGirl: 0,
                meetCheck: true,
                activeRelationshipGirl: 1,
                relationshipPreviewMode: 3,
                relationshipPreviewGirl: 0,
                normalRelationshipType: 2,
                transientRelationshipType: 2);
            Require(
                !ordinary.Evaluate(activeManaka) &&
                ordinary.Evaluate(inversePreviewManaka) &&
                matchingPreview.Evaluate(activeManaka) &&
                matchingPreview.Evaluate(samePreviewManaka) &&
                !changedPreview.Evaluate(samePreviewManaka) &&
                !changedPreview.Evaluate(inversePreviewManaka),
                "Original selectors 115/116 transient relationship comparison changed.");
        }

        private static LovePlusFriendConditionContext CreateConditionContext(
            LovePlusProgressionState progression,
            ScenarioGameState state,
            int selectedGirl = -1,
            bool meetCheck = false,
            int activeRelationshipGirl = -1,
            int relationshipPreviewMode = 0,
            int relationshipPreviewGirl = -1,
            int normalRelationshipType = 0,
            int transientRelationshipType = 0) =>
            new LovePlusFriendConditionContext(
                progression,
                state,
                new LovePlusPlayerAbilityState(state),
                dayKind: 1,
                slot: 0,
                actionCategory: 0x02,
                selectedGirl: selectedGirl,
                meetCheck: meetCheck,
                activeRelationshipGirl: activeRelationshipGirl,
                relationshipPreviewMode: relationshipPreviewMode,
                relationshipPreviewGirl: relationshipPreviewGirl,
                normalRelationshipType: normalRelationshipType,
                transientRelationshipType: transientRelationshipType);

        private static bool EvaluateSituation(
            LovePlusProgressionState progression,
            ScenarioGameState state,
            LovePlusFriendConditionPredicate predicate,
            int slot,
            byte category) =>
            new LovePlusFriendConditionContext(
                    progression,
                    state,
                    new LovePlusPlayerAbilityState(state),
                    dayKind: 1,
                    slot: slot,
                    actionCategory: category,
                    selectedGirl: 0)
                .Evaluate(predicate);

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
