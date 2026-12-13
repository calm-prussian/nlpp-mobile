using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Replays selected daily routes through the original script interpreter.
    /// No event is acknowledged until its script and native side effects finish.
    /// </summary>
    public static class FriendModeHeadlessReplaySmokeTest
    {
        private const int DayCount = 100;

        [MenuItem("LovePlus/Verify Friend Mode Headless Replay")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Friend Mode headless replay passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                RunAll();
                Debug.Log("LOVEPLUS_FRIEND_MODE_HEADLESS_REPLAY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunQuestPriorityFromCommandLine()
        {
            try
            {
                RunAll(questPriority: true);
                Debug.Log("LOVEPLUS_FRIEND_QUEST_PRIORITY_REPLAY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunBalancedRivalryFromCommandLine()
        {
            try
            {
                RunAll(balancedRivalry: true);
                Debug.Log("LOVEPLUS_FRIEND_BALANCED_RIVALRY_REPLAY_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunAllPlayerPoliciesFromCommandLine()
        {
            try
            {
                FriendRivalryConditionSmokeTest.RunFromCommandLine();
                FriendFourSystemsSmokeTest.RunFromCommandLine();
                ScenarioRuntimeSmokeTest.RunFromCommandLine();
                FriendModeBranchMatrixSmokeTest.RunCrossOverFromCommandLine();
                RunAll();
                RunAll(questPriority: true);
                RunAll(balancedRivalry: true);
                Debug.Log("LOVEPLUS_FRIEND_ALL_PLAYER_POLICIES_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunConditionConsumersFromCommandLine()
        {
            try
            {
                FriendByteFlagConditionSmokeTest.RunFromCommandLine();
                FriendByteNativeSmokeTest.RunFromCommandLine();
                FriendFeelingConditionSmokeTest.RunFromCommandLine();
                FriendEncounterSituationNativeSmokeTest.RunFromCommandLine();
                FriendEncounterSituationNativeSmokeTest.RunDayKindsFromCommandLine();
                FriendModeDebugSnapshotSmokeTest.RunAll();
                FriendConditionDatabaseSmokeTest.RunFromCommandLine();
                FriendScheduleExecutionOrderSmokeTest.RunFromCommandLine();
                StoryModeSchedulerSmokeTest.RunFromCommandLine();
                StoryModeScheduledEventSmokeTest.RunFromCommandLine();
                StoryModeDemoFlowSmokeTest.RunFromCommandLine();
                FriendQuestOriginalScriptSmokeTest.RunFromCommandLine();
                FriendQuestSlotSearchSmokeTest.RunFromCommandLine();
                FriendQuestSlotSearchSmokeTest.RunWithoutMailFromCommandLine();
                Debug.Log("LOVEPLUS_FRIEND_CONDITION_CONSUMERS_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunRivalryWeekdayPoliciesFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root,
                "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            // Only vary new-game calendar/player inputs. No flag, score or
            // condition mutation to manufacture a reaction window.
            for (var day = 7; day <= 12; day++)
                Replay(2, scan, catalog, false, 1, new DateTime(2026, 1, day),
                    outputSuffix: "weekday-audit");
            Debug.Log("LOVEPLUS_FRIEND_RIVALRY_WEEKDAY_POLICIES_OK routes=6");
        }

        public static void RunRivalryDeferredPlayerPoliciesFromCommandLine()
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root,
                    "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var output = Path.Combine(root, "build/friend-natural-quest-coverage");
                var baseName = "balanced-with-1-calendar-20260110-clock-control-girl-2.json";
                Replay(2, scan, catalog, false, 1, new DateTime(2026, 1, 10),
                    outputSuffix: "clock-control");
                var baseline = File.ReadAllText(Path.Combine(output, baseName));
                Replay(2, scan, catalog, false, 1, new DateTime(2026, 1, 10),
                    outputSuffix: "clock-control");
                Require(File.ReadAllText(Path.Combine(output, baseName)) == baseline,
                    "Explicit-clock full natural replay is not deterministic");
                for (var deferrals = 1; deferrals <= 3; deferrals++)
                {
                    Replay(2, scan, catalog, false, 1, new DateTime(2026, 1, 10),
                        outputSuffix: "clock-defer-type-" + deferrals, deferTypeSelections: deferrals);
                    var row = JObject.Parse(File.ReadAllText(Path.Combine(output,
                        "balanced-with-1-calendar-20260110-clock-defer-type-" + deferrals + "-girl-2.json")));
                    var baseActions = JObject.Parse(baseline)["player_actions"].ToArray();
                    var actions = row["player_actions"].ToArray();
                    var first = row["player_type_deferrals"].FirstOrDefault();
                    var prefixLength = first == null ? Math.Min(baseActions.Length, actions.Length)
                        : (int)first["day"] * 4 + (int)first["slot"];
                    Require(JToken.DeepEquals(new JArray(baseActions.Take(prefixLength)),
                            new JArray(actions.Take(prefixLength))),
                        "Test policy diverged before its first intentional deferral");
                }
                Debug.Log("LOVEPLUS_FRIEND_RIVALRY_DEFERRED_PLAYER_POLICIES_OK unique_routes=4 deterministic_repeats=1");
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        public static void RunReactionWindowPlayerPoliciesFromCommandLine() => RunReactionWindowPlayerPolicies(false);

        public static void RunPostFeelingReactionPlayerPoliciesFromCommandLine() => RunReactionWindowPlayerPolicies(true);

        private static void RunReactionWindowPlayerPolicies(bool postFeeling)
        {
            var previous = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                foreach (var rival in Enumerable.Range(0, LovePlusProgressionState.GirlCount).Where(value => value != girl))
                    Replay(girl, scan, catalog, false, rival, new DateTime(2026, 1, 10),
                        outputSuffix: postFeeling ? "post-feeling-reaction-player" : "reaction-window-player",
                        deferTypeSelections: 2, preferReactionActions: true);
                Debug.Log("LOVEPLUS_FRIEND_REACTION_WINDOW_PLAYER_POLICIES_OK routes=6");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally { Application.SetStackTraceLogType(LogType.Log, previous); }
        }

        public static void RunCalendarPlayerPoliciesFromCommandLine()
        {
            RunCalendarPlayerPolicies(false);
        }

        public static void RunCurrentCalendarPlayerPoliciesFromCommandLine()
        {
            RunCalendarPlayerPolicies(true);
        }

        public static void RunDayKindCalendarPlayerPoliciesFromCommandLine()
        {
            RunCalendarPlayerPolicies(true, "post-day-kind-vm");
        }

        public static void RunByteOwnerCalendarPlayerPoliciesFromCommandLine()
        {
            FriendByteFlagConditionSmokeTest.RunFromCommandLine();
            FriendByteNativeSmokeTest.RunFromCommandLine();
            RunCalendarPlayerPolicies(true, "post-byte-native-vm");
        }

        private static void RunCalendarPlayerPolicies(bool currentRevision, string currentSuffix = "current-vm")
        {
            var previousLogStackTraces = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root,
                    "build/LovePlusContent/v1"), false);
                Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                // Calendar/player inputs only. Original scripts, predicates,
                // RNG and all milestone writes remain unchanged. April's
                // baseline policies are retained as separate output files.
                foreach (var month in currentRevision ? new[] { 1, 4, 7, 10 } : new[] { 1, 7, 10 })
                for (var girl = 0; girl < LovePlusProgressionState.GirlCount; girl++)
                {
                    var date = new DateTime(2026, month, 6);
                    Replay(girl, scan, catalog, true, initialDate: date,
                        outputSuffix: currentRevision ? currentSuffix : null);
                    foreach (var rival in Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                        .Where(value => value != girl))
                        Replay(girl, scan, catalog, false, rival, date,
                            outputSuffix: currentRevision ? currentSuffix : null);
                }
                Debug.Log(currentRevision
                    ? "LOVEPLUS_FRIEND_CURRENT_CALENDAR_PLAYER_POLICIES_OK routes=36"
                    : "LOVEPLUS_FRIEND_CALENDAR_PLAYER_POLICIES_OK routes=27");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                Application.SetStackTraceLogType(LogType.Log, previousLogStackTraces);
            }
        }

        public static void RunFixtureValidationFromCommandLine()
        {
            try
            {
                StoryModeOriginalActionSmokeTest.RunAll();
                StoryModeFourteenDayProgressionSmokeTest.RunAll();
                StoryModeHeroineCoverageSmokeTest.RunAll();
                FriendConditionDatabaseSmokeTest.RunFromCommandLine();
                FriendSeasonalEncounterSmokeTest.RunAll();
                Debug.Log("LOVEPLUS_FRIEND_FIXTURE_VALIDATION_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunDreamRouteFromCommandLine()
        {
            try
            {
                var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(
                    Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
                Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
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
                for (var girl = 0;
                    girl < LovePlusProgressionState.GirlCount; girl++)
                {
                    var state = new ScenarioGameState();
                    RunRoute(
                        dreamTokens[girl],
                        state,
                        new LovePlusProgressionState(),
                        scan,
                        catalog,
                        0,
                        3);
                    Require(state.ReadBitFlag(dreamFlags[girl]) != 0,
                        $"girl {girl} dream script did not write its original completion flag");
                }
                Debug.Log("LOVEPLUS_FRIEND_MODE_DREAM_ROUTE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void RunEndingChainFromCommandLine()
        {
            try
            {
                var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(
                    Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
                Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var resolver = new LovePlusFriendScheduleEventResolver(database);
                var introductionFlags = new[]
                {
                    0x94000002u,
                    0x8b000002u,
                    0x81000002u
                };
                var dreamFlags = new[]
                {
                    0x940008adu,
                    0x8b00089fu,
                    0x8100089fu
                };
                var afterDreamFlags = new[]
                {
                    0x940007f0u,
                    0x8b0007f0u,
                    0x810007f0u
                };
                var refusalFlags = new[]
                {
                    0x01000020u,
                    0x02000020u,
                    0x03000020u
                };
                var dreamTokens = new[]
                {
                    0x14002a0000000000ul,
                    0x0b002a0000000000ul,
                    0x01002a0000000000ul
                };
                var afterDreamTokens = new[]
                {
                    0x1400250000000000ul,
                    0x0b00250000000000ul,
                    0x0100250000000000ul
                };
                var declarationTokens = new[]
                {
                    0x1400020000040000ul,
                    0x0b00020000040000ul,
                    0x0100020000040000ul
                };
                var actionCategories = new byte[] { 0x0c, 0x0d, 0x0e };

                for (var girl = 0;
                    girl < LovePlusProgressionState.GirlCount; girl++)
                {
                    var progression = new LovePlusProgressionState(
                        originalDate: new LovePlusOriginalCalendarDate(
                            2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    progression.OpeningProfile.SetCharacter(girl);
                    var state = new ScenarioGameState();
                    state.WriteBitFlag(introductionFlags[girl], 1);
                    var abilities = new LovePlusPlayerAbilityState(state);

                    progression.Relationship(checked((uint)girl))
                        .SetNativeCandidateScores(250, 0);

                    var dream = resolver.ResolveSleepDream(
                        progression, state, abilities, dayKind: 1);
                    Require(dream != null && dream.Token == dreamTokens[girl],
                        $"girl {girl} condition_042 did not resolve from its original predicates");
                    RunRoute(dream.Token, state, progression, scan, catalog, 0, 3);
                    Require(state.ReadBitFlag(dreamFlags[girl]) != 0,
                        $"girl {girl} dream did not commit its code.bin completion flag");

                    var afterDreamSave = LovePlusSaveCodec.Restore(
                        LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                            LovePlusSaveCodec.Capture(
                                progression,
                                state,
                                revision: 1,
                                savedAt: DateTimeOffset.Parse(
                                    "2026-09-17T00:00:00Z")))));
                    progression = afterDreamSave.Progression;
                    state = afterDreamSave.ScenarioState;
                    abilities = new LovePlusPlayerAbilityState(state);
                    Require(state.ReadBitFlag(dreamFlags[girl]) != 0 &&
                            resolver.ResolveSleepDream(
                                progression, state, abilities, dayKind: 1) == null,
                        $"girl {girl} dream boundary was not stable after save/restore");

                    var afterDream = resolver.ResolveBeforeActionEvent(
                        progression,
                        state,
                        abilities,
                        dayKind: 1,
                        slot: 0,
                        action: new LovePlusScheduleAction(actionCategories[girl]));
                    Require(afterDream != null &&
                            afterDream.Token == afterDreamTokens[girl],
                        $"girl {girl} condition_037 was not selected after the dream");
                    RunRoute(afterDream.Token, state, progression, scan, catalog, 1, 0);
                    Require(state.ReadBitFlag(afterDreamFlags[girl]) != 0,
                        $"girl {girl} after-dream script did not commit its code.bin flag");

                    var beforeDeclarationJson = LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(
                            progression,
                            state,
                            revision: 2,
                            savedAt: DateTimeOffset.Parse(
                                "2026-09-17T00:01:00Z")));
                    var beforeDeclarationSave = LovePlusSaveCodec.Restore(
                        LovePlusSaveCodec.Deserialize(beforeDeclarationJson));
                    progression = beforeDeclarationSave.Progression;
                    state = beforeDeclarationSave.ScenarioState;
                    abilities = new LovePlusPlayerAbilityState(state);

                    // Evaluate condition_002 itself here. In a zero-history
                    // component fixture condition_001 correctly has higher
                    // descriptor priority; the full replay proves that its
                    // earlier stage routes eventually stop pre-empting this
                    // query. This assertion covers the exact declaration
                    // predicates and script without inventing a production
                    // shortcut around descriptor ordering.
                    var girlCode = new[] { "tkn", "kby", "ang" }[girl];
                    var declarationContext = new LovePlusFriendConditionContext(
                        progression,
                        state,
                        abilities,
                        dayKind: 1,
                        slot: 2,
                        actionCategory: actionCategories[girl],
                        selectedGirl: -1);
                    var declaration = database.Evaluate(
                            $"condition_002{girlCode}_declaration_00",
                            declarationContext.Evaluate)
                        .FirstOrDefault(value => value.Token != 0);
                    Require(declaration != null &&
                            declaration.Token == declarationTokens[girl],
                        $"girl {girl} condition_002 predicates did not select the original route");
                    RunRoute(declaration.Token, state, progression, scan, catalog, 1, 2);
                    Require(progression.FriendMode.IsCompleted &&
                            progression.FriendMode.LoverGirlId == girl,
                        $"girl {girl} declaration did not complete Friend Mode");

                    var refusalSave = LovePlusSaveCodec.Restore(
                        LovePlusSaveCodec.Deserialize(beforeDeclarationJson));
                    RunRoute(
                        declaration.Token,
                        refusalSave.ScenarioState,
                        refusalSave.Progression,
                        scan,
                        catalog,
                        1,
                        2,
                        (_, optionCount) => optionCount - 1);
                    Require(refusalSave.Progression.FriendMode.IsActive &&
                            refusalSave.Progression.FriendMode.LoverGirlId == -1 &&
                            refusalSave.ScenarioState.ReadBitFlag(refusalFlags[girl]) != 0,
                        $"girl {girl} declaration refusal did not block only that relationship");

                    var allRefusedSave = LovePlusSaveCodec.Restore(
                        LovePlusSaveCodec.Deserialize(beforeDeclarationJson));
                    for (var other = 0; other < refusalFlags.Length; other++)
                    {
                        if (other != girl)
                        {
                            allRefusedSave.ScenarioState.WriteBitFlag(
                                refusalFlags[other], 1);
                        }
                    }
                    RunRoute(
                        declaration.Token,
                        allRefusedSave.ScenarioState,
                        allRefusedSave.Progression,
                        scan,
                        catalog,
                        1,
                        2,
                        (_, optionCount) => optionCount - 1);
                    Require(allRefusedSave.Progression.FriendMode.IsCompleted &&
                            allRefusedSave.Progression.FriendMode.LoverGirlId == -1 &&
                            allRefusedSave.Progression.FriendMode.RawGameOverValue == uint.MaxValue,
                        $"girl {girl} final refusal did not enter the original no-lover ending");
                }
                Debug.Log("LOVEPLUS_FRIEND_MODE_ENDING_CHAIN_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void RunAll(bool questPriority = false, bool balancedRivalry = false)
        {
            var previousLogStackTraces = Application.GetStackTraceLogType(LogType.Log);
            Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            try
            {
                var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var scan = LovePlusExternalContentScanner.Scan(
                    Path.Combine(repository, "build", "LovePlusContent", "v1"), false);
                Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                for (var openingGirl = 0;
                    openingGirl < LovePlusProgressionState.GirlCount; openingGirl++)
                {
                    if (balancedRivalry)
                    {
                        foreach (var rival in Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Where(value => value != openingGirl))
                            Replay(openingGirl, scan, catalog, false, rival);
                    }
                    else Replay(openingGirl, scan, catalog, questPriority);
                }
            }
            finally
            {
                Application.SetStackTraceLogType(LogType.Log, previousLogStackTraces);
            }
        }

        internal static void Replay(
            int openingGirl,
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            bool questPriority,
            int rivalGirl = -1,
            DateTime? initialDate = null,
            Action<LovePlusProgressionState, ScenarioGameState, LovePlusStoryModeState,
                string, LovePlusEventState> observeState = null,
            string outputSuffix = null,
            int deferTypeSelections = 0,
            bool preferReactionActions = false,
            ISet<ulong> declinedOfferTokens = null,
            int prioritizeActiveQuest = -1,
            int declineOffersAtScore = 0,
            ISet<ulong> preferredOfferTokens = null,
            Func<LovePlusEventState, LovePlusProgressionState, ScenarioGameState,
                LovePlusStoryModeState, Func<int, int, int>> questChoicePlanner = null,
            ISet<ulong> preferredAdvTokens = null,
            bool allowAlternateQuestStories = false,
            bool preferVisibleAdv = false,
            int deferDeclarationSelections = 0,
            bool preferPersonalityCandidates = false,
            bool preferCrossOverToPersonality = false,
            ISet<ulong> preferredVisibleStoryTokens = null,
            int preferredMailRecipient = -1,
            Action<ScenarioRuntime, ulong, int, int, string> observeLiveRuntime = null,
            bool requirePolicyCoverage = true,
            LovePlusPersistentSession initialSession = null)
        {
            var alternatePolicy = questPriority || rivalGirl >= 0 || declinedOfferTokens != null;
            var startDate = initialDate ?? new DateTime(2026, 4, 6);
            var progression = initialSession?.Progression ?? new LovePlusProgressionState(
                originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(startDate));
            progression.OpeningProfile.SetCharacter(openingGirl);
            progression.OpeningProfile.SetInitialSeason(
                progression.Calendar.OriginalDate.SeasonIndex);
            var scenarioState = initialSession?.ScenarioState ?? new ScenarioGameState();
            // Opening must use the same progression-bound native handlers as
            // subsequent routes, not the flags-only first-appearance fixture.
            RunRoute(0x1000000000000000ul, scenarioState, progression,
                scan, catalog, 0, 0, openingGirl: openingGirl,
                observeRuntime: runtime => observeLiveRuntime?.Invoke(
                    runtime, 0x1000000000000000ul, 0, 0, "opening"));
            Require(progression.OpeningProfile.RoomStyle >= 0 && progression.OpeningProfile.FirstPersonStyle >= 0,
                "original opening did not persist room and first-person choices");
            var story = initialSession?.StoryMode ?? new LovePlusStoryModeState();
            var session = new LovePlusStoryModeSession(
                progression, scenarioState, story,
                LovePlusStoryModeDemoContent.Create(),
                new LovePlusFriendScheduleEventResolver(
                    LovePlusFriendConditionDatabase.LoadFromResources()));
            session.BeginOpening();
            session.CompleteOpeningAndBuildSchedule(
                LovePlusFriendModeDayKindResolver.Resolve(
                    progression.Calendar));

            var executedRoutes = 0;
            var completedTelephoneCall = false;
            var completedMailReply = false;
            var proactiveMailCount = 0;
            var morningMailCount = 0;
            var eveningMailCount = 0;
            var completedDream = false;
            var restoredAllEncounters = false;
            var restoredActiveQuest = false;
            var restoredForcedDate = false;
            var mailCatalog = LovePlusFriendMailNativeCatalog.LoadFromResources();
            var questHistory = new List<object>();
            var questLastStates = new Dictionary<int, string>();
            var acceptedQuests = new HashSet<int>();
            var completedQuests = new HashSet<int>();
            var failedQuests = new HashSet<int>();
            var originalConditions = LovePlusFriendConditionDatabase.LoadFromResources();
            var crossOverTokens = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }
                .SelectMany(code => originalConditions.AllPossibleResults(
                    "condition_050" + code + "_adv_append_cross_over"))
                .Select(result => result.Token));
            var crossOverHistory = new List<object>();
            // Original 142 SINF objects 130..132 are the TYPE follow-up
            // reactions verified by FriendModeBranchMatrixSmokeTest. Merely
            // seeing some other 142 scene is not rivalry coverage.
            var reactionTokens = new HashSet<ulong>(new[] { "tkn", "kby", "ang" }
                .SelectMany(code => originalConditions.AllPossibleResults(
                    "condition_142" + code + "_friend_part"))
                .Where(result => ((result.Token >> 24) & 0xffffu) >= 0x130 &&
                    ((result.Token >> 24) & 0xffffu) <= 0x132).Select(result => result.Token));
            var reactionHistory = new List<object>();
            var remainingTypeDeferrals = deferTypeSelections;
            var playerDeferrals = new List<object>();
            var remainingDeclarationDeferrals = deferDeclarationSelections;
            var playerDeclarationDeferrals = new List<object>();
            var playerReactionChoices = new List<object>();
            var playerAdvChoices = new List<object>();
            var pendingAdvRestore = false;
            var advRestoreCount = 0;
            var playerActions = new List<object>();
            // Test-player preference only. Membership comes from original STAT;
            // it must not replace the separate 142 reaction lookahead query.
            var personalityTokens = preferPersonalityCandidates
                ? new HashSet<ulong>(new[] { "tkn", "kby", "ang" }.SelectMany(code =>
                    originalConditions.AllPossibleResults("condition_050" + code + "_chara_type_event"))
                    .Select(result => result.Token)) : null;
            var playerOfferDeclines = new List<object>();
            var playerQuestDeferrals = new List<object>();
            var restoredTargetQuestStates = new HashSet<uint>();
            var pendingRivalryRestore = false;
            var rivalryRestoreCount = 0;
            ObserveQuests("new-game", null);
            for (var day = 0; day < DayCount; day++)
            {
                if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                {
                    break;
                }
                Require(story.Phase == LovePlusStoryModePhase.Planning &&
                        story.CurrentDaySchedule != null &&
                        story.CurrentDaySchedule.GameDay == day,
                    "day " + day + " did not enter planning");

                // Two separate Home opportunities, not two sends at bedtime.
                // This is deterministic player input, not a daily mail quota.
                if (ReadAndSendHomeMail("morning")) morningMailCount++;
                ObserveQuests("morning-mail", null);

                if (pendingRivalryRestore)
                {
                    session = RoundTripAtPlanningBoundary(ref progression, ref scenarioState, ref story,
                        "natural-rivalry", day);
                    pendingRivalryRestore = false;
                    rivalryRestoreCount++;
                }
                if (pendingAdvRestore)
                {
                    session = RoundTripAtPlanningBoundary(ref progression, ref scenarioState, ref story,
                        "natural-preferred-adv", day);
                    pendingAdvRestore = false;
                    advRestoreCount++;
                }

                if (prioritizeActiveQuest >= 0)
                {
                    var record = LovePlusFriendQuestState.ReadRecordBits(scenarioState, prioritizeActiveQuest);
                    if ((LovePlusFriendQuestState.IsActive(scenarioState, prioritizeActiveQuest) ||
                         LovePlusFriendQuestState.IsFinished(scenarioState, prioritizeActiveQuest)) &&
                        restoredTargetQuestStates.Add(record))
                        session = RoundTripAtPlanningBoundary(ref progression, ref scenarioState, ref story,
                            "target-quest-" + prioritizeActiveQuest + "-state-" + record, day);
                }

                if (!restoredAllEncounters &&
                    Enumerable.Range(0, LovePlusProgressionState.GirlCount).All(girl =>
                        LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)girl), scenarioState)))
                {
                    session = RoundTripAtPlanningBoundary(
                        ref progression, ref scenarioState, ref story,
                        "all-encounters", day);
                    restoredAllEncounters = true;
                }
                if (!restoredActiveQuest &&
                    LovePlusFriendModeDebugSnapshot.Capture(
                            0, progression, scenarioState, story)
                        .quests.Any(value => (value.state &
                            LovePlusFriendQuestNativeTable.ActiveMask) != 0))
                {
                    session = RoundTripAtPlanningBoundary(
                        ref progression, ref scenarioState, ref story,
                        "active-quest", day);
                    restoredActiveQuest = true;
                }
                if (!restoredForcedDate &&
                    story.CurrentDaySchedule.Slots.Any(slot =>
                        slot.Candidates.Any(candidate =>
                            candidate.Source ==
                                LovePlusScheduleCandidateSource.ForcedSpecial &&
                            candidate.Action.Category == 0x18)))
                {
                    session = RoundTripAtPlanningBoundary(
                        ref progression, ref scenarioState, ref story,
                        "forced-date", day);
                    restoredForcedDate = true;
                }
                foreach (var slot in story.CurrentDaySchedule.Slots)
                {
                    // Deterministic test-player policy, never production rules:
                    // meet unseen heroines, then pursue the selected heroine.
                    var candidates = slot.Candidates.ToList();
                    // A test-player policy: distribute attention between two
                    // girls using observed scores. Never inject eligibility,
                    // select an unavailable route or alter native thresholds.
                    var pursuedGirl = openingGirl;
                    if (rivalGirl >= 0)
                    {
                        var pair = new[] { openingGirl, rivalGirl };
                        pursuedGirl = pair.OrderBy(girl => progression.Relationship((uint)girl)
                            .NativeCandidateScore).ThenBy(girl => (girl == pair[day % 2] ? 0 : 1)).First();
                    }
                    var selectedIndex = candidates.FindIndex(candidate =>
                        candidate.EventState.IsEvent &&
                        candidate.EventState.HeroineIndex >= 0 &&
                        candidate.EventState.HeroineIndex <
                            LovePlusProgressionState.GirlCount &&
                        !LovePlusFriendModeNativeRules.IsEncounterHeroineAvailable(
                            checked((uint)candidate.EventState.HeroineIndex),
                            scenarioState));
                    if (selectedIndex < 0 && (questPriority || (prioritizeActiveQuest >= 0 &&
                        LovePlusFriendQuestState.IsActive(scenarioState, prioritizeActiveQuest))))
                    {
                        // Alternate test player: choose an available ToDo icon
                        // before pursuing the main heroine. No injected task,
                        // score, clock, RNG result or eligibility override.
                        selectedIndex = candidates.FindIndex(candidate =>
                            candidate.Source == LovePlusScheduleCandidateSource.PartQuest);
                    }
                    if (selectedIndex < 0)
                    {
                        selectedIndex = candidates.FindIndex(candidate =>
                            candidate.EventState.IsEvent &&
                            candidate.EventState.HeroineIndex == pursuedGirl);
                    }
                    if (selectedIndex < 0)
                    {
                        var preferredCategories = pursuedGirl == 0
                            ? new byte[] { 0x0c, 0x04, 0x07, 0x03 }
                            : pursuedGirl == 1
                                ? new byte[] { 0x0d, 0x08, 0x03 }
                                : new byte[] { 0x0e, 0x09, 0x0a, 0x05 };
                        foreach (var category in preferredCategories)
                        {
                            selectedIndex = candidates.FindIndex(candidate =>
                                candidate.Action.Category == category);
                            if (selectedIndex >= 0) break;
                        }
                    }
                    if (selectedIndex < 0)
                    {
                        selectedIndex = candidates.FindIndex(candidate =>
                            candidate.EventState.IsEvent);
                    }
                    if (selectedIndex < 0) selectedIndex = 0;
                    var preserveQuestWindow = prioritizeActiveQuest >= 0 &&
                        LovePlusFriendQuestState.IsActive(scenarioState, prioritizeActiveQuest);
                    if (!preserveQuestWindow && preferredOfferTokens != null && candidates[selectedIndex].EventState.IsEvent)
                    {
                        var before = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, scenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: story));
                        var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                        var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                            new LovePlusPlayerAbilityState(copy.ScenarioState),
                            LovePlusFriendModeDayKindResolver.Resolve(copy.Progression.Calendar), slot.Slot, 2, -1);
                        preserveQuestWindow = new[] { "tkn", "kby", "ang" }.SelectMany(code => originalConditions.Evaluate(
                            "condition_142" + code + "_friend_part_quest_noicon", context.Evaluate))
                            .Any(result => preferredOfferTokens.Contains(result.Token));
                        Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, scenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: story)) == before,
                            "Offer test-player lookahead changed live state/RNG");
                    }
                    if (preserveQuestWindow && candidates[selectedIndex].EventState.IsEvent &&
                        candidates[selectedIndex].Source != LovePlusScheduleCandidateSource.PartQuest)
                    {
                        // Prefer an accepted task or a currently eligible offer
                        // over an optional visible story. Choose an existing Normal
                        // alternative, never suppress execution-time events.
                        var alternative = candidates.FindIndex(candidate =>
                            candidate.Source == LovePlusScheduleCandidateSource.Normal && !candidate.EventState.IsEvent);
                        if (alternative < 0 && allowAlternateQuestStories)
                        {
                            // Player-only fallback: another heroine's visible
                            // story can be chosen when every action has a scene.
                            // Avoid actual declaration identities from STAT,
                            // not a guessed category or a suppressed event.
                            var declarations = new[] { "tkn", "kby", "ang" }
                                .SelectMany(code => originalConditions.AllPossibleResults(
                                    "condition_002" + code + "_declaration_00"))
                                .Select(result => result.Token).ToHashSet();
                            alternative = candidates.FindIndex(candidate =>
                                candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                                !declarations.Contains(candidate.EventState.Token));
                        }
                        if (alternative >= 0)
                        {
                            playerQuestDeferrals.Add(new { day, slot = slot.Slot, quest = prioritizeActiveQuest,
                                offered_token = "0x" + candidates[selectedIndex].EventState.Token.ToString("x16"),
                                selected_category = candidates[alternative].Action.Category });
                            selectedIndex = alternative;
                        }
                    }
                    if (preferReactionActions || preferredAdvTokens != null)
                    {
                        // Test-player lookahead, not a scheduler override. These
                        // hidden execution events have no planning-preview token.
                        // Query a complete save copy and choose only an existing
                        // ordinary action; execution still resolves all priorities
                        // and RNG normally. No token/flag/score is written here.
                        var before = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            progression, scenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: story));
                        var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(before));
                        for (var index = 0; index < candidates.Count; index++)
                        {
                            if (candidates[index].EventState.IsEvent)
                            {
                                if (preferVisibleAdv && preferredAdvTokens?.Contains(candidates[index].EventState.Token) == true)
                                {
                                    selectedIndex = index;
                                    playerAdvChoices.Add(new { day, slot = slot.Slot,
                                        category = candidates[index].Action.Category, source = "existing-visible-candidate",
                                        token = "0x" + candidates[index].EventState.Token.ToString("x16") });
                                    break;
                                }
                                continue;
                            }
                            var context = new LovePlusFriendConditionContext(copy.Progression,
                                copy.ScenarioState, new LovePlusPlayerAbilityState(copy.ScenarioState),
                                LovePlusFriendModeDayKindResolver.Resolve(copy.Progression.Calendar),
                                slot.Slot, candidates[index].Action.Category, -1);
                            var matching = new[] { "tkn", "kby", "ang" }
                                .SelectMany(code => originalConditions.Evaluate(
                                    preferredAdvTokens == null ? "condition_142" + code + "_friend_part" :
                                        "condition_001" + code + "_adv_00", context.Evaluate))
                                .Where(result => (preferredAdvTokens ?? reactionTokens).Contains(result.Token)).ToArray();
                            if (matching.Length == 0) continue;
                            selectedIndex = index;
                            (preferredAdvTokens == null ? playerReactionChoices : playerAdvChoices).Add(new { day, slot = slot.Slot,
                                category = candidates[index].Action.Category,
                                qualified_tokens = matching.Select(result => "0x" + result.Token.ToString("x16")).ToArray() });
                            break;
                        }
                        Require(LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                                progression, scenarioState, 1, DateTimeOffset.UnixEpoch, storyMode: story)) == before,
                            "Reaction test-player lookahead changed live state/RNG");
                    }
                    if (remainingDeclarationDeferrals > 0)
                    {
                        // An alternate test player postpones an offered confession
                        // by choosing an existing action, not by rejecting it in
                        // dialogue or changing original story eligibility.
                        var declarations = new[] { "tkn", "kby", "ang" }
                            .SelectMany(code => originalConditions.AllPossibleResults(
                                "condition_002" + code + "_declaration_00"))
                            .Select(result => result.Token).ToHashSet();
                        if (declarations.Contains(candidates[selectedIndex].EventState.Token))
                        {
                            var alternative = candidates.FindIndex(candidate =>
                                candidate.Source == LovePlusScheduleCandidateSource.Normal &&
                                candidate.EventState.IsEvent && !declarations.Contains(candidate.EventState.Token));
                            if (alternative < 0) alternative = candidates.FindIndex(candidate =>
                                !declarations.Contains(candidate.EventState.Token));
                            if (alternative >= 0)
                            {
                                playerDeclarationDeferrals.Add(new { day, slot = slot.Slot,
                                    offered_token = "0x" + candidates[selectedIndex].EventState.Token.ToString("x16"),
                                    selected_category = candidates[alternative].Action.Category });
                                selectedIndex = alternative;
                                remainingDeclarationDeferrals--;
                            }
                        }
                    }
                    if (deferTypeSelections > 0)
                    {
                        // Test-player action choices only. Select an already
                        // offered reaction, or postpone an offered TYPE event
                        // by choosing another legal candidate. Never edit the
                        // candidate list, flags, date, scores or original RNG.
                        var reactionIndex = candidates.FindIndex(candidate =>
                            candidate.EventState.IsEvent &&
                            reactionTokens.Contains(candidate.EventState.Token));
                        if (reactionIndex >= 0) selectedIndex = reactionIndex;
                        var selectedToken = candidates[selectedIndex].EventState.Token;
                        bool IsTypeCross(ulong token) => crossOverTokens.Contains(token) &&
                            ((token >> 16) & 0xffu) >= 5 && ((token >> 16) & 0xffu) <= 7;
                        if (remainingTypeDeferrals > 0 && candidates[selectedIndex].EventState.IsEvent &&
                            IsTypeCross(selectedToken))
                        {
                            var alternative = candidates.FindIndex(candidate =>
                                !IsTypeCross(candidate.EventState.Token));
                            if (alternative >= 0)
                            {
                                playerDeferrals.Add(new { day, slot = slot.Slot,
                                    offered_token = "0x" + selectedToken.ToString("x16"),
                                    selected_category = candidates[alternative].Action.Category });
                                selectedIndex = alternative;
                                remainingTypeDeferrals--;
                            }
                        }
                    }
                    if (personalityTokens != null)
                    {
                        var personalityIndex = candidates.FindIndex(candidate => candidate.EventState.IsEvent &&
                            personalityTokens.Contains(candidate.EventState.Token));
                        if (personalityIndex >= 0)
                        {
                            // Test-player tie-break between already visible actions.
                            // No phase threshold or route eligibility is synthesized.
                            var crossIndex = preferCrossOverToPersonality ? candidates.FindIndex(candidate =>
                                candidate.EventState.IsEvent && crossOverTokens.Contains(candidate.EventState.Token) &&
                                candidate.EventState.HeroineIndex == candidates[personalityIndex].EventState.HeroineIndex) : -1;
                            var preferredIndex = crossIndex >= 0 ? crossIndex : personalityIndex;
                            playerAdvChoices.Add(new { day, slot = slot.Slot,
                                category = candidates[preferredIndex].Action.Category,
                                source = crossIndex >= 0 ? "existing-visible-cross-over-candidate" : "existing-visible-personality-candidate",
                                previous_index = crossIndex >= 0 ? personalityIndex : selectedIndex, selected_index = preferredIndex,
                                token = "0x" + candidates[preferredIndex].EventState.Token.ToString("x16") });
                            selectedIndex = preferredIndex;
                        }
                    }
                    if (preferredVisibleStoryTokens != null)
                    {
                        // Test player only: select an action the real scheduler already exposed.
                        var preferredIndex = candidates.FindIndex(candidate => candidate.EventState.IsEvent &&
                            preferredVisibleStoryTokens.Contains(candidate.EventState.Token));
                        if (preferredIndex >= 0 && preferredIndex != selectedIndex)
                        {
                            playerAdvChoices.Add(new { day, slot = slot.Slot,
                                category = candidates[preferredIndex].Action.Category,
                                source = "existing-visible-upstream-candidate",
                                previous_index = selectedIndex, selected_index = preferredIndex,
                                token = "0x" + candidates[preferredIndex].EventState.Token.ToString("x16") });
                            selectedIndex = preferredIndex;
                        }
                    }
                    Debug.Log("LOVEPLUS_FRIEND_REPLAY_CANDIDATES: girl=" +
                        openingGirl + " day=" + day + " slot=" + slot.Slot +
                        " selected=" + selectedIndex + " entries=" +
                        string.Join(",", slot.Candidates.Select((candidate, index) =>
                            index + ":" + candidate.Source + ":" +
                            candidate.Action.Category.ToString("x2") + ":" +
                            (candidate.EventState.IsEvent
                                ? candidate.EventState.Token.ToString("x16")
                                : "normal"))));
                    session.CommitCandidate(slot.Slot, selectedIndex);
                    playerActions.Add(new { day, slot = slot.Slot, selected_index = selectedIndex,
                        category = candidates[selectedIndex].Action.Category,
                        token = "0x" + candidates[selectedIndex].EventState.Token.ToString("x16") });
                }
                session.ConfirmSchedule();

                var executedSlots = 0;
                while (story.Phase == LovePlusStoryModePhase.ReadyToExecute)
                {
                    Require(++executedSlots <= LovePlusCalendarState.OriginalDayPartCount,
                        "day " + day + " repeated a schedule slot");
                    var slot = story.CurrentDaySchedule.NextExecutableSlot().Slot;
                    observeState?.Invoke(progression, scenarioState, story, "pre-execute", null);
                    var execution = session.ExecuteNextSlot();
                    Require(execution.Slot == slot, "day " + day + " native owner slot order");
                    if (execution.IsStoryEvent)
                    {
                        // Do not use the "-script" completion suffix here:
                        // existing diagnostics subscribe to completed writes.
                        observeState?.Invoke(progression, scenarioState, story, "schedule-before-execute", execution.EventState);
                        RunRoute(execution.EventState.Token, scenarioState,
                            progression, scan, catalog, day, slot,
                            choiceSelector: OfferChoices(execution.EventState, day, slot),
                            commandTalkSearch: session.CreateCommandTalkSearch(),
                            observeRuntime: runtime => observeLiveRuntime?.Invoke(
                                runtime, execution.EventState.Token, day, slot, "schedule-before-execute"));
                        ObserveQuests("schedule-script", execution.EventState);
                        executedRoutes++;
                        session.CompleteScheduledEvent();
                        ObserveQuests("schedule-complete", execution.EventState);
                        if (preferredAdvTokens?.Contains(execution.EventState.Token) == true) pendingAdvRestore = true;
                        if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                        {
                            break;
                        }
                    }
                    else if (execution.IsSilentSpecial)
                    {
                        Require(execution.NormalResult == null,
                            "forced date placeholder received ordinary action result");
                    }
                    if (story.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                    {
                        session.SettleNormalResult();
                        var followup = session.AcknowledgeNormalResult();
                        if (followup != null)
                        {
                            observeState?.Invoke(progression, scenarioState, story, "followup-before-execute", followup);
                            RunRoute(followup.Token, scenarioState,
                                progression, scan, catalog, day, slot,
                                choiceSelector: OfferChoices(followup, day, slot),
                                commandTalkSearch: session.CreateCommandTalkSearch(),
                                observeRuntime: runtime => observeLiveRuntime?.Invoke(
                                    runtime, followup.Token, day, slot, "followup-before-execute"));
                            ObserveQuests("followup-script", followup);
                            executedRoutes++;
                            session.CompleteScheduledEvent();
                            ObserveQuests("followup-complete", followup);
                            if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                            {
                                break;
                            }
                        }
                    }
                }
                if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                {
                    break;
                }
                Require(story.Phase == LovePlusStoryModePhase.DayComplete &&
                        story.CurrentDaySchedule.IsComplete,
                    "day " + day + " did not settle");
                if (ReadAndSendHomeMail("bedtime")) eveningMailCount++;
                ObserveQuests("bedtime-mail", null);
                if (!completedTelephoneCall &&
                    LovePlusFriendModeTelephoneResolver.CallableGirlSelectors(progression)
                        .Contains(openingGirl))
                {
                    var telephoneToken = LovePlusFriendModeTelephoneResolver
                        .ConversationToken(progression, openingGirl);
                    RunRoute(telephoneToken, scenarioState, progression,
                        scan, catalog, day, 3);
                    LovePlusFriendModeTelephoneResolver.RecordCall(
                        progression, openingGirl,
                        LovePlusFriendModeTelephoneResolver.NormalFriendTelephoneType,
                        LovePlusFriendTelephoneOutcome.Completed);
                    completedTelephoneCall = true;
                    executedRoutes++;
                }
                var snapshot = LovePlusFriendModeDebugSnapshot.Capture(
                    0, progression, scenarioState, story);
                Debug.Log("LOVEPLUS_FRIEND_REPLAY_DAY: girl=" + openingGirl +
                    " day=" + day + " date=" + snapshot.original_year + "-" +
                    snapshot.original_month + "-" + snapshot.original_day +
                    " routes=" + executedRoutes +
                    " abilities=" + string.Join(",",
                        snapshot.abilities.Select(value => value.value.ToString())) +
                    " tokimeki=" + string.Join(",",
                        snapshot.relationships.Select(value => value.tokimeki.ToString())) +
                    " native_score=" + string.Join(",",
                        Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Select(index => progression.Relationship(checked((uint)index))
                                .NativeCandidateScore.ToString())) +
                    " native_cap=" + string.Join(",",
                        Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Select(index => LovePlusFriendModeNativeRules.AffectionCap(
                                checked((uint)index), scenarioState).ToString())) +
                    " native_stage=" + string.Join(",",
                        Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Select(index => LovePlusFriendModeNativeRules
                                .ConditionRelationshipStage(
                                    checked((uint)index),
                                    progression.Relationship(checked((uint)index))
                                        .NativeCandidateScore, scenarioState).ToString())) +
                    " feeling=" + string.Join(",",
                        snapshot.relationships.Select(value => value.feeling.ToString())) +
                    " mail_contact=" + string.Join(",",
                        snapshot.relationships.Select(value =>
                            value.mail_menu_enabled ? "1" : "0")) +
                    " mail_qualified=" + string.Join(",", snapshot.relationships.Select(value => value.mail_contact_notified ? "1" : "0")) +
                    " contact_receipts=" + progression.FriendMode.Communications.ContactMailReceiptHistory +
                    " quest=" + string.Join(",",
                        snapshot.quests.Select(value =>
                            value.quest_id + ":" + value.state_name + ":" +
                            value.current_action_count + ":" +
                            (value.has_deadline
                                ? value.deadline_difference.ToString()
                                : "none"))) +
                    " mail=" + snapshot.mailbox_count +
                    " calls=" + snapshot.telephone_history_count +
                    " phase=" + snapshot.friend_mode_phase);
                if (day + 1 < DayCount)
                {
                    LovePlusFriendModeDayEndMailResolver.Consume(
                        scenarioState, progression);
                    session.SleepAndBuildNextDay();
                    completedDream |= CompleteBoundaryEvents(
                        session, story, scenarioState, progression,
                        scan, catalog, day + 1);
                    ObserveQuests("day-boundary", null);
                    if (story.Phase == LovePlusStoryModePhase.FriendModeCompleted)
                    {
                        break;
                    }
                    var incoming = LovePlusFriendModeOrdinaryMailResolver
                        .TryGenerateForCurrentDay(
                            scenarioState, progression, mailCatalog);
                    if (incoming != null)
                    {
                        var replies = LovePlusFriendModeMailReplyResolver.Options(
                            incoming, mailCatalog);
                        if (replies.Count > 0)
                        {
                            var resolution = LovePlusFriendModeMailReplyResolver.Send(
                                progression, incoming.Id, replies[0],
                                scenarioState, mailCatalog,
                                originalLocalClock: startDate.AddDays(progression.Calendar.Day).AddHours(8));
                            Require(incoming.IsReplied &&
                                    resolution.OutgoingMail.NativeMailId == replies[0],
                                "original ordinary mail reply was not committed");
                            Debug.Log("LOVEPLUS_FRIEND_REPLAY_MAIL_REPLY: girl=" +
                                openingGirl + " day=" + (day + 1) + " incoming=" +
                                incoming.NativeMailId + " outgoing=" + replies[0] +
                                " response=" +
                                (resolution.AutomaticResponse == null
                                    ? "none"
                                    : resolution.AutomaticResponse.NativeMailId.ToString()));
                            completedMailReply = true;
                        }
                    }
                }
            }
            if (story.Phase != LovePlusStoryModePhase.FriendModeCompleted)
            {
                LovePlusFriendModeDayEndMailResolver.Consume(
                    scenarioState, progression);
                var terminalSchedule = session.SleepAndBuildNextDay();
                Require(terminalSchedule == null &&
                        story.Phase == LovePlusStoryModePhase.ExecutingScenario,
                    "original day-limit gate did not create a boundary event");
                completedDream |= CompleteBoundaryEvents(
                    session, story, scenarioState, progression,
                    scan, catalog, DayCount);
            }
            Require(story.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                    progression.FriendMode.IsCompleted,
                "Friend Mode did not reach an original terminal script");
            Require(executedRoutes > 0, "no original routes executed");
            ObserveQuests("terminal", null);
            var output = Path.Combine(Application.dataPath, "..", "build", "friend-natural-quest-coverage");
            Directory.CreateDirectory(output);
            var policy = rivalGirl >= 0 ? "balanced-with-" + rivalGirl
                : questPriority ? "quest-priority" : "heroine-priority";
            if (initialDate.HasValue) policy += "-calendar-" + startDate.ToString("yyyyMMdd");
            if (!string.IsNullOrEmpty(outputSuffix)) policy += "-" + outputSuffix;
            File.WriteAllText(Path.Combine(output, policy + "-girl-" + openingGirl + ".json"),
                JsonConvert.SerializeObject(new
                {
                    opening_girl = openingGirl,
                    player_policy = policy,
                    initial_date = startDate.ToString("yyyy-MM-dd"),
                    final_day = progression.Calendar.Day,
                    final_partner = progression.FriendMode.LoverGirlId,
                    morning_mail = morningMailCount,
                    evening_mail = eveningMailCount,
                    accepted = acceptedQuests.OrderBy(value => value).ToArray(),
                    completed = completedQuests.OrderBy(value => value).ToArray(),
                    failed = failedQuests.OrderBy(value => value).ToArray(),
                    cross_over_events = crossOverHistory,
                    cross_over_reactions = reactionHistory,
                    rivalry_save_restores = rivalryRestoreCount,
                    player_type_deferrals = playerDeferrals,
                    player_declaration_deferrals = playerDeclarationDeferrals,
                    player_reaction_choices = playerReactionChoices,
                    player_adv_choices = playerAdvChoices,
                    adv_save_restores = advRestoreCount,
                    player_actions = playerActions,
                    player_offer_declines = playerOfferDeclines,
                    player_quest_deferrals = playerQuestDeferrals,
                    target_quest_save_restores = restoredTargetQuestStates.OrderBy(value => value).ToArray(),
                    replay_clock = "explicit-local-08:00-morning-22:00-bedtime-v1",
                    transitions = questHistory,
                    boundary = "original scripts and natural schedule; deterministic test player; no GPU/frame-timing parity claim"
                }, Formatting.Indented));
            // A bounded calendar matrix may reach the original day-100 ending.
            // Coverage expectations for the spring test policy are optional;
            // successful script execution, terminal state and quest consistency are not.
            Require((!requirePolicyCoverage || completedQuests.Count != 0) && completedQuests.All(acceptedQuests.Contains),
                "natural ToDo coverage must include observed acceptance before completion");
            Require(!requirePolicyCoverage || alternatePolicy || (morningMailCount > 0 && eveningMailCount > 0),
                "morning and bedtime mail opportunities were not independently exercised");
            Debug.Log("LOVEPLUS_FRIEND_NATURAL_QUEST_COVERAGE_OK girl=" + openingGirl +
                " policy=" + policy +
                " accepted=" + string.Join(",", acceptedQuests.OrderBy(value => value)) +
                " completed=" + string.Join(",", completedQuests.OrderBy(value => value)) +
                " failed=" + string.Join(",", failedQuests.OrderBy(value => value)));
            // Original Friend Home does not offer proactive telephone calls;
            // that menu belongs to RealTime. Do not force the old p050 contact
            // flag to manufacture a Friend call in this natural replay.
            Require(!requirePolicyCoverage || alternatePolicy || (progression.FriendMode.Communications.HasReceivedContactMail(openingGirl, 446) &&
                    progression.FriendMode.Communications.HasReceivedContactMail(openingGirl, 448) &&
                    progression.FriendMode.Communications.IsMailContactEnabled(openingGirl)),
                "natural script stages, 446 read and 448 receipt must reach the native mail menu");
            Require(!requirePolicyCoverage || alternatePolicy || proactiveMailCount > 0,
                "original proactive mail compose path was unreachable");
            if (progression.FriendMode.LoverGirlId >= 0)
            {
                Require(completedDream,
                    "a confession ending completed without the condition_042 dream chain");
            }
            else
            {
                // A fast confession route can finish before the morning
                // condition.mlp draw yields a replyable incoming row. The
                // non-confession 100-day route must still exercise that path;
                // its deterministic contract is also covered by the focused
                // Home lifecycle smoke.
                Require(!requirePolicyCoverage || alternatePolicy || completedMailReply,
                    "ordinary mail and its original reply options were unreachable");
            }
            Require(!requirePolicyCoverage || alternatePolicy || progression.FriendMode.LoverGirlId == openingGirl,
                "the two-opportunity original mail policy did not reach the target confession");
            Require(!requirePolicyCoverage || (restoredAllEncounters && restoredActiveQuest && (alternatePolicy || restoredForcedDate)),
                "natural encounter, active ToDo, and forced-date save boundaries were not all reached");
            Require(Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                    .All(girl => LovePlusFriendModeNativeRules
                        .IsEncounterHeroineAvailable(
                            checked((uint)girl), scenarioState)),
                "the original encounter routes did not introduce all three heroines");

            bool ReadAndSendHomeMail(string opportunity)
            {
                // Explicit external input for reproducible testing. These
                // hours describe the test player, not Friend Mode rules.
                var replayClock = startDate.AddDays(progression.Calendar.Day)
                    .AddHours(opportunity == "morning" ? 8 : 22);
                foreach (var incoming in progression.FriendMode.Communications.Mail
                    .Where(value => value.Direction == LovePlusFriendMailDirection.Incoming).ToArray())
                {
                    if (!incoming.IsRead)
                        LovePlusFriendQuestMailResolver.OpenMail(progression, scenarioState, incoming.Id, mailCatalog);
                    var options = LovePlusFriendModeMailReplyResolver.Options(incoming, mailCatalog);
                    if (options.Count == 0) continue;
                    // First offered reply is a test-player policy. Original mail
                    // rows decide which replies exist and whether a ToDo advances.
                    observeState?.Invoke(progression, scenarioState, story, "mail-reply-before", null);
                    LovePlusFriendModeMailReplyResolver.Send(progression, incoming.Id,
                        options[0], scenarioState, mailCatalog, originalLocalClock: replayClock);
                    observeState?.Invoke(progression, scenarioState, story, "mail-reply-after", null);
                    completedMailReply = true;
                }
                var recipient = rivalGirl >= 0 ? new[] { openingGirl, rivalGirl }
                    .Where(girl => progression.FriendMode.Communications.IsMailContactEnabled(girl))
                    .OrderBy(girl => girl == preferredMailRecipient ? 0 : 1)
                    .ThenBy(girl => progression.Relationship((uint)girl).NativeCandidateScore)
                    .DefaultIfEmpty(-1).First() : openingGirl;
                if (recipient < 0 || !progression.FriendMode.Communications.IsMailContactEnabled(recipient)) return false;
                var offered = LovePlusFriendModeMailReplyResolver.ProactiveOptions(0);
                Require(offered.Count != 0, "native compose has no first-category phrase at " + opportunity);
                observeState?.Invoke(progression, scenarioState, story, "proactive-mail-before", null);
                LovePlusFriendModeMailReplyResolver.SendProactive(
                    progression, recipient, offered[0], scenarioState, mailCatalog,
                    originalLocalClock: replayClock);
                observeState?.Invoke(progression, scenarioState, story, "proactive-mail-after", null);
                proactiveMailCount++;
                return true;
            }

            Func<int, int, int> OfferChoices(LovePlusEventState ev, int currentDay, int currentSlot)
            {
                var planned = questChoicePlanner?.Invoke(ev, progression, scenarioState, story);
                if (planned != null) return planned;
                if (declinedOfferTokens == null || !declinedOfferTokens.Contains(ev.Token)) return null;
                if (ev.HeroineIndex < 0 || progression.Relationship((uint)ev.HeroineIndex).NativeCandidateScore < declineOffersAtScore)
                    return null;
                // Explicit alternate test-player dialogue input. The original
                // script alone decides whether the response refuses a quest.
                return (choice, count) =>
                {
                    var selected = count - 1;
                    playerOfferDeclines.Add(new { day = currentDay, slot = currentSlot,
                        token = "0x" + ev.Token.ToString("x16"), choice, count, selected });
                    return selected;
                };
            }

            void ObserveQuests(string boundary, LovePlusEventState ev)
            {
                observeState?.Invoke(progression, scenarioState, story, boundary, ev);
                if (ev != null && boundary.EndsWith("-script", StringComparison.Ordinal) &&
                    (crossOverTokens.Contains(ev.Token) || reactionTokens.Contains(ev.Token)))
                {
                    var isCross = crossOverTokens.Contains(ev.Token);
                    (isCross ? crossOverHistory : reactionHistory).Add(new
                    {
                        day = progression.Calendar.Day,
                        slot = progression.Calendar.DayPart,
                        token = "0x" + ev.Token.ToString("x16"),
                        source = ev.StableEventId,
                        scores = Enumerable.Range(0, LovePlusProgressionState.GirlCount)
                            .Select(girl => progression.Relationship((uint)girl).NativeCandidateScore).ToArray()
                    });
                    pendingRivalryRestore = true;
                    Debug.Log((isCross ? "LOVEPLUS_FRIEND_NATURAL_CROSS_OVER" :
                        "LOVEPLUS_FRIEND_NATURAL_RIVALRY_REACTION") + ": opening=" + openingGirl +
                        " rival=" + rivalGirl + " day=" + progression.Calendar.Day +
                        " token=0x" + ev.Token.ToString("x16"));
                }
                foreach (var row in LovePlusFriendModeDebugSnapshot.Capture(
                    0, progression, scenarioState, story).quests)
                {
                    if (LovePlusFriendQuestState.IsActive(scenarioState, row.quest_id)) acceptedQuests.Add(row.quest_id);
                    if (LovePlusFriendQuestState.IsFinished(scenarioState, row.quest_id)) completedQuests.Add(row.quest_id);
                    if (LovePlusFriendQuestState.IsFailed(scenarioState, row.quest_id)) failedQuests.Add(row.quest_id);
                    var key = row.state + ":" + row.current_action_count + ":" + row.state_name;
                    if (questLastStates.TryGetValue(row.quest_id, out var last) && last == key) continue;
                    questLastStates[row.quest_id] = key;
                    questHistory.Add(new
                    {
                        day = progression.Calendar.Day,
                        slot = progression.Calendar.DayPart,
                        boundary,
                        token = ev == null ? null : "0x" + ev.Token.ToString("x16"),
                        source = ev?.StableEventId,
                        quest = row
                    });
                }
            }
        }

        private static LovePlusStoryModeSession RoundTripAtPlanningBoundary(
            ref LovePlusProgressionState progression,
            ref ScenarioGameState scenarioState,
            ref LovePlusStoryModeState story,
            string milestone,
            int day)
        {
            Require(story.Phase == LovePlusStoryModePhase.Planning &&
                    story.CurrentDaySchedule != null,
                milestone + " save was attempted outside a planning boundary");
            var expectedDay = progression.Calendar.Day;
            var expectedScheduleDay = story.CurrentDaySchedule.GameDay;
            var loaded = LovePlusSaveCodec.Restore(
                LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(
                        LovePlusSaveCodec.Capture(
                            progression,
                            scenarioState,
                            revision: day + 1,
                            savedAt: DateTimeOffset.Parse("2026-09-17T00:00:00Z")
                                .AddDays(day),
                            storyMode: story))));
            progression = loaded.Progression;
            scenarioState = loaded.ScenarioState;
            story = loaded.StoryMode;
            Require(progression.Calendar.Day == expectedDay &&
                    story.Phase == LovePlusStoryModePhase.Planning &&
                    story.CurrentDaySchedule != null &&
                    story.CurrentDaySchedule.GameDay == expectedScheduleDay,
                milestone + " save/restore changed the planning boundary");
            Debug.Log("LOVEPLUS_FRIEND_REPLAY_RESTORE: milestone=" + milestone +
                " day=" + day);
            return new LovePlusStoryModeSession(
                progression,
                scenarioState,
                story,
                LovePlusStoryModeDemoContent.Create(),
                new LovePlusFriendScheduleEventResolver(
                    LovePlusFriendConditionDatabase.LoadFromResources()));
        }

        private static bool CompleteBoundaryEvents(
            LovePlusStoryModeSession session,
            LovePlusStoryModeState story,
            ScenarioGameState scenarioState,
            LovePlusProgressionState progression,
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            int day)
        {
            var completedDream = false;
            while (story.Phase == LovePlusStoryModePhase.ExecutingScenario &&
                   story.CurrentDaySchedule == null)
            {
                var boundary = session.CurrentExecutingEvent;
                Require(boundary != null, "day-boundary phase has no event");
                completedDream |= boundary.StableEventId != null &&
                    boundary.StableEventId.StartsWith(
                        "friend-condition:dream:", StringComparison.Ordinal);
                RunRoute(boundary.Token, scenarioState, progression,
                    scan, catalog, day, 3);
                session.CompleteScheduledEvent();
            }
            return completedDream;
        }

        internal static void RunRoute(
            ulong token,
            ScenarioGameState state,
            LovePlusProgressionState progression,
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            int day,
            int slot,
            Func<int, int, int> choiceSelector = null,
            Func<ulong> commandTalkSearch = null,
            int? openingGirl = null,
            Action<ScenarioRuntime> observeRuntime = null,
            LovePlusPlayerProfile playerProfile = null)
        {
            Debug.Log("LOVEPLUS_FRIEND_REPLAY_ROUTE: day=" + day + " slot=" + slot +
                " token=0x" + token.ToString("x16"));
            var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
            using (var player = new LovePlusScenarioPlayerSession(loaded))
            {
                //The headless fixture owns a real Player NameCode record,
                //just as a new StoryModeState owns its default Profile. Only
                //a wholly unconstructed fixture receives the native constructor;
                //existing/partial records must not be reset between routes.
                var profile = playerProfile ?? LovePlusPlayerProfile.CreateDefault();
                if (LovePlusLoverPlayerNameSession.CaptureArchive(state) == null)
                    LovePlusLoverPlayerNameSession.InitializeNewPlayer(state, profile);
                var text = LovePlusFriendMailTextCatalog.LoadFromResources();
                using var nameText = new LovePlusLoverDateTextScope(
                    new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo()), text);
                LovePlusLoverScriptNameText.Initialize(state, progression.LoverMode, profile, text,
                    nameText.SetNativeSlot, nameText.SetNativeSlotUnavailable, true);
                var commands = player.CreateCommandRegistry();
                LovePlusFriendModePortableCommands.Register(
                    commands, progression, _ => { },
                    (girl, name) => Require(girl < LovePlusProgressionState.GirlCount,
                        name + " invalid heroine"),
                    _ => { }, _ => { });
                // These are persistent opening owners, not presentation-only fallbacks.
                // The original p000 choices call 103/102 with their branch values.
                commands.Register(103, context => progression.OpeningProfile.WriteNativeRoomStyle(
                    context, context.Runtime.LoverScriptProcess?.Replay ?? 0), replace: true);
                commands.Register(102, context =>
                {
                    var result = LovePlusLoverScriptTextCommands.ExecuteBound(context);
                    if (context.Arguments.Count != 0 && context.Runtime.ScriptTextCommands.CanWriteFirstPerson)
                    {
                        var value = unchecked((byte)context.RequireLastArgument());
                        if (value <= 1) progression.OpeningProfile.SetFirstPersonStyle(value);
                    }
                    return result;
                }, NativeCommandImplementationStatus.Portable, true);
                if (openingGirl.HasValue)
                {
                    // The selected opening-profile response is test input;
                    // all original script state writes retain real handlers.
                    commands.Register(292, _ => ScenarioCommandResult.Completed(
                        checked((uint)openingGirl.Value)), replace: true);
                }
                // Same calendar-backed getSeason as the actual UI host. The
                // prior headless harness silently used the registry's zero
                // fallback, so a summer/winter save still replayed spring.
                commands.Register(128, _ => ScenarioCommandResult.Completed(
                    checked((uint)progression.Calendar.OriginalDate.SeasonIndex)),
                    NativeCommandImplementationStatus.Portable, true);
                // Deterministic test-player input for the original DR dream
                // mini-game. code.bin's main native table routes IDs 438..473
                // to its zero-return fallback; the interactive DR owner is not
                // present in that table. A headless run has no pointer surface,
                // so visit each distinct script-authored hit target once. This
                // is test input only; it is not registered by the game runtime.
                var visitedDreamTargets = new HashSet<string>(StringComparer.Ordinal);
                commands.Register(
                    448,
                    context =>
                    {
                        var target = string.Join(",", context.Arguments.Select(
                            value => value.ToString()));
                        return ScenarioCommandResult.Completed(
                            visitedDreamTargets.Add(target) ? 1u : 0u);
                    },
                    NativeCommandImplementationStatus.Portable,
                    true);
                // The same absent DR owner supplies speech-recognition result
                // 3 for a successful phrase. Use that documented script result
                // as deterministic headless player input so ASR retry loops can
                // be replayed without a microphone.
                commands.Register(
                    454,
                    _ => ScenarioCommandResult.Completed(3),
                    NativeCommandImplementationStatus.Portable,
                    true);
                var runtime = new ScenarioRuntime(
                    state, commands,
                    new SceneDataPresentationDispatchHandler(
                        loaded.Presentations, player.Presentation),
                    loaded.Scripts);
                using var scriptText = new LovePlusLoverScriptTextCommands(runtime, nameText, text,
                    true, true, 0, null, null);
                runtime.ScriptTextCommands = scriptText;
                using var nameVoice = new LovePlusScriptCallingNameVoice(runtime, profile,
                    progression.ProfileGirl, !progression.LoverMode.IsActive, 0, text,
                    nameText.SetNativeSlot, () => !nameText.IsDisposed);
                using var presentationOwners = new HeadlessPresentationOwners(runtime, commands,
                    progression, player.Presentation, nameText, text);
                var completedOnEntry = progression.FriendMode.IsCompleted;
                var endingOnEntry = progression.FriendMode.IsEnding;
                var observedEndingRequest = false;
                int[] encounterBefore = null;
                runtime.OperationExecuting += operation =>
                {
                    if (operation.op == "call_native" && operation.function_id == 302)
                        encounterBefore = state.SnapshotEncounterLog();
                };
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 302)
                    {
                        Require(encounterBefore != null, "encounter history lacked its actual pre-call owner");
                        var expected = context.Arguments.Count != 0 && context.RequireLastArgument() < 3
                            ? new[] { checked((int)context.RequireLastArgument()) }.Concat(encounterBefore.Take(7)).ToArray()
                            : encounterBefore;
                        Require(state.SnapshotEncounterLog().SequenceEqual(expected) &&
                            result.ReturnValue == (uint)context.Arguments.Count,
                            "native302 bypassed the actual Player encounter-history write or argc");
                    }
                    if (context.Operation.function_id != 301 || completedOnEntry) return;
                    Require(progression.FriendMode.IsEnding && !progression.FriendMode.IsCompleted,
                        "native301 completed Friend before the actual VM END");
                    Require(progression.FriendMode.RawGameOverValue == (context.Arguments.Count == 0
                        ? uint.MaxValue : context.RequireLastArgument()) &&
                        result.ReturnValue == (uint)context.Arguments.Count,
                        "native301 did not preserve its actual ending request and argc");
                    observedEndingRequest = true;
                };
                runtime.CommandTalkSearch = commandTalkSearch;
                observeRuntime?.Invoke(runtime);
                var status = runtime.Start(loaded.ScenarioObject,
                    checked((int)(token & 0xffffu)));
                var resumes = 0;
                var choices = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 2048)
                {
                    var ticket = runtime.PendingTicket;
                    Require(ticket != null, "route suspended without ticket");
                    var choiceIndex = 0;
                    if (ticket.Kind == ScenarioTicketKind.Choice)
                    {
                        var optionCount = checked((int)ticket.Payload);
                        choiceIndex = choiceSelector != null
                            ? choiceSelector(choices, optionCount)
                            : choices == 0 &&
                              (token == 0x14008e013f040000ul ||
                               token == 0x0b03cb04b0000005ul) ? 1 : 0;
                        if (choiceIndex < 0 || choiceIndex >= optionCount)
                        {
                            throw new InvalidOperationException(
                                $"choice selector returned {choiceIndex} for {ticket.Payload} options");
                        }
                        choices++;
                    }
                    status = runtime.Resume(ticket,
                        ticket.Kind == ScenarioTicketKind.Choice
                            // Original t142 object 206 has a two-step
                            // invitation branch. Declining the first prompt
                            // keeps its selector-1 follow-up reachable.
                            // k971/object16's other answer reaches its
                            // script-owned quest-success flag. These are
                            // test-player choices, never production rules.
                            ? ticket.EncodeChoiceIndex(choiceIndex)
                            : 0);
                }
                Require(status == ScenarioRuntimeStatus.Completed,
                    "route 0x" + token.ToString("x16") + " failed on day " + day +
                    " slot " + slot + ": " +
                    (runtime.Error?.Message ?? status.ToString() +
                        (runtime.PendingTicket == null
                            ? string.Empty
                            : " at " + runtime.PendingTicket.Label + "/" +
                              runtime.PendingTicket.Kind)));
                //The headless schedule host consumes only the real request
                //after full VM END. Fault/suspension exits above keep it pending.
                //Lover initialization, coda/Profile writes and durable save or
                //retry remain with the caller's actual schedule/save host.
                if (progression.FriendMode.IsEnding)
                {
                    Require(observedEndingRequest || endingOnEntry,
                        "headless END has no observed original ending request");
                    var raw = progression.FriendMode.RawGameOverValue;
                    var girl = raw < LovePlusProgressionState.GirlCount ? checked((int)raw) : -1;
                    progression.FriendMode.Complete(girl);
                    Require(runtime.Status == ScenarioRuntimeStatus.Completed &&
                        progression.FriendMode.IsCompleted && progression.FriendMode.LoverGirlId == girl,
                        "headless host failed to consume the actual request at VM END");
                }
            }
        }

        //The Editor headless host owns these real control states even though
        //it does not draw a canvas. Dialogue notifications begin the actual
        //Message timer; native520/1057/1077 keep their common command bodies.
        private sealed class HeadlessPresentationOwners : IDisposable
        {
            private readonly ScenarioRuntime runtime;
            private readonly LovePlusScenarioPlayerPresentationSink presentation;
            private readonly LovePlusLoverDateTextScope scope;
            private readonly LovePlusMessageControlState message;
            private bool disposed;

            public HeadlessPresentationOwners(ScenarioRuntime runtime, NativeCommandRegistry commands,
                LovePlusProgressionState progression, LovePlusScenarioPlayerPresentationSink presentation,
                LovePlusLoverDateTextScope scope, LovePlusFriendMailTextCatalog text)
            {
                this.runtime = runtime;
                this.presentation = presentation;
                this.scope = scope;
                message = LovePlusMessageControlState.ForProcess((object)runtime.LoverScriptProcess ??
                    runtime.LoverDateStageContext?.Process ?? (object)runtime);
                var hardware = new LovePlusHardwarePositionState();
                hardware.Initialize();
                LovePlusPresentationControlCommands.Bind(runtime, new LovePlusPresentationControlCommands.Inputs
                {
                    ProcessPresent = true, MessagePresent = true, Message = message,
                    HardwarePosition = hardware,
                    //This ordinary Friend fixture has no StaffRoll task.
                    StaffRoll = () => new LovePlusStaffRollLcdObservation(false),
                    TextPresent = true, SetText = scope.SetNativeSlot, ResolveText = text.Resolve,
                    Validate = Validate
                });
                //Exercise the actual player registry, including302. Bind the
                //same progression, Player history and Bit bank explicitly;
                //a registry override must not hide a production regression.
                var friend = LovePlusFriendStateProcessOwners.ForProgression(progression, runtime.GameState,
                    replay: 0, processPresent: true, flagsPresent: true);
                friend.Validate = Validate;
                LovePlusFriendStateCommands.Bind(runtime, friend);
                presentation.DialoguePresented += BeginLine;
            }

            private void BeginLine(SceneDialogueLine line)
            {
                Validate();
                message.BeginLine();
            }

            private void Validate()
            {
                if (disposed || scope.IsDisposed || message.IsRetired)
                    throw new ObjectDisposedException(nameof(HeadlessPresentationOwners));
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                presentation.DialoguePresented -= BeginLine;
                LovePlusFriendStateCommands.Retire(runtime);
                message.Dispose();
            }
        }

        private static void Require(bool condition, string detail)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Friend Mode headless replay failed: " + detail);
            }
        }
    }
}
