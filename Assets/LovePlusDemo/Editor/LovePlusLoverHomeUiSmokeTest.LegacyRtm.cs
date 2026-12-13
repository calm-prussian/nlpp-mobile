using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static string legacyRtmSource, legacyRtmHash;
        private static double legacyRtmInput;
        private static int legacyRtmLines;
        private static bool legacyRtmStarted;
        private static ScenarioRuntime legacyRtmVm;

        public static void RunLegacyRtmFromCommandLine()
        {
            legacyRtmSource = Environment.GetEnvironmentVariable("LOVEPLUS_LEGACY_RTM_SAVE");
            Require(File.Exists(legacyRtmSource), "Set LOVEPLUS_LEGACY_RTM_SAVE to a read-only captured slot.");
            legacyRtmLines = 0; legacyRtmStarted = false; legacyRtmInput = 0; legacyRtmVm = null;
            Run(false);
        }

        private static string LegacyHash(byte[] bytes)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        private static void InitializeLegacyRtm(LovePlusPersistentSession live)
        {
            var bytes = File.ReadAllBytes(legacyRtmSource); legacyRtmHash = LegacyHash(bytes);
            File.WriteAllBytes(Path.Combine(output, "saves", live.SlotName + ".json"), bytes);
            Require(live.TryLoad(), "Captured RTM slot did not load.");
            Require(live.HasScheduledEventCheckpoint && live.StoryMode.PendingFollowupEvent != null,
                "Captured RTM slot must retain its actual pending event checkpoint.");
            var clock = live.StoryMode.LoverCurrentDay.ObservedAt.Value;
            typeof(LovePlusDemoBootstrap).GetField("loverEditorClock", Private)
                .SetValue(host, (Func<DateTime>)(() => clock));
            Call("RecreateStoryModeSession");
            Call("ObserveAudioHomeMap", true);
            Call("StartScheduledStoryEvent", live.StoryMode.PendingFollowupEvent.Copy());
        }

        private static void TickLegacyRtm(LovePlusPersistentSession live)
        {
            var vm = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (rainReview && vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice)
            { TickRainReview(); return; }
            Require(vm?.Status != ScenarioRuntimeStatus.Faulted, "Captured RTM scenario faulted.");
            if (vm != null && !legacyRtmStarted) { legacyRtmStarted = true; legacyRtmVm = vm; }
            if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Dialogue &&
                EditorApplication.timeSinceStartup >= legacyRtmInput)
            {
                legacyRtmLines++;
                if (legacyRtmLines == 1)
                {
                    // Cosmetic compatibility must not grant script Map reads.
                    if (!new LovePlusDownloadedSpotEventState(live.ScenarioState).TryReadAudioScheduleContext(0, out _))
                    {
                        var rejected = false;
                        try { Call("ReadAudioGlobalMapContext", 0); }
                        catch (TargetInvocationException error)
                        { rejected = error.InnerException?.GetType().Name == "IncompleteAudioMapSourceException"; }
                        Require(rejected, "Cosmetic compatibility weakened strict Map queries.");
                    }
                    LovePlusScenarioCapture.Capture(host, output, "legacy-rtm-dialogue", 720, 1592);
                }
                Call("OnScenarioAdvance"); legacyRtmInput = EditorApplication.timeSinceStartup + .5;
            }
            else if (vm?.PendingTicket?.Kind == ScenarioTicketKind.Choice &&
                EditorApplication.timeSinceStartup >= legacyRtmInput)
            {
                var button = Get<Canvas>("canvas").GetComponentsInChildren<Button>()
                    .FirstOrDefault(item => item.name == "Scenario Choice 1" && item.IsActive() && item.IsInteractable());
                if (button != null && TryClick(button)) legacyRtmInput = EditorApplication.timeSinceStartup + .5;
            }
            else if (vm?.Status == ScenarioRuntimeStatus.Completed &&
                !Get<bool>("scenarioRuntimeCompleted") && EditorApplication.timeSinceStartup >= legacyRtmInput)
            {
                Call("OnScenarioAdvance"); legacyRtmInput = EditorApplication.timeSinceStartup + .5;
            }
            // Home retires the driver and resets its UI completion fields on
            // return. Observe the original VM and committed transaction instead.
            if (!legacyRtmStarted || legacyRtmVm.Status != ScenarioRuntimeStatus.Completed || live.HasScheduledEventCheckpoint) return;
            Require(legacyRtmLines > 0, "Captured RTM event did not complete its actual dialogue.");
            var store = new LovePlusJsonSaveStore(Path.Combine(output, "saves"));
            Call("SaveFromUi");
            var restored = LovePlusSaveCodec.Restore(store.Load(live.SlotName));
            Require(restored.StoryMode.Phase != LovePlusStoryModePhase.Faulted, "Saved RTM result did not reload.");
            Require(LegacyHash(File.ReadAllBytes(legacyRtmSource)) == legacyRtmHash, "Source slot was modified.");
            File.WriteAllText(Path.Combine(output, "legacy-rtm-report.json"), JsonConvert.SerializeObject(new {
                sourceSha256 = legacyRtmHash, lines = legacyRtmLines, actualEnd = true, reloaded = true,
                downloadedSourceKnown = new LovePlusDownloadedSpotEventState(live.ScenarioState)
                    .TryReadAudioScheduleContext(0, out _),
                scope = "Captured phone checkpoint and original pending token, fixed captured clock, real VM END/save/reload; isolated copy only."
            }, Formatting.Indented));
            LovePlusScenarioCapture.Capture(host, output, "legacy-rtm-complete", 720, 1592); Finish();
        }
    }
}
