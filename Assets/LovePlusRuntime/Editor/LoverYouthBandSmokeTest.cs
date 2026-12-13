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
    //Actual refine selection and complete original k116 VMs. Confessed/Home
    //fixture; this does not claim a new from-zero confession or Capsule UI.
    public static class LoverYouthBandSmokeTest
    {
        public static void RunFromCommandLine()
        {
            VerifyPartialClockInputs();
            var root = Directory.GetCurrentDirectory();
            var output = Environment.GetEnvironmentVariable("LOVEPLUS_YOUTH_BAND_OUTPUT") ??
                Path.Combine(root, "build/lover-script-initialization-20261101/youth-cpu");
            Directory.CreateDirectory(output);
            var directory = Path.Combine(Path.GetTempPath(), "loveplus-youth-band-" + Guid.NewGuid().ToString("N"));
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var text = LovePlusFriendMailTextCatalog.Parse(File.ReadAllBytes("unity-assets/content/LovePlusDemo/Runtime/Mail/textresource_jpn.bytes"));
            var rows = new List<object>();
            var at = new DateTime(2026,10,1,18,15,0);
            try
            {
                var store = new LovePlusJsonSaveStore(directory);
                var persistent = new LovePlusPersistentSession(store, localNowProvider: () => at);
                persistent.StoryMode.BeginOpening(); persistent.StoryMode.CompleteOpening();
                persistent.Progression.FriendMode.Complete(1);
                persistent.Progression.LoverMode.CompleteConfession(1, persistent.Progression.Relationship(1), persistent.Progression.Calendar.OriginalDate);
                persistent.StoryMode.CompleteFriendMode();
                //Explicit confessed/Home-ready fixture metadata; no youth seen
                //or Band flag is injected. Natural confession is a separate proof.
                LovePlusLoverActivityStatistics.InitializeNewRelationship(persistent.ScenarioState);
                LovePlusRenewalRomanticStatistics.InitializeNewRelationship(persistent.ScenarioState, 1);
                persistent.ScenarioState.WriteBitFlag(LovePlusLoverHomeInterruptResolver.TutorialStartedFlag, 1); LovePlusLoverHomeInterruptResolver.MarkInitialFirstDateSeen(persistent.ScenarioState);
                var fixture = persistent.Save(); fixture.progression.profile_confession_date = at.ToString("O");
                fixture.progression.profile_girl = 1; //Explicit accepted-coda fixture, independent of its Ending/Lover record.
                store.Save(persistent.SlotName, fixture); Need(persistent.TryLoad(), "Fixture profile did not reload.");
                var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
                using (var bank = new LovePlusScriptTextBank())
                using (var scope = new LovePlusLoverDateTextScope(resolver, text, bank))
                {
                    var bandWrites = 0; var bandQueries = 0; var injectedFailure = false;
                    for (var episode = 0; episode < 24; episode++, at = at.AddDays(1))
                    {
                        var state = persistent.ScenarioState;
                        var host = Host(persistent);
                        if (episode == 0) host.InitializeLoverHome(observedTime: at);
                        else host.ObserveLoverClock(at, homeFashion: new LovePlusLoverHomeFashionState(1));
                        var input = new LovePlusLoverDreamProgressionInput(persistent.Progression, at,
                            bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                            scenarioState: state, playerProfile: persistent.StoryMode.Profile, currentDay: host.LoverCurrentDay,
                            calendarEnabled: true) { IsFriendContext = false, NativeClockTime = at, IgnoreFixedStudySessionCapacity = true };
                        var context = new LovePlusLoverDreamConditionContext(state, input);
                        var selected = LovePlusLoverHomeSecondaryRules.Youth(at, 1,
                            LovePlusLoverSleepEventResolver.LoadFromResources(), context.Evaluate,
                            count => (int)state.NextRandom((uint)count), state.ReadBitFlag);
                        Need(selected != null && selected.Type == 2 && selected.Subtype == 44, "No actual youthful refine winner at episode " + episode);
                        if (episode == 6)
                        {
                            persistent.Save();
                            var source = Path.Combine(output,"before-first-band"); Directory.CreateDirectory(source);
                            foreach (var file in Directory.GetFiles(directory)) File.Copy(file,Path.Combine(source,Path.GetFileName(file)),true);
                        }
                        host.BeginLoverHomeSecondary(selected); persistent.BeginLoverHomeSecondaryCheckpoint(); persistent.Save();
                        if (episode == 6 && !injectedFailure)
                        {
                            var savedBand = store.LoadSharedBandSettings().band;
                            var failed = false;
                            try { Play(persistent, selected, at, scan, catalog, text, scope, true, _ => { }, _ => { }); }
                            catch (InvalidOperationException error) when (error.ToString().Contains("youth-band-test-failure")) { failed = true; }
                            Need(failed, "Real764 failure injection was not reached.");
                            persistent.AbortEvent(); persistent.Save();
                            Need(store.LoadSharedBandSettings().band == savedBand, "Failed actual youth764 published common settings.");
                            Need(persistent.RollbackScheduledEventCheckpoint(), "Youth checkpoint was not retained after failure.");
                            state = persistent.ScenarioState; host = Host(persistent);
                            Need(state.ReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag) == 0 && state.ReadBitFlag(0x8b001dd5) == 0,
                                "Failed actual youth764 exposed flag/seen writes.");
                            persistent.BeginLoverHomeSecondaryCheckpoint(); persistent.Save(); injectedFailure = true;
                        }
                        var ids = new List<uint>();
                        Play(persistent, selected, at, scan, catalog, text, scope, false,
                            value => { bandWrites++; ids.Add(764); }, value => { bandQueries++; ids.Add(765); });
                        persistent.CompleteEvent(); host.CompleteScheduledEvent(); persistent.SaveCompletedLoverHomeSecondary();
                        Need(persistent.TryLoad(), "Completed youth save failed to reload.");
                        Need(persistent.ScenarioState.ReadBitFlag(0x04000635) == 1, "Original youth script did not set its daily guard.");
                        if (episode >= 6)
                            Need(persistent.ScenarioState.TryReadU8Flag(LovePlusLoverScriptTextCommands.BandFlag, out var flag) &&
                                persistent.ScenarioState.SharedBandSettings.TryRead(out var common) && flag == common && common == 2,
                                "Actual first Band choice or later query lost its shared/slot state.");
                        rows.Add(new { episode = episode + 1, clock = at, token = selected.Token.ToString("x16"), ids,
                            commonBand = store.LoadSharedBandSettings().band, daily = persistent.ScenarioState.ReadBitFlag(0x04000635) });
                    }
                    Need(injectedFailure && bandWrites == 1 && bandQueries >= 2, "Complete24 youth sequence did not cover original Band sites.");
                    File.WriteAllText(Path.Combine(output,"report.json"), JsonConvert.SerializeObject(new { passed=true, rows, bandWrites, bandQueries, injectedFailure,
                        scope="Confessed Rinko/Home component fixture; actual refine and24 complete k116 VMs, real daily reset, no seen/Band injections. Failed real764 rollback/retry and completed save/reload. Headless presentation/input adapters; no full24-day graphical/device or Capsule UI claim." }, Formatting.Indented));
                }
            }
            finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
            Debug.Log("LOVEPLUS_YOUTH_BAND_OK actual-refine24/full-VM/daily-reset/764-failure-retry/shared-save/765");
        }

        private static void VerifyPartialClockInputs()
        {
            var state = new ScenarioGameState(); state.WriteBitFlag(0x04000635,1);
            LovePlusLoverClockForwardFlags.ApplyObserved(state,new DateTime(2026,10,1),new DateTime(2026,10,2),null,null,1);
            Need(state.ReadBitFlag(0x04000635) == 0,"Known daily reset was blocked by unrelated unknown profile months.");
            state.WriteBitFlag(0x04000635,1); var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var failed = false;
            try { LovePlusLoverClockForwardFlags.ApplyObserved(state,new DateTime(2026,5,31),new DateTime(2026,6,1),4,null,1); }
            catch (NotSupportedException) { failed = true; }
            Need(failed && before == JsonConvert.SerializeObject(state.CaptureSnapshot()),"Unknown seasonal month left partial reset writes or was defaulted.");
        }

        private static void Play(LovePlusPersistentSession persistent, LovePlusEventState selected, DateTime at,
            LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog, LovePlusFriendMailTextCatalog text,
            LovePlusLoverDateTextScope scope, bool fail, Action<uint> write, Action<uint> query)
        {
            LovePlusLoverScriptTextCommands owner = null;
            try
            {
                persistent.BeginEvent("youth-band-component");
                FriendModeHeadlessReplaySmokeTest.RunRoute(selected.Token, persistent.ScenarioState, persistent.Progression,
                    scan, catalog, 0, 0, openingGirl: 1, choiceSelector: (ordinal,count) => 0,
                    observeRuntime: runtime =>
                    {
                        LovePlusLoverScriptNameText.Initialize(runtime.GameState, persistent.Progression.LoverMode, persistent.StoryMode.Profile,
                            text, scope.SetNativeSlot, scope.SetNativeSlotUnavailable, false);
                        scope.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(at));
                        runtime.BindScriptInputs(at, persistent.StoryMode.Profile);
                        owner = new LovePlusLoverScriptTextCommands(runtime,scope,text,true,true,0,true,true);
                        runtime.ScriptTextCommands = owner; owner.InitializeBandText();
                        runtime.NativeCommandExecuted += (command,result) =>
                        {
                            if (command.Operation.function_id == 764)
                            {
                                write(command.RequireLastArgument());
                                if (fail) throw new InvalidOperationException("youth-band-test-failure");
                            }
                            if (command.Operation.function_id == 765) query(result.ReturnValue);
                        };
                    });
            }
            finally { owner?.Dispose(); }
        }
        private static LovePlusStoryModeSession Host(LovePlusPersistentSession persistent) =>
            new LovePlusStoryModeSession(persistent.Progression, persistent.ScenarioState, persistent.StoryMode, LovePlusStoryModeDemoContent.Create());
        private static void Need(bool value, string why) { if (!value) throw new InvalidOperationException(why); }
    }
}
