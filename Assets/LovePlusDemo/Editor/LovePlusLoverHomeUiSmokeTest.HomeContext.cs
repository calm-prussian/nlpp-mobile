using System;
using System.Collections.Generic;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static readonly Dictionary<LovePlusLoverScriptProcessState, short?> homeMapObserved =
            new Dictionary<LovePlusLoverScriptProcessState, short?>();
        private static readonly List<object> homeMapCopies = new List<object>();
        private static int homeMapInvariantChecks;
        private static double homeMapNextFlush;
        private static readonly List<object> homeMapNativeReads = new List<object>();

        private static void ObserveHomeMapQa()
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_HOME_CONTEXT_QA") != "1") return;
            var driver = Get<ScenarioRuntimeDriver>("scenarioDriver");
            var vm = driver?.Runtime;
            if (vm == null || vm.Status == ScenarioRuntimeStatus.Idle || vm.Status == ScenarioRuntimeStatus.Faulted) return;
            var process = vm.LoverScriptProcess;
            if (process == null) return;
            var replay = Get<LovePlusLoverEventReplaySession>("loverArchiveEvent");
            var scheduled = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var isReplay = replay != null && ReferenceEquals(process, replay.Process);
            var isScheduled = scheduled != null && ReferenceEquals(process, scheduled.Process);
            if (!isReplay && !isScheduled) return;
            if (homeMapObserved.TryGetValue(process, out var copied))
                Require(copied == process.HomeActionMapId, "Home context changed after resource/scene wait.");
            else
            {
                if (isScheduled)
                    Require(process.HomeActionMapId == Get<short?>("scheduledActionMap"), "Scheduled process borrowed another Home context.");
                else
                    Require(process.HomeActionMapId == Get<LovePlusLoverHomeActionMap>("loverHomeActionMap").Value,
                        "Replay lost its actual Home launch context.");
                vm.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id != 921) return;
                    if (isScheduled)
                        Require(process.HomeActionMapId.HasValue && result.ReturnValue == unchecked((uint)(int)process.HomeActionMapId.Value),
                            "Actual scheduled921 did not read its copied Home map after the quiz adapters.");
                    homeMapNativeReads.Add(new { replay = isReplay, map = process.HomeActionMapId, result = result.ReturnValue });
                };
                homeMapObserved.Add(process, process.HomeActionMapId);
                homeMapCopies.Add(new { kind = isReplay ? "replay" : "scheduled", map = process.HomeActionMapId,
                    replay = process.Replay, sceneClock = vm.ScriptInputClock });
            }
            homeMapInvariantChecks++;
            if (EditorApplication.timeSinceStartup >= homeMapNextFlush)
            {
                homeMapNextFlush = EditorApplication.timeSinceStartup + 1;
                FlushHomeMapQa();
            }
        }

        private static void FlushHomeMapQa()
        {
            if (Environment.GetEnvironmentVariable("LOVEPLUS_HOME_CONTEXT_QA") == "1" && !string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "home-context-qa.json"), JsonConvert.SerializeObject(new
                {
                    copies = homeMapCopies, checks = homeMapInvariantChecks, nativeReads = homeMapNativeReads,
                    scope = "Actual production scheduled/replay process copies; real routes and waits. No injected921 or synthetic event result."
                }, Formatting.Indented));
            }
        }
    }
}
