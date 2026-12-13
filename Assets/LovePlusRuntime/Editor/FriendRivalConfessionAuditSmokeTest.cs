using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using LovePlus.Demo;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Automated parity verification for Friend Mode remaining test items:
    /// - FT-02: Native 301 (0x3e94bc) &amp; ordinary confession coda (0x4b13fc / 0x4b594c / 0x268e74)
    /// - FT-03: Native 55 (0x3eab44 -> 0x364178/0x3640d4 -> 0x361a30), 1180 (0x361410), and 0x363f44 reader
    /// - FT-01: All 24 remaining 050 rival &amp; 142 jealousy STAT condition trees &amp; negative gates
    /// </summary>
    public static class FriendRivalConfessionAuditSmokeTest
    {
        private sealed class FakeBackgroundSink : IScenarioBackgroundSink,
            IScenarioOriginalBackgroundIdentitySource,
            IScenarioBackgroundIdentitySource,
            IScenarioBackgroundTimeBandSource
        {
            private readonly LovePlusBackgroundDocument document;
            public int CurrentRawBackground { get; private set; } = -1;
            public int CurrentBackgroundOverride { get; private set; } = -1;
            public int CurrentScriptBackground => CurrentRawBackground;
            public int? CurrentBackgroundTimeBand { get; private set; }

            public FakeBackgroundSink(LovePlusBackgroundDocument document)
            {
                this.document = document;
            }

            public void SetBackground(uint selector, uint optionMask0, uint optionMask1)
            {
                if (document.TryResolve(selector, optionMask0, optionMask1, 0x11u, null, out var resolution) &&
                    resolution?.Resource != null)
                {
                    CurrentRawBackground = unchecked((short)resolution.Resource.background_id);
                    CurrentBackgroundOverride = LovePlusReviewedStateQueryCommands.RawBackgroundOverride(
                        resolution.RequestedSelector, resolution.Resource.background_id);
                    CurrentBackgroundTimeBand = document.TryReadOriginalTimeBand(
                        resolution.Resource.background_id, out var band)
                        ? band
                        : (int?)null;
                }
                else
                {
                    CurrentRawBackground = -1;
                    CurrentBackgroundOverride = -1;
                    CurrentBackgroundTimeBand = null;
                }
            }
        }

        public static void RunFromCommandLine()
        {
            try
            {
                var ft02Checks = VerifyOrdinaryConfession301And4b13fc();
                var ft03Checks = VerifyBackgroundPeriodLook55And1180();
                var ft01Checks = VerifyRival050AndJealousy142Conditions();
                var closureChecks = VerifyFinalClosuresFt04Date1174AndTravel04A9();
                var endingQueryChecks = FriendEndingQuerySmokeTest.Verify();
                StoryModeSpotVisitSmokeTest.VerifyClearBackgroundPeriodLook();
                Debug.Log($"LOVEPLUS_FRIEND_FT01_FT02_FT03_AUDIT_PASS: ft01={ft01Checks} ft02={ft02Checks} ft03={ft03Checks} closures={closureChecks} endingQuery={endingQueryChecks}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        private static int VerifyOrdinaryConfession301And4b13fc()
        {
            var checks = 0;
            var database = LovePlusFriendConditionDatabase.Parse(
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            var acceptedCodaFlags = new uint[] { 0x94000036u, 0x8b000036u, 0x81000036u };
            var refusalSourceFlags = new uint[] { 0x01000020u, 0x02000020u, 0x03000020u };
            var refusalLoverFlags = new uint[] { 0x01000035u, 0x02000034u, 0x03000034u };
            var testCases = new[]
            {
                // girl, zeroBasedDay (progressDay = day + 1), expectItem142, expectItem143, refusedMask
                (girl: 0u, zeroDay: 69, item142: true,  item143: false, refusedMask: 0b010), // day 70 -> 70%3=1, <=70 item 142
                (girl: 1u, zeroDay: 84, item142: false, item143: false, refusedMask: 0b101), // day 85 -> 85%3=1, neither
                (girl: 2u, zeroDay: 99, item142: false, item143: true,  refusedMask: 0b011), // day 100 -> 100%3=1, ==100 item 143
                (girl: 0u, zeroDay: 41, item142: true,  item143: false, refusedMask: 0b000), // day 42 -> 42%3=0
                (girl: 1u, zeroDay: 55, item142: true,  item143: false, refusedMask: 0b100), // day 56 -> 56%3=2
            };

            foreach (var tc in testCases)
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                var story = new LovePlusStoryModeState();
                story.BeginOpening();
                story.CompleteOpening();

                var expectedProgressDay = (uint)(tc.zeroDay + 1);
                new LovePlusProgressDayCounterState(state).ObserveFriendDay(tc.zeroDay);
                new LovePlusLoverSpecialItemState(state).InitializeNewSave();
                new LovePlusLoverClockRecoveryState(state).ObserveQuestTimeBits(0x03);
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);

                // Seed refusal flags on other girls, 3c4b48 dirty flags, and 0x040003a5
                for (var g = 0; g < 3; g++)
                    state.WriteBitFlag(refusalSourceFlags[g], (uint)((tc.refusedMask >> g) & 1));
                state.WriteBitFlag(0x03000032u, 1);
                state.WriteBitFlag(0x01000034u, 1);
                state.WriteU8Flag(0x02000018u, 7);
                state.WriteU8Flag(0x0100000au, 3);
                const uint firstOverrideU8 = 33554444u; // 0x0200000c (quest 145 ResultCounterOverride)
                state.WriteU8Flag(firstOverrideU8, 5);
                state.WriteBitFlag(0x040003a5u, 1);

                // Seed accepted ordinary confession coda flag
                state.WriteBitFlag(acceptedCodaFlags[tc.girl], 1);

                var session = new LovePlusStoryModeSession(
                    progression, state, story, LovePlusStoryModeDemoContent.Create(),
                    new LovePlusFriendScheduleEventResolver(database));

                // 1) Execute ordinary confession coda -> RecordOrdinaryConfessionDate (0x4b13fc)
                var codaEvent = new LovePlusEventState(
                    type: 0x02, subtype: 0x00, token: 0x1400020000040000UL,
                    heroineIndex: (int)tc.girl, metadataIndex: (int)tc.girl, stableEventId: "confession-coda");
                story.BeginDayBoundaryEvent(codaEvent);

                // Simulate native 301 running inside the confession/ending script before VM END
                var commands = LovePlusNativeCommands.CreateDefault(null);
                new LovePlusFriendEndingContext(progression, processPresent: true, hasFlagOwner: true)
                    .ConfigureEnding(commands);
                var runtime = new ScenarioRuntime(state, commands);
                runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                using (var nameVoice = new LovePlusScriptCallingNameVoice(
                    runtime, profile: null, profileGirl: tc.girl, forceKind: false, replay: 0,
                    text: null, setText: null, playerPresent: true, nameState: state))
                {
                    // Run 104(1, 2), 104(0, 1), and 301(tc.girl) within ONE ScriptProcess:
                    // - 104(1, 2) sets Process+278 = 2 and NameCode = 2
                    // - 104(0, 1) sets NameCode = 1 WITHOUT updating Process+278
                    // - 301(tc.girl) calls FUN_003e53c4(Player+3c, Process+278) which restores NameCode = 2!
                    ExecuteSequence(runtime,
                        (104u, new uint[] { 1u, 2u }),
                        (104u, new uint[] { 0u, 1u }),
                        (301u, new uint[] { tc.girl }));
                    Require(runtime.ReturnValue == 1, "Native 301 did not return argc=1.");
                }

                // Verify 301 (FUN_003e94bc) immediate writes BEFORE VM END
                Require(progression.FriendMode.IsEnding && !progression.FriendMode.IsCompleted,
                    "Native 301 must mark IsEnding without completing FriendMode before VM END.");
                Require(LovePlusLoverPlayerNameSession.TryReadCurrent(state, out var afterKind, out _) && afterKind == 2,
                    $"Native 301 (3e53c4) failed to sync Process+278=2 to Player NameCode (got {afterKind}).");
                for (var g = 0; g < 3; g++)
                {
                    var expectedRefusal = (uint)((tc.refusedMask >> g) & 1);
                    Require(state.ReadBitFlag(refusalLoverFlags[g]) == expectedRefusal,
                        $"Native 301 (25b164) failed to copy refusal flag for girl {g}.");
                }
                Require(state.ReadNativeValue(LovePlusLoverStatisticsState.FriendCompletedDayKey) == expectedProgressDay,
                    "Native 301 failed to write Statistics+0x74 = ProgressDay.");
                Require(state.ReadU8Flag(0x040001f3u) == (byte)(expectedProgressDay % 3u),
                    $"Native 301 failed to write U8[0x040001f3] = {expectedProgressDay % 3u} (got {state.ReadU8Flag(0x040001f3u)}).");
                checks++;

                // 2) Complete scheduled event -> triggers 4b13fc (RecordOrdinaryConfessionDate) AND CompleteFriendModeAfterEndingScript
                session.CompleteScheduledEvent();

                // Verify 4b13fc writes
                Require(progression.ProfileGirl == tc.girl,
                    "4b13fc failed to record Profile+34 confession girl.");
                Require(progression.ProfileConfessionDate.HasValue,
                    "4b13fc failed to record Profile+38 confession date.");
                Require(new LovePlusLoverClockRecoveryState(state).TryReadQuestTimeBits(out var mapBits) && mapBits == 0,
                    $"4b15f0 (361360) failed to reset Map+53d to 0 (got {mapBits}).");
                Require(state.ReadBitFlag(0x03000032u) == 0 && state.ReadBitFlag(0x01000034u) == 0 &&
                        state.ReadU8Flag(0x02000018u) == 0 && state.ReadU8Flag(0x0100000au) == 0 &&
                        state.ReadU8Flag(firstOverrideU8) == 0,
                    "4b15fc (3c4b48) failed to clear active Friend quest/outing flags.");
                var specials = new LovePlusLoverSpecialItemState(state);
                Require(specials.TryOwns(142u, out var has142) && has142 == tc.item142,
                    $"4b1628 (496480) SpecialItem 142 mismatch for day {expectedProgressDay}: expected {tc.item142}, got {has142}.");
                Require(specials.TryOwns(143u, out var has143) && has143 == tc.item143,
                    $"4b1640 (496480) SpecialItem 143 mismatch for day {expectedProgressDay}: expected {tc.item143}, got {has143}.");

                // Verify 4b594c + 268e74 (Lover transition)
                Require(state.ReadBitFlag(0x040003a5u) == 0, "4b594c failed to clear 0x040003a5.");
                Require(progression.FriendMode.IsCompleted && progression.FriendMode.LoverGirlId == (int)tc.girl,
                    "FriendMode did not complete with expected LoverGirlId.");
                Require(progression.LoverMode.IsActive && progression.LoverMode.GirlId == (int)tc.girl &&
                        progression.LoverMode.NativeMode == 2 &&
                        progression.LoverMode.Feeling == 128 && progression.LoverMode.Friendship == 0,
                    "LoverMode.CompleteConfession (268e74) state mismatch.");

                // Save/cold-reload roundtrip
                var snapshot = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UtcNow);
                var restored = LovePlusSaveCodec.Restore(snapshot);
                Require(restored.ScenarioState.ReadU8Flag(0x040001f3u) == (byte)(expectedProgressDay % 3u),
                    "U8[0x040001f3] did not survive save roundtrip.");
                Require(restored.ScenarioState.ReadBitFlag(refusalLoverFlags[0]) == (uint)(tc.refusedMask & 1),
                    "Copied refusal bit flag did not survive save roundtrip.");
                Require(restored.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.FriendCompletedDayKey) == expectedProgressDay,
                    "FriendCompletedDayKey did not survive save roundtrip.");
                checks++;
            }

            // 3) Verify Retrospect 301 does NOT overwrite ordinary Friend 301 fields!
            {
                var path = Path.Combine(Path.GetTempPath(), "loveplus-ft02-retro-" + Guid.NewGuid().ToString("N"));
                try
                {
                    var now = new DateTime(2026, 12, 3, 12, 0, 0);
                    var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(path), localNowProvider: () => now);
                    persistent.StoryMode.BeginOpening();
                    persistent.StoryMode.CompleteOpening();
                    persistent.Progression.FriendMode.Complete(0);
                    persistent.Progression.LoverMode.CompleteConfession(0, persistent.Progression.Relationship(0),
                        persistent.Progression.Calendar.OriginalDate);
                    persistent.StoryMode.CompleteFriendMode();
                    new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode,
                        LovePlusStoryModeDemoContent.Create(), new LovePlusFriendScheduleEventResolver(database))
                        .InitializeLoverHome(observedTime: now);
                    persistent.BeginRetrospect(now);
                    persistent.ScenarioState.WriteBitFlag(0x01000020u, 1);
                    persistent.ScenarioState.WriteBitFlag(0x01000035u, 0);
                    persistent.ScenarioState.WriteU8Flag(0x040001f3u, 2);
                    persistent.ScenarioState.WriteNativeValue(LovePlusLoverStatisticsState.FriendCompletedDayKey, 77);

                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    new LovePlusFriendEndingContext(persistent.Progression, processPresent: true, hasFlagOwner: true)
                        .Configure(commands, bindRetrospectEnding: true);
                    var runtime = new ScenarioRuntime(persistent.ScenarioState, commands);
                    StoryModeSpotVisitSmokeTest.Execute(runtime, 301, new JArray(1u));
                    Require(persistent.ScenarioState.ReadBitFlag(0x01000035u) == 0 &&
                            persistent.ScenarioState.ReadU8Flag(0x040001f3u) == 2 &&
                            persistent.ScenarioState.ReadNativeValue(LovePlusLoverStatisticsState.FriendCompletedDayKey) == 77,
                        "Retrospect native 301 must not mutate ordinary-confession 25b164/040001f3/Statistics+74 fields.");
                    checks++;
                }
                finally { if (Directory.Exists(path)) Directory.Delete(path, true); }
            }

            return checks;
        }

        private static int VerifyBackgroundPeriodLook55And1180()
        {
            var checks = 0;
            var bgJson = File.ReadAllText("unity-assets/content/LovePlusDemo/Runtime/unity_backgrounds_v1.json");
            var bgDoc = LovePlusBackgroundDocument.FromJson(bgJson);

            // Verify BGParam timeBand extraction & 362100 aliases
            Require(bgDoc.TryReadOriginalTimeBand(10001u, out var tbDay) && tbDay == 3, "10001 timeBand expected 3.");
            Require(bgDoc.TryReadOriginalTimeBand(10002u, out var tbEve) && tbEve == 4, "10002 timeBand expected 4.");
            Require(bgDoc.TryReadOriginalTimeBand(10003u, out var tbNight) && tbNight == 5, "10003 timeBand expected 5.");
            Require(bgDoc.TryReadOriginalTimeBand(10694u, out var tbSpecial) && tbSpecial == 5, "10694 raw timeBand expected 5.");
            Require(bgDoc.TryReadOriginalTimeBand(10247u, out var tbAlias1) && tbAlias1 == 1, "10247->10248 alias timeBand expected 1.");
            Require(bgDoc.TryReadOriginalTimeBand(10250u, out var tbAlias2) && tbAlias2 == 3, "10250->10249 alias timeBand expected 3.");
            checks += 6;

            var sink = new FakeBackgroundSink(bgDoc);
            var commands = LovePlusNativeCommands.CreateDefault(null, background: sink);
            var scriptState = new ScenarioGameState();
            var globalMap = new ScenarioGameState();
            var mapRecovery = new LovePlusLoverClockRecoveryState(globalMap);
            mapRecovery.InitializeNewSave();

            var runtime = new ScenarioRuntime(scriptState, commands);
            runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            var source = new LovePlusFriendSpotVisitCommands.Inputs
            {
                ProcessPresent = true,
                C0Present = true,
                MapPresent = true,
                Map = globalMap
            };
            LovePlusFriendSpotVisitCommands.Bind(runtime, source);

            // 1) Logical selector 0 with optionMask=0x20 (evening) -> sets bit 0
            StoryModeSpotVisitSmokeTest.Execute(runtime, 55, new JArray(0x20u, 0u));
            Require(mapRecovery.TryReadQuestTimeBits(out var bits) && bits == 0x01,
                $"55(0, 0x20) expected Map+53d=0x01, got 0x{bits:x2}.");
            checks++;

            // 2) Logical selector 0 with optionMask=0x40 (night) -> ORs bit 1, keeps bit 0 -> 0x03
            StoryModeSpotVisitSmokeTest.Execute(runtime, 55, new JArray(0x40u, 0u));
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x03,
                $"55(0, 0x40) expected Map+53d=0x03, got 0x{bits:x2}.");
            checks++;

            // 3) 1180 clears Map+53d back to 0x00
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1180, new JArray());
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x00,
                $"1180 expected Map+53d=0x00, got 0x{bits:x2}.");
            checks++;

            // 4) Direct ID 10694 (0x29c6) with optionMask=0x40:
            //    FUN_003640d4 ignores optionMask and overrides 0x29c6 -> bit 0 ONLY (0x01, NOT bit 1!)
            StoryModeSpotVisitSmokeTest.Execute(runtime, 55, new JArray(0x40u, 10694u));
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x01,
                $"55(10694, 0x40) expected Map+53d=0x01 (0x29c6 evening override), got 0x{bits:x2}.");
            checks++;

            // 5) Direct ID 10003 (timeBand 5 = night) -> sets bit 1 -> 0x03
            StoryModeSpotVisitSmokeTest.Execute(runtime, 55, new JArray(0u, 10003u));
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x03,
                $"55(10003) expected Map+53d=0x03, got 0x{bits:x2}.");
            checks++;

            // 6) Gallery / replay (C0Present = false): neither 1180 nor 55 mutates Map+53d!
            source.C0Present = false;
            StoryModeSpotVisitSmokeTest.Execute(runtime, 1180, new JArray());
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x03,
                "Gallery 1180 (C0Present=false) must not clear Map+53d.");
            mapRecovery.ObserveQuestTimeBits(0x00);
            StoryModeSpotVisitSmokeTest.Execute(runtime, 55, new JArray(0x40u, 0u));
            Require(mapRecovery.TryReadQuestTimeBits(out bits) && bits == 0x00,
                "Gallery 55 (C0Present=false) must not set Map+53d.");
            checks += 2;

            // 7) Exhaustive 192-case verification of FUN_00363f44 (ApplyStickyBackgroundPeriodMask):
            //    24 hours x 4 (bit0, bit1) states x 2 base masks (0, 0x200 rain)
            foreach (var baseMask in new uint[] { 0u, 0x200u })
            {
                for (var hour = 0; hour < 24; hour++)
                {
                    for (byte q = 0; q < 4; q++)
                    {
                        var actual = LovePlusLoverClockRecoveryState.ApplyStickyBackgroundPeriodMask(baseMask, q, hour);
                        var expected = baseMask;
                        if ((q & 2) != 0) expected |= 0x40u;
                        else if ((q & 1) != 0 && hour >= 15 && hour <= 17) expected |= 0x20u;
                        Require(actual == expected,
                            $"363f44 mismatch for base=0x{baseMask:x}, q={q}, hour={hour}: expected 0x{expected:x}, got 0x{actual:x}.");
                        checks++;
                    }
                }
            }

            return checks;
        }

        private static int VerifyRival050AndJealousy142Conditions()
        {
            var checks = 0;
            var database = LovePlusFriendConditionDatabase.Parse(
                File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"));
            var gapDoc = JObject.Parse(File.ReadAllText("docs/learning/friend-gallery-bedtime-mail-gap-v1.json"));
            var predicatesByIndex = (JObject)gapDoc["predicates"];
            var targets = (JArray)gapDoc["targets"];
            Require(targets.Count == 24, $"Expected 24 remaining 050/142 targets, got {targets.Count}.");

            var rivalryPairs = new[,] { { 0, 1 }, { 0, 2 }, { 1, 0 }, { 1, 2 }, { 2, 0 }, { 2, 1 } };
            var matched050 = 0;
            var matched142 = 0;

            foreach (JObject target in targets)
            {
                var caseId = (string)target["case_id"];
                var expectedToken = ulong.Parse(((string)target["token"]).Substring(2), NumberStyles.HexNumber);
                var path = (JObject)((JArray)target["paths"])[0];
                var query = (string)path["query"];
                var predicateIds = ((JArray)path["predicates"]).Select(v => (int)v).ToArray();

                // Build a clean legal Friend Mode state satisfying ONLY this path's predicates
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                new LovePlusProgressDayCounterState(state).ObserveFriendDay(80);
                // Mark all 3 girls introduced via original 892734 descriptor (prerequisite for selector 104/105/106 >= 1)
                for (var g = 0; g < 3; g++) FriendOriginalComponentFixture.Introduce(state, g);

                var selectedGirl = -1;
                var scores = new[] { 220, 220, 220 };
                var charTypes = new[] { 0, 0, 0 };
                var charTypeStates = new[] { 7, 7, 7 };
                var hasSelector112 = false;
                var selector112Girl = -1;
                var requiredPositiveBitFlags = new List<uint>();
                var requiredActiveTimeFlags = new List<uint>();

                foreach (var pid in predicateIds)
                {
                    var pr = (JObject)predicatesByIndex[pid.ToString()];
                    var sel = (int)pr["selector"];
                    var arg = (uint)(long)pr["argument"];
                    var aux = (int)pr["auxiliary_argument"];

                    switch (sel)
                    {
                        case 6: // SelectedGirl == arg - 1
                            selectedGirl = unchecked((short)arg) - 1;
                            break;
                        case 18:
                        case 19:
                        case 22:
                        case 23:
                        case 26:
                        case 27: // BitFlag (aux = expected 0/1)
                            state.WriteBitFlag(arg, (uint)aux);
                            if (aux != 0) requiredPositiveBitFlags.Add(arg);
                            break;
                        case 21:
                        case 25:
                        case 29: // FriendTimeFlag (aux = 1 active, 0 inactive)
                            if (aux != 0)
                            {
                                // ProgressDay is 81 (ObserveFriendDay(80)); mode=1 deadline day 85 is active.
                                LovePlusFriendTimeFlags.SetDeadline(state, arg, 85, 23, 1);
                                requiredActiveTimeFlags.Add(arg);
                            }
                            else
                            {
                                LovePlusFriendTimeFlags.Clear(state, arg);
                            }
                            break;
                        case 59:
                        case 60:
                        case 61:
                        {
                            var girlIdx = sel - 59;
                            for (var rawType = 0; rawType < 4; rawType++)
                            {
                                if (LovePlusFriendModeNativeRules.ConditionRelationshipMode((uint)girlIdx, rawType) == (int)arg)
                                {
                                    charTypes[girlIdx] = rawType;
                                    break;
                                }
                            }
                            break;
                        }
                        case 104:
                        case 105:
                        case 106:
                            // Acquaintance + score>=120 already satisfies stage>=1
                            break;
                        case 107: scores[0] = Math.Max(scores[0], (int)arg + 10); break;
                        case 108: scores[1] = Math.Max(scores[1], (int)arg + 10); break;
                        case 109: scores[2] = Math.Max(scores[2], (int)arg + 10); break;
                        case 110: // Pair comparison: Pairs[arg] = {a, b} requires score[a] >= score[b]
                            var a = rivalryPairs[(int)arg, 0];
                            var b = rivalryPairs[(int)arg, 1];
                            scores[a] = Math.Max(scores[a], scores[b] + 5);
                            break;
                        case 112: // CharacterTypePhase == arg (3 => state 7)
                            hasSelector112 = true;
                            selector112Girl = aux;
                            charTypeStates[aux] = arg == 3u ? 7 : 0;
                            break;
                    }
                }

                for (var g = 0; g < 3; g++)
                {
                    var rel = progression.Relationship((uint)g);
                    rel.SetTokimeki(scores[g]);
                    rel.SetNativeCandidateScores(scores[g], scores[g]);
                    rel.SetCharacterType(charTypes[g]);
                    rel.SetCharacterTypeChangeState(charTypeStates[g]);
                }

                // Find a legal (dayKind, slot, actionCategory) schedule window matching this path's
                // selector 1 (CalendarAxis), selector 35 (RelationshipAxis/slot), and selector 113 (encounter).
                var dayKind = 0;
                var slot = 0;
                byte actionCategory = 0;
                var matchedWindow = false;
                for (var dk = 0; dk <= 10 && !matchedWindow; dk++)
                {
                    for (var s = 0; s < 4 && !matchedWindow; s++)
                    {
                        for (byte cat = 0; cat <= 30 && !matchedWindow; cat++)
                        {
                            var probe = new LovePlusFriendConditionContext(progression, state, abilities, dk, s, cat, selectedGirl);
                            if (database.Evaluate(query, probe.Evaluate, readResultFlag: state.ReadBitFlag)
                                .Any(r => r.Token == expectedToken))
                            {
                                dayKind = dk;
                                slot = s;
                                actionCategory = cat;
                                matchedWindow = true;
                            }
                        }
                    }
                }
                Require(matchedWindow,
                    $"FT-01 target {caseId} (0x{expectedToken:x16} via {query}) was NOT matched by Unity FriendConditionDatabase for any legal (dayKind, slot, actionCategory)!");
                if (query.Contains("050")) matched050++;
                else if (query.Contains("142")) matched142++;
                checks++;

                // Negative gate checks: verify Unity blocks when key prerequisite is missing
                if (hasSelector112 && selector112Girl >= 0)
                {
                    progression.Relationship((uint)selector112Girl).SetCharacterTypeChangeState(6); // phase 2 != 3
                    var blockedCtx = new LovePlusFriendConditionContext(progression, state, abilities, dayKind, slot, actionCategory, selectedGirl);
                    var blocked = database.Evaluate(query, blockedCtx.Evaluate, readResultFlag: state.ReadBitFlag);
                    Require(!blocked.Any(r => r.Token == expectedToken),
                        $"FT-01 negative gate failed: {caseId} still matched with CharacterTypeChangeState=6 (phase 2).");
                    progression.Relationship((uint)selector112Girl).SetCharacterTypeChangeState(7);
                    checks++;
                }
                if (requiredActiveTimeFlags.Count > 0)
                {
                    LovePlusFriendTimeFlags.Clear(state, requiredActiveTimeFlags[0]);
                    var blockedCtx = new LovePlusFriendConditionContext(progression, state, abilities, dayKind, slot, actionCategory, selectedGirl);
                    var blocked = database.Evaluate(query, blockedCtx.Evaluate, readResultFlag: state.ReadBitFlag);
                    Require(!blocked.Any(r => r.Token == expectedToken),
                        $"FT-01 negative gate failed: {caseId} still matched after clearing time flag 0x{requiredActiveTimeFlags[0]:x8}.");
                    checks++;
                }
            }

            Require(matched050 == 12 && matched142 == 12,
                $"Expected 12 matched 050 and 12 matched 142 targets, got {matched050} and {matched142}.");
            return checks;
        }

        private static int VerifyFinalClosuresFt04Date1174AndTravel04A9()
        {
            var checks = 0;

            // 1) FT-04: FallbackMotionList2 returns native_motion_list_index == 2 for all 3 girls x 3 variants,
            //    while strict Target(1370, ...) continues to return null.
            for (var axis = 0; axis < 3; axis++)
            {
                for (var variant = 0; variant < 3; variant++)
                {
                    Require(LovePlusNativeMotionCatalog.Target(1370u, axis, variant) == null,
                        $"Strict Target(1370, {axis}, {variant}) must remain null.");
                    var fallback = LovePlusNativeMotionCatalog.FallbackMotionList2(axis, variant);
                    Require(fallback != null && fallback.native_motion_list_index == 2 &&
                            fallback.phase_groups != null && fallback.phase_groups.Length > 0,
                        $"FT-04 FallbackMotionList2({axis}, {variant}) did not resolve MotionList[2].");
                    checks++;
                }
            }

            // 2) 1174 Date entry bit-flag sampling (0x003b0078):
            //    When live BitFlags owner is absent, defaults stay 1/1/1; when present, samples 0x04000026/0x0400063a/0x04000027.
            var defaultDate = new LovePlusLoverDateScriptState();
            defaultDate.SampleEntryBitFlags(null);
            Require(defaultDate.GetArchiveFlag(6) == 1 && defaultDate.GetArchiveFlag(9) == 1 && defaultDate.GetArchiveFlag(13) == 1,
                "3b0078 absent BitFlags owner must preserve default 1/1/1.");
            var liveFlags = new ScenarioGameState();
            liveFlags.WriteBitFlag(0x04000026u, 0);
            liveFlags.WriteBitFlag(0x0400063au, 1);
            liveFlags.WriteBitFlag(0x04000027u, 0);
            defaultDate.SampleEntryBitFlags(liveFlags);
            Require(defaultDate.GetArchiveFlag(6) == 0 && defaultDate.GetArchiveFlag(9) == 1 && defaultDate.GetArchiveFlag(13) == 0,
                "3b0078 live BitFlags sampling did not copy 0x04000026/0x0400063a/0x04000027 into archive slots 6/9/13.");
            checks += 2;

            // 3) 04-A9 Travel Gallery 255-slot 25260c collection (including explicit native 76 value=0 writes + persistence)
            var tempDir = Path.Combine(Path.GetTempPath(), "loveplus-04a9-travel-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new LovePlusJsonSaveStore(tempDir);
                var gallery = store.LoadTravelGallery();
                Require(!gallery.IsVisible && gallery.CollectedFlagCount == 0, "Fresh travel gallery should start empty.");
                var stateZero = new ScenarioGameState();
                // Explicit native 76 write with value=0 on Manaka travel flag 0x94000b8e (25260c still collects!)
                stateZero.WriteBitFlag(0x94000b8eu, 0);
                stateZero.WriteBitFlag(0x8b000b7eu, 1);
                Require(LovePlusLoverTravelTables.HasGalleryFlags(stateZero), "HasGalleryFlags must recognize explicit value=0 write.");
                Require(gallery.ObserveFlags(stateZero), "ObserveFlags should report newly collected travel flags.");
                Require(gallery.IsVisible && gallery.CollectedFlagCount == 2 &&
                        gallery.CollectedFlags.Contains(0x94000b8eu) && gallery.CollectedFlags.Contains(0x8b000b7eu),
                    "TravelGallery did not collect both value=0 and value=1 25260c flags.");
                store.SaveTravelGallery(gallery);
                var reloaded = store.LoadTravelGallery();
                Require(reloaded.IsVisible && reloaded.CollectedFlagCount == 2 &&
                        reloaded.CollectedFlags.Contains(0x94000b8eu) && reloaded.CollectedFlags.Contains(0x8b000b7eu),
                    "TravelGallery collected_flags did not survive SaveTravelGallery/LoadTravelGallery roundtrip.");
                checks += 3;
            }
            finally { if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true); }

            return checks;
        }

        private static void ExecuteSequence(ScenarioRuntime runtime, params (uint Command, uint[] Args)[] calls)
        {
            var operations = new ScenarioOperation[calls.Length];
            for (var i = 0; i < calls.Length; i++)
            {
                var offset = (i + 1) * 4;
                operations[i] = new ScenarioOperation
                {
                    op = "call_native",
                    function_id = calls[i].Command,
                    function = "ft-audit-seq",
                    argument_count = calls[i].Args.Length,
                    source_offsets = new[] { offset },
                    arguments = calls[i].Args.Select((value, idx) => new ScenarioArgument
                    {
                        push_index = idx,
                        value = new ScenarioExpression { kind = "constant", value = new JValue((long)value) }
                    }).ToArray()
                };
            }
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry", code_offset = 0 } },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "entry",
                        offset = 0,
                        operations = operations,
                        state_out = new ScenarioBlockState
                        {
                            accumulator = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = calls.Length * 4 },
                            condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) }
                        },
                        terminator = new ScenarioTerminator { op = "end_stream" }
                    }
                }
            });
            Require(status == ScenarioRuntimeStatus.Completed, "ExecuteSequence failed: " + runtime.Error);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
