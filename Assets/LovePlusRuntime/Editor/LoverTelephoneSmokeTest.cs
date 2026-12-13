using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverTelephoneSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var count = 0;
            var answerphoneCount = 0;
            foreach (var girl in new[] { 0, 1, 2 })
            foreach (var type in new[] { 0, 1, 2, 3 })
            foreach (var feeling in new[] { 80, 128, 192 })
            foreach (var route in new[] { -1, 0, 1, 2, 3, 4, 5, 6 })
            {
                if (!LovePlusFriendModeNativeRules.IsCharacterTypeAllowed((uint)girl, type)) continue;
                if (route > 0 && feeling != 128) continue;
                var live = new ScenarioGameState();
                new LovePlusLoverStatisticsState(live).InitializeNewSave();
                new LovePlusPlayerAbilityState(live).InitializeOriginalDefaults();
                var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                    2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                progression.Relationship((uint)girl).SetCharacterType(type);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyClockFeeling(feeling);
                LovePlusLoverActivityStatistics.InitializeNewRelationship(live);
                var record = new LovePlusLoverDateParentReturn(live);
                if (route > 0) record.ObserveRecentCall((byte)route, 123456789);
                var baseline = JsonConvert.SerializeObject(live.CaptureSnapshot());
                var now = new DateTime(2012, 4, 9, 18, 0, 0);
                var transaction = route > 0
                    ? LovePlusLoverTelephoneTransaction.CreateAnswerphone(live, progression.LoverMode, now)
                    : new LovePlusLoverTelephoneTransaction(live, progression.LoverMode, now, route == -1);
                var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, transaction.Token);
                var presentation = new Presentation();
                var commands = LovePlusNativeCommands.CreateDefault(presentation, sceneDataCatalog: loaded.Presentations);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException(
                    "Telephone fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(transaction.State, commands,
                    new SceneDataPresentationDispatchHandler(loaded.Presentations, presentation), loaded.Scripts);
                transaction.Configure(commands, runtime, new LovePlusFriendSpotVisitContext(
                    progression.Calendar.OriginalDate, mode: 1, lover: progression.LoverMode, nativeDateContextPresent: false));
                ExpectFailure(() => transaction.Commit(runtime), "Unfinished phone committed.");
                var status = runtime.Start(loaded.ScenarioObject, 0);
                for (var step = 0; status == ScenarioRuntimeStatus.Suspended && step < 10000; step++)
                    status = runtime.Resume(runtime.PendingTicket, 1);
                Require(status == ScenarioRuntimeStatus.Completed, "Original phone failed " + transaction.Token.ToString("x16") + ": " + runtime.Error);
                Require(presentation.DialogueCount > 0, "Original phone did not speak.");
                Require(JsonConvert.SerializeObject(live.CaptureSnapshot()) == baseline, "Uncommitted phone changed live state.");
                transaction.Commit(runtime);
                Require(transaction.IsCommitted && JsonConvert.SerializeObject(live.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(transaction.State.CaptureSnapshot()), "Phone did not commit VM state.");
                ExpectFailure(() => transaction.Commit(runtime), "Phone committed twice.");
                if (route > 0)
                {
                    Require(record.TryReadRecentCall(out var priority, out var clock) && priority == 0 &&
                        clock == LovePlusLoverTelephoneManagerSession.NativeClock(now), "Answerphone completion did not consume the message.");
                    answerphoneCount++;
                }
                else count++;
            }
            Debug.Log("LOVEPLUS_LOVER_TELEPHONE_OK: " + count + " original ordinary/busy calls and " + answerphoneCount +
                " original answerphone calls; isolated commit and duplicate guards.");
        }

        private static void ExpectFailure(Action action, string message)
        {
            try { action(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException(message);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }

        private sealed class Presentation : IScenarioPresentationSink
        {
            public int DialogueCount;
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { DialogueCount++; }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
