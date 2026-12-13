using System;
using LovePlus.Demo;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>
    /// Actual scheduler/save-codec integration with original resolver resources.
    /// Explicit predicate fixtures verify host boundaries, not natural eligibility
    /// or VM playback (which are validated by their separate suites).
    /// </summary>
    public static class LoverSleepHostSmokeTest
    {
        private static readonly DateTime SleepDate = new DateTime(2012, 4, 9, 23, 0, 0);

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_SLEEP_HOST_OK");
        }

        public static void RunAll()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var resolver = new LovePlusLoverSleepEventResolver(
                LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"))),
                File.ReadAllBytes(Path.Combine(root,
                    "Assets/LovePlusContent/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes")));
            VerifyCompleteAndResume(resolver);
            VerifyUnknownAndEmpty(resolver);
            VerifyOrdinary(root, resolver);
            var output = Path.Combine(root, "build/lover-sleep-host");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                scope = "Actual original refine/STAT resolver, StoryModeSession and complete save codec; explicit condition fixtures, no natural playthrough claim",
                pre_before_sleep = true,
                saved_pre_recovery_keeps_token_and_rng = true,
                saved_dream_recovery_keeps_token_and_rng = true,
                empty_normal_handoff = true,
                ordinary_subtype4 = true,
                unavailable_input_preserved = true,
                no_friend_schedule_or_day_advance = true,
                save_cross_owner_validation = true
            }, Formatting.Indented));
        }

        private static void VerifyCompleteAndResume(LovePlusLoverSleepEventResolver resolver)
        {
            var loaded = Fixture();
            var host = Host(loaded);
            var selectionRequests = new List<byte>();
            var randomCalls = 0;
            LovePlusLoverSleepEventResolver.Selection Resolve(byte request)
            {
                selectionRequests.Add(request);
                return resolver.Resolve(_ => true, null, count =>
                {
                    randomCalls++;
                    return (int)loaded.ScenarioState.NextRandom((uint)count);
                }, request);
            }
            var pre = host.BeginLoverSleep(SleepDate, Resolve);
            Require(pre.Type == 2 && pre.Subtype == 0x23 && pre.Token != 0 && host.IsExecutingLoverSleepEvent &&
                selectionRequests.SequenceEqual(new byte[] { 0x23 }) && randomCalls == 1,
                "Host must dispatch and save pre-sleep before selecting sleep.");
            var preId = loaded.Progression.LoverMode.CurrentSleep.Pending.RequestId;
            var stateBeforeFault = ScenarioJson(loaded);
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            Require(host.CurrentExecutingEvent.Token == pre.Token &&
                loaded.Progression.LoverMode.CurrentSleep.Pending.RequestId == preId,
                "Complete save lost pre-sleep identity.");
            host.AbortScheduledEvent("Injected pre-sleep failure");
            Require(loaded.StoryMode.Phase == LovePlusStoryModePhase.Faulted &&
                loaded.Progression.LoverMode.CurrentSleep.LastInterruption == "Injected pre-sleep failure",
                "Fault must retain the selected Lover event.");
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            host.RecoverFromFault();
            var retry = host.ContinueLoverSleep(_ => throw new NotSupportedException("Owner deliberately unavailable during retry"));
            Require(retry.Token == pre.Token && randomCalls == 1 && ScenarioJson(loaded) == stateBeforeFault,
                "Fault/reload must not consume RNG, reevaluate owners or change game state.");
            host.CompleteScheduledEvent();
            Require(loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                loaded.Progression.LoverMode.CurrentSleep.CurrentPhase == LovePlusLoverSleepPhase.SelectSleep,
                "Pre-sleep completion must return to Lover home, not Friend planning/completion.");
            AssertDateAndSchedule(loaded);
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            Reject(() => host.ContinueLoverSleep(_ => throw new NotSupportedException("Sleep owner missing")),
                "Unknown owner after pre-sleep");
            Require(loaded.Progression.LoverMode.CurrentSleep.CurrentPhase == LovePlusLoverSleepPhase.SelectSleep &&
                loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                loaded.StoryMode.PendingFollowupEvent == null, "Unknown sleep owner fabricated a dispatch.");
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            var dream = host.ContinueLoverSleep(Resolve);
            Require(dream.Type == 2 && dream.Subtype == 3 && dream.Token != 0 &&
                loaded.Progression.LoverMode.CurrentSleep.Pending.IsDream && randomCalls == 2 &&
                selectionRequests.SequenceEqual(new byte[] { 0x23, 3 }),
                "Host must dispatch the actual second selection as Dream.");
            var dreamId = loaded.Progression.LoverMode.CurrentSleep.Pending.RequestId;
            stateBeforeFault = ScenarioJson(loaded);
            host.AbortScheduledEvent("Cancelled dream");
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            host.RecoverFromFault();
            retry = host.ContinueLoverSleep(_ => throw new Exception("Saved dream must never reselect."));
            Require(retry.Token == dream.Token && loaded.Progression.LoverMode.CurrentSleep.Pending.RequestId == dreamId &&
                ScenarioJson(loaded) == stateBeforeFault && randomCalls == 2,
                "Dream cancellation/restore lost identity or advanced RNG.");
            VerifyCorruptCrossOwnerSave(loaded);
            host.CompleteScheduledEvent();
            Require(loaded.Progression.LoverMode.CurrentSleep.IsComplete &&
                loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                loaded.StoryMode.PendingFollowupEvent == null, "Dream normal completion failed Lover handoff.");
            Reject(host.CompleteScheduledEvent, "Duplicate completion");
            AssertDateAndSchedule(loaded);
            loaded = Roundtrip(loaded);
            Require(Host(loaded).ContinueLoverSleep(_ => throw new Exception("Completed sleep cannot reselect.")) == null,
                "Completed sleep must remain complete after save load.");
            AssertDateAndSchedule(loaded);
        }

        private static void VerifyUnknownAndEmpty(LovePlusLoverSleepEventResolver resolver)
        {
            var loaded = Fixture();
            var host = Host(loaded);
            Reject(() => host.BeginLoverSleep(SleepDate.AddDays(1), _ => null), "Unprocessed future Lover date");
            Require(loaded.Progression.LoverMode.CurrentSleep == null, "Rejected date created a pending sleep.");
            Reject(() => host.BeginLoverSleep(SleepDate, _ => throw new NotSupportedException("Missing initial owner")),
                "Unknown pre-sleep owner");
            Require(loaded.Progression.LoverMode.CurrentSleep.CurrentPhase == LovePlusLoverSleepPhase.SelectPreSleep &&
                loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome &&
                loaded.StoryMode.PendingFollowupEvent == null, "Initial unknown condition changed the pending phase.");
            loaded = Roundtrip(loaded);
            host = Host(loaded);
            var requests = new List<byte>();
            var value = host.ContinueLoverSleep(request =>
            {
                requests.Add(request);
                // Actual original refine rejects selector35 and yields no candidates.
                return resolver.Resolve(_ => false, null, _ => throw new Exception("Empty candidates do not use RNG"), request);
            });
            Require(value == null && requests.SequenceEqual(new byte[] { 0x23, 3 }) &&
                loaded.Progression.LoverMode.CurrentSleep.IsComplete &&
                loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome,
                "Empty actual selection must finish normal handoff without a zero-token script.");
            AssertDateAndSchedule(Roundtrip(loaded));
        }

        private static void VerifyOrdinary(string root, LovePlusLoverSleepEventResolver resolver)
        {
            var report = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/lover-sleep-native-report.json")));
            var row = report["priority"].First(value => (string)value["name"] == "ordinary_only");
            var allowed = new HashSet<string>(((JArray)row["allowedPredicates"])
                .Select(value => string.Join(":", value.Select(part => (uint)part))));
            var loaded = Fixture();
            var host = Host(loaded);
            LovePlusLoverSleepEventResolver.Selection Resolve(byte request) => resolver.Resolve(
                p => allowed.Contains(string.Join(":", (uint)p.Selector, unchecked((uint)p.Operand), p.Argument, p.AuxiliaryArgument)),
                null, _ => throw new Exception("Single ordinary candidate does not draw RNG"), request);
            var pre = host.BeginLoverSleep(SleepDate, Resolve);
            Require(pre.Subtype == 0x23 && pre.Token != 0, "Ordinary pre-sleep still uses subtype0x23.");
            host.CompleteScheduledEvent();
            var ordinary = host.ContinueLoverSleep(Resolve);
            Require(ordinary.Subtype == 4 && ordinary.Token != 0 &&
                !loaded.Progression.LoverMode.CurrentSleep.Pending.IsDream,
                "Ordinary winner must preserve subtype4 without entering Dream.");
            loaded = Roundtrip(loaded);
            Host(loaded).CompleteScheduledEvent();
            Require(loaded.Progression.LoverMode.CurrentSleep.IsComplete &&
                loaded.StoryMode.Phase == LovePlusStoryModePhase.LoverHome, "Ordinary sleep did not finish its own session.");
            AssertDateAndSchedule(Roundtrip(loaded));
        }

        private static void VerifyCorruptCrossOwnerSave(LovePlusLoadedSave loaded)
        {
            var mismatched = Capture(loaded);
            mismatched.story_mode.pending_followup_event.token ^= 0x100ul;
            Reject(() => LovePlusSaveCodec.Restore(mismatched), "Mismatched pending owners");
            var missing = Capture(loaded);
            missing.progression.lover_mode.sleep = null;
            Reject(() => LovePlusSaveCodec.Restore(missing), "Lover event missing saved sleep");
        }

        private static LovePlusLoadedSave Fixture()
        {
            var progression = new LovePlusProgressionState(originalDate:
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            progression.FriendMode.Complete(1);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var story = new LovePlusStoryModeState();
            story.BeginOpening();
            story.CompleteOpening();
            story.CompleteFriendMode();
            return LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(progression, new ScenarioGameState(),
                1, DateTimeOffset.UnixEpoch, story));
        }

        private static LovePlusStoryModeSession Host(LovePlusLoadedSave loaded) => new LovePlusStoryModeSession(
            loaded.Progression, loaded.ScenarioState, loaded.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static LovePlusSaveDocument Capture(LovePlusLoadedSave loaded) => LovePlusSaveCodec.Capture(
            loaded.Progression, loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch, loaded.StoryMode);
        private static LovePlusLoadedSave Roundtrip(LovePlusLoadedSave loaded)
        {
            var json = LovePlusSaveCodec.Serialize(Capture(loaded));
            var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
            Require(json == LovePlusSaveCodec.Serialize(Capture(restored)), "Full save roundtrip changed payload.");
            return restored;
        }
        private static string ScenarioJson(LovePlusLoadedSave loaded) => JsonConvert.SerializeObject(Capture(loaded).scenario_state);
        private static void AssertDateAndSchedule(LovePlusLoadedSave loaded)
        {
            var date = loaded.Progression.Calendar.OriginalDate;
            Require(loaded.Progression.Calendar.Day == 0 && date.Year == 2012 && date.Month == 4 && date.Day == 9 &&
                loaded.Progression.LoverMode.LastUpdateDate == SleepDate.Date &&
                loaded.StoryMode.CurrentDaySchedule == null && loaded.Progression.FriendMode.IsCompleted,
                "Lover sleep must not synthesize Friend slots, advance its day or update dates without the RTC owner.");
        }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); }
            catch (InvalidOperationException) { rejected = true; }
            catch (NotSupportedException) { rejected = true; }
            catch (FormatException) { rejected = true; }
            Require(rejected, message + " must be rejected.");
        }
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Lover sleep host: " + message);
        }
    }
}
