using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverConfessionHostSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_CONFESSION_HOST_OK");
        }

        public static void RunAll()
        {
            VerifyCallingNameSource();
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                "docs/learning/friend-declaration-evidence-v1.json")));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var scripts = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var rows = new List<object>();
            foreach (var row in proof["cases"])
            {
                var girl = (int)row["girl"];
                var type = (int)row["character_type"];
                var progression = new LovePlusProgressionState(originalDate:
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                var state = new ScenarioGameState();
                progression.Relationship((uint)girl).SetCharacterType(type);
                progression.Relationship((uint)girl).AddFeeling(210 - progression.Relationship((uint)girl).Feeling);
                var token = Convert.ToUInt64(((string)row["token"]).Substring(2), 16);
                var story = Boundary(token, girl, ordinary: true);
                // Explicit component input: run each original declaration script,
                // not a claim that this fixture naturally reached its conditions.
                FriendModeHeadlessReplaySmokeTest.RunRoute(token, state, progression,
                    scan, scripts, 0, 2, (_, count) => 0);
                Require(progression.FriendMode.IsCompleted && progression.FriendMode.LoverGirlId == girl,
                    "Original acceptance script did not select its heroine.");
                Require(!progression.LoverMode.HasNativeRecord,
                    "Native301 must wait for the host completion boundary.");

                var pending = Save(progression, state, story);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(pending));
                Require(restored.Progression.LoverMode.Availability == LovePlusLoverStateAvailability.NotStarted,
                    "New pending completion was mistaken for an unavailable legacy save.");
                var host = Host(restored.Progression, restored.ScenarioState, restored.StoryMode);
                host.AbortScheduledEvent("Injected failure after native301");
                Require(!restored.Progression.LoverMode.HasNativeRecord, "Aborted script initialized Lover state.");
                Require(!restored.Progression.ProfileConfessionDate.HasValue, "Aborted declaration wrote profile date.");
                restored.StoryMode.RecoverToPlanning();
                var acceptedAt = new DateTime(2020, 1, 4, 22, 31, 12);
                host.CurrentNativeTime = () => acceptedAt;
                host.CompleteScheduledEvent();
                Require(new LovePlusLoverIncomingTelephoneState(restored.ScenarioState).TryRead(out _, out _),
                    "First confession from an old Friend save lacks its incoming telephone owner.");
                Require(LovePlusRenewalKissStatistics.TryReadTotal(restored.ScenarioState, out var kisses) && kisses == 0,
                    "First confession from an old Friend save lacks its initial kiss counters.");
                Require(restored.Progression.ProfileConfessionDate == acceptedAt,
                    "Original declaration coda did not write its separate profile clock date.");
                Require(restored.Progression.ProfileGirl == (uint)girl,
                    "Original declaration coda discarded its independent Profile+34 girl.");
                var lover = restored.Progression.LoverMode;
                Require(lover.IsActive && lover.GirlId == girl && lover.CharacterType == type &&
                    lover.Feeling == 128 && lover.Friendship == 0 &&
                    lover.RelationshipStartedDate == new DateTime(2012, 4, 9),
                    "Completed host failed native initialization or copied Friend affection.");
                Require(restored.StoryMode.Phase == LovePlusStoryModePhase.FriendModeCompleted &&
                    restored.Progression.Calendar.Day == 0, "Confession must not advance a fake Lover day.");
                lover.AddInteractionCounter(0, 4);
                var after = Save(restored.Progression, restored.ScenarioState, restored.StoryMode);
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
                Require(after == Save(loaded.Progression, loaded.ScenarioState, loaded.StoryMode) &&
                    loaded.Progression.LoverMode.TryReadCounter(0, out var counter) && counter == 4,
                    "Lover state failed complete save roundtrip.");
                rows.Add(new { girl, type, token = token.ToString("x16"), pending_restore = true,
                    abort_did_not_initialize = true, completed_restore = true,
                    profile_girl = restored.Progression.ProfileGirl });
            }
            VerifyRejectedAndLegacy();
            VerifyExistingFirstRelationshipOwners();
            VerifyAnniversary();
            var output = Path.Combine(root, "build/lover-confession-host");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new
            {
                scope = "Original declaration VM plus host completion component fixtures; not natural Lover playthroughs",
                rows, rejected_no_record = true, legacy_not_reinitialized = true, anniversary_stable = true
            }, Formatting.Indented));
        }

        private static void VerifyCallingNameSource()
        {
            for (var girl = 0; girl < 3; girl++)
                for (var shape = 0; shape < 5; shape++)
                {
                    var progression = new LovePlusProgressionState();
                    progression.FriendMode.RequestEnding((uint)girl); progression.FriendMode.Complete(girl);
                    var state = new ScenarioGameState();
                    byte? expected = null;
                    if (shape >= 1 && shape <= 3)
                    {
                        LovePlusLoverHerNameSession.InitializeNewPlayer(state);
                        expected = shape == 2 ? (byte?)(7 + girl) : (byte?)0;
                        state.WriteNativeValue(0x4c510161u + (uint)girl, expected.Value);
                        if (shape == 3)
                        {
                            var partial = state.CaptureSnapshot();
                            partial.native_values = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(partial.native_values, value => value.id != 0x4c510161u + (uint)girl));
                            state = ScenarioGameState.FromSnapshot(partial); expected = null;
                        }
                    }
                    else if (shape == 4) state.WriteNativeValue(0x4c510161u + (uint)girl, 8); //owner unknown
                    var source = state.SnapshotNativeValues();
                    var doc = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch,
                        Boundary(0x10000a0000000000ul, girl));
                    var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(doc)));
                    Host(loaded.Progression, loaded.ScenarioState, loaded.StoryMode).CompleteScheduledEvent();
                    Require(loaded.Progression.LoverMode.RecordByte50 == expected,
                        "Natural host discarded a known Friend name or fabricated an unknown calling name.");
                    foreach (var pair in source)
                        Require(loaded.ScenarioState.TryReadNativeValue(pair.Key, out var value) && value == pair.Value,
                            "Confession changed its original calling-name source record.");
                    var after = LovePlusSaveCodec.Capture(loaded.Progression, loaded.ScenarioState, 2, DateTimeOffset.UnixEpoch, loaded.StoryMode);
                    Require(LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(after))).Progression.LoverMode.RecordByte50 == expected,
                        "Known/unknown confession calling name failed save roundtrip.");
                }
        }

        private static void VerifyRejectedAndLegacy()
        {
            foreach (var legacy in new[] { false, true })
            {
                var progression = new LovePlusProgressionState();
                var state = new ScenarioGameState();
                progression.FriendMode.RequestEnding(legacy ? 1u : uint.MaxValue);
                progression.FriendMode.Complete(legacy ? 1 : -1);
                var story = Boundary(0x10000a0000000000ul, -1);
                var document = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, story);
                if (legacy)
                {
                    document.progression.schema = 2;
                    document.progression.lover_mode = null;
                }
                var loaded = LovePlusSaveCodec.Restore(document);
                Host(loaded.Progression, loaded.ScenarioState, loaded.StoryMode).CompleteScheduledEvent();
                Require(!loaded.Progression.LoverMode.HasNativeRecord &&
                    loaded.Progression.LoverMode.Availability == (legacy
                        ? LovePlusLoverStateAvailability.LegacyUnavailable : LovePlusLoverStateAvailability.NotStarted),
                    "Rejected or unavailable legacy completion fabricated native history.");
                Require(!new LovePlusLoverIncomingTelephoneState(loaded.ScenarioState).TryRead(out _, out _) &&
                    !LovePlusRenewalKissStatistics.TryReadTotal(loaded.ScenarioState, out _),
                    "Rejected or already completed legacy save acquired fabricated telephone/kiss history.");
            }
        }

        private static void VerifyExistingFirstRelationshipOwners()
        {
            for (var shape = 0; shape < 3; shape++)
            {
                var partial = shape != 0;
                var progression = new LovePlusProgressionState();
                progression.FriendMode.RequestEnding(0);
                progression.FriendMode.Complete(0);
                var state = new ScenarioGameState();
                if (!partial)
                {
                    new LovePlusLoverDateParentReturn(state).InitializeNewSave();
                    new LovePlusLoverIncomingTelephoneState(state).ObserveClock(new DateTime(2017, 7, 2));
                    new LovePlusLoverDateParentReturn(state).ObserveRecentCall(3, 123456);
                    LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                    LovePlusRenewalKissStatistics.RecordChainResult(state, 2, 2);
                }
                else
                {
                    // Presence matters even for an explicitly unavailable owner.
                    state.WriteNativeValue(0x4c500020, 0);
                    // Shape 2 contains only a known delta, with no availability
                    // flag. It must not become a fabricated complete total.
                    state.WriteNativeValue(shape == 1 ? 0xa5f67100u : 0xa5f67106u, shape == 1 ? 0u : 3u);
                }
                var before = state.SnapshotNativeValues();
                var host = Host(progression, state, Boundary(0x10000a0000000000ul, 0));
                host.CompleteScheduledEvent();
                foreach (var pair in before)
                    Require(state.ReadNativeValue(pair.Key) == pair.Value,
                        "First relationship compatibility overwrote an existing record.");
                if (partial)
                    Require(!new LovePlusLoverIncomingTelephoneState(state).TryRead(out _, out _) &&
                        !LovePlusRenewalKissStatistics.TryReadTotal(state, out _),
                        "Partial history was silently completed with fresh defaults.");
                var after = Save(progression, state, host.StoryMode);
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
                Require(after == Save(restored.Progression, restored.ScenarioState, restored.StoryMode),
                    "Compatibility state changed after save/reload.");
            }
        }

        private static void VerifyAnniversary()
        {
            var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(
                Path.GetFullPath("build/lover-confession-host/title")), "fixture");
            var progression = session.Progression;
            progression.FriendMode.Complete(1);
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var started = progression.LoverMode.RelationshipStartedDate;
            progression.Calendar.AdvanceDay();
            Require(new LovePlusTitleConditionContext(session, DateTime.Today).Anniversary == started,
                "Title anniversary moved with the calendar.");
        }

        private static LovePlusStoryModeState Boundary(ulong token, int girl, bool ordinary = false)
        {
            var story = new LovePlusStoryModeState();
            story.BeginOpening();
            story.CompleteOpening();
            story.BeginDayBoundaryEvent(new LovePlusEventState((byte)(ordinary ? 3 : 2),
                (byte)(ordinary ? 0 : 0x22), token, girl));
            return story;
        }

        private static LovePlusStoryModeSession Host(LovePlusProgressionState progression,
            ScenarioGameState state, LovePlusStoryModeState story) =>
            new LovePlusStoryModeSession(progression, state, story, LovePlusStoryModeDemoContent.Create());
        private static string Save(LovePlusProgressionState progression, ScenarioGameState state,
            LovePlusStoryModeState story) => LovePlusSaveCodec.Serialize(
                LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch, story));
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
