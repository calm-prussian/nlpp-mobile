using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeLipSyncSmokeTest
    {
        private sealed class Fixture
        {
            public uint voice;
            public int duration;
            public int[] codes, times;
            public int[][] mouths;
        }

        public static void RunFromCommandLine()
        {
            VerifyModeCommand();
            VerifyPlaybackEventOrder();
            var fixtures = JsonConvert.DeserializeObject<Fixture[]>(File.ReadAllText("build/native-lip-sync/arm-fixtures.json"));
            foreach (var fixture in fixtures)
            {
                var track = LovePlusNativeLipSyncData.Find(fixture.voice);
                Require(track != null && track.EventCount == fixture.codes.Length && track.DurationMilliseconds == fixture.duration,
                    "Native lip record mismatch: " + fixture.voice);
                for (var index = 0; index < track.EventCount; index++)
                    Require(track.EventTime(index) == fixture.times[index] && track.EventCode(index) == fixture.codes[index],
                        $"Native lip timing mismatch {fixture.voice}/{index}");
                foreach (var group in fixture.mouths.GroupBy(value => value[0]))
                    Require(track.MouthAt(group.Key) == group.Last()[1],
                        $"Native mouth mismatch {fixture.voice} t={group.Key}: {track.MouthAt(group.Key)} != {group.Last()[1]}");
                Require(track.MouthAt(fixture.duration + 100) == 0, "Mouth did not close at original completion");
                Require(track.MouthAt(0) == fixture.mouths.Where(row => row[0] == 0).Last()[1], "Replay/seek retained stale mouth state");
            }
            var aliased = LovePlusNativeLipSyncData.Find(0x10000000);
            Require(aliased.DurationMilliseconds == LovePlusNativeLipSyncData.Find(84867).DurationMilliseconds,
                "Native alternate voice namespace mismatch");
            Require(LovePlusNativeLipSyncData.Find(uint.MaxValue) == null, "Unknown voice gained a guessed lip track");
            Debug.Log("LOVEPLUS_NATIVE_LIP_SYNC_OK: original ARM timing and mouth-state fixtures");
        }

        private static void VerifyPlaybackEventOrder()
        {
            var track = LovePlusNativeLipSyncData.Find(67472); // Nene, Look at me.
            Require(track != null && track.EventTime(6) == 713 && track.EventTime(7) == 713,
                "Original same-deadline mouth fixture is missing.");
            foreach (var time in new[] { 0, 37, 187, 338, 413, 563 }) track.AdvancePlayback(time);
            Require(track.AdvancePlayback(713) == 3, "The first mouth event at 713 ms was skipped.");
            Require(track.AdvancePlayback(713) == 0, "The second event should run on the next update at the same playback position.");
            Require(track.AdvancePlayback(787) == 0 && track.AdvancePlayback(788) == 4,
                "Processing two events at one deadline disturbed the next deadline.");
            Require(track.AdvancePlayback(563) == 1 && track.AdvancePlayback(713) == 3,
                "A backward seek must restore the pose and advance from the new cursor.");
            Require(LovePlusNativeLipSyncData.Find(67472).AdvancePlayback(0) == 3,
                "Replaying the same voice retained its previous event cursor.");
        }

        private static void VerifyModeCommand()
        {
            var host = new GameObject("Native lip mode regression");
            try
            {
                var audio = host.AddComponent<UnityScenarioAudioSink>();
                bool? enabled = null;
                audio.LipSyncChanged += value => enabled = value;
                var registry = LovePlusNativeCommands.CreateDefault(null, audio: audio);
                var game = new ScenarioGameState();
                const uint legacyKey = unchecked(0xa5000000u + 25u * 65537u);
                game.WriteNativeValue(legacyKey, 77);
                var runtime = new ScenarioRuntime(game, registry);
                ScenarioCommandResult Call(int id, params uint[] arguments) =>
                    registry.Execute((NativeCommandContext)Activator.CreateInstance(
                        typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new object[] { runtime, new ScenarioOperation
                        {
                            op = "call_native", function_id = id, argument_count = arguments.Length
                        }, arguments }, null));
                foreach (var mode in new uint?[] { 0, 1, 2, 3, uint.MaxValue, null })
                {
                    enabled = null;
                    var arguments = mode.HasValue ? new uint[] { mode.Value } : Array.Empty<uint>();
                    var previous = runtime.ScriptLipSyncMode;
                    Require(Call(25, arguments).ReturnValue == arguments.Length, "Lip mode lost its original arity.");
                    bool? expected = !mode.HasValue || mode == 0 ? true : mode < 3 ? false : (bool?)null;
                    Require(enabled == expected, $"Original lip mode {mode}: got {enabled}, expected {expected}");
                    Require(runtime.ScriptLipSyncMode == (expected.HasValue ? mode.GetValueOrDefault() : previous),
                        "Lip mode did not retain its actual Process value.");
                }
                Call(25, 9, 2);
                Require(enabled == false && runtime.ScriptLipSyncMode == 2, "Mode must read the last script argument.");
                Require(Call(648, 9, 256).ReturnValue == 2 && enabled == true && runtime.ScriptLipSyncMode == 2,
                    "Actor enable used a byte-truncated argument or rewrote ScriptProcess mode.");
                Require(Call(648).ReturnValue == 0 && enabled == true, "Empty actor-enable call changed the mouth writer.");
                Call(648, 0);
                Require(enabled == false && runtime.ScriptLipSyncMode == 2, "Actor disable changed ScriptProcess mode.");
                foreach (var id in new[] { 34, 33 })
                {
                    enabled = null;
                    Call(id, 1);
                    Require(enabled == (id == 33) && runtime.ScriptLipSyncMode == (id == 33 ? 0u : 1u),
                        "Show/hide did not reset both native lip owners.");
                }
                Call(25, 2);
                Require(new ScenarioRuntime(game, registry).ScriptLipSyncMode == 0 &&
                    game.ReadNativeValue(legacyKey) == 77, "Lip mode leaked into a fresh process or overwrote an old save key.");

                var process = new LovePlusLoverScriptProcessState();
                runtime.LoverScriptProcess = process;
                Call(25, 2);
                Call(648, 1);
                Require(process.LipSyncMode == 2 && enabled == true,
                    "648 changed the actual Process's mode together with the actor.");
                var root = LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                    LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(35, 0));
                Require(runtime.Start(root) == ScenarioRuntimeStatus.Completed && process.LipSyncMode == 0,
                    "A newly admitted root kept the old +28c value on the same Process.");
                runtime = new ScenarioRuntime(game, registry);
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                    { ProcessPresent = false });
                enabled = null;
                Call(25, 2);
                Call(648, 1);
                Require(enabled == null && runtime.ScriptLipSyncMode == 0,
                    "A missing Process changed the actor's mouth writer.");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
