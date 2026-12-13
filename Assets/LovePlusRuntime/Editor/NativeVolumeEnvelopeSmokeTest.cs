#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeVolumeEnvelopeSmokeTest
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        public static void RunFromCommandLine()
        {
            VerifyModel(); VerifySink();
            Debug.Log("LOVEPLUS_NATIVE_VOLUME_ENVELOPE_OK");
        }

        private static void VerifyModel()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/volume_envelope_native.json"));
            var checks = 0;
            foreach (var row in document["cases"])
            {
                var start = new LovePlusNativeSoundEnvelope();
                var volume = new LovePlusNativeSoundEnvelope();
                var startAge = 0; var volumeAge = 0;
                foreach (var step in row["steps"])
                {
                    var action = step["action"];
                    switch ((string)action["op"])
                    {
                        case "set":
                            volume.Retarget(BitConverter.Int32BitsToSingle(unchecked((int)(uint)action["gain_bits"])), (int)action["frames"], volumeAge);
                            volumeAge = 0; break;
                        case "tick":
                            startAge += (int)action["count"]; volumeAge += (int)action["count"]; break;
                        case "counter-then-tick":
                            volumeAge = (int)action["elapsed"]; startAge++; break;
                        case "start": start.BeginFadeIn((int)action["frames"]); startAge = 0; break;
                        case "release": start.BeginRelease((int)action["frames"], startAge); startAge = 0; break;
                        default: throw new InvalidOperationException("Unknown ARM fixture operation.");
                    }
                    var state = step["state"];
                    Need(Fields(start, state["start"]) && Fields(volume, state["volume"]) &&
                        Bits(start.AtFrame(startAge) * volume.AtFrame(volumeAge)) == (uint)state["output_bits"],
                        "Original SDK volume differs: " + row["label"] + " / " + action);
                    checks += 7;
                }
            }
            Need(document["cases"].Count() == 56, "Original SDK volume matrix changed.");
            Debug.Log("LOVEPLUS_NATIVE_VOLUME_ENVELOPE_MODEL_OK cases=56 checks=" + checks);
        }

        private static bool Fields(LovePlusNativeSoundEnvelope envelope, JToken original) =>
            Bits(envelope.From) == (uint)original["from_bits"] && Bits(envelope.Target) == (uint)original["target_bits"] &&
            envelope.Frames == (int)original["frames"];

        private static float Sample(object group, double dsp) => (float)typeof(UnityScenarioAudioSink)
            .GetMethod("CurrentNativeVolume", Private).Invoke(null, new[] { group, (object)dsp });
        private static T Field<T>(object group, string name) => (T)group.GetType().GetField(name).GetValue(group);
        private static void VerifySink()
        {
            var root = new GameObject("SDK volume sampler QA");
            try
            {
                var template = root.AddComponent<AudioSource>(); template.playOnAwake = false;
                var sink = root.AddComponent<UnityScenarioAudioSink>(); sink.Initialize(NativeAudioVolumeSmokeTest.Document(), template);
                var runtime = NativeAudioVolumeSmokeTest.Runtime(sink);
                var selector = 0x010001eeu;
                NativeAudioVolumeSmokeTest.Call(runtime, 10, selector);
                var general = NativeAudioVolumeSmokeTest.Groups(sink).Single();
                NativeAudioVolumeSmokeTest.Call(runtime, 16, 100, 0, selector);
                var clock = Field<double>(general, "NativeVolumeStartedDsp");
                var failures = new List<string>();
                if (Bits(Sample(general, clock + .5 / 60d)) != Bits(1f)) failures.Add("volume changed before its first integer tick");
                var expected = new LovePlusNativeSoundEnvelope(); expected.Retarget(0, 6, 0);
                if (Bits(Sample(general, clock + 2.5 / 60d)) != Bits(expected.AtFrame(2))) failures.Add("fractional DSP time interpolated between native ticks");
                if (Sample(general, clock + .1) != 0) failures.Add("exact end boundary did not expose target0");

                NativeAudioVolumeSmokeTest.Call(runtime, 9, selector);
                var bgm = NativeAudioVolumeSmokeTest.Groups(sink).Single(group =>
                    Field<ScenarioAudioBus>(group, "RequestedBus") == ScenarioAudioBus.BackgroundMusic);
                // Controlled original signed-byte configuration boundary. This
                // does not claim a natural producer for percent128/default75.
                sink.BackgroundMusic.DuckPercent = 128;
                sink.BackgroundMusic.VoiceStarted();
                bgm.GetType().GetField("NativeVolumeStartedDsp").SetValue(bgm, AudioSettings.dspTime - 1);
                if (Sample(bgm, AudioSettings.dspTime) != 0) failures.Add("SDK negative target remained a negative rendered gain");
                sink.BackgroundMusic.ObserveVoiceActivity(false);
                if (Field<float>(bgm, "NativeVolumeFrom") != 0) failures.Add("positive restoration resumed from raw negative metadata");
                clock = Field<double>(bgm, "NativeVolumeStartedDsp");
                expected = new LovePlusNativeSoundEnvelope(); expected.Retarget(0, 0, 0); expected.Retarget(1, 6, 0);
                if (Bits(Sample(bgm, clock + 1.5 / 60d)) != Bits(expected.AtFrame(1))) failures.Add("restoration did not use its original first positive tick");
                Need(failures.Count == 0, string.Join("; ", failures));
                Debug.Log("LOVEPLUS_NATIVE_VOLUME_ENVELOPE_SINK_OK integer-boundaries/retarget/clamped-driver-target");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
        private static uint Bits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
