using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalTutorialSessionsSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_RENEWAL_TUTORIAL_SESSIONS_OK");
        }

        public static void RunKissTouchTimingFromCommandLine()
        {
            KissChargeUsesNativeEndTimer();
            KissAllowsAnotherTouchAfterAnEarlyDragOff();
            Debug.Log("LOVEPLUS_KISS_TOUCH_TIMING_OK");
        }

        public static void RunAll()
        {
            RomanticArmCases();
            RomanticEarnsGoldenTimeOnRelease();
            KissLifecycleArmCases();
            KissRequiresInputAndVoiceCompletion();
            KissChargeUsesNativeEndTimer();
            KissAllowsAnotherTouchAfterAnEarlyDragOff();
            KissRefillsAndContinuesAcrossRounds();
            KissResultDispatchesWhileContactVoiceIsPlaying();
            PersonEyesPreservesNativeCadence();
            PersistentEffectsPreserveAvailability();
            VoiceSelectionMatchesOriginalArm();
            MandatoryTutorialFollowsOriginalInterrupt();
            DialogueInterruptMatchesOriginalArm();
        }

        private static void RomanticEarnsGoldenTimeOnRelease()
        {
            var session = new LovePlusRenewalTutorialRomanticSession(0, 0, 0, new LovePlusRenewalVoiceCatalog(1));
            var parts = (bool[])Field(session, "good");
            var capacity = (float[])Field(session, "capacity");
            var part = Array.FindIndex(parts, 1, value => value);
            byte region = 0;
            for (byte candidate = 1; candidate < 25; candidate++)
                if (LovePlusRenewalParameters.HitMask(candidate) == (1u << part)) { region = candidate; break; }
            Require(region > 0, "The original good part has no input region.");
            var timeBonus = 0;
            var goldenCues = 0;
            session.TimeBonusRequested += seconds => timeBonus += seconds;
            session.SoundRequested += id => { if (id == 0x41000012) goldenCues++; };
            session.Step(0, false, 0, 0, true, false);
            session.Step(.05, true, region, 5, true, false);
            var strokeSeconds = (capacity[part] - 4.5) / LovePlusRenewalParameters.At(0x2cc);
            session.Step(strokeSeconds, true, region, 5, true, false);
            Require(timeBonus == 0 && !session.FinalPeriod, "The bonus was awarded while still holding.");
            session.Step(.05, false, 0, 0, true, false);
            Require(timeBonus == 5 && !session.FinalPeriod, "The qualifying release must add exactly five seconds of Golden Time.");
            session.Step(session.DurationSeconds - 4.9 - (strokeSeconds + .1), false, 0, 0, true, false);
            Require(session.FinalPeriod && goldenCues > 0, "The earned Golden Time did not activate before the round ended.");
            var gauge = session.Gauge;
            session.Step(.1, true, region, 5, true, false);
            session.Step(2, true, region, 5, true, false);
            Require(session.Gauge >= gauge + 7.99f, "Golden Time did not renew the previously depleted part.");
        }

        private static void KissRefillsAndContinuesAcrossRounds()
        {
            var context = new LovePlusRenewalOrdinaryContext(0, false, false, new DateTime(2026, 11, 7), 0, 255, 0);
            var session = new LovePlusRenewalOrdinaryKissSession(0, 5, 0, 128, 500, context, new LovePlusRenewalVoiceCatalog(1));
            var input = new LovePlusRenewalKissInput();
            var refills = new List<int>();
            var spent = 0;
            session.RoundHeartsChanged += (budget, refill) => refills.Add(refill ? budget : -budget);
            session.HeartSpent += (_, __) => spent++;
            void Tick(double seconds, bool held = false, bool released = false, byte region = 0)
            {
                input.Step(held, released, region, seconds);
                session.Step(seconds, input, true, true, false);
            }
            void Until(Func<bool> ready)
            {
                for (var i = 0; i < 24 && !ready(); i++) Tick(.5);
                Require(ready(), "The Kiss owner stalled before the next input or result.");
            }
            void Attempt(bool good)
            {
                Until(() => session.AcceptingInput);
                var cue = session.Cue;
                if (!good)
                {
                    var wrongRegion = (byte)(cue == 0 ? 10 : 1);
                    Tick(.05, held: true, region: wrongRegion);
                    Tick(.05, released: true, region: wrongRegion);
                    Require(session.Feedback == 2, "A wrong gesture scored during the refill test.");
                    return;
                }
                var region = new byte[] { 1, 10, 11, 3, 3 }[cue];
                Tick(cue == 4 ? 2.6 : 4.5);
                Tick(.05, held: true, region: region);
                if (cue == 4)
                {
                    for (var i = 0; i < 41 && session.AcceptingInput; i++) Tick(.05, held: true, region: region);
                }
                else Tick(.05, released: true, region: region);
                Require(!session.AcceptingInput && session.Feedback == 0, "The timed kiss did not score before refill.");
            }

            for (var i = 0; i < 5; i++) Attempt(true);
            Until(() => session.AcceptingInput && session.ChainCount == 1);
            Require(session.RemainingHearts == 5 && refills.Count == 2 && refills[0] == -5 && refills[1] == 5,
                "The first chain must refill the original five slots after draining them.");
            for (var i = 0; i < 5; i++) Attempt(i < 4);
            Until(() => session.AcceptingInput && session.ChainCount == 2);
            Require(session.RemainingHearts == 4 && refills.Count == 4 && refills[2] == -4 && refills[3] == 4,
                "The following chain must reduce the budget by one and refill four slots.");
            for (var i = 0; i < 4; i++) Attempt(false);
            Until(() => session.Completed);
            Require(session.Result == 2 && session.AttemptCount == 14 && spent == 14,
                "Refilled kisses did not settle and publish exactly once.");
        }

        private static void KissChargeUsesNativeEndTimer()
        {
            var session = new LovePlusRenewalTutorialKissSession(0, new LovePlusRenewalVoiceCatalog(1));
            Property(session, "NativeState", 1);
            Property(session, "Cue", 4);
            var input = new LovePlusRenewalKissInput();
            var chargeEnds = 0;
            session.TouchChargeEnded += () => chargeEnds++;
            void Tick(double seconds, byte region)
            {
                input.Step(true, false, region, seconds);
                session.Step(seconds, input, true, true, false);
            }

            Tick(.25, 3);
            Tick(.25, 3);
            Require(Math.Abs((double)Field(session, "cueEnd") - 2.1) < .00001,
                "Mouth charge must restart the end timer with the native 1.6-second duration.");
            Tick(.01, 0);
            Require(Math.Abs((double)Field(session, "cueEnd") - .5) < .00001 && session.AttemptCount == 0 && chargeEnds == 1,
                "Drag-off must zero the native end duration without restarting the timer or spending an attempt.");
        }

        private static void KissAllowsAnotherTouchAfterAnEarlyDragOff()
        {
            var context = new LovePlusRenewalOrdinaryContext(0, false, false, new DateTime(2026, 11, 7), 0, 255, 0);
            var session = new LovePlusRenewalOrdinaryKissSession(0, 2, 0, 0, 200, context, new LovePlusRenewalVoiceCatalog(1));
            var input = new LovePlusRenewalKissInput();
            void Tick(double seconds, bool held = false, bool released = false, byte region = 0)
            {
                input.Step(held, released, region, seconds);
                session.Step(seconds, input, true, true, false);
            }

            // Enter through the normal intro and camera states.
            for (var i = 0; i < 12 && !session.AcceptingInput; i++) Tick(1);
            Require(session.AcceptingInput, "Kiss did not enter the live input state.");
            Tick(.05, held: true, region: 3);
            Tick(.05, held: true); // Drag off the model. Timer 7 shortens while timer 6 still runs.
            Tick(.05, released: true);
            Require(session.AttemptCount == 0, "Dragging off the model spent a kiss.");
            Tick(.5);

            var region = new byte[] { 1, 10, 11, 3, 3 }[session.Cue];
            Tick(.05, held: true, region: region);
            Tick(.05, released: true, region: region);
            Require(session.AttemptCount == 1 && session.RemainingHearts == 1 && session.Score == 0 &&
                session.Feedback == (session.Cue == 4 ? 2 : 1),
                "A new early touch after dragging off must receive normal timing or gesture feedback.");
        }

        private static void KissResultDispatchesWhileContactVoiceIsPlaying()
        {
            var session = new LovePlusRenewalTutorialKissSession(0, new LovePlusRenewalVoiceCatalog(1));
            Property(session, "NativeState", 0x17);
            Property(session, "Feedback", 1);
            var input = new LovePlusRenewalKissInput();
            var queued = 0;
            session.VoiceRequested += _ => queued++;
            session.Step(1, input, true, true, true);
            Require(session.NativeState == 3 && queued == 1,
                "The result scene must dispatch while the contact voice is still playing.");
            session.Step(2, input, true, true, true);
            Require(session.NativeState == 3 && queued == 1, "The result must still wait for voice completion.");
        }

        private static void DialogueInterruptMatchesOriginalArm()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_interrupt_native.json")));
            foreach (var row in proof["rows"])
            {
                var state = new ScenarioGameState();
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                var host = new LovePlusLoverSkinshipHost(state, progression.LoverMode, () => 0, _ => { });
                host.SetTutorial(true);
                host.SetInterruptEnabled(true);
                host.PersonEyes = (int)row["eyes"];
                state.WriteGlobal(3, 7);
                state.WriteGlobal(4, 9);
                Require(!host.TryAcceptTutorialInterrupt(false, 1, true, true) &&
                    !host.TryAcceptTutorialInterrupt(true, 0, true, true) &&
                    !host.TryAcceptTutorialInterrupt(true, 1, false, true) &&
                    !host.TryAcceptTutorialInterrupt(true, 1, true, false) && state.ReadGlobal(3) == 7,
                    "Tutorial interruption requires an actual ready model hit during dialogue.");
                Require(host.TryAcceptTutorialInterrupt(true, 1, true, true), "Valid tutorial press was lost.");
                uint slot3 = 7, slot4 = 9;
                foreach (var write in row["writes"])
                    if ((int)write[0] == 3) slot3 = (uint)write[1]; else slot4 = (uint)write[1];
                Require(state.ReadGlobal(3) == slot3 && state.ReadGlobal(4) == slot4,
                    "Tutorial interrupt global writeback differs from3f08b0.");
                host.SetInterruptEnabled(false);
                Require(!host.TryAcceptTutorialInterrupt(true, 1, true, true), "Disabled interruption accepted a press.");
            }
        }

        private static void MandatoryTutorialFollowsOriginalInterrupt()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_home_interrupt_native.json")));
            Require((int)proof["maximum_priority"] == 127 && (int)proof["maximum_other_priority"] == 120,
                "Mandatory fast path requires a unique highest-priority original result.");
            var now = new DateTime(2026, 10, 25, 9, 12, 34);
            foreach (var row in proof["eligibility"])
            {
                var state = new ScenarioGameState();
                state.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, (uint)row[1]);
                var found = LovePlusLoverHomeInterruptResolver.TryResolveMandatoryTutorial(state,
                    (int)row[0], now, 0x38, 0, out var result);
                Require(found == (bool)row[2], "Mandatory tutorial eligibility differs from original ARM.");
                if (found)
                    Require(result.Type == 5 && result.Subtype == 27 && result.Date == now &&
                        result.Token == LovePlusLoverHomeInterruptResolver.TutorialToken,
                        "RTC interrupt descriptor differs from native3b3cc8/3b4420.");
                Require(state.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) == (uint)row[1],
                    "Resolving the tutorial must not consume the script-owned flag.");
                LovePlusFriendTimeFlags.SetClockFrozen(state, true);
                Require(!LovePlusLoverHomeInterruptResolver.TryResolveMandatoryTutorial(state, (int)row[0], now, 0x38, 0, out _),
                    "A frozen clock cannot deliver a new RTC interruption.");
            }
            Require(!LovePlusLoverHomeInterruptResolver.CanRequest(false, 0x6c, 0) &&
                !LovePlusLoverHomeInterruptResolver.CanRequest(false, 0x38, 5),
                "Existing event and L+ communication owner must retain ownership.");
        }

        private static void VoiceSelectionMatchesOriginalArm()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_voice_native.json")));
            Require(LovePlusRenewalVoiceCatalog.OriginalInitialRandomState == (uint)proof["initial_seed"],
                "Voice RNG must start from native initialized data.");
            var catalog = new LovePlusRenewalVoiceCatalog(LovePlusRenewalVoiceCatalog.OriginalInitialRandomState);
            Require(catalog.RandomState == (uint)proof["shuffled_seed"], "Original complete voice shuffle consumed a different RNG sequence.");
            var matched = 0;
            foreach (var row in proof["rows"])
            {
                var token = catalog.Select((int)row[0], (int)row[1], (int)row[2], (int)row[3], (int)row[4], (uint)row[5]);
                Require(token.ToString("x16") == (string)row[6], "Original voice selection differs at query " + matched);
                matched++;
            }
            Require(matched == 1050, "Original voice selection matrix incomplete.");
        }

        private static void RomanticArmCases()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_romantic_native.json")));
            var matched = 0;
            var catalog = new LovePlusRenewalVoiceCatalog(1);
            foreach (var row in proof["rows"])
            {
                var session = new LovePlusRenewalTutorialRomanticSession(0, 0, 0, catalog);
                Property(session, "NativeState", 1);
                Property(session, "Gauge", (float)row["gauge"]);
                Property(session, "Kisses", (int)((float)row["gauge"] / 100));
                Field(session, "elapsed", 10.0 - (double)row["delta"]);
                Field(session, "lastRegion", (byte)1);
                Field(session, "finalSeconds", 0f);
                ((bool[])Field(session, "good"))[1] = (bool)row["good"];
                ((float[])Field(session, "capacity"))[1] = (float)row["capacity"];
                session.Step((double)row["delta"], true, 1, 5, true, false);
                var expected = row["expected"];
                Near(session.Gauge, (float)expected["Gauge"], "Gauge");
                Near(((float[])Field(session, "capacity"))[1], (float)expected["Capacity"], "Capacity");
                Near((float)Field(session, "finalSeconds"), (float)expected["FinalSeconds"], "FinalSeconds");
                Require(session.Kisses == (int)expected["Kisses"] && session.NativeState == (int)expected["State"] &&
                    (int)Field(session, "overuseCount") == (int)expected["Overuse"], "Original romantic owner differs.");
                matched++;
            }
            Require(matched == 192, "Original romantic matrix incomplete.");
            var idle = new LovePlusRenewalTutorialRomanticSession(0, 0, 0, catalog);
            idle.Step(0, false, 0, 0, true, false);
            idle.Step(60, false, 0, 0, true, false);
            idle.Step(0, false, 0, 0, true, false);
            Require(idle.Completed && idle.Result == 1 && idle.Kisses == 0, "No-input romance must fail on original timeout.");
        }

        private static void KissLifecycleArmCases()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/renewal_kiss_lifecycle_native.json")));
            var matched = 0;
            var catalog = new LovePlusRenewalVoiceCatalog(1);
            foreach (var row in proof["rows"])
            {
                var session = new LovePlusRenewalTutorialKissSession(0, catalog);
                var phase = (int)row["phase"];
                Property(session, "NativeState", phase);
                Property(session, "Feedback", 1);
                Property(session, "TutorialResult", 2);
                Field(session, "nextState", 2);
                Field(session, "waitUntil", 1.0);
                Field(session, "feedbackUntil", 1.0);
                Field(session, "accepted", phase == 1 ? 1 : 0);
                var voiceCount = 0;
                var friendship = 0;
                session.VoiceRequested += token => voiceCount++;
                session.FriendshipChanged += delta => friendship += delta;
                session.Step((bool)row["timer_ready"] ? 20 : 0, new LovePlusRenewalKissInput(),
                    (bool)row["scene_matches"], (bool)row["ui_ready"], (bool)row["voice_playing"]);
                var expected = row["expected"];
                Require(session.NativeState == (int)expected["state"] && session.Result == (uint)expected["result"] &&
                    session.Completed == (bool)expected["complete"], "Original kiss lifecycle edge differs at state " + phase);
                Require(voiceCount == ((JArray)expected["voices"]).Count &&
                    friendship == (phase == 0 ? 5 : 0), "Original kiss effect boundary differs.");
                matched++;
            }
            Require(matched == 56, "Original tutorial lifecycle matrix incomplete.");
        }

        private static void KissRequiresInputAndVoiceCompletion()
        {
            for (uint seed = 1; seed <= 12; seed++)
            {
                var session = new LovePlusRenewalTutorialKissSession(0, new LovePlusRenewalVoiceCatalog(seed));
                var input = new LovePlusRenewalKissInput();
                var voice = false;
                var voices = 0;
                var motions = 0;
                var attempts = 0;
                session.VoiceRequested += token => { Require(token != 0, "Original voice token missing."); voice = true; voices++; };
                session.MotionRequested += selector => { Require(selector >= 0x20a && selector <= 0x20f, "Unknown original cue motion."); motions++; };
                session.AcceptedInput += () => attempts++;
                session.Step(0, input, true, true, false);
                session.Step(0, input, true, true, false);
                session.Step(0, input, true, true, false);
                Require(voice && session.NativeState == 3, "Intro scene must own the voice gate.");
                session.Step(30, input, true, true, true);
                Require(session.NativeState == 3 && !session.Completed, "Elapsed time cannot bypass a playing voice.");
                voice = false;
                session.Step(0, input, true, true, false);
                session.Step(0, input, true, true, false);
                Require(session.AcceptingInput, "Original tutorial skips only camera timer13.");
                input.Step(true, false, 1, 0.05);
                session.Step(0.05, input, true, true, false);
                input.Step(false, true, 1, 0.05);
                session.Step(0.05, input, true, true, false);
                Require(attempts == 1 && !session.Completed, "One physical press/release must enter feedback before completion.");
                for (var frame = 0; frame < 200 && !session.Completed; frame++)
                {
                    input.Step(false, false, 0, 0.1);
                    voice = false;
                    session.Step(0.1, input, true, true, voice);
                }
                Require(session.Completed && session.Result == 2 && voices == 3 && motions >= 3,
                    "Tutorial must finish after intro, feedback and final voice; native result2 is distinct from cue judgement.");
            }
        }

        private static void PersonEyesPreservesNativeCadence()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/renewal_person_eyes_native.json")));
            foreach (var row in proof["rows"])
            {
                var candidate = new LovePlusRenewalPersonEyes();
                var value = candidate.Read((long)row[0] / 1000000000.0);
                Require(candidate.Frame == (int)row[1] && value == (int)row[2], "Original f32 eye timer differs at nanosecond " + row[0]);
            }
            var eyes = new LovePlusRenewalPersonEyes();
            eyes.Read(1);
            Require(eyes.Frame == 0, "Person eyes uses strict greater-than timing.");
            eyes.Read(1.001);
            Require(eyes.Frame == 1, "One elapsed interval must advance one frame.");
            eyes.Read(200);
            Require(eyes.Frame == 2, "Native eyes does not catch up skipped frames.");
            eyes.SelectTutorial();
            Require(eyes.Frame == 2 && eyes.Value == LovePlusRenewalParameters.PersonEyes(7, 2), "Tutorial mode selection preserves native global cursor.");
            var voices = new LovePlusRenewalVoiceCatalog(1);
            var count = 0;
            foreach (var row in proof["selections"])
            {
                Field(voices, "seed", (uint)row[1]);
                var previousFrame = eyes.Frame;
                eyes.SelectOrdinary((int)row[0], voices);
                Require(eyes.Mode == (int)row[2] && eyes.EnvironmentClass == (int)row[3] &&
                    voices.RandomState == (uint)row[4] && eyes.Frame == previousFrame,
                    "Ordinary renewal pattern selection differs from57637c/561760.");
                count++;
            }
            Require(count == 700, "All ordinary level/probability boundaries must be compared.");
        }

        private static void PersistentEffectsPreserveAvailability()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/renewal_effects_native.json")));
            foreach (var row in proof["kiss"])
            {
                var state = new ScenarioGameState();
                LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                state.WriteNativeValue(0xa5f67101, (uint)row[0]);
                LovePlusRenewalKissStatistics.RecordAttempts(state, (int)row[1]);
                Require(LovePlusRenewalKissStatistics.TryReadTotal(state, out var count) && count == (int)row[2],
                    "Original kiss count must narrow before saturating.");
            }
            var legacy = new ScenarioGameState();
            LovePlusRenewalKissStatistics.RecordAttempts(legacy, 1);
            Require(!LovePlusRenewalKissStatistics.TryReadTotal(legacy, out _) &&
                LovePlusRenewalKissStatistics.ReadKnownAdditionalAttempts(legacy) == 1,
                "A new attempt must preserve an unavailable legacy total.");
            foreach (var row in proof["romantic"])
            {
                var state = new ScenarioGameState();
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(state, 0);
                state.WriteNativeValue(0xa5f67201, (uint)row[0]);
                LovePlusRenewalRomanticStatistics.RecordSuccess(state, 0);
                Require(LovePlusRenewalRomanticStatistics.TryReadTotal(state, 0, out var total) && total == (ushort)row[1],
                    "Romantic successes must match original269ba8 saturation.");
                Require(!LovePlusRenewalRomanticStatistics.TryReadTotal(state, 1, out _), "Another heroine must remain unavailable.");
            }
            LovePlusRenewalRomanticStatistics.RecordSuccess(legacy, 0);
            Require(!LovePlusRenewalRomanticStatistics.TryReadTotal(legacy, 0, out _) &&
                LovePlusRenewalRomanticStatistics.ReadKnownAdditionalSuccesses(legacy, 0) == 1,
                "Legacy romantic total must remain unknown after a new success.");
            foreach (var row in proof["friendship"])
            {
                var progression = new LovePlusProgressionState();
                var lover = progression.LoverMode;
                lover.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
                Property(lover, "Friendship", (int)row[0]);
                lover.AddFriendshipDelta((int)row[1]);
                Require(lover.Friendship == (int)row[2], "Friendship must match the original bounded owner.");
            }
        }

        private static object Field(object owner, string name) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
        private static void Field(object owner, string name, object value) => owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);
        private static void Property(object owner, string name, object value) => owner.GetType().GetProperty(name).SetValue(owner, value);
        private static void Near(float actual, float expected, string name) => Require(Math.Abs(actual - expected) < 0.0001f, name + " differs from original ARM.");
        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
