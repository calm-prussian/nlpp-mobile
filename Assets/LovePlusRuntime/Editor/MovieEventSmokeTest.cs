using System;
using System.Collections.Generic;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class MovieEventSmokeTest
    {
        public static void RunNativeParityFromCommandLine()
        {
            try
            {
                var fixture = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                    "..", "build", "friend-movie-event-cases.json")));
                Require((string)fixture["code_sha256"] == LovePlusMovieEventTable.CodeSha256, "fixture hash");
                var state = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(state);
                var sink = new RecordingSink();
                var globals = new LovePlusScriptGlobalInputs();
                var registry = LovePlusNativeCommands.CreateDefault(null, audio: sink, eventBackgroundSprite: sink,
                    scriptGlobals: globals);
                var registryWithoutImage = LovePlusNativeCommands.CreateDefault(null, audio: sink, scriptGlobals: globals);
                var count = 0;
                foreach (var row in (JArray)fixture["cases"])
                {
                    var runtime = new ScenarioRuntime(new ScenarioGameState(),
                        ((bool?)row["event_bg_present"] ?? true) ? registry : registryWithoutImage);
                    var processPresent = (bool?)row["process_present"] ?? true;
                    var datePresent = (bool?)row["date_present"] ?? false;
                    var replay = (byte)row["mode"];
                    var hasMap = (bool)row["bound"];
                    if (processPresent) runtime.LoverScriptProcess = new LovePlusLoverScriptProcessState(replay);
                    LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, (int)row["background"],
                        (int?)row["background_override"] ?? -1);
                    LovePlusFriendSpotVisitCommands.Bind(runtime, new LovePlusFriendSpotVisitCommands.Inputs
                    {
                        ProcessPresent = processPresent, Replay = replay, MapPresent = hasMap, Map = hasMap ? state : null,
                        C0Present = (bool?)row["process_map_present"] ?? true,
                        Background = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                        DatePresent = () => !datePresent, // Verify the actual global observation wins.
                        Extra = () => ((int?)row["extra"] ?? 0) != 0
                    });
                    sink.Events.Clear();
                    sink.Image = new LovePlusEventBackgroundLifecycle((int?)row["image_state"] ?? 0);
                    using (datePresent ? globals.ObserveDateCreated(runtime) : null)
                        StoryModeSpotVisitSmokeTest.Execute(runtime, (int?)row["command"] ?? 73, (JArray)row["arguments"]);
                    Require(runtime.ReturnValue == (uint)row["result"], "movie ABI " + count);
                    Require(sink.Image.Phase == (int)row["phase"], "event background phase " + count);
                    Require(JToken.DeepEquals(sink.Events, row["events"]), "movie events case " + count +
                        " expected=" + row["events"] + " actual=" + sink.Events);
                    for (var group = 0; group < 7; group++)
                    {
                        var bytes = new byte[LovePlusFriendSpotCountTable.NativeSaveStride];
                        LovePlusFriendSpotCounts.WriteNativePayload(state, (uint)group, bytes);
                        Require(bytes.Take(LovePlusFriendSpotCountTable.PayloadSize).SequenceEqual(
                            ((JArray)row["counts"][group]).Select(x => (byte)x)), "movie counts " + count + "/" + group);
                    }
                    for (var i = 0; i < 112; i++)
                        Require(LovePlusFriendSpotHistory.ReadRecord(state, i) ==
                            ((uint)row["bits"][3*i] | (uint)row["bits"][3*i+1] << 8 | (uint)row["bits"][3*i+2] << 16),
                            "movie does not write experience " + count);
                    if (++count % 37 == 0)
                        state = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                            LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, count)))).ScenarioState;
                }
                EventBackgroundSpriteSmokeTest.RunFromCommandLine();
                TestUnityAudioAndImages();
                Debug.Log("LOVEPLUS_MOVIE_EVENT_NATIVE_PARITY_OK cases=" + count);
                EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }

        private static void TestUnityAudioAndImages()
        {
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_audio_v1");
            Require(asset != null, "staged audio catalog");
            var doc = LovePlusAudioDocument.FromJson(asset.text);
            // Keep real selectors/status/family; suppress file I/O only. These
            // tests inspect actual production playback owners, not recorded calls.
            foreach (var entry in doc.entries) entry.layers = Array.Empty<LovePlusAudioLayerData>();
            var host = new GameObject("Native movie audio test");
            var canvas = new GameObject("Native movie image test", typeof(RectTransform));
            try
            {
                var audio = host.AddComponent<UnityScenarioAudioSink>();
                audio.Initialize(doc, null);
                var groups = (IDictionary)typeof(UnityScenarioAudioSink).GetField("groups",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(audio);
                var bgm = (IList)groups[ScenarioAudioBus.BackgroundMusic];
                var independent = (IList)groups[ScenarioAudioBus.SoundEffect];
                var music = LovePlusMovieEventTable.Rows[0, 4];
                audio.PlayEventMusic(music, false, LovePlusMovieEventTable.StopMilliseconds);
                Require(bgm.Count == 1, "ordinary movie creates BGM owner");
                var first = bgm[0];
                audio.PlayEventMusic(music, false, LovePlusMovieEventTable.StopMilliseconds);
                Require(bgm.Count == 1 && ReferenceEquals(first, bgm[0]), "same BGM is not restarted");
                ((IList)first.GetType().GetField("Sources").GetValue(first)).Add(host.AddComponent<AudioSource>());
                audio.PlayEventMusic(LovePlusMovieEventTable.Rows[1, 4], false, LovePlusMovieEventTable.StopMilliseconds);
                Require(bgm.Count == 2 && (bool)first.GetType().GetField("Stopped").GetValue(first), "replace previous BGM");
                Require(LovePlusSoundArchivePlayerRules.TryGet(music, out var oldBinding) &&
                    LovePlusSoundArchivePlayerRules.TryGet(LovePlusMovieEventTable.Rows[1, 4], out var nextBinding) &&
                    oldBinding.Player == nextBinding.Player && oldBinding.Capacity == 1 && nextBinding.Capacity == 1,
                    "movie BGM fixtures must use their actual shared single-voice archive player");
                Require((bool)first.GetType().GetMethod("IsComplete").Invoke(first, new object[] { AudioSettings.dspTime }),
                    "the full archive player must retire the replaced BGM immediately");

                // A stop without a new admission retains the twelve-frame release.
                var second = bgm[1];
                ((IList)second.GetType().GetField("Sources").GetValue(second)).Add(host.AddComponent<AudioSource>());
                audio.Stop(ScenarioAudioBus.BackgroundMusic, new[] { LovePlusMovieEventTable.StopMilliseconds });
                var release = (double)second.GetType().GetField("StopReleaseDsp").GetValue(second);
                Require((bool)second.GetType().GetField("Stopped").GetValue(second) && release > AudioSettings.dspTime,
                    "explicit BGM stop must retain its release owner");
                Require(!(bool)second.GetType().GetMethod("IsComplete").Invoke(second, new object[] { release - .000001 }) &&
                    (bool)second.GetType().GetMethod("IsComplete").Invoke(second, new object[] { release }),
                    "explicit BGM release must complete at its deadline");
                audio.PlayEventMusic(LovePlusMovieEventTable.Rows[10, 4], true, LovePlusMovieEventTable.StopMilliseconds);
                Require(independent.Count == 1 && bgm.Count == 2, "BGM-named independent entry keeps independent owner");
                var separate = independent[0];
                audio.Stop(ScenarioAudioBus.BackgroundMusic, new[] { 0u });
                Require(!(bool)separate.GetType().GetField("Stopped").GetValue(separate), "BGM stop does not stop independent entry");
                audio.PlayEventMusic(music, false, LovePlusMovieEventTable.StopMilliseconds);
                Require(bgm.Count == 3, "stopped BGM may start again");

                var image = host.AddComponent<LovePlus.Demo.LovePlusEventBackgroundSpritePresentationController>();
                image.Initialize((RectTransform)canvas.transform);
                for (var row = 0; row < LovePlusMovieEventTable.Rows.GetLength(0); row++)
                {
                    image.StartEventBackgroundSprite(LovePlusMovieEventTable.Rows[row, 0]);
                    // Native start is nonblocking: ready/load, bind, then fade.
                    // Wait for phase6 before issuing the next texture request.
                    for (var frame = 0; frame < 20 && image.NativePhase != 6; frame++)
                        image.AdvancePresentationFrame(16000000);
                    Require(image.CurrentResourceId == LovePlusMovieEventTable.Rows[row, 1] && image.IsVisible,
                        "native movie texture is loaded and visible " + row);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                UnityEngine.Object.DestroyImmediate(canvas);
            }
        }

        private sealed class RecordingSink : IScenarioAudioSink, IScenarioEventBackgroundSpriteSink
        {
            public readonly JArray Events = new JArray();
            public LovePlusEventBackgroundLifecycle Image;
            public void StartEventBackgroundSprite(uint selector)
            {
                Require(LovePlusEventBackgroundSpriteData.TryResolve(selector, out var entry), "movie image exists");
                if (Image.Start(selector)) Events.Add(new JArray("image", entry.ResourceId));
            }
            public void EndEventBackgroundSprite() => Image.End();
            public void PlayEventMusic(uint selector, bool independent, uint transitionMilliseconds)
            {
                if (independent)
                {
                    Events.Add(new JArray("stop", transitionMilliseconds));
                    Events.Add(new JArray("independent", selector, 0, 0));
                }
                else Events.Add(new JArray("bgm", selector, 0, 1, 127, 0));
            }
            public void Play(ScenarioAudioBus bus, uint selector, IReadOnlyList<uint> args) =>
                Events.Add(new JArray("unexpected-play", bus.ToString(), selector));
            public void Stop(ScenarioAudioBus bus, IReadOnlyList<uint> args) => Events.Add(new JArray("stop", args[0]));
            public void SetVolume(ScenarioAudioBus bus, IReadOnlyList<uint> args) { }
            public void StartFootsteps(IReadOnlyList<uint> args) { }
            public void StopFootsteps(IReadOnlyList<uint> args) { }
            public void SetGirlBgm(IReadOnlyList<uint> args) { }
            public void SetSpotBgm() { }
            public void SetLipSync(bool enabled) { }
            public ScenarioAsyncTicket CreateWaitTicket(ScenarioAudioWaitKind kind) => null;
        }
    }
}
