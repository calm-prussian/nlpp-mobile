using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeAudioVolumeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        public static void RunRegressionsFromCommandLine()
        {
            RunFromCommandLine();
            NativeVoiceQueueSmokeTest.RunRegressionsFromCommandLine();
            Debug.Log("LOVEPLUS_NATIVE_AUDIO_VOLUME_REGRESSIONS_OK");
        }

        public static LovePlusAudioDocument Document() => LovePlusAudioDocument.FromJson(
            LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_audio_v1").text);
        private static uint Bits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name).GetValue(target);
        public static object[] Groups(UnityScenarioAudioSink sink) => ((IDictionary)typeof(UnityScenarioAudioSink).GetField("groups", Private)
            .GetValue(sink)).Values.Cast<IList>().SelectMany(list => list.Cast<object>()).ToArray();
        public static float Volume(object group) => Field<float>(group, "NativeVolumeGain");
        public static AudioSource[] Sources(object group) => Field<List<AudioSource>>(group, "Sources").ToArray();
        public static uint Selector(object group) => Field<uint>(group, "Selector");
        public static ScenarioRuntime Runtime(UnityScenarioAudioSink sink) => new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(null, audio: sink));
        public static void Call(ScenarioRuntime runtime, int native, params uint[] arguments)
        {
            Need(runtime.Start(NativeAsyncRegistrationSmokeTest.Program(LoverDateScriptSmokeTest.Call(native, arguments))) ==
                ScenarioRuntimeStatus.Completed, "Volume producer failed: " + runtime.Error);
            var results = (Dictionary<int, uint>)typeof(ScenarioRuntime).GetField("operationResults", Private).GetValue(runtime);
            Need(results[0] == arguments.Length, "Actual native changed arity: " + native);
        }

        private sealed class Playback : ILovePlusNativeSoundEffectPlayback
        {
            private readonly List<JObject> events;
            private readonly long handle;
            public Playback(List<JObject> events, long handle) { this.events = events; this.handle = handle; }
            public long Start(short frames) => handle;
            public bool IsPlaying(long value) => true;
            public void Stop(long value, short frames) { }
            public void SetVolume(long value, float gain, short frames) => events.Add(new JObject
            { ["handle"] = value, ["high"] = 0, ["frames"] = frames, ["bits"] = Bits(gain) });
        }

        public static void RunFromCommandLine()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/audio_volume_native.json"));
            foreach (var row in data["abi"])
            {
                var args = row["arguments"].Values<uint>().ToArray(); var named = (int)row["native"] == 16;
                var command = named ? LovePlusNativeAudioVolumeCommand.Named(args) : LovePlusNativeAudioVolumeCommand.Environment(args);
                Need(command.Enabled == row["requests"].Any(), "Zero-argument volume dispatch differs.");
                if (!command.Enabled) continue;
                var expected = row["requests"][0];
                Need(command.Volume == (int)expected["volume"] && command.Milliseconds == (int)expected["milliseconds"] &&
                    (!named || command.Selector == (uint)expected["selector"]), "Original volume stack ABI differs: " + row);
            }
            foreach (var row in data["outputs"].Concat(data["slots"]))
            {
                var pool = new LovePlusNativeSoundEffectPool(); var events = new List<JObject>();
                var slotIndex = (int?)row["slot"];
                if (slotIndex.HasValue)
                {
                    var slot = pool.Slots[slotIndex.Value];
                    typeof(LovePlusNativeSoundEffectPool.Slot).GetProperty("State").SetValue(slot, (byte)row["state"]);
                    typeof(LovePlusNativeSoundEffectPool.Slot).GetProperty("Handle").SetValue(slot, (long)(900 + slotIndex.Value));
                    typeof(LovePlusNativeSoundEffectPool.Slot).GetField("Playback", Private).SetValue(slot, new Playback(events, 900 + slotIndex.Value));
                }
                else
                {
                    pool.Play(100, 0, 0, 1000, new Playback(events, 1));
                    pool.PlayEnvironment(101, 0, 1000, new Playback(events, 2));
                    pool.PlayFootsteps(0, 1000, new Playback(events, 3));
                }
                var before = pool.Slots.Select(s => (s.Selector, s.State, s.Handle, s.FadeFrames, s.DeadlineMilliseconds)).ToArray();
                var command = LovePlusNativeAudioVolumeCommand.Environment(row["arguments"].Values<uint>().ToArray());
                pool.SetEnvironmentVolume(command.Gain, command.FadeFrames);
                Need(JToken.DeepEquals(new JArray(events), row["events"]), "Native17 driver selection/float bits/frames differ: " + row);
                Need(before.SequenceEqual(pool.Slots.Select(s => (s.Selector, s.State, s.Handle, s.FadeFrames, s.DeadlineMilliseconds))), "Volume changed bank records.");
            }

            var root = new GameObject("Native audio volume actual sink QA");
            try
            {
                var sink = root.AddComponent<UnityScenarioAudioSink>();
                var document = Document();
                // The two named instances and the control must be alive together.
                // These selectors use distinct original archive players.
                const uint target = 0x010001ee, alias = 0x01000034, other = 0x01000354;
                var targetEntry = document.entries.Single(entry => entry.selector == target);
                var aliasEntry = document.entries.Single(entry => entry.selector == alias);
                // Controlled name alias in this private deserialized catalog.
                // Original name matching is independently executed by ARM.
                aliasEntry.name = targetEntry.name;
                foreach (var row in data["command_replay"])
                {
                    sink.Initialize(document, null); var runtime = Runtime(sink);
                    Call(runtime, 10, target); Call(runtime, 10, alias); Call(runtime, 10, other);
                    Call(runtime, 10, 3000, 0, target);
                    Call(runtime, 16, (uint)row["milliseconds"], (uint)row["volume"], target);
                    var groups = Groups(sink); var expected = row["command"];
                    Need(groups.Length == 3 && groups.Where(g => Selector(g) != other).All(g => Bits(Volume(g)) == (uint)expected["bits"] &&
                        Field<short>(g, "NativeVolumeFrames") == (int)expected["frames"]) && groups.Where(g => Selector(g) == other).All(g => Volume(g) == 1),
                        "Named native16 changed the wrong current instances or gain/frame target.");
                    sink.SoundEffectPool.Tick((long)(Time.realtimeSinceStartupAsDouble * 1000) + 4000);
                    Need(Bits(Volume(Groups(sink).Last())) == (uint)row["next_start"]["bits"] && !sink.IsFading,
                        "Named command leaked into a later output or created a presentation fade wait.");
                }
                sink.Initialize(document, null);
                var actual = Runtime(sink);
                foreach (var row in data["abi"]) Call(actual, (int)row["native"], row["arguments"].Values<uint>().ToArray());
                Call(actual, 10, target); Call(actual, 11, alias); Call(actual, 18, 0);
                Call(actual, 17, 11, 500, 64);
                Need(Volume(Groups(sink)[0]) == 1 && Groups(sink).Skip(1).All(g => Bits(Volume(g)) == 1057030660 && Field<short>(g, "NativeVolumeFrames") == 30),
                    "Actual native17 lost top-of-stack arguments or modified general SE.");
                Call(actual, 17);
                Need(Groups(sink).Skip(1).All(g => Volume(g) == 0) && Volume(Groups(sink)[0]) == 1, "Actual zero-argument native17 did not mute only environment/footsteps.");
                Call(actual, 16, uint.MaxValue);
                Need(Volume(Groups(sink)[0]) == 1, "Unknown named selector changed an entire bus.");
                sink.ResetAtPortableBoundary(); sink.Initialize(document, null); actual = Runtime(sink);
                Call(actual, 11, alias); Call(actual, 18, 0);
                Need(Groups(sink).All(g => Volume(g) == 1), "Retired volume automation survived initialization.");
                sink.Initialize(document, null); actual = Runtime(sink);
                for (var index = 0; index < 16; index++) Call(actual, 10, target);
                Call(actual, 11, other);
                var overflow = Groups(sink).Single(g => Selector(g) == other);
                Call(actual, 17);
                Need(Volume(overflow) == 1 && sink.SoundEffectPool.Slots.All(s => s.State == 1),
                    "Native17 reached an untracked overflow output instead of its actual bank records.");
                Call(actual, 16, other);
                Need(Volume(overflow) == 0 && Groups(sink).Where(g => Selector(g) == target).All(g => Volume(g) == 1),
                    "Named volume failed to find the live overflow output or changed unrelated instances.");
                VerifyAudioDeviceResetInvalidatesCachedClips(sink);
                Debug.Log("LOVEPLUS_NATIVE_AUDIO_VOLUME_OK: 108 ARM ABI/slot/command cases plus8 actual next-start initializers; actual16/17 arity, name aliases, pending/new handles, environment/footsteps, zero-argument mute, unknown selector, retirement, and Issue #46 device-reset cache invalidation");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyAudioDeviceResetInvalidatesCachedClips(UnityScenarioAudioSink sink)
        {
            var uiClips = (Dictionary<string, AudioClip>)typeof(UnityScenarioAudioSink)
                .GetField("cachedUiClips", Private).GetValue(sink);
            var bgmClips = (IDictionary)typeof(UnityScenarioAudioSink)
                .GetField("cachedBgmClips", Private).GetValue(sink);
            var prewarmGenField = typeof(UnityScenarioAudioSink)
                .GetField("uiPrewarmGeneration", Private);

            var uiClip = AudioClip.Create("SAR_SE_SYS_KETTEI_test", 128, 1, 22050, false);
            var bgmClip = AudioClip.Create("STRM_BGM_test", 256, 2, 44100, false);
            var bgmEntryType = typeof(UnityScenarioAudioSink).GetNestedType("CachedBgmClipEntry", BindingFlags.NonPublic);
            var bgmEntry = Activator.CreateInstance(bgmEntryType);
            bgmEntryType.GetField("Key").SetValue(bgmEntry, "test/bgm.ogg");
            bgmEntryType.GetField("Clip").SetValue(bgmEntry, bgmClip);
            bgmEntryType.GetField("PcmBytes").SetValue(bgmEntry, 2048L);
            bgmEntryType.GetField("ActiveRefCount").SetValue(bgmEntry, 0);

            uiClips["resource/audio/portable/ui_test.ogg"] = uiClip;
            bgmClips["test/bgm.ogg"] = bgmEntry;
            var genBefore = (int)prewarmGenField.GetValue(sink);
            var onAudioConfigChanged = typeof(UnityScenarioAudioSink).GetMethod("OnAudioConfigurationChanged", Private);
            Need(onAudioConfigChanged != null, "OnAudioConfigurationChanged handler was not found on UnityScenarioAudioSink.");

            // deviceWasChanged == false must keep caches intact.
            onAudioConfigChanged.Invoke(sink, new object[] { false });
            Need(uiClips.Count == 1 && bgmClips.Count == 1 && (int)prewarmGenField.GetValue(sink) == genBefore,
                "deviceWasChanged=false unexpectedly cleared runtime AudioClip caches.");

            // deviceWasChanged == true must invalidate cachedUiClips, cachedBgmClips, and bump uiPrewarmGeneration.
            onAudioConfigChanged.Invoke(sink, new object[] { true });
            Need(uiClips.Count == 0 && bgmClips.Count == 0,
                $"deviceWasChanged=true failed to clear runtime AudioClip caches: ui={uiClips.Count}, bgm={bgmClips.Count}");
            Need((int)prewarmGenField.GetValue(sink) > genBefore,
                "deviceWasChanged=true did not increment uiPrewarmGeneration.");
            Need(uiClip == null && bgmClip == null,
                "deviceWasChanged=true did not destroy idle stale runtime AudioClips.");

            // Even when paused before document load, deviceWasChanged=true must still clear caches
            // and flag audioDeviceResetPending for recovery on resume.
            var pausedUiClip = AudioClip.Create("SAR_SE_SYS_CANCEL_test", 128, 1, 22050, false);
            uiClips["resource/audio/portable/ui_paused.ogg"] = pausedUiClip;
            sink.SetApplicationPaused(true);
            onAudioConfigChanged.Invoke(sink, new object[] { true });
            var pendingField = typeof(UnityScenarioAudioSink).GetField("audioDeviceResetPending", Private);
            Need(uiClips.Count == 0 && (bool)pendingField.GetValue(sink),
                "Paused deviceWasChanged=true did not immediately clear stale UI clips or mark reset pending.");
            sink.SetApplicationPaused(false);
            Need(!(bool)pendingField.GetValue(sink),
                "Resuming from pause did not consume audioDeviceResetPending.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
