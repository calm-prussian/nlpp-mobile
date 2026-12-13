using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class NativeAudioVolumeOutputSmokeTest
    {
        private static readonly List<object> volumeEnvelopeSamples = new List<object>();
        private const string VolumeEnvelopeScope = "Isolated scene; actual original BGM/environment media and packed voice7520; real native16/17/8/9/12/15, active AudioSource gain, integer-frame retarget, independent user gain/release and retirement. Signed duck percent128 is an explicit original config boundary, not a natural writer. Task-muted output; no player saves/preferences/device or hardware waveform parity.";

        private static IEnumerator VerifyVolumeEnvelope()
        {
            root = new GameObject("SDK volume envelope real output QA"); root.AddComponent<AudioListener>();
            var template = root.AddComponent<AudioSource>(); template.playOnAwake = false; template.mute = true;
            var sink = root.AddComponent<UnityScenarioAudioSink>(); var document = NativeAudioVolumeSmokeTest.Document(); sink.Initialize(document, template); Mute(sink);
            var presentation = root.AddComponent<UnityScenarioPresentationSink>(); presentation.Initialize(template, null, null, null, null);
            root.AddComponent<LovePlus.Demo.LovePlusExternalScenarioVoiceLoader>().Initialize(presentation);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), LovePlusNativeCommands.CreateDefault(presentation, audio: sink));
            void Call(int id, params uint[] args) => NativeAudioVolumeSmokeTest.Call(runtime, id, args);
            object[] Groups() => NativeAudioVolumeSmokeTest.Groups(sink);
            var selector = 0x010001eeu;
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .5f);
            Call(9, selector);
            var bgm = Groups().Single(group => EnvelopeField<ScenarioAudioBus>(group, "RequestedBus") == ScenarioAudioBus.BackgroundMusic);
            var until = Time.realtimeSinceStartupAsDouble + 15;
            while (!EnvelopePlaying(bgm) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(EnvelopePlaying(bgm), "BGM source never reached actual playback.");
            Call(16, 2000, 0, selector);
            var oldClock = EnvelopeClock(bgm);
            var original = new LovePlusNativeSoundEnvelope(); original.Retarget(0, 120, 0);
            Need(EnvelopeBits(EnvelopeSample(bgm, oldClock + 1.5 / 60d)) == EnvelopeBits(original.AtFrame(1)),
                "Real named setter retained fractional-frame interpolation.");
            while (AudioSettings.dspTime < oldClock + .35) yield return null;
            CaptureVolumeEnvelope("named-ramp-before-retarget", bgm, .5f, .6f, .95f);
            Call(16, 1000, 96, selector);
            var started = EnvelopeClock(bgm);
            var oldAge = Math.Min(120, (int)Math.Max(0d, Math.Floor((started - oldClock) * 60d)));
            Need(EnvelopeBits(EnvelopeField<float>(bgm, "NativeVolumeFrom")) == EnvelopeBits(original.AtFrame(oldAge)),
                "Real target replacement did not sample the old integer frame.");
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .4f);
            Need(EnvelopeClock(bgm) == started && NativeBackgroundMusicOutputSmokeTest.Query(runtime) == 127 && !sink.IsFading,
                "User volume/retarget restarted its clock, changed BGM query or became a wait.");
            while (AudioSettings.dspTime < started + 1.2) yield return null;
            CheckOutput(bgm, 96 * .007874016f, .4f);
            volumeEnvelopeSamples.Add(new { label = "named-retarget", oldClock, started, oldAge,
                from = EnvelopeField<float>(bgm, "NativeVolumeFrom"), target = Curve(bgm).Target });
            passed.Add("actual-named-volume-integer-frame-retarget-user-product-and-query");

            Call(11, 16778192u);
            var environment = Groups().Single(group => EnvelopeField<ScenarioAudioBus>(group, "RequestedBus") == ScenarioAudioBus.Environment);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!EnvelopePlaying(environment) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(EnvelopePlaying(environment), "Environment source never started.");
            sink.SetUserVolume(ScenarioAudioBus.Environment, .6f);
            Call(17, 1000, 32); started = EnvelopeClock(environment);
            while (AudioSettings.dspTime < started + .5) yield return null;
            CaptureVolumeEnvelope("environment-ramp", environment, .6f, .45f, .9f);
            Call(17, 0, 0);
            Need(Curve(environment).Frames == 0 && Curve(environment).Target == 0, "Immediate native17 did not replace its old ramp.");
            CheckOutput(environment, 0, .6f); CheckOutput(bgm, 96 * .007874016f, .4f);
            passed.Add("actual-environment-ramp-and-immediate-overwrite-keep-other-owner");

            // Original signed-byte configuration boundary, explicitly not a
            // fabricated natural unlock or inferred player preference.
            sink.BackgroundMusic.DuckPercent = 128;
            Call(8, 7520);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (!sink.BackgroundMusic.Ducked && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(sink.BackgroundMusic.Ducked && EnvelopeField<float>(bgm, "NativeVolumeGain") < 0 && Curve(bgm).Target == 0,
                "Actual voice start did not distinguish the signed request and clamped SDK target.");
            started = EnvelopeClock(bgm);
            while (AudioSettings.dspTime < started + .16 && sink.BackgroundMusic.Ducked) yield return null;
            Need(sink.BackgroundMusic.Ducked, "Voice fixture ended before the six-frame signed-target boundary.");
            CheckOutput(bgm, 0, .4f);
            while (sink.BackgroundMusic.Ducked && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(!sink.BackgroundMusic.Ducked && EnvelopeField<float>(bgm, "NativeVolumeFrom") == 0,
                "Actual voice-end restoration resumed from raw negative gain.");
            started = EnvelopeClock(bgm);
            var expected = new LovePlusNativeSoundEnvelope(); expected.Retarget(0, 0, 0); expected.Retarget(1, 6, 0);
            var first = EnvelopeSample(bgm, started + 1.5 / 60d);
            Need(EnvelopeBits(first) == EnvelopeBits(expected.AtFrame(1)), "Actual voice-end first tick remained silent or fractional.");
            volumeEnvelopeSamples.Add(new { label = "signed-duck-natural-voice-end", percent = 128,
                from = EnvelopeField<float>(bgm, "NativeVolumeFrom"), firstTick = first, target = Curve(bgm).Target });
            while (AudioSettings.dspTime < started + .2) yield return null;
            CheckOutput(bgm, 1, .4f); sink.BackgroundMusic.DuckPercent = 75;
            passed.Add("actual-packed-voice-end-restores-from-sdk-zero-signed-config-fixture");

            Call(16, 2000, 0, selector); started = EnvelopeClock(bgm);
            while (AudioSettings.dspTime < started + .3) yield return null;
            Call(12, 1000);
            var releaseClock = EnvelopeField<double>(bgm, "NativeStartEnvelopeDsp");
            var release = EnvelopeField<LovePlusNativeSoundEnvelope>(bgm, "NativeStartEnvelope");
            Need(release.Frames == 60 && EnvelopeClock(bgm) == started,
                "Stop used instance-volume gain to shorten the independent start/release fader.");
            while (AudioSettings.dspTime < releaseClock + .2) yield return null;
            Call(16, 500, 96, selector);
            Need(EnvelopeField<double>(bgm, "NativeStartEnvelopeDsp") == releaseClock && release.Frames == 60,
                "Retarget during release restarted the release owner.");
            Need(EnvelopePlaying(bgm), "Release completed before its original deadline.");
            volumeEnvelopeSamples.Add(new { label = "retarget-during-release", releaseClock, release.Frames,
                volumeClock = EnvelopeClock(bgm), from = EnvelopeField<float>(bgm, "NativeVolumeFrom") });
            sink.ResetAtPortableBoundary(); yield return null; yield return null;
            Need(!EnvelopePlaying(bgm) && !sink.IsFading, "Retirement retained the old ramp/playing source.");
            Call(9, selector); sink.Initialize(document, template); Mute(sink);
            yield return null; yield return null;
            Need(Groups().Length == 0 && !sink.IsFading && NativeBackgroundMusicOutputSmokeTest.Query(runtime) == 0,
                "Reinitialization retained old automation or BGM owner.");
            passed.Add("actual-retarget-during-release-retirement-and-reinitialization");
        }

        private static T EnvelopeField<T>(object group, string name) => (T)group.GetType().GetField(name).GetValue(group);
        private static LovePlusNativeSoundEnvelope Curve(object group) => EnvelopeField<LovePlusNativeSoundEnvelope>(group, "NativeVolumeEnvelope");
        private static double EnvelopeClock(object group) => EnvelopeField<double>(group, "NativeVolumeStartedDsp");
        private static uint EnvelopeBits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static float EnvelopeSample(object group, double dsp) => (float)typeof(UnityScenarioAudioSink)
            .GetMethod("CurrentNativeVolume", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new[] { group, (object)dsp });
        private static bool EnvelopePlaying(object group) => NativeAudioVolumeSmokeTest.Sources(group).Any(source => source != null && source.isPlaying);
        private static void CaptureVolumeEnvelope(string label, object group, float user, float minimum, float maximum)
        {
            var sources = NativeAudioVolumeSmokeTest.Sources(group).Where(source => source != null && source.isPlaying).ToArray();
            Need(sources.Length > 0, "No real playing source at " + label);
            var gains = sources.Select(source => source.volume / BaseGain(group, source, user)).ToArray();
            Need(gains.All(gain => gain >= minimum && gain <= maximum), "Rendered volume outside " + label + ": " + string.Join(",", gains));
            volumeEnvelopeSamples.Add(new { label, dsp = AudioSettings.dspTime, clock = EnvelopeClock(group),
                Curve(group).From, Curve(group).Target, Curve(group).Frames, gains });
        }
    }
}
