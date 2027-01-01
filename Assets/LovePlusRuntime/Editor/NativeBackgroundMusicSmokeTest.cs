using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeBackgroundMusicSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunRegressionsFromCommandLine()
        {
            RunModeDispatchFromCommandLine();
            RunFromCommandLine(); RunSinkFromCommandLine();
            NativeAudioVolumeSmokeTest.RunRegressionsFromCommandLine();
            LovePlusDemoEditorBridge.Invoke("LovePlus.Demo.Editor.LovePlusMyroomAudioSmokeTest", "RunFromCommandLine");
            Debug.Log("LOVEPLUS_NATIVE_BGM_REGRESSIONS_OK");
        }

        public static void RunModeDispatchFromCommandLine()
        {
            CheckModeDispatch(null);
            Debug.Log("LOVEPLUS_NATIVE_BGM_MODE_DISPATCH_OK retail22 arity, no wait/state/RNG/fallback");
        }

        private static void CheckModeDispatch(UnityScenarioAudioSink sink)
        {
            var fixture = JObject.Parse(File.ReadAllText("tools/data/audio_mode_dispatch_native.json"));
            foreach (var row in fixture["rows"].Where(row => !(bool)row["process"]))
            {
                var arguments = row["arguments"].Values<uint>().ToArray();
                var state = new ScenarioGameState();
                state.WriteNativeValue(unchecked(0xA5000000u + 22u * 65537u), 99);
                var registry = LovePlusNativeCommands.CreateDefault(null, audio: sink);
                string before = null, after = null;
                registry.Register(65534, context =>
                {
                    before = Newtonsoft.Json.JsonConvert.SerializeObject(context.GameState.CaptureSnapshot());
                    return ScenarioCommandResult.Completed();
                });
                registry.Register(65535, context =>
                {
                    after = Newtonsoft.Json.JsonConvert.SerializeObject(context.GameState.CaptureSnapshot());
                    return ScenarioCommandResult.Completed();
                });
                var runtime = new ScenarioRuntime(state, registry);
                var seen = 0;
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id != 22) return;
                    seen++;
                    Need(result.Ticket == null && result.ReturnValue == (uint)row["result"] &&
                        context.CompatibilityFallback == null, "Retail22 changed arity, waited or used a fallback.");
                };
                Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(
                    LoverDateScriptSmokeTest.Call(65534), LoverDateScriptSmokeTest.Call(22, arguments),
                    LoverDateScriptSmokeTest.Call(65535))) == ScenarioRuntimeStatus.Completed,
                    "Retail22 dispatch failed: " + runtime.Error);
                Need(seen == 1 && before != null && before == after && runtime.RegisteredAsyncCommands.Count == 0,
                    "Retail22 mutated state/RNG or registered an asynchronous task.");
            }
        }

        public static void RunSinkFromCommandLine()
        {
            var root = new GameObject("Native BGM actual bindings QA");
            try
            {
                var template = root.AddComponent<AudioSource>(); template.playOnAwake = false;
                var sink = root.AddComponent<UnityScenarioAudioSink>(); sink.Initialize(NativeAudioVolumeSmokeTest.Document(), template);
                var state = new ScenarioGameState(); var legacyKey = unchecked(0xA5000000u + 1066u * 65537u);
                state.WriteNativeValue(legacyKey, 99);
                var runtime = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null, audio: sink));
                uint Query(params uint[] args)
                {
                    Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1066, args))) == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
                    return ((Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(runtime))[0];
                }
                void Call(int native, params uint[] args) => NativeAudioVolumeSmokeTest.Call(runtime, native, args);
                Need(Query(11, 19) == 0, "BGM query fabricated an owner from persisted native state.");
                Call(9); Call(15, 64); Need(Query() == 0, "Idle BGM volume was changed without a current handle.");
                Call(9, 0x010001ee); var first = NativeAudioVolumeSmokeTest.Groups(sink).Single();
                Need(Query() == 127, "Actual start did not produce original volume127.");
                Call(15, 11, 500, 64);
                Need(Query() == 64 && NativeAudioVolumeSmokeTest.Volume(first) == 64 * .007874016f && !sink.IsFading,
                    "Actual native15/query stack ABI or volume wait differs.");
                CheckModeDispatch(sink);
                Need(NativeAudioVolumeSmokeTest.Groups(sink).Length == 1 &&
                    ReferenceEquals(first, NativeAudioVolumeSmokeTest.Groups(sink).Single()) && Query() == 64 &&
                    NativeAudioVolumeSmokeTest.Volume(first) == 64 * .007874016f && !sink.IsFading,
                    "Retail22 changed an active BGM handle, target, gain or fade.");
                Call(9, 999, 0x010001ee);
                Need(NativeAudioVolumeSmokeTest.Groups(sink).Length == 1 && Query() == 64, "Same-song keep reset the handle or volume.");
                var entry = sink.Document.entries.Single(e => e.selector == 0x010001ee);
                var oldStatus = entry.playback_status; var oldLayers = entry.layers; var oldVariants = entry.variants;
                entry.playback_status = "bounded_random_variants"; entry.layers = Array.Empty<LovePlusAudioLayerData>();
                entry.variants = Enumerable.Range(0, 4).Select(i => new LovePlusAudioVariantData { layers = oldLayers }).ToArray();
                var random = UnityEngine.Random.state;
                Call(9, 999, 0x010001ee);
                Need(UnityEngine.Random.state.Equals(random), "Same-song keep consumed a new portable random variant.");
                entry.playback_status = oldStatus; entry.layers = oldLayers; entry.variants = oldVariants;
                // Keep both handles active in distinct original SoundPlayers.
                const uint generalSelector = 0x01000354;
                Call(10, generalSelector);
                var general = NativeAudioVolumeSmokeTest.Groups(sink).Single(g => NativeAudioVolumeSmokeTest.Selector(g) == generalSelector);
                Call(15, 127); sink.BackgroundMusic.VoiceStarted();
                Need(NativeAudioVolumeSmokeTest.Volume(first) == .75f && NativeAudioVolumeSmokeTest.Volume(general) == 1 && Query() == 127,
                    "Ducking changed the queried target or a general sound handle.");
                Call(15, 64);
                Need(unchecked((uint)BitConverter.SingleToInt32Bits(NativeAudioVolumeSmokeTest.Volume(first))) == 1052869382 && Query() == 64,
                    "Volume during ducking did not preserve the original product.");
                sink.BackgroundMusic.ObserveVoiceActivity(false);
                Call(16, 0x010001ee);
                Need(NativeAudioVolumeSmokeTest.Volume(first) == 0 && Query() == 64, "Named gain wrote the independent BGM target.");
                Call(9, 0x010001f5);
                Need(Query() == 127 && (bool)first.GetType().GetField("Stopped").GetValue(first), "Replacement did not produce a fresh BGM target/retire old handle.");
                Call(12); Need(Query() == 0 && !sink.BackgroundMusic.HasHandle, "Original stop did not clear current BGM state immediately.");
                Call(9, 0x010001ee); Call(15, 64);
                var current = NativeAudioVolumeSmokeTest.Groups(sink).Last(g => !(bool)g.GetType().GetField("Stopped").GetValue(g) &&
                    NativeAudioVolumeSmokeTest.Selector(g) == 0x010001ee);
                current.GetType().GetField("PendingLoads").SetValue(current, 0);
                current.GetType().GetField("ScheduledEndDsp").SetValue(current, -1d);
                typeof(UnityScenarioAudioSink).GetMethod("Update", Private).Invoke(sink, null);
                Need(!sink.BackgroundMusic.HasHandle && Query() == 64, "Natural end incorrectly behaved like explicit stop.");
                Call(15, 127); Call(12, 700); Need(Query() == 64, "Idle setters/stop changed the retained target after natural end.");
                Need(state.ReadNativeValue(legacyKey) == 99, "Live audio state overwrote old saved values.");
                var absent = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
                absent.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(1066)));
                Need(((Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(absent))[0] == 0,
                    "Absent audio returned an invented saved BGM volume.");
                sink.BackgroundMusic.DuckEnabled = false;
                sink.BackgroundMusic.DuckPercent = 128;
                sink.ResetAtPortableBoundary();
                Need(Query() == 0 && !sink.BackgroundMusic.DuckEnabled && sink.BackgroundMusic.DuckPercent == 128,
                    "Scene retirement did not separate playback state from sound work configuration.");
                sink.Initialize(sink.Document, template);
                Need(Query() == 0 && sink.BackgroundMusic.DuckEnabled && sink.BackgroundMusic.DuckPercent == 75,
                    "New sound work did not restore original duck configuration defaults.");
                VerifyGirlAndSpotMusic(sink, runtime);
                Debug.Log("LOVEPLUS_NATIVE_BGM_SINK_OK actual9/12/15/1066, keep, general-handle isolation, query/duck/instance separation, natural-end versus stop, old saved key and absent owner");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyGirlAndSpotMusic(UnityScenarioAudioSink sink, ScenarioRuntime runtime)
        {
            int? relationship = 2;
            sink.ConfigureGirlBgmRelationshipProvider(girl => girl == 0 ? relationship : null);
            void Call(int native, params uint[] arguments) => NativeAudioVolumeSmokeTest.Call(runtime, native, arguments);
            object CheckStart(uint selector)
            {
                var group = NativeAudioVolumeSmokeTest.Groups(sink).Last(g => NativeAudioVolumeSmokeTest.Selector(g) == selector);
                Need((short)group.GetType().GetField("NativeFadeInFrames").GetValue(group) == 0,
                    "Fixed theme or spot start inherited a script argument as a fade.");
                return group;
            }

            Call(23, 8000, 0);
            var first = CheckStart(0x010001f1);
            Call(15, 64);
            Call(23, 9000, 0);
            Need(ReferenceEquals(first, CheckStart(0x010001f1)) && sink.CurrentBackgroundMusicVolume == 64,
                "Same relationship theme did not retain its current handle and gain.");
            relationship = 3;
            Call(23, 9000, 0);
            CheckStart(0x010001f3);
            Call(23, 9000, 1);
            CheckStart(0x010001f5);

            sink.ConfigureSpotBgmContextProvider(() => new LovePlusSpotBgmContext(
                10055, new DateTime(2026, 7, 18, 12, 0, 0), 0, new LovePlusSpotScheduleContext(999, 3)));
            Call(24, 9000, 7);
            var spot = CheckStart(0x0100022b);
            CheckStart(0x010003df);
            Call(23);
            Call(23, uint.MaxValue);
            Need(ReferenceEquals(spot, CheckStart(0x0100022b)) && sink.UseSpotBgm,
                "An empty or invalid theme command changed current spot playback.");
            Debug.Log("LOVEPLUS_NATIVE_GIRL_SPOT_BGM_OK");
        }

        private sealed class Driver
        {
            public long Next;
            public bool Open = true;
            public readonly HashSet<long> Live = new HashSet<long>();
            public readonly JArray Events = new JArray();
            public readonly LovePlusNativeBackgroundMusic Bgm = new LovePlusNativeBackgroundMusic();
        }
        private sealed class BgmPlayback : ILovePlusNativeSoundEffectPlayback
        {
            private readonly Driver driver; private readonly uint selector;
            public BgmPlayback(Driver driver, uint selector) { this.driver = driver; this.selector = selector; }
            public long Start(short frames)
            {
                if (!driver.Open) return -1;
                var handle = ++driver.Next; driver.Live.Add(handle);
                driver.Events.Add(new JObject { ["kind"] = "bgm-start", ["selector"] = selector, ["frames"] = frames, ["handle"] = handle }); return handle;
            }
            public bool IsPlaying(long handle) => driver.Live.Contains(handle);
            public void Stop(long handle, short frames) => driver.Events.Add(new JObject { ["kind"] = "stop", ["handle"] = handle, ["frames"] = frames });
            public void SetVolume(long handle, float gain, short frames) => Volume(driver, handle, gain, frames);
        }
        private sealed class VoicePlayback : ILovePlusNativeVoicePlayback
        {
            private readonly Driver driver; private readonly uint selector;
            public VoicePlayback(Driver driver, uint selector) { this.driver = driver; this.selector = selector; }
            public bool IsReady => true;
            public bool Acquire() { driver.Events.Add(new JObject { ["kind"] = "acquire", ["selector"] = selector }); return true; }
            public void Release() => driver.Events.Add(new JObject { ["kind"] = "release", ["selector"] = selector });
            public long Start()
            {
                var handle = ++driver.Next; driver.Live.Add(handle);
                driver.Events.Add(new JObject { ["kind"] = "start", ["selector"] = selector, ["handle"] = handle }); return handle;
            }
            public bool IsPlaying(long handle) => driver.Live.Contains(handle);
            public void SetVolume(long handle, float gain, short frames) => Volume(driver, handle, gain, frames);
            public void Stop(long handle) => driver.Events.Add(new JObject { ["kind"] = "stop", ["handle"] = handle, ["frames"] = 0 });
            public void Started(uint id, short tag)
            {
                driver.Bgm.VoiceStarted();
                driver.Events.Add(new JObject { ["kind"] = "started", ["selector"] = id, ["tag"] = tag });
            }
            public void Finished(uint id, short tag) => driver.Events.Add(new JObject { ["kind"] = "finished", ["selector"] = id, ["tag"] = tag });
        }
        private static void Volume(Driver driver, long handle, float gain, short frames) => driver.Events.Add(new JObject
        { ["kind"] = "volume", ["handle"] = handle, ["frames"] = frames, ["bits"] = unchecked((uint)BitConverter.SingleToInt32Bits(gain)) });

        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/bgm_native.json")); var count = 0;
            foreach (var scenario in data["scenarios"])
            {
                var driver = new Driver(); var bgm = driver.Bgm; var voices = new LovePlusNativeVoiceQueue(); long now = 1000;
                foreach (var row in scenario["frames"])
                {
                    driver.Events.Clear(); var action = row["action"]; now = (long?)action["now"] ?? now;
                    driver.Open = (bool?)action["open"] ?? driver.Open;
                    bgm.DuckEnabled = (bool?)action["enabled"] ?? bgm.DuckEnabled;
                    bgm.DuckPercent = (byte?)action["percent"] ?? bgm.DuckPercent;
                    long? result = null;
                    void Start(uint id, uint fade, bool keep, int volume, bool restart)
                    { result = bgm.Start(id, fade, keep, volume, restart, id == uint.MaxValue ? null : () => new BgmPlayback(driver, id)); }
                    switch ((string)action["op"])
                    {
                        case "native":
                            var args = action["arguments"].Values<uint>().ToArray();
                            uint Arg(int top, uint fallback = 0) => args.Length > top ? args[args.Length - top - 1] : fallback;
                            switch ((int)action["native"])
                            {
                                case 9: if (args.Length > 0) Start(Arg(0), Arg(1), true, 127, false); break;
                                case 12: bgm.Stop(Arg(0, 500)); break;
                                case 15: bgm.SetVolume(unchecked((int)Arg(0)), Arg(1)); break;
                                case 1066: break;
                                case 8:
                                    if (args.Length > 0) voices.Enqueue(Arg(0), Arg(1), unchecked((sbyte)Arg(2, 127)), unchecked((short)Arg(3)), true, now, new VoicePlayback(driver, Arg(0)));
                                    break;
                                default: throw new NotSupportedException(action.ToString());
                            }
                            result = (int)action["native"] == 1066 ? bgm.Volume : args.Length;
                            break;
                        case "start":
                            Start((uint)action["selector"], (uint?)action["fade"] ?? 0, (bool?)action["keep"] ?? true, (int?)action["volume"] ?? 127, (bool?)action["restart"] ?? false); break;
                        case "tick":
                            foreach (var handle in action["end"]?.Values<long>() ?? Enumerable.Empty<long>()) driver.Live.Remove(handle);
                            voices.Tick(now); bgm.ObserveVoiceActivity(voices.LastUpdateHadActiveVoice); bgm.TickPlayback(); break;
                        case "voice-stop": voices.StopAll((uint?)action["fade"] ?? 0, now); break;
                        default: throw new NotSupportedException(action.ToString());
                    }
                    var context = scenario["name"] + "/" + count + " " + action;
                    var expected = row["state"];
                    Need(result == (long?)row["result"] && bgm.Volume == (uint)row["query"], "BGM result/query differs: " + context);
                    Need(bgm.Selector == (uint)expected["selector"] && bgm.Handle == (long)expected["handle"] && bgm.Volume == (byte)expected["volume"] &&
                        bgm.Ducked == (bool)expected["ducked"] && bgm.DuckEnabled == (bool)expected["enabled"] && bgm.DuckPercent == (byte)expected["percent"] &&
                        bgm.AutoRestart == (bool)expected["restart"], "BGM header differs: " + context);
                    Need(JToken.DeepEquals(driver.Events, row["events"]), "BGM events/float bits differ: " + context + " actual=" + driver.Events + " expected=" + row["events"]);
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_BGM_MODEL_OK scenarios=" + data["scenarios"].Count() + " steps=" + count);
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
