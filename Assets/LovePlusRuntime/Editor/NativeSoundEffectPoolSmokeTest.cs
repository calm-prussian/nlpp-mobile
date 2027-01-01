using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeSoundEffectPoolSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            RunSinkFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusRegisteredAllWaitSmokeTest", "RunRegressionsFromCommandLine");
            Debug.Log("LOVEPLUS_NATIVE_SE_REGRESSIONS_OK");
        }

        public static void RunSinkFromCommandLine()
        {
            var root = new GameObject("Native general sound sink QA");
            try
            {
                var sink = root.AddComponent<UnityScenarioAudioSink>();
                var document = LovePlusAudioDocument.FromJson(LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_audio_v1").text);
                sink.Initialize(document, null);
                var commands = LovePlusNativeCommands.CreateDefault(null, audio: sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                var groups = (System.Collections.IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(sink);
                int CountGroups() => groups.Values.Cast<System.Collections.IList>().Sum(values => values.Count);
                uint Result(int offset) => ((Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(runtime))[offset];
                void Call(int native, params uint[] args)
                {
                    Require(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, args))) !=
                        ScenarioRuntimeStatus.Faulted, "Actual audio native failed: " + runtime.Error);
                    if (native == 18)
                        Require(runtime.Status == ScenarioRuntimeStatus.Completed && runtime.PendingTicket == null,
                            "sdFootStepsStart unexpectedly suspended the actual VM.");
                    if (runtime.Status == ScenarioRuntimeStatus.Suspended)
                    {
                        Require(sink.IsComplete(runtime.PendingTicket), "Expected an idle actual audio wait.");
                        runtime.Resume(runtime.PendingTicket, 999);
                    }
                    Require(Result(0) == args.Length, "Actual audio native changed statement arity: " + native);
                }
                var footstepStarts = 0;
                sink.FootstepsChanged += (active, _) => { if (active) footstepStarts++; };
                Call(18);
                Require(!sink.FootstepsActive && sink.ActiveFootstepSelector == null && footstepStarts == 0 &&
                    sink.SoundEffectPool.Slots.All(slot => slot.State == 0) && CountGroups() == 0,
                    "Zero-argument sdFootStepsStart produced a footstep or output on an idle actual owner.");
                foreach (var sample in new[]
                {
                    (Option: 0x100u, Selector: 0x01000357u),
                    (Option: 0x101u, Selector: 0x01000355u),
                    (Option: 0x102u, Selector: 0x01000356u),
                })
                {
                    Call(18, sample.Option);
                    Require(sink.FootstepsActive && sink.ActiveFootstepSelector == sample.Selector &&
                        sink.SoundEffectPool.Slots.Count(slot => slot.State == 3 && slot.Selector == sample.Selector) == 1 &&
                        sink.SoundEffectPool.Slots.Count(slot => slot.State == 3) == 1,
                        "sdFootStepsStart did not use the final option's low byte on its actual sound owner.");
                }
                var footstepHandle = sink.SoundEffectPool.Slots.Single(slot => slot.State == 3).Handle;
                var footstepGroupCount = CountGroups();
                Call(18);
                Require(sink.FootstepsActive && sink.ActiveFootstepSelector == 0x01000356u && footstepStarts == 3 &&
                    sink.SoundEffectPool.Slots.Single(slot => slot.State == 3).Handle == footstepHandle &&
                    CountGroups() == footstepGroupCount,
                    "Zero-argument sdFootStepsStart replaced an existing actual footstep owner.");
                Call(18, 17, 0x101);
                Require(sink.ActiveFootstepSelector == 0x01000355u && footstepStarts == 4 &&
                    sink.SoundEffectPool.Slots.Single(slot => slot.State == 3).Selector == 0x01000355u,
                    "Two-argument sdFootStepsStart changed its final-option selection.");
                sink.ResetAtPortableBoundary();
                sink.Initialize(document, null);
                foreach (var id in new[] { 10, 11, 13, 14, 19, 20, 21 }) Call(id);
                foreach (var id in new[] { 20, 21 }) Call(id, 17, 19, 23);
                var liveWait = sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect);
                Call(10, 100, 0x01000354);
                Require(sink.SoundEffectPool.IsBusy && !sink.IsComplete(liveWait), "A wait snapshot ignored a sound produced after ticket creation.");
                var group = ((System.Collections.IList)((System.Collections.IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private).GetValue(sink))[ScenarioAudioBus.SoundEffect])[0];
                Require((short)group.GetType().GetField("NativeFadeInFrames").GetValue(group) == 6,
                    "Original fade parameter did not reach the actual output request.");
                Call(13, 0x01000354);
                Require(!sink.IsComplete(liveWait), "A stop request freed state1 before the original manager update.");
                typeof(UnityScenarioAudioSink).GetMethod("Update", Private).Invoke(sink, null);
                Require(sink.IsComplete(liveWait) && !sink.IsComplete(liveWait), "Actual manager update failed to release/consume the live wait once.");
                runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(10, 6000, 100, 0x01000354),
                    LoverDateScriptSmokeTest.Call(21, 17, 19)));
                var delayedTicket = runtime.PendingTicket;
                Require(delayedTicket != null && sink.SoundEffectPool.Slots[0].State == 4 &&
                    !sink.IsComplete(delayedTicket), "Actual native10->21 did not retain its delayed output.");
                runtime.ReportExternalFailure(new OperationCanceledException("Retired isolated audio owner"));
                sink.ResetAtPortableBoundary();
                Require(!sink.SoundEffectPool.IsBusy && !sink.IsComplete(delayedTicket), "Retirement retained an audio wait/delayed request.");
                Call(11, 100, 0x01000354); Call(11, 900, 0x01000354); Call(18, 0);
                Require(sink.SoundEffectPool.Slots.Count(slot => slot.State == 2) == 1 && sink.SoundEffectPool.Slots.Count(slot => slot.State == 3) == 1,
                    "Actual environment/footstep producers did not share the native bank.");
                Require(sink.IsComplete(sink.CreateWaitTicket(ScenarioAudioWaitKind.SoundEffect)), "Nonblocking environment/footstep states entered sdWaitSe.");
                for (var index = 0; index < 14; index++) Call(10, 0x01000354);
                var count = CountGroups();
                Call(10, 6000, 100, 0x01000354);
                Require(sink.SoundEffectPool.Slots.All(slot => slot.State != 0) && CountGroups() == count + 1,
                    "Full native bank suppressed immediate untracked output or stole a slot.");
                sink.ResetAtPortableBoundary();
                sink.Initialize(document, null);
                Call(10, 0x010001ee); // BGM_004 via a general native handle.
                Require(((System.Collections.IList)groups[ScenarioAudioBus.BackgroundMusic]).Count == 0 && sink.SoundEffectPool.IsBusy,
                    "Archive category replaced the native general handle with exclusive BGM ownership.");
                sink.ResetAtPortableBoundary();
                Debug.Log("LOVEPLUS_NATIVE_SE_SINK_OK default handlers/real sink: arity, footstep zero-argument guard/low byte, live waits, delay/cancel, shared bank/overflow and BGM-category general handles");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private sealed class Driver
        {
            public long Next;
            public readonly HashSet<long> Live = new HashSet<long>();
            public readonly JArray Events = new JArray();
        }
        private sealed class Playback : ILovePlusNativeSoundEffectPlayback
        {
            private readonly Driver driver;
            private readonly uint selector;
            public Playback(Driver driver, uint selector) { this.driver = driver; this.selector = selector; }
            public long Start(short frames)
            {
                var handle = ++driver.Next; driver.Live.Add(handle);
                driver.Events.Add(new JObject { ["kind"] = "start", ["selector"] = selector, ["frames"] = frames, ["handle"] = handle });
                return handle;
            }
            public bool IsPlaying(long handle) => driver.Live.Contains(handle);
            public void Stop(long handle, short frames) => driver.Events.Add(new JObject { ["kind"] = "stop", ["handle"] = handle, ["frames"] = frames });
            public void SetVolume(long handle, float gain, short frames) => driver.Events.Add(new JObject
            { ["kind"] = "volume", ["handle"] = handle, ["frames"] = frames, ["bits"] = unchecked((uint)BitConverter.SingleToInt32Bits(gain)) });
        }
        private sealed class RetiringPlayback : ILovePlusNativeSoundEffectPlayback
        {
            public Action OnStart;
            public long Start(short frames) { OnStart(); return 999; }
            public bool IsPlaying(long handle) => false;
            public void Stop(long handle, short frames) { }
            public void SetVolume(long handle, float gain, short frames) { }
        }
        private static void CheckRetiredStart()
        {
            for (var mode = 0; mode < 3; mode++)
            {
                var pool = new LovePlusNativeSoundEffectPool(); var driver = new Driver();
                var retired = new RetiringPlayback { OnStart = () =>
                {
                    pool.Reset(); pool.Play(200, 0, 0, 1000, new Playback(driver, 200));
                } };
                if (mode == 0) pool.Play(100, 0, 0, 1000, retired);
                else if (mode == 1) { pool.Play(100, 0, 10, 990, retired); pool.Tick(1000); }
                else pool.PlayEnvironment(100, 0, 1000, retired);
                Require(pool.Slots[0].State == 1 && pool.Slots[0].Selector == 200 && pool.Slots[0].Handle == 1 &&
                    pool.Slots[0].DeadlineMilliseconds == 1000,
                    "A retired output-start callback overwrote its replacement sound owner.");
            }
        }
        public static void RunFromCommandLine()
        {
            CheckRetiredStart();
            var data = JObject.Parse(File.ReadAllText("tools/data/sound_effect_pool_native.json"));
            var count = 0;
            foreach (var scenario in data["scenarios"])
            {
                var pool = new LovePlusNativeSoundEffectPool(); var driver = new Driver(); long now = 1000;
                foreach (var row in scenario["frames"])
                {
                    driver.Events.Clear();
                    var action = row["action"]; now = (long?)action["now"] ?? now;
                    if ((string)action["op"] == "tick")
                    {
                        if ((bool?)action["end_all"] == true) driver.Live.Clear();
                        pool.Tick(now);
                    }
                    else
                    {
                        var args = action["arguments"].Values<uint>().ToArray();
                        uint Arg(int top, uint fallback = 0) => args.Length > top ? args[args.Length - top - 1] : fallback;
                        var selector = Arg(0);
                        var playback = selector == uint.MaxValue ? null : new Playback(driver, selector);
                        switch ((int)action["native"])
                        {
                            case 10: if (args.Length > 0) pool.Play(selector, Arg(1), Arg(2), now, playback); break;
                            case 11: if (args.Length > 0) pool.PlayEnvironment(selector, Arg(1), now, playback); break;
                            case 13: if (args.Length > 0 && playback != null) pool.Stop(selector, Arg(1, 500)); break;
                            case 14: pool.StopEnvironment(Arg(0, 500)); break;
                            case 18:
                                selector = LovePlusNativeSoundEffectPool.FootstepSelector(Arg(0));
                                pool.PlayFootsteps(Arg(0), now, selector == uint.MaxValue ? null : new Playback(driver, selector)); break;
                            case 19: pool.StopFootsteps(Arg(0)); break;
                            case 20: case 21: break; // Original queries do not mutate this pool.
                            default: throw new NotSupportedException(action.ToString());
                        }
                    }
                    var context = scenario["name"] + "/" + count + ": " + action;
                    Require(pool.IsBusy == (bool)row["busy"], "Native SE wait mismatch " + context);
                    Require(JToken.DeepEquals(driver.Events, row["events"]), "Native SE driver events differ " + context + " actual=" + driver.Events + " expected=" + row["events"]);
                    for (var index = 0; index < 16; index++)
                    {
                        var slot = pool.Slots[index]; var expected = row["slots"][index];
                        Require(slot.Selector == (uint)expected["selector"] && slot.State == (byte)expected["state"] &&
                            slot.FadeFrames == (short)expected["frames"] && slot.Handle == (long)expected["handle"] &&
                            slot.DeadlineMilliseconds == (long)expected["deadline"], "Native SE slot mismatch " + context + " slot=" + index);
                    }
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_SE_POOL_OK scenarios=" + data["scenarios"].Count() + " frames=" + count + " original constructor/producer/update/stop/wait and output callbacks");
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
