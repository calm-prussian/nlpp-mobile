using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusRenewalOrdinaryUiSmokeTest
    {
        private static bool shortGraphical;
        private static readonly List<object> shortRuns = new List<object>();
        private static LovePlusRenewalTutorialKissSession shortObserved;
        private static int shortHolds;
        private static bool shortHoldCaptured;
        private const string ShortScope = "Explicit isolated DatePlay and t051 model preparation, original t913 objects35/42. Actual1161, pointer collision, voice, model gating, disable and controller restoration. Prepared hearts4/gauge77.5 are backup inputs, not successful kiss output. No natural full-date or phone claim.";

        public static void RunShortKissFromCommandLine()
        {
            LovePlus.Scenario.Editor.RenewalShortKissSmokeTest.RunFromCommandLine();
            LovePlus.Scenario.Editor.LoverDateTextSmokeTest.RunFromCommandLine();
            LovePlusNativeGazeSmokeTest.RunFromCommandLine();
            LovePlusNativeFaceColorSmokeTest.RunFromCommandLine();
            Run(false, false, true);
        }

        private static LovePlusLoadedScenario LoadShortGraphicalScene()
        {
            var catalog = Get<LovePlusScenarioPlayerCatalogDocument>("scriptBankCatalog");
            return LovePlusScenarioPlayerLoader.Load(Get<LovePlusContentScanResult>("scriptBankScan"),
                catalog, catalog.RequireEntry("script/t913"), run == 0 ? 35 : 42, 0);
        }

        private static void BeforeShortGraphicalStart()
        {
            shortObserved = null; shortHolds = 0; shortHoldCaptured = false;
            var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
            host.CaptureRomanticResult(4, 77.5f);
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver").Runtime;
            runtime.RejectGenericPortableCommands = true;
            Get<LovePlusCameraPresentationController>("cameraPresentation").RefreshViewport();
            Capture("short-" + run + "-prepared");
        }

        private static void TickShortGraphical(ScenarioRuntime runtime)
        {
            var voiceDriver = Get<ScenarioRuntimeDriver>("loverRenewalVoiceDriver");
            if (voiceDriver != null && !ReferenceEquals(voiceDriver, lastVoiceDriver))
            { lastVoiceDriver = voiceDriver; voiceScenes++; }
            if (voiceDriver != null && Get<UnityScenarioPresentationSink>("scenarioPresentation").IsVoiceSequencePlaying)
                heardVoice = true;
            if (shortHolds > 0 && !shortHoldCaptured)
            { Capture("short-" + run + "-hold-eyelids"); shortHoldCaptured = true; }
            var host = Get<LovePlusLoverSkinshipHost>("loverRenewalHost");
            var input = Get<UnityRenewalSkinshipInput>("loverRenewalInput");
            var kiss = Get<LovePlusRenewalTutorialKissSession>("loverRenewalKiss");
            if (kiss != null && !ReferenceEquals(kiss, shortObserved))
            {
                shortObserved = kiss;
                Require(kiss.IsShort && !kiss.IsTutorial && kiss.Budget == 1 && host.ShortKiss.Enabled,
                    "Original1161 failed to select its one-heart physical short session.");
                kiss.ShortPresentationHoldRequested += () => shortHolds++;
            }
            if (input != null && input.Active)
            {
                input.SetEditorSamples(true);
                DriveInput(host, input);
            }
            if (runtime?.Status != ScenarioRuntimeStatus.Completed)
            {
                if (runtime?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue) Call("OnScenarioAdvance");
                return;
            }
            Require(shortObserved != null && shortObserved.Completed && kissAttempts == 1 &&
                shortObserved.GoodCount == 3 && shortObserved.BadCount == 0,
                "Short script ended without its original physical good kiss.");
            Require(voiceScenes > 0 && heardVoice, "Short kiss did not play its actual voice subscene.");
            Require(!host.ShortKiss.Enabled && host.Hearts == 4 && host.RomanticGauge == 77.5f,
                "Original1161 disable failed to restore the earlier controller.");
            Require(run == 0 ? shortHolds == 0 : shortHolds == 2,
                "Special kind3 tail did not follow both original state2 transitions.");
            Require(LovePlusRenewalKissStatistics.TryReadTotal(date.State, out var attempts) && attempts == 1,
                "Short physical kiss was not recorded exactly once.");
            shortRuns.Add(new { run, scriptObject = run == 0 ? 35 : 42, kissAttempts,
                good = shortObserved.GoodCount, bad = shortObserved.BadCount, shortHolds,
                host.Hearts, host.RomanticGauge });
            Capture("short-" + run + "-completed");
            EndRun();
            if (run++ == 0) { BeginWarmup(); return; }
            Finish();
        }
    }
}
