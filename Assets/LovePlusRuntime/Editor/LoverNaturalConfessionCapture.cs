using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Demo;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Capture a naturally selected declaration before its script runs.
    /// The preceding playthrough uses the existing deterministic player policy;
    /// no relationship, ability, confession or tutorial flags are injected.</summary>
    public static class LoverNaturalConfessionCapture
    {
        private sealed class BoundaryCaptured : Exception { }

        public static void VerifyCompletedPhoneSaveFromCommandLine()
        {
            var path = Environment.GetEnvironmentVariable("LOVEPLUS_COMPLETED_TUTORIAL_SAVE");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new InvalidOperationException("Provide the actual completed phone save via LOVEPLUS_COMPLETED_TUTORIAL_SAVE.");
            var json = File.ReadAllText(path);
            var document = LovePlusSaveCodec.Deserialize(json);
            var raw = Newtonsoft.Json.Linq.JObject.Parse(json);
            if (raw["scheduled_event_checkpoint"]?.Type != Newtonsoft.Json.Linq.JTokenType.Null)
                throw new InvalidOperationException("Completed phone tutorial still has a rollback checkpoint.");
            var loaded = LovePlusSaveCodec.Restore(document);
            if (!loaded.Progression.FriendMode.IsCompleted || !loaded.Progression.LoverMode.IsActive ||
                loaded.StoryMode.PendingFollowupEvent != null ||
                loaded.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) != 1)
                throw new InvalidOperationException("Phone save is not a completed first tutorial boundary.");
            var now = new DateTime(2026, 10, 26, 17, 0, 0);
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var before = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    loaded.Progression, loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch, loaded.StoryMode));
                var host = new LovePlusStoryModeSession(loaded.Progression, loaded.ScenarioState,
                    loaded.StoryMode, LovePlusStoryModeDemoContent.Create());
                if (host.TryBeginMandatoryLoverTutorial(now) != null || host.IsExecutingLoverHomeInterrupt)
                    throw new InvalidOperationException("Completed phone tutorial was dispatched again after reload.");
                var after = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                    loaded.Progression, loaded.ScenarioState, 1, DateTimeOffset.UnixEpoch, loaded.StoryMode));
                if (before != after)
                    throw new InvalidOperationException("Tutorial re-entry check changed the completed phone save.");
                loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(after));
            }
            // A separate in-memory negative control proves dispatch remains
            // live when the original tutorial flag is absent. Never save it.
            var pending = LovePlusSaveCodec.Restore(document);
            pending.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 0);
            var pendingHost = new LovePlusStoryModeSession(pending.Progression, pending.ScenarioState,
                pending.StoryMode, LovePlusStoryModeDemoContent.Create());
            if (pendingHost.TryBeginMandatoryLoverTutorial(now)?.Token != LovePlusLoverHomeInterruptResolver.TutorialToken)
                throw new InvalidOperationException("Negative control did not dispatch the uncompleted tutorial.");
            if (File.ReadAllText(path) != json)
                throw new InvalidOperationException("Phone evidence file was changed during verification.");
            Debug.Log("LOVEPLUS_COMPLETED_PHONE_TUTORIAL_RELOAD_OK: " + Path.GetFullPath(path));
        }

        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath("build/lover-natural-confession/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(root);
            var scan = LovePlusExternalContentScanner.Scan(Path.GetFullPath("build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var declarations = new HashSet<ulong>(LovePlusFriendConditionDatabase.LoadFromResources()
                .AllPossibleResults("condition_002tkn_declaration_00").Select(row => row.Token));
            var observations = 0;
            var scripts = 0;
            var captured = false;
            // Run the same full new-player initialization as the phone. The
            // older Friend-only replay's bare state omits later Lover owners.
            var initialSession = new LovePlusPersistentSession(
                new LovePlusJsonSaveStore(Path.Combine(root, "initial-session")),
                "natural", () => new DateTime(2026, 4, 6));
            try
            {
                FriendModeHeadlessReplaySmokeTest.Replay(0, scan, catalog, false,
                    initialDate: new DateTime(2026, 4, 6),
                    observeState: (progression, state, story, milestone, current) =>
                    {
                        observations++;
                        if (!milestone.EndsWith("before-execute", StringComparison.Ordinal) || current == null) return;
                        scripts++;
                        if (!declarations.Contains(current.Token)) return;
                        if (!new LovePlusLoverIncomingTelephoneState(state).TryRead(out _, out _))
                            throw new InvalidOperationException("Capture lacks the production new-game incoming telephone owner.");
                        if (progression.FriendMode.IsCompleted || progression.LoverMode.HasNativeRecord ||
                            state.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) != 0)
                            throw new InvalidOperationException("Capture is already past the natural declaration boundary.");
                        var document = LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UtcNow, story);
                        var json = LovePlusSaveCodec.Serialize(document);
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(json));
                        if (restored.Progression.FriendMode.IsCompleted || restored.Progression.LoverMode.HasNativeRecord ||
                            restored.ScenarioState.ReadBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag) != 0)
                            throw new InvalidOperationException("Roundtrip changed the pre-declaration relationship.");
                        var restoredSession = new LovePlusStoryModeSession(restored.Progression,
                            restored.ScenarioState, restored.StoryMode, LovePlusStoryModeDemoContent.Create());
                        if (restored.StoryMode.Phase != story.Phase ||
                            restoredSession.CurrentExecutingEvent?.Token != current.Token)
                            throw new InvalidOperationException("Roundtrip lost the selected declaration event.");
                        // Run acceptance on the restored copy only. The phone
                        // input remains before the declaration and its tutorial.
                        var acceptedAt = new DateTime(2026, 10, 26, 15, 0, 0);
                        FriendModeHeadlessReplaySmokeTest.RunRoute(current.Token,
                            restored.ScenarioState, restored.Progression, scan, catalog,
                            progression.Calendar.Day, 0, (_, count) => 0);
                        if (!restored.Progression.FriendMode.IsCompleted ||
                            restored.Progression.LoverMode.HasNativeRecord)
                            throw new InvalidOperationException("Declaration did not retain the host completion boundary.");
                        restoredSession.CurrentNativeTime = () => acceptedAt;
                        restoredSession.CompleteScheduledEvent();
                        restoredSession.EnterLoverHome();
                        restoredSession.ObserveLoverClock(acceptedAt);
                        var tutorial = restoredSession.TryBeginMandatoryLoverTutorial(acceptedAt);
                        if (!restored.Progression.LoverMode.IsActive ||
                            tutorial?.Token != LovePlusLoverHomeInterruptResolver.TutorialToken ||
                            !new LovePlusLoverIncomingTelephoneState(restored.ScenarioState).TryRead(out _, out _))
                            throw new InvalidOperationException("Natural acceptance failed the first tutorial dispatch.");
                        File.WriteAllText(Path.Combine(root, "before-confession.json"), json);
                        File.WriteAllText(Path.Combine(root, "evidence.json"), JsonConvert.SerializeObject(new
                        {
                            source = "Production new-game initialization, original opening and actual schedule selections through deterministic headless player policy",
                            scope = "Natural trigger in Unity logic; earlier days were not manually played on the phone",
                            openingGirl = 0, initialDate = "2026-04-06", observations, scripts,
                            gameDay = progression.Calendar.Day, milestone, token = current.Token.ToString("x16"),
                            phase = story.Phase.ToString(), tutorialSkipped = false, loverStateInjected = false,
                            restoredCopyAcceptanceAndTutorialDispatch = true
                        }, Formatting.Indented));
                        captured = true;
                        throw new BoundaryCaptured();
                    }, requirePolicyCoverage: false, initialSession: initialSession);
            }
            catch (BoundaryCaptured) { }
            if (!captured) throw new InvalidOperationException("Natural policy did not select a Manaka declaration; no fixture fabricated.");
            Debug.Log("LOVEPLUS_NATURAL_CONFESSION_CAPTURE_OK: " + root);
        }
    }
}
