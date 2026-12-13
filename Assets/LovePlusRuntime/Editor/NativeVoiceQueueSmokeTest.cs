using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeVoiceQueueSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine(); RunSinkFromCommandLine();
            NativeSoundEffectPoolSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_VOICE_REGRESSIONS_OK");
        }
        public static void RunSinkFromCommandLine()
        {
            var root = new GameObject("Native voice bindings QA"); var secondary = new GameObject("Shared voice presentation QA");
            var clips = new Dictionary<uint, AudioClip>();
            try
            {
                var template = root.AddComponent<AudioSource>(); template.playOnAwake = false;
                var sink = root.AddComponent<UnityScenarioPresentationSink>(); sink.Initialize(template, null, null, null, null);
                var other = secondary.AddComponent<UnityScenarioPresentationSink>(); other.Initialize(template, null, null, null, null);
                Need(ReferenceEquals(sink.VoicePlayback, other.VoicePlayback), "Presentations with one native source did not share a queue.");
                var alternate = root.AddComponent<AudioSource>(); alternate.playOnAwake = false;
                var alternateOwner = UnityScenarioVoicePlayback.GetOrCreate(alternate);
                Need(!ReferenceEquals(sink.VoicePlayback, alternateOwner) &&
                    UnityScenarioVoicePlayback.Find(template) == sink.VoicePlayback && UnityScenarioVoicePlayback.Find(alternate) == alternateOwner,
                    "Different source templates on one object acquired the wrong queue owner.");
                clips.Add(100, AudioClip.Create("voice_000100", 1600, 1, 16000, false));
                clips.Add(101, AudioClip.Create("voice_000101", 1600, 1, 16000, false));
                sink.VoiceResolver = id => clips.TryGetValue(id, out var clip) ? clip : null;
                other.VoiceResolver = sink.VoiceResolver;
                var audio = root.AddComponent<UnityScenarioAudioSink>(); audio.Initialize(new LovePlusAudioDocument(), template);
                var commands = LovePlusNativeCommands.CreateDefault(sink, audio: audio);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands);
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(8),
                    LoverDateScriptSmokeTest.Call(8, 100), LoverDateScriptSmokeTest.Call(8, 64, 500, 101), LoverDateScriptSmokeTest.Call(20, 17, 19))) ==
                    ScenarioRuntimeStatus.Suspended, "Actual native8 -> native20 chain failed: " + runtime.Error);
                var queue = sink.VoicePlayback.Queue;
                Need(queue.Slots[0].Selector == 100 && queue.Slots[1].Selector == 101 && queue.Slots[1].DelayMilliseconds == 500 &&
                    queue.Slots[1].Volume == 64 && queue.Slots[1].Order == 1 && !audio.IsComplete(runtime.PendingTicket),
                    "Actual voice producer lost append/delay/volume or wait observed just an idle template.");
                Need(sink.ActiveVoiceSource != template && sink.ReferencesVoiceClip(clips[101]), "Actual queued output/source identity is missing.");
                var old = runtime.PendingTicket; runtime.ReportExternalFailure(new OperationCanceledException("Isolated voice owner retired"));
                audio.ResetAtPortableBoundary();
                Need(!queue.IsBusy && !audio.IsComplete(old), "Voice retirement retained records/tickets.");
                SceneVoiceCue Cue(uint id, long timing)
                {
                    var cue = new SceneVoiceCue();
                    typeof(SceneVoiceCue).GetProperty("VoiceId").SetValue(cue, id);
                    typeof(SceneVoiceCue).GetProperty("TimingValue").SetValue(cue, timing);
                    return cue;
                }
                sink.PlayVoiceSequence(new[] { Cue(100, 0), Cue(101, 500) });
                var loader = root.AddComponent<LovePlus.Demo.LovePlusExternalScenarioVoiceLoader>();
                typeof(LovePlus.Demo.LovePlusExternalScenarioVoiceLoader).GetField("presentation", Private).SetValue(loader, sink);
                var cache = (Dictionary<uint, AudioClip>)typeof(LovePlus.Demo.LovePlusExternalScenarioVoiceLoader).GetField("clips", Private).GetValue(loader);
                var fifo = (Queue<uint>)typeof(LovePlus.Demo.LovePlusExternalScenarioVoiceLoader).GetField("packedVoiceCacheOrder", Private).GetValue(loader);
                for (uint id = 100; id < 230; id++)
                {
                    var clip = clips.TryGetValue(id, out var value) ? value : AudioClip.Create("cache_" + id, 16, 1, 16000, false);
                    cache.Add(id, clip); fifo.Enqueue(id);
                }
                typeof(LovePlus.Demo.LovePlusExternalScenarioVoiceLoader).GetMethod("TrimPackedVoiceCache", Private).Invoke(loader, null);
                Need(cache.Count == 128 && cache.ContainsKey(100) && cache.ContainsKey(101) && clips[100] != null && clips[101] != null,
                    "Voice cache evicted an active or queued native resource.");
                sink.RetireVoicePlayback();
                var titleCommands = LovePlusNativeCommands.CreateDefault(other);
                var titleRuntime = new ScenarioRuntime(new ScenarioGameState(), titleCommands);
                titleRuntime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(20, 17, 19, 23)));
                var ticket = titleRuntime.PendingTicket;
                Need(ticket != null && other.IsComplete(ticket) && !other.IsComplete(ticket), "Voice-only host has no single-consumption wait owner.");
                titleRuntime.Resume(ticket, 999);
                var results = (Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(titleRuntime);
                Need(results[0] == 3, "Voice-only wait clobbered original statement arity.");
                Debug.Log("LOVEPLUS_NATIVE_VOICE_SINK_OK actual native8/20, shared presentations, SceneData append, pending wait, cache pinning, retirement and voice-only owner");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(secondary); UnityEngine.Object.DestroyImmediate(root);
                foreach (var clip in clips.Values) if (clip != null) UnityEngine.Object.DestroyImmediate(clip);
            }
        }
        private sealed class Driver
        {
            public bool Ready = true, Acquire = true, Open = true;
            public long Next;
            public readonly HashSet<long> Live = new HashSet<long>();
            public readonly JArray Events = new JArray();
        }
        private sealed class Playback : ILovePlusNativeVoicePlayback
        {
            private readonly Driver driver; private readonly uint selector;
            public Playback(Driver driver, uint selector) { this.driver = driver; this.selector = selector; }
            public bool IsReady => driver.Ready;
            public bool Acquire() { driver.Events.Add(new JObject { ["kind"] = "acquire", ["selector"] = selector }); return driver.Acquire; }
            public void Release() => driver.Events.Add(new JObject { ["kind"] = "release", ["selector"] = selector });
            public long Start()
            {
                if (!driver.Open) return -1;
                var handle = ++driver.Next; driver.Live.Add(handle);
                driver.Events.Add(new JObject { ["kind"] = "start", ["selector"] = selector, ["handle"] = handle }); return handle;
            }
            public bool IsPlaying(long handle) => driver.Live.Contains(handle);
            public void SetVolume(long handle, float gain, short frames) => driver.Events.Add(new JObject
            { ["kind"] = "volume", ["handle"] = handle, ["frames"] = frames, ["bits"] = unchecked((uint)BitConverter.SingleToInt32Bits(gain)) });
            public void Stop(long handle) => driver.Events.Add(new JObject { ["kind"] = "stop", ["handle"] = handle, ["frames"] = 0 });
            public void Started(uint id, short tag) => driver.Events.Add(new JObject { ["kind"] = "started", ["selector"] = id, ["tag"] = tag });
            public void Finished(uint id, short tag) => driver.Events.Add(new JObject { ["kind"] = "finished", ["selector"] = id, ["tag"] = tag });
        }
        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/voice_queue_native.json")); var count = 0;
            foreach (var scenario in data["scenarios"])
            {
                var queue = new LovePlusNativeVoiceQueue(); var driver = new Driver(); long now = 1000;
                foreach (var row in scenario["frames"])
                {
                    driver.Events.Clear(); var action = row["action"]; now = (long?)action["now"] ?? now;
                    driver.Ready = (bool?)action["ready"] ?? driver.Ready; driver.Acquire = (bool?)action["acquire"] ?? driver.Acquire;
                    driver.Open = (bool?)action["open"] ?? driver.Open;
                    queue.StopEnabled = (bool?)action["enabled"] ?? queue.StopEnabled;
                    long? result = null;
                    switch ((string)action["op"])
                    {
                        case "native8":
                            var args = action["arguments"].Values<uint>().ToArray();
                            if (args.Length > 0)
                            {
                                uint Arg(int top, uint fallback) => args.Length > top ? args[args.Length - top - 1] : fallback;
                                var id = LovePlusNativeVoiceQueue.NormalizeVoiceId(Arg(0, 0));
                                queue.Enqueue(id, Arg(1, 0), unchecked((sbyte)Arg(2, 127)), unchecked((short)Arg(3, 0)), true, now, new Playback(driver, id));
                            }
                            result = args.Length; break;
                        case "enqueue":
                            var selector = (uint)action["selector"];
                            result = queue.Enqueue(selector, unchecked((uint)((long?)action["delay"] ?? 0)), (int?)action["volume"] ?? 127,
                                (int?)action["tag"] ?? 0, (bool?)action["append"] ?? true, now, new Playback(driver, selector)); break;
                        case "tick":
                            if ((bool?)action["end_all"] == true) driver.Live.Clear();
                            foreach (var id in action["end"]?.Values<long>() ?? Enumerable.Empty<long>()) driver.Live.Remove(id);
                            queue.Tick(now); break;
                        case "stop": queue.StopAll(unchecked((uint)((long?)action["fade"] ?? 0)), now); break;
                        default: throw new NotSupportedException(action.ToString());
                    }
                    var context = scenario["name"] + "/" + count + " " + action;
                    Need(result == (long?)row["result"] && queue.IsBusy == (bool)row["busy"], "Voice result/wait differs: " + context);
                    Need(JToken.DeepEquals(driver.Events, row["events"]), "Voice callbacks differ: " + context + " actual=" + driver.Events + " expected=" + row["events"]);
                    for (var index = 0; index < 16; index++)
                    {
                        var slot = queue.Slots[index]; var expected = row["slots"][index];
                        Need(slot.Tag == (short)expected["tag"] && slot.Order == (ushort)expected["order"] && slot.Volume == (byte)expected["volume"] &&
                            slot.Selector == (uint)expected["selector"] && slot.Handle == (long)expected["handle"] && slot.EnqueuedMilliseconds == (long)expected["enqueued"] &&
                            slot.DelayMilliseconds == (long)expected["delay"] && slot.StopAtMilliseconds == (long)expected["stop_at"], "Voice slot differs: " + context + " slot=" + index);
                    }
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_VOICE_QUEUE_OK scenarios=" + data["scenarios"].Count() + " steps=" + count + " original slots/callbacks/volume bits");
        }
        private static void Need(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
