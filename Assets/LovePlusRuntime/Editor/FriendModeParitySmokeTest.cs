#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LovePlus.Demo;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class FriendModeParitySmokeTest
    {
        [MenuItem("LovePlus/Tests/Friend Mode Parity Verification")]
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            VerifyRelationshipStartedDateAndModifiers(root);
            VerifyWakeupSoonFirstDateAndRetrospectCoda(root);
            VerifyFriendResetPenaltyAndSavedGirl();
            VerifyFriendEncounter921And922Overrides();
            VerifyOriginal3dsFriendModeImport();
            VerifyFriendNaturalDreamTimeDayAndSection4Import();
            VerifySpecialItemEnablementAndGuideBrowser();
            VerifyFriendRoomSubpageUi();
            Debug.Log("LOVEPLUS_FRIEND_MODE_PARITY_SMOKE_PASS");
        }

        public static void RunRegressionSuiteFromCommandLine()
        {
            var tests = new (string Name, Action Run)[]
            {
                ("FriendModeParitySmokeTest", RunFromCommandLine),
                ("FriendConditionDatabaseSmokeTest", FriendConditionDatabaseSmokeTest.RunFromMenu),
                ("FriendFirstAppearanceDaySmokeTest", FriendFirstAppearanceDaySmokeTest.RunRegressionFromCommandLine),
                ("FriendEndingQuerySmokeTest", FriendEndingQuerySmokeTest.RunFromCommandLine),
                ("FriendModeHomeLifecycleSmokeTest", FriendModeHomeLifecycleSmokeTest.RunFromMenu),
                ("LoverDateOwnerHostSmokeTest", LoverDateOwnerHostSmokeTest.RunFromCommandLine),
                ("LoverHomeRtcSmokeTest", LoverHomeRtcSmokeTest.RunFromCommandLine),
                ("RetrospectSessionSmokeTest", RetrospectSessionSmokeTest.RunFromCommandLine),
                ("TutorialGuideSaveSmokeTest", TutorialGuideSaveSmokeTest.RunFromCommandLine),
                ("RelationshipByte40SmokeTest", RelationshipByte40SmokeTest.RunFromCommandLine),
                ("PresentationCommandCompletionSmokeTest", PresentationCommandCompletionSmokeTest.RunRemainingFromCommandLine),
                ("LovePlusStoryRecoverySmokeTest", () => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusStoryRecoverySmokeTest", "RunFromCommandLine")),
                ("LovePlusTodoUiSmokeTest", () => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusTodoUiSmokeTest", "RunFromMenu")),
                ("LovePlusGameSettingsSmokeTest", () => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusGameSettingsSmokeTest", "RunFromMenu")),
                ("LovePlusDataManagementUiSmokeTest", () => LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusDataManagementUiSmokeTest", "RunFromCommandLine"))
            };
            var failures = new System.Collections.Generic.List<string>();
            foreach (var (name, run) in tests)
            {
                Debug.Log("LOVEPLUS_SUITE_START: " + name);
                try
                {
                    run();
                    Debug.Log("LOVEPLUS_SUITE_PASS: " + name);
                }
                catch (Exception ex)
                {
                    Debug.LogError($"LOVEPLUS_SUITE_FAIL: {name}: {ex.GetType().Name}: {ex.Message}");
                    failures.Add($"{name}: {ex.Message}");
                }
            }
            if (failures.Count > 0)
                throw new InvalidOperationException("Regression suite failures: " + string.Join(" | ", failures));
            Debug.Log($"LOVEPLUS_FRIEND_PARITY_REGRESSION_SUITE_PASS count={tests.Length}");
        }

        private static void VerifyRelationshipStartedDateAndModifiers(string root)
        {
            var storeDir = Path.Combine(Path.GetTempPath(), "loveplus-fmp-clock-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(storeDir);
                var opening = new DateTime(2026, 4, 1, 9, 0, 0);
                var realConfessionTime = new DateTime(2026, 12, 3, 18, 30, 0);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => opening);
                persistent.StartNewGame();
                persistent.StoryMode.BeginOpening();
                persistent.StoryMode.CompleteOpening();

                // Test Friend day-end 0x48e1dc modifier counter decay.
                LovePlusOriginalAbilityEffectResolver.SetModifierCount(persistent.ScenarioState, 5, 3);
                var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
                var session = new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState,
                    persistent.StoryMode, LovePlusStoryModeDemoContent.Create(),
                    new LovePlusFriendScheduleEventResolver(database))
                {
                    CurrentNativeTime = () => realConfessionTime
                };

                // Run one full Friend day and advance to verify 0x48e1dc modifier decay.
                session.BuildSchedule(LovePlusFriendModeDayKindResolver.Resolve(persistent.Progression.Calendar));
                for (var slot = 0; slot < 4; slot++) session.CommitCandidate(slot, 0);
                session.ConfirmSchedule();
                for (var slot = 0; slot < 4; slot++)
                {
                    session.ExecuteNextSlot();
                    while (persistent.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult ||
                           persistent.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario)
                    {
                        if (persistent.StoryMode.Phase == LovePlusStoryModePhase.PresentingNormalResult)
                        {
                            session.SettleNormalResult();
                            session.AcknowledgeNormalResult();
                        }
                        else
                        {
                            session.CompleteScheduledEvent();
                        }
                    }
                }
                session.SleepAndBuildNextDay();
                while (persistent.StoryMode.Phase == LovePlusStoryModePhase.ExecutingScenario)
                    session.CompleteScheduledEvent();
                Need(LovePlusOriginalAbilityEffectResolver.GetModifierCount(persistent.ScenarioState, 5) == 2,
                    "Friend day-end did not decrement ability modifier counter (0x48e1dc).");

                // Complete confession on accelerated Friend day 5, real time 2026-12-03.
                var confProg = new LovePlusProgressionState(day: 5,
                    originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(opening, 5), observedDate: opening);
                var confState = new ScenarioGameState();
                confState.WriteBitFlag(0x040003a5u, 1);
                var confStory = new LovePlusStoryModeState();
                confStory.BeginOpening(); confStory.CompleteOpening();
                var confSession = new LovePlusStoryModeSession(confProg, confState, confStory,
                    LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database))
                {
                    CurrentNativeTime = () => realConfessionTime
                };
                confProg.FriendMode.RequestEnding(0);
                confStory.BeginDayBoundaryEvent(new LovePlusEventState(1, 0, 0x1400000000040000ul, 0));
                confSession.CompleteScheduledEvent();
                Need(confProg.LoverMode.IsActive, "Confession did not enter Lover Mode.");
                var started = confProg.LoverMode.RelationshipStartedDate;
                Need(started.HasValue && started.Value.Year == 2026 && started.Value.Month == 12 && started.Value.Day == 3,
                    $"RelationshipStartedDate used Friend calendar instead of RTC: {started:yyyy-MM-dd}");
                Need(confState.ReadBitFlag(0x040003a5u) == 0,
                    "Ordinary confession did not clear 0x040003a5.");
            }
            finally { if (Directory.Exists(storeDir)) Directory.Delete(storeDir, true); }
        }

        private static void VerifyWakeupSoonFirstDateAndRetrospectCoda(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var now = new DateTime(2026, 12, 3, 18, 30, 0);
            var progression = new LovePlusProgressionState(originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(now), observedDate: now);
            var state = new ScenarioGameState();
            progression.FriendMode.Complete(0);
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0),
                LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(now));
            var story = new LovePlusStoryModeState();
            story.BeginOpening(); story.CompleteOpening(); story.CompleteFriendMode();
            var session = new LovePlusStoryModeSession(progression, state, story,
                LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database))
            {
                CurrentNativeTime = () => now
            };
            session.InitializeLoverHome(observedTime: now);

            LovePlusEventState RunWakeupSoon()
            {
                var resolver = LovePlusLoverSleepEventResolver.LoadFromResources();
                return session.TryBeginLoverWakeupSoon(now, staged =>
                {
                    var input = new LovePlusLoverDreamProgressionInput(progression, now,
                        bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                        scenarioState: staged, playerProfile: story.Profile,
                        weatherAvailable: false, currentDay: session.LoverCurrentDay, calendarEnabled: true)
                    {
                        NativeClockTime = now,
                        IsFriendContext = false,
                        IgnoreFixedStudySessionCapacity = true,
                        StorageTaskPresent = false
                    };
                    var ctx = new LovePlusLoverDreamConditionContext(staged, input);
                    return LovePlusLoverHomeInterruptResolver.ResolveWakeupSoon(
                        staged, now, 0x38, 0, resolver, ctx.Evaluate,
                        count => (int)staged.NextRandom((uint)count));
                });
            }

            // Fresh post-confession Lover save: FirstDateSeenFlag(0) == 0 -> must resolve First Date [tka]142:208!
            var firstDate = RunWakeupSoon();
            Need(firstDate != null && firstDate.Token == LovePlusLoverHomeInterruptResolver.FirstDateToken(0) &&
                firstDate.Type == 4,
                "Post-confession wakeup_soon did not resolve Manaka First Date (t142:208).");
            session.CompleteScheduledEvent();

            // After First Date flag is set, wakeup_soon returns null and p091 tutorial can trigger.
            LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(state);
            Need(RunWakeupSoon() == null,
                "Wakeup_soon fired again after FirstDateSeenFlag was set.");

            // After Retrospect same-girl personality change (0x040003a5 == 1), wakeup_soon resolves [tka]143!
            state.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1);
            state.WriteBitFlag(0x040003a5u, 1);
            var coda = RunWakeupSoon();
            Need(coda != null && coda.Type == 4,
                "Retrospect personality-change follow-up (0x040003a5 == 1) did not resolve in wakeup_soon.");
            session.CompleteScheduledEvent();
        }

        private static void VerifyFriendResetPenaltyAndSavedGirl()
        {
            var now = new DateTime(2026, 12, 3, 12, 0, 0);
            var progression = new LovePlusProgressionState(originalDate: LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(now), observedDate: now);
            var state = new ScenarioGameState();
            // Girl 1 (Rinko) and Girl 2 (Nene) both met (introduced + stage >= 1), tied score 100, Nene most recently encountered.
            progression.Relationship(1).SetNativeCandidateScores(100, 0);
            progression.Relationship(2).SetNativeCandidateScores(100, 0);
            state.WriteBitFlag(0x8b000002u, 1); // Rinko introduced
            state.WriteBitFlag(0x81000002u, 1); // Nene introduced
            state.PushEncounterLog(2);
            Need(LovePlusFriendModeNativeRules.ResolveSavedFriendGirl(progression, state) == 2,
                "ResolveSavedFriendGirl did not break tie via EncounterLog[0].");

            // !hasSceneGirl must NOT increment InterruptionCount; per-girl Friend bit flag routes a925 -> a041.
            var storeDir = Path.Combine(Path.GetTempPath(), "loveplus-fmp-rec-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(storeDir);
                var session = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                session.StartNewGame();
                session.StoryMode.BeginOpening();
                session.StoryMode.CompleteOpening();
                session.StartNewStorySession(new DateTimeOffset(now));
                session.Save();

                // Reload with no met girl and no OpeningProfile.Character -> must NOT increment InterruptionCount!
                var reloadNoGirl = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(reloadNoGirl.TryLoad(), "Reload Friend slot with no girl.");
                var reviewNoGirl = reloadNoGirl.ReviewStorySession(new DateTimeOffset(now.AddMinutes(5)), friend: true);
                Need(reviewNoGirl.Prompt == LovePlusStoryRecoveryPrompt.None,
                    "Missing Friend scene girl unexpectedly returned a recovery prompt.");
                reloadNoGirl.ContinueStorySession(reviewNoGirl);
                Need(store.TryLoad(session.SlotName, out var afterNoGirl) &&
                     afterNoGirl.story_session_recovery.InterruptionCount == 0,
                    "Missing Friend scene girl incremented InterruptionCount.");

                // Now set Nene met and test FirstReminder (a925) -> sets 0x81000851 -> next time routes Apology (a041).
                reloadNoGirl.Progression.OpeningProfile.SetCharacter(2);
                reloadNoGirl.Save();
                var reloadNene = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(reloadNene.TryLoad(), "Reload Friend slot with Nene.");
                var firstReview = reloadNene.ReviewStorySession(new DateTimeOffset(now.AddMinutes(5)), friend: true);
                Need(firstReview.Prompt == LovePlusStoryRecoveryPrompt.FirstReminder && firstReview.SceneGirl == 2,
                    "First Nene Friend penalty did not select FirstReminder (a925).");
                reloadNene.ContinueStorySession(firstReview);
                Need(reloadNene.ScenarioState.ReadBitFlag(0x81000851u) == 1,
                    "ContinueStorySession did not set Nene's FriendFirstReminderFlag (0x81000851).");

                var reloadNene2 = new LovePlusPersistentSession(store, "save01", localNowProvider: () => now);
                Need(reloadNene2.TryLoad(), "Reload Friend slot after first penalty.");
                var secondReview = reloadNene2.ReviewStorySession(new DateTimeOffset(now.AddMinutes(10)), friend: true);
                Need(secondReview.Prompt == LovePlusStoryRecoveryPrompt.Apology && secondReview.SceneGirl == 2,
                    "Second Nene Friend penalty with 0x81000851 set did not select Apology (a041).");
            }
            finally { if (Directory.Exists(storeDir)) Directory.Delete(storeDir, true); }
        }

        private static void VerifyFriendEncounter921And922Overrides()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            uint RunNativeCall(ScenarioGameState state, uint routeHigh, uint routeLow, uint functionId, params uint[] args)
            {
                var argNodes = args.Select((v, i) => new ScenarioArgument
                {
                    push_index = i,
                    value = new ScenarioExpression { kind = "constant", value = v }
                }).ToArray();
                var obj = new ScenarioObjectIr
                {
                    index = 0,
                    route = new ScenarioDispatchRoute { dispatch_route_high = routeHigh, dispatch_route_low = routeLow },
                    entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "bb0" } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "bb0",
                            operations = new[]
                            {
                                new ScenarioOperation
                                {
                                    op = "call_native",
                                    function_id = functionId,
                                    argument_count = args.Length,
                                    arguments = argNodes,
                                    source_offsets = new[] { 1 }
                                }
                            },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = new ScenarioExpression { kind = "operation_result", source_offset = 1 },
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                            },
                            terminator = new ScenarioTerminator
                            {
                                op = "return",
                                value = new ScenarioExpression { kind = "operation_result", source_offset = 1 }
                            }
                        }
                    }
                };
                var rt = new ScenarioRuntime(state, commands);
                var status = rt.Start(obj, 0);
                Need(status == ScenarioRuntimeStatus.Completed, $"VM call {functionId} ended in {status}: {rt.Error?.Message}");
                return rt.ReturnValue;
            }

            // [tka]921 face encounter: 632 -> 1, 638 -> 0.
            var state921 = new ScenarioGameState();
            var rt921_632 = RunNativeCall(state921, 0x14039900u, 0x00040000u, 632);
            var rt921_638 = RunNativeCall(state921, 0x14039900u, 0x00040000u, 638);
            Need(rt921_632 == 1u && rt921_638 == 0u,
                $"t921 face encounter returned 632={rt921_632}, 638={rt921_638} (expected 1, 0).");

            // [tka]922 voice encounter: 699 -> 0, 656 -> 1, 669 writes Friend calling name.
            var state922 = new ScenarioGameState();
            LovePlusLoverHerNameSession.InitializeNewPlayer(state922);
            var r699 = RunNativeCall(state922, 0x0b039a00u, 0x00040000u, 699, 0u);
            var r656 = RunNativeCall(state922, 0x0b039a00u, 0x00040000u, 656);
            var r669 = RunNativeCall(state922, 0x0b039a00u, 0x00040000u, 669, 1u, 1u);
            Need(r699 == 0u && r656 == 1u && r669 == 2u,
                $"k922 voice encounter returned 699={r699}, 656={r656}, 669={r669}.");
            var rinkoName = LovePlusLoverHerNameSession.ReadName(state922, new LovePlusLoverModeState(), 1);
            Need(rinkoName == 1, $"k922 669 did not persist Rinko calling name (got {rinkoName}).");

            // Default unrouted synthetic script retains original SkipRecognition fallback.
            var stateDef = new ScenarioGameState();
            Need(RunNativeCall(stateDef, 0x14006400u, 0x00040000u, 632) == 0u &&
                 RunNativeCall(stateDef, 0x14006400u, 0x00040000u, 656) == 0xffu,
                "Default SkipRecognition fallback was altered for non-921/922 scripts.");
        }

        private static void VerifyOriginal3dsFriendModeImport()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-fmp-3ds-" + Guid.NewGuid().ToString("N"));
            try
            {
                var archiveDir = Path.Combine(root, "3ds");
                var saveRoot = Path.Combine(root, "unity");
                Directory.CreateDirectory(archiveDir);
                Directory.CreateDirectory(saveRoot);
                WriteSyntheticFriendArchive(archiveDir);

                var asm = typeof(LovePlusJsonSaveStore).Assembly;
                var archiveType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
                var importerType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true);
                var archive = archiveType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { archiveDir, null });
                var convert = importerType.GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic);
                var store = new LovePlusJsonSaveStore(saveRoot);

                var doc = (LovePlusSaveDocument)convert.Invoke(null, new object[] { archive, 0, store });
                Need(store.TryImportEmptySlot("save01", doc), "Import Friend 3DS slot into save01.");
                var session = new LovePlusPersistentSession(store, "save01");
                Need(session.TryLoad(), "Imported Friend 3DS slot failed cold load.");

                var state = session.ScenarioState;
                var prog = session.Progression;
                // Section 03: ability previous + growth flags + PlayerType + FirstPersonStyle
                Need(state.ReadNativeValue(LovePlusNativeStateKeys.PlayerAbilityPrevious(0)) == 40u, "Ability previous not imported.");
                Need(state.ReadNativeValue(LovePlusOriginalAbilityEffectResolver.AbilityGrowthFlagStateKey(0, 0)) == 1u, "Ability growth flag 0 not imported.");
                Need(prog.FriendMode.MailCallbacks.Value10 == 145 && prog.FriendMode.MailCallbacks.Previous10 == 140 &&
                     prog.FriendMode.MailCallbacks.Value1C == 112 && prog.FriendMode.MailCallbacks.PersonalityKind == 1 &&
                     prog.FriendMode.MailCallbacks.PersonalityChange == 2,
                    "PlayerType (Section 03 +0x261) not imported.");
                Need(prog.OpeningProfile.FirstPersonStyle == 1 && prog.OpeningProfile.Character == 2,
                    "FirstPersonStyle or Friend OpeningProfile.Character not imported.");

                // Section 05: previous schedule grades (day 12 -> Calendar.Day = 11 -> previous_day = 10)
                var prevGrades = prog.FriendScheduleHistory.ReadPreviousGrades(prog.Calendar.Day);
                Need(prevGrades != null && prevGrades.SequenceEqual(new[] { 0, 1, 2, 3 }),
                    "Previous schedule grades (Section 05) not imported.");

                // Section 07: ability modifier counters
                Need(LovePlusOriginalAbilityEffectResolver.GetModifierCount(state, 7) == 4,
                    "Ability modifier counter (Section 07 +0x12B3) not imported.");

                // Section 10: TIME deadlines
                Need(LovePlusFriendTimeFlags.IsEnabled(state, 0x04000001u, 12, 8, 1),
                    "TIME deadline (Section 10) not imported.");

                // Section 11: TODO quest active/finished/actionCount + 1-based -> 0-based deadline alignment
                Need(LovePlusFriendQuestState.IsActive(state, 1) && LovePlusFriendQuestState.ReadActionCount(state, 1) == 3,
                    "Active TODO quest (Section 11) not imported.");
                Need(LovePlusFriendQuestState.TryGetNativeDeadlineDifference(state, 1, prog.Calendar.Day, out var questDiff) &&
                     questDiff == 6,
                    $"Imported 3DS Friend quest deadline off-by-one: expected 18-12=6, got {questDiff}.");
                Need(LovePlusFriendQuestState.IsFinished(state, 2) &&
                     LovePlusFriendQuestState.TryGetCompletionDate(state, 2, out var compDate) &&
                     compDate == new DateTime(2026, 4, 15),
                    "Finished TODO quest + completion date (Section 11) not imported.");

                // Section 12: native_relationship_40
                Need(prog.Relationship(0).NativeRelationship40 == 1 && prog.Relationship(1).NativeRelationship40 == 0,
                    "Relationship native_relationship_40 (Section 12 +0x2a) not imported.");

                // Section 14: Town spot counts, spot history, cooldown
                Need(LovePlusFriendSpotCounts.ReadDateCooldown(state) == 9, "Town cooldown (Section 14 +0xD1D) not imported.");
                Need(LovePlusFriendSpotHistory.ReadRecord(state, 0) == 0x051403u, "Town spot history (Section 14 +0x5FD) not imported.");

                // Section 21: Event history global + girl dates
                Need(new LovePlusLoverGlobalEventHistory(state).TryAge(0, new DateTime(2026, 4, 11), out var gAge) && gAge == 1,
                    "Global event date history (Section 21) not imported.");
                Need(new LovePlusLoverEventDateHistory(state).TryRead(1, 2, out var girlEv) && girlEv == new DateTime(2026, 4, 12),
                    "Girl event date history (Section 21) not imported.");

                // Section 22: Web read state + Guide 8 banks
                var web = new LovePlusLocalWebReadState(state);
                Need(web.IsNew(0) == true && web.LastRead(0) == new DateTime(2026, 4, 10),
                    "Web read state (Section 22 +0x118) not imported.");
                Need(session.Guide != null && session.Guide.HasSeenTutorial(15),
                    "Guide banks (Section 22 +0x13D) not imported.");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        private static void WriteSyntheticFriendArchive(string dir)
        {
            int[] commonSizes = { 0x100, 0x51, 0x1c, 0x5e00, 0x1c, 0x200 };
            int[] sectionSizes =
            {
                0x73, 0xaa, 0xc6, 0x3c0, 0x1fc, 0x1fc, 0x14d, 0x1400, 0x1e4c, 0x2864,
                0x304, 0x2000, 0x5e4, 0x43, 0xd2d, 0x3f07, 0x41, 0x400, 0xa00, 0x800,
                0x70, 0x548, 0x29b, 0x152, 0x6b
            };
            void W16(byte[] b, int o, ushort v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); }
            void W32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
            void WClock(byte[] b, int o, int y, byte m, byte d, byte h, byte min) { W32(b, o, (uint)y); b[o + 4] = m; b[o + 5] = d; b[o + 7] = h; b[o + 8] = min; }
            void WAscii(byte[] b, int o, string s) { var raw = Encoding.UTF8.GetBytes(s); Array.Copy(raw, 0, b, o, raw.Length); }

            for (var i = 0; i < commonSizes.Length; i++)
            {
                var b = new byte[commonSizes[i]];
                if (i == 0) WAscii(b, 0, "LP2H69");
                if (i == 3 || i == 4) W32(b, 0, 1);
                File.WriteAllBytes(Path.Combine(dir, "savedata" + i), b);
            }
            for (var slot = 0; slot < 3; slot++)
            {
                var secs = sectionSizes.Select(sz => new byte[sz]).ToArray();
                W32(secs[0], 0, 4); W32(secs[1], 0, 1); W32(secs[2], 0, 1); W32(secs[6], 0, 2);
                W32(secs[8], 0, 10); W32(secs[9], 0, 5); W32(secs[12], 0, 2); W32(secs[18], 0, 0);
                if (slot == 0)
                {
                    secs[0][4] = 1; secs[0][6] = 1; W32(secs[0], 8, 2); // occupied, opening done, girl 2
                    WClock(secs[0], 0x0c, 2026, 4, 1, 9, 0);
                    WClock(secs[0], 0x18, 2026, 4, 12, 18, 0);
                    WClock(secs[1], 0x1a, 2026, 4, 12, 18, 5);
                    WAscii(secs[2], 4, "Taro"); WAscii(secs[2], 0x14, "Yamada");
                    WAscii(secs[2], 0x24, "たろう"); WAscii(secs[2], 0x44, "やまだ"); WAscii(secs[2], 0x64, "Taro");
                    secs[2][0x84] = 5; secs[2][0x85] = 15; W32(secs[2], 0x92, 1);

                    // Section 03: Player
                    W32(secs[3], 0, 3);
                    W32(secs[3], 0x08, 1); W16(secs[3], 0x0c, 55); W16(secs[3], 0x0e, 40); secs[3][0x10] = 1;
                    W32(secs[3], 0x261, 1); W16(secs[3], 0x265, 145); W16(secs[3], 0x267, 140);
                    W16(secs[3], 0x269, 112); W16(secs[3], 0x26b, 110); secs[3][0x26d] = 1; secs[3][0x26e] = 2;
                    W32(secs[3], 0x27d, 1); secs[3][0x299] = 1; // FirstPersonStyle = 1
                    W32(secs[3], 0x33c, 30); W32(secs[3], 0x340, 30);
                    for (var e = 0; e < 8; e++) secs[3][0x370 + e] = 0xff;

                    // Section 05: Previous Schedule grades (002008d0: grade is at action+0x09, external_lock at +0x1d8)
                    W32(secs[5], 0, 1);
                    for (var s = 0; s < 4; s++)
                    {
                        var aOff = 0x10 + s * 0x37;
                        W32(secs[5], aOff, 1);
                        secs[5][aOff + 4] = (byte)(3 + s);
                        secs[5][aOff + 9] = (byte)s;
                        secs[5][0x1d8 + s] = 1;
                    }

                    // Section 06: Stats day 12
                    W32(secs[6], 8, 12);

                    // Section 07: ItemMaster ver 5 + modifier[7] = 4
                    W16(secs[7], 0, 5);
                    W16(secs[7], 0x12b3 + 7 * 2, 4);

                    // Section 10: TIME ver 2, bank 0 entry 1 deadline=20 hour=23 mode=1 enabled=1
                    W32(secs[10], 0, 2);
                    var tOff = 0x004 + 12;
                    W32(secs[10], tOff + 4, 20); secs[10][tOff + 8] = 23; secs[10][tOff + 9] = 3; // enabled | (mode1<<1)

                    // Section 11: TODO quest 1 active (count=3), quest 2 finished (2026-04-15)
                    W16(secs[11], 0, 0x1648); W16(secs[11], 2, 1); W16(secs[11], 4, 179);
                    var q1 = 8;
                    secs[11][q1] = 1; secs[11][q1 + 1] = 1; secs[11][q1 + 0x18] = 3;
                    W16(secs[11], q1 + 0x0a, 18);
                    var q2 = 8 + 0x20;
                    secs[11][q2] = 1; secs[11][q2 + 0x0c] = 1;
                    secs[11][q2 + 0x0d] = 126; secs[11][q2 + 0x0e] = 4; secs[11][q2 + 0x0f] = 15; // 1900+126=2026

                    // Section 12: mode 1 + byte_40 on girl 0
                    secs[12][4] = 1;
                    for (var g = 0; g < 3; g++) secs[12][8 + g * 0xaf + 0x0c] = (byte)g;
                    secs[12][8 + 0x2a] = 1;

                    // Section 14: Town spot history[0] = 0x051403, cooldown = 9
                    secs[14][0x5fd] = 0x03; secs[14][0x5fe] = 0x14; secs[14][0x5ff] = 0x05;
                    secs[14][0xd1d] = 9;

                    // Section 15: Mail header clocks
                    W16(secs[15], 0, 2026); secs[15][2] = 4; secs[15][3] = 12;
                    W16(secs[15], 6, 2026); secs[15][8] = 4; secs[15][9] = 12;

                    // Section 21: Event history ver 5
                    W32(secs[21], 0, 5);
                    for (var i = 0; i < 32; i++) W32(secs[21], 0x00c + i * 4, 0xffffffffu);
                    var epoch = new DateTime(2000, 1, 1);
                    W32(secs[21], 0x00c, (uint)(new DateTime(2026, 4, 10) - epoch).Days);
                    W32(secs[21], 0x02c + (1 * 8 + 2) * 4, (uint)(new DateTime(2026, 4, 12) - epoch).Days);

                    // Section 22: Web ver 1 + Guide ver 1 (tutorial 15 seen)
                    W32(secs[22], 0x118, 1);
                    secs[22][0x11c] = 1; // page 0 NEW
                    W16(secs[22], 0x11d, 2026); secs[22][0x11f] = 4; secs[22][0x120] = 10;
                    W32(secs[22], 0x13d, 1);
                    secs[22][0x141 + (15 >> 3)] = (byte)(1 << (15 & 7));
                }
                for (var s = 0; s < secs.Length; s++)
                    File.WriteAllBytes(Path.Combine(dir, "savedata" + (commonSizes.Length + slot * 25 + s)), secs[s]);
            }
        }

        private static void VerifyFriendNaturalDreamTimeDayAndSection4Import()
        {
            // 1) Natural Dream TIME day base: ordinary Friend Day 1 (Calendar.Day == 0) has 1-based ProgressDay == 1.
            // A dream writing native 81(delta=1) on sleep night must remain valid on Day 2 (ProgressDay == 2) and expire on Day 3.
            var prog = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            var live = new ScenarioGameState();
            var progressCounter = new LovePlusProgressDayCounterState(live);
            progressCounter.ResetForMode(); // ProgressDay = 1
            var sleepDay = LovePlusNaturalDreamTransaction.ResolveFriendSleepTimeDay(live, prog);
            Need(sleepDay == 1, $"Friend Day 1 sleep TIME day should be 1-based (1), got {sleepDay}.");
            var gallery = LovePlusDreamGalleryCatalog.LoadResource();
            var entry = gallery.RequireEntry("dream:0:0");
            LovePlusNaturalDreamTransaction.DeferDayAdvance(live, prog.Calendar.Day);
            using (var tx = new LovePlusNaturalDreamTransaction(live, entry, sleepDay, 23, 1))
            {
                tx.State.WriteBitFlag(entry.UnlockHistoryId, 1);
                // Execute native 81(delta=1, flag=0x01000005) through LovePlusSharedFlagCommands bound on ScenarioRuntime,
                // matching LovePlusDreamGalleryPlayback's real Natural Dream VM binding.
                var dreamCommands = new NativeCommandRegistry();
                LovePlusSharedFlagCommands.ConfigureDefault(dreamCommands);
                var dreamRuntime = new ScenarioRuntime(tx.State, dreamCommands);
                tx.BindSharedFlags(dreamRuntime);
                var op81 = new ScenarioOperation
                {
                    op = "call_native",
                    function_id = 81,
                    function = "addTimeFlag",
                    argument_count = 2,
                    source_offsets = new[] { 0, 1 },
                    arguments = new[]
                    {
                        new ScenarioArgument { push_index = 0, value = new ScenarioExpression { kind = "constant", value = 1u } },
                        new ScenarioArgument { push_index = 1, value = new ScenarioExpression { kind = "constant", value = 0x01000005u } }
                    }
                };
                var opResult = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
                var dreamStatus = dreamRuntime.Start(new ScenarioObjectIr
                {
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                    blocks = new[]
                    {
                        new ScenarioBasicBlock
                        {
                            label = "main",
                            operations = new[] { op81 },
                            state_out = new ScenarioBlockState
                            {
                                accumulator = opResult,
                                condition_flag = new ScenarioExpression { kind = "constant", value = 0 }
                            },
                            terminator = new ScenarioTerminator { op = "return", value = opResult }
                        }
                    }
                });
                Need(dreamStatus == ScenarioRuntimeStatus.Completed, "Natural dream native 81 VM did not complete.");
                tx.Commit();
            }
            Need(LovePlusNaturalDreamTransaction.CompleteDeferredDayAdvance(live, prog),
                "CompleteDeferredDayAdvance did not advance day.");
            var nextProgressDay = progressCounter.ReadForFriend(prog);
            Need(prog.Calendar.Day == 1 && nextProgressDay == 2u,
                $"Expected Calendar.Day=1 and ProgressDay=2 after dream, got {prog.Calendar.Day}/{nextProgressDay}.");
            Need(LovePlusFriendTimeFlags.IsEnabledWithProgressDay(live, 0x01000005u, nextProgressDay, 8, 1),
                "1-day post-dream TIME flag expired prematurely on next morning (0-based vs 1-based mismatch).");
            Need(!LovePlusFriendTimeFlags.IsEnabledWithProgressDay(live, 0x01000005u, 3u, 8, 1),
                "1-day post-dream TIME flag did not expire on Day 3.");

            // 2) 3DS Section 04 (current Friend day plan) import: 2 completed + 2 committed slots -> ReadyToExecute, DayPart=2.
            var tmpRoot = Path.Combine(Path.GetTempPath(), "lp_sec4_import_" + Guid.NewGuid().ToString("N"));
            var archiveDir = Path.Combine(tmpRoot, "archive");
            var saveRoot = Path.Combine(tmpRoot, "saves");
            Directory.CreateDirectory(archiveDir);
            Directory.CreateDirectory(saveRoot);
            try
            {
                WriteSyntheticFriendArchive(archiveDir);
                // Patch slot 0 Section 04 (savedata10) with a confirmed 4-slot plan: slots 0..1 completed, slots 2..3 pending.
                var sec4Path = Path.Combine(archiveDir, "savedata10");
                var sec4 = File.ReadAllBytes(sec4Path);
                sec4[0] = 1; // version 1
                for (var s = 0; s < 4; s++)
                {
                    var aOff = 0x10 + s * 0x37;
                    sec4[aOff] = 1; // action version
                    sec4[aOff + 4] = (byte)(3 + s); // category 3..6
                    sec4[aOff + 9] = s < 2 ? (byte)(s + 1) : (byte)LovePlusScheduleSlot.UnresolvedGrade;
                    sec4[0x1d8 + s] = 0; // external_lock is separate from grade
                }
                File.WriteAllBytes(sec4Path, sec4);

                var asm = typeof(LovePlusJsonSaveStore).Assembly;
                var archiveType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsArchive", true);
                var importerType = asm.GetType("LovePlus.Scenario.LovePlusOriginal3dsSaveImporter", true);
                var archive = archiveType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { archiveDir, null });
                var convert = importerType.GetMethod("Convert", BindingFlags.Static | BindingFlags.NonPublic);
                var store = new LovePlusJsonSaveStore(saveRoot);
                var doc = (LovePlusSaveDocument)convert.Invoke(null, new object[] { archive, 0, store });
                Need(store.TryImportEmptySlot("save02", doc), "Import Friend 3DS slot with Section 04 failed.");
                var session = new LovePlusPersistentSession(store, "save02");
                Need(session.TryLoad(), "Cold load of Section 04 imported save failed.");
                Need(session.StoryMode.Phase == LovePlusStoryModePhase.ReadyToExecute &&
                     session.Progression.Calendar.DayPart == 2 &&
                     session.StoryMode.CurrentDaySchedule != null &&
                     session.StoryMode.CurrentDaySchedule.Confirmed &&
                     session.StoryMode.CurrentDaySchedule.Slots[0].State == LovePlusScheduleSlotState.Completed &&
                     session.StoryMode.CurrentDaySchedule.Slots[0].Grade == 1 &&
                     session.StoryMode.CurrentDaySchedule.Slots[1].State == LovePlusScheduleSlotState.Completed &&
                     session.StoryMode.CurrentDaySchedule.Slots[1].Grade == 2 &&
                     session.StoryMode.CurrentDaySchedule.Slots[2].State == LovePlusScheduleSlotState.Committed &&
                     session.StoryMode.CurrentDaySchedule.Slots[3].State == LovePlusScheduleSlotState.Committed,
                    "Section 04 in-progress Friend day schedule was not restored accurately.");
            }
            finally { if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, true); }

            // 3) Pending mail fixed 30 ms pacing: 120 frames at 120 Hz (1.0s) == 60 frames at 60 Hz (1.0s) == 33 ticks.
            var pacingGo = new GameObject("FriendMailPacingTest");
            try
            {
                var boot = pacingGo.AddComponent<LovePlusDemoBootstrap>();
                var store = new LovePlusJsonSaveStore(Path.Combine(Path.GetTempPath(), "lp_mail_pace_" + Guid.NewGuid().ToString("N")));
                var session = new LovePlusPersistentSession(store, "save01");
                session.StartNewGame(LovePlusPlayerProfile.CreateDefault());
                session.StoryMode.BeginOpening();
                session.StoryMode.CompleteOpening();
                session.Progression.Calendar.AdvanceDayPart(); // slot 1 (bypasses freeze)
                session.Progression.FriendMode.Communications.PendingMail.Enqueue(594, 0, session.ScenarioState);
                var roomObj = new GameObject("RoomRoot");
                roomObj.transform.SetParent(pacingGo.transform, false);
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", flags).SetValue(boot, session);
                typeof(LovePlusDemoBootstrap).GetField("roomRoot", flags).SetValue(boot, roomObj);
                var pump = typeof(LovePlusDemoBootstrap).GetMethod("PumpFriendPendingMail", flags);
                var reset = typeof(LovePlusDemoBootstrap).GetMethod("ResetFriendPendingMailPacing", flags);

                // 60 frames at 60 Hz = 1.0 s -> 33 ticks (33 * 30,000,000 = 990,000,000 ns)
                for (var f = 0; f < 60; f++) pump.Invoke(boot, new object[] { 1f / 60f });
                var elapsed60 = session.Progression.FriendMode.Communications.PendingMail.ElapsedUnits;
                Need(elapsed60 == 33L * 30000000L, $"60 Hz pending mail pacing mismatch: {elapsed60}");

                // Reset with a fresh session and run 120 frames at 120 Hz = 1.0 s -> must also be 33 ticks (NOT 120 ticks!)
                var session120 = new LovePlusPersistentSession(store, "save02");
                session120.StartNewGame(LovePlusPlayerProfile.CreateDefault());
                session120.StoryMode.BeginOpening();
                session120.StoryMode.CompleteOpening();
                session120.Progression.Calendar.AdvanceDayPart(); // slot 1
                session120.Progression.FriendMode.Communications.PendingMail.Enqueue(594, 0, session120.ScenarioState);
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", flags).SetValue(boot, session120);
                reset.Invoke(boot, null);
                for (var f = 0; f < 120; f++) pump.Invoke(boot, new object[] { 1f / 120f });
                var elapsed120 = session120.Progression.FriendMode.Communications.PendingMail.ElapsedUnits;
                Need(elapsed120 == 33L * 30000000L, $"120 Hz pending mail pacing mismatch: {elapsed120}");

                // 4) ResolveTodoRelationshipDays: 0 in Friend Mode, real days in Lover Mode.
                typeof(LovePlusDemoBootstrap).GetField("persistentSession", flags).SetValue(boot, session);
                var resolveDays = typeof(LovePlusDemoBootstrap).GetMethod("ResolveTodoRelationshipDays", flags);
                Need((int)resolveDays.Invoke(boot, null) == 0,
                    "ResolveTodoRelationshipDays must return 0 in Friend Mode.");
                session.Progression.FriendMode.Complete(0);
                session.Progression.LoverMode.CompleteConfession(0, session.Progression.Relationship(0),
                    new LovePlusOriginalCalendarDate(2025, 1, 1, LovePlusOriginalCalendarDateSeed.Id));
                var stats = new LovePlusLoverStatisticsState(session.ScenarioState);
                stats.TryAdvanceClockCounters(400);
                var resolvedLoverDays = (int)resolveDays.Invoke(boot, null);
                Need(resolvedLoverDays == 400,
                    $"ResolveTodoRelationshipDays must read real Lover relationship days (400), got {resolvedLoverDays}.");
            }
            finally { UnityEngine.Object.DestroyImmediate(pacingGo); }
        }

        private static void VerifySpecialItemEnablementAndGuideBrowser()
        {
            var state = new ScenarioGameState();
            var items = new LovePlusLoverSpecialItemState(state);
            items.InitializeNewSave();
            items.Acquire(1);   // 完成青春的一页
            items.Acquire(149); // SOS
            Need(items.Notification && items.TryIsNew(149, out var isNew) && isNew &&
                 items.TryEnabled(149, out var enBefore) && !enBefore,
                "Newly acquired SpecialItem 149 should be NEW and not yet enabled.");
            Need(LovePlusAchievementCatalog.IsUnlocked(LovePlusAchievementCatalog.All[0], state, 0),
                "Achievement #1 did not reflect acquired SpecialItem 1.");
            var enabled = items.EnablePendingNewItems();
            Need(enabled.SequenceEqual(new[] { 1, 149 }) &&
                 !items.Notification &&
                 items.TryEnabled(149, out var enAfter) && enAfter &&
                 items.TryIsNew(149, out var newAfter) && !newAfter,
                "EnablePendingNewItems (677d24/496590) did not enable items and clear NEW/notification.");

            var guide = LovePlusGuideState.CreateNew();
            guide.MarkTutorialSeen(15);
            Need(guide.HasSeenTutorial(15) && guide.HasNewTutorial(15), "Guide tutorial NEW flag missing.");
            guide.ClearTutorialNew(15);
            Need(guide.HasSeenTutorial(15) && !guide.HasNewTutorial(15), "ClearTutorialNew failed.");
            Need(LovePlusLplusPresentation.GuideCategoryCount == 37, "Unexpected GuideCategoryCount.");
            LovePlusLplusPresentation.GetGuideCategoryRange(0, out var start, out var end);
            Need(start == 11 && end == 15, $"Guide category 0 range was {start}..{end} (expected 11..15).");
        }

        private static void VerifyFriendRoomSubpageUi()
        {
            var font = LovePlus.Content.LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular")
                ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var root = new GameObject("FriendParityUiTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                // 1) Status page 4-category filtering + SpecialItem enablement notice.
                var state = new ScenarioGameState();
                var items = new LovePlusLoverSpecialItemState(state);
                items.InitializeNewSave();
                items.Acquire(149); // SOS newly acquired -> pending enablement!
                var todoRoot = new GameObject("ToDoRoot", typeof(RectTransform));
                todoRoot.transform.SetParent(root.transform, false);
                var todo = root.AddComponent<LovePlusTodoUi>();
                var persisted = 0;
                todo.Initialize(todoRoot, font, () => state, () => 1, () => 0, () => { }, () => persisted++);
                Need(todo.HasNewMyData, "Pending SpecialItem notification did not light up HasNewMyData.");
                todo.ShowMainMenu();
                var statusBtn = todoRoot.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Status Button");
                statusBtn.onClick.Invoke();
                // Trigger immediate RebuildStatusList via reflection if slide animation deferred it.
                var statusPage = todoRoot.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Achievement Status Page").gameObject;
                if (!statusPage.activeSelf)
                {
                    typeof(LovePlusTodoUi).GetMethod("RebuildStatusList", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(todo, new object[] { true });
                    statusPage.SetActive(true);
                }
                Need(items.TryEnabled(149, out var enabled149) && enabled149 && !items.Notification && persisted > 0,
                    "Opening Status page did not enable pending SpecialItem 149 and persist.");
                var unlockOverlay = statusPage.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Achievement Unlock Overlay").gameObject;
                Need(unlockOverlay.activeSelf, "Status unlock notification overlay did not appear.");
                var memoriesTab = statusPage.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Achievement Filter Memories");
                memoriesTab.onClick.Invoke();
                var content = statusPage.GetComponentsInChildren<Transform>(true).Single(t => t.name == "Content");
                Need(content.childCount == LovePlusAchievementCatalog.All.Count(a => a.Category == "Memories"),
                    "Memories filter tab did not filter achievement rows.");

                // 2) Option (btn09) Myroom Tutorial Browser subpage + Friend MypageTutorial replay.
                var guide = LovePlusGuideState.CreateNew();
                guide.MarkTutorialSeen(12);
                var settings = root.AddComponent<LovePlusGameSettingsOverlay>();
                settings.Initialize(root.transform, font, new LovePlusGameSettingsState(), _ => { });
                var clearedSaves = 0;
                settings.GuideProvider = () => guide;
                settings.FriendRoomContextProvider = () => true;
                settings.OnTutorialStateChanged = () => clearedSaves++;
                settings.Show(LovePlusGameSettingsHost.Myroom, null);
                var tutorialBtn = root.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Myroom Tutorial Button");
                Need(tutorialBtn.gameObject.activeInHierarchy, "Myroom Tutorial Button is not visible in Myroom Option.");
                tutorialBtn.onClick.Invoke();
                var tutorialPage = root.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Tutorial Browser Page").gameObject;
                Need(tutorialPage.activeSelf, "Tutorial Browser Page did not open.");
                var mypageBtn = tutorialPage.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Tutorial Friend Mypage Button");
                mypageBtn.onClick.Invoke();
                var detailView = tutorialPage.GetComponentsInChildren<Transform>(true)
                    .Single(t => t.name == "Tutorial Detail Viewport").gameObject;
                Need(detailView.activeSelf, "Friend MypageTutorial detail did not open.");
                var backBtn = tutorialPage.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Tutorial Browser Back");
                backBtn.onClick.Invoke();
                Need(!detailView.activeSelf, "Back from Friend MypageTutorial did not return to list.");
                var catBtn = tutorialPage.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(b => b.name == "Tutorial Category Button 00");
                catBtn.onClick.Invoke();
                Need(!guide.HasNewTutorial(12) && clearedSaves == 1,
                    "Viewing a tutorial in Tutorial Browser did not clear its NEW bit and notify save.");
                Need(detailView.activeSelf, "Tutorial Detail Viewport did not open.");
                backBtn.onClick.Invoke();
                Need(!detailView.activeSelf, "First Back in Tutorial Browser did not return to list.");
                backBtn.onClick.Invoke();
                Need(!tutorialPage.activeSelf, "Second Back in Tutorial Browser did not return to Option.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("FriendModeParitySmokeTest failed: " + message);
        }
    }
}
#endif
