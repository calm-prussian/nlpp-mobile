using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool advancedArchiveReplay, advancedArchiveCompleted;
        private static int advancedArchiveChecks;
        private static string advancedArchiveRecords;
        private static readonly HashSet<ScenarioRuntime> advancedArchiveRuntimes = new HashSet<ScenarioRuntime>();
        private static readonly List<object> advancedArchiveCommands = new List<object>();
        private static int advancedArchiveObservedCommands;
        private static object AdvancedArchiveReplayReport => new
        {
            enabled = advancedArchiveReplay, completed = advancedArchiveCompleted,
            checks = advancedArchiveChecks, observedCommands = advancedArchiveObservedCommands,
            records = advancedArchiveRecords == null ? null : JToken.Parse(advancedArchiveRecords),
            commands = advancedArchiveCommands,
            scope = "LVR-04-R1: actual completed advanced-obento Date save; formal Home/Diary entry, cancel/re-entry, natural replay return and disk reload. Exact key presence/value, inventory and complete live-save equality; no injected eligibility or archived results."
        };

        private static void ResetAdvancedArchiveReplay(ScenarioGameState source)
        {
            advancedArchiveReplay = Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_ADVANCED_OBENTO") == "1";
            advancedArchiveCompleted = false; advancedArchiveObservedCommands = 0;
            advancedArchiveChecks = 0; advancedArchiveRecords = null;
            advancedArchiveRuntimes.Clear(); advancedArchiveCommands.Clear();
            if (!advancedArchiveReplay) return;
            Require(archiveReplayHomeEntry && !ordinaryArchiveReplay,
                "Advanced Date replay proof requires the formal Home entry and actual Date archive.");
            var requestedMain = Environment.GetEnvironmentVariable("LOVEPLUS_ARCHIVE_REPLAY_OBENTO_MAIN");
            var main = 14;
            Require(string.IsNullOrEmpty(requestedMain) || int.TryParse(requestedMain, out main) && main >= 6 && main <= 18,
                "Expected an original advanced-obento main from 6 through 18.");
            Require(source.TryReadU8Flag(0x040001eeu + (uint)main, out var count) && count == 1,
                "Source must contain the actually completed first advanced-obento acquisition for main " + main + ".");
        }

        private static string AdvancedArchiveRecords(LovePlusPersistentSession live)
        {
            var state = live.ScenarioState;
            //Native observers run inside the VM, outside the SaveCodec event
            //boundary. Observe these owners directly without requesting a
            //whole-progression save while its continuation is active.
            var snapshot = state.CaptureSnapshot();
            return JsonConvert.SerializeObject(new
            {
                counts = Enumerable.Range(0, 13).Select(index =>
                {
                    var id = 0x040001f4u + (uint)index;
                    var known = state.TryReadU8Flag(id, out var value);
                    return new { id, known, value = known ? (byte?)value : null };
                }).ToArray(),
                //Keep the actual saved TIME bank, including partial records and
                //its clock. Never turn a missing metadata/deadline into zero.
                time = snapshot.native_values.Where(record => record.id >= 0xa5f50000u && record.id < 0xa5f50300u).ToArray(),
                inventory = live.Progression.LoverMode.Inventory
            });
        }

        private static void AssertAdvancedArchiveReplayRecords(LovePlusPersistentSession live)
        {
            if (!advancedArchiveReplay) return;
            var actual = AdvancedArchiveRecords(live);
            if (advancedArchiveRecords == null) advancedArchiveRecords = actual;
            Require(actual == advancedArchiveRecords,
                "Advanced Date replay changed obento counts, TIME record presence/value or inventory.");
            advancedArchiveChecks++;
        }

        private static void ObserveAdvancedArchiveReplay(LovePlusPersistentSession live)
        {
            if (!advancedArchiveReplay) return;
            var replay = Get<LovePlusLoverDateReplaySession>("loverArchiveDate");
            var runtime = Get<ScenarioRuntimeDriver>("scenarioDriver")?.Runtime;
            if (replay == null || runtime == null || !ReferenceEquals(runtime.GameState, replay.State) ||
                !advancedArchiveRuntimes.Add(runtime)) return;
            runtime.NativeCommandExecuted += (context, result) =>
            {
                var id = context.Operation.function_id;
                Require(context.Runtime.LoverScriptProcess?.Replay == 1,
                    "Advanced replay command lost its actual ScriptProcess replay byte.");
                advancedArchiveObservedCommands++;
                if (id != 133 && id != 1024 && id != 1026 && id != 660 && id != 661 && id != 884) return;
                AssertAdvancedArchiveReplayRecords(live);
                advancedArchiveCommands.Add(new { id, stage = replay.Date.Stage, replay = context.Runtime.LoverScriptProcess.Replay,
                    arguments = context.Arguments.ToArray(), result = result.ReturnValue, suspended = result.IsSuspended });
            };
        }

        private static void CompleteAdvancedArchiveReplay(LovePlusPersistentSession live)
        {
            if (!advancedArchiveReplay) return;
            AssertAdvancedArchiveReplayRecords(live);
            //The recognized f002 archive takes the original p900 replay
            //branch to38 and calls its recorded events via1026. It does not
            //re-run live stage14 to generate/acquire the lunchbox again.
            Require(archiveReplayCancelled && archiveReplayFinished && archiveReplayReloaded &&
                advancedArchiveObservedCommands > 0 && archiveReplayRecorded > 0 &&
                archiveReplayPlaying.Date.GetArchiveFlag(5) == 1 && archiveReplayStages.Contains(38) &&
                archiveReplayPlaying.CompletedStages > 0 && archiveReplayPlaying.AtReturnBoundary,
                "Advanced Date archive did not complete cancellation, re-entry, original recorded events and reload.");
            advancedArchiveCompleted = true;
        }
    }
}
