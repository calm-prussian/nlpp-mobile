using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class NativeBackgroundMusicOutputSmokeTest
    {
        private static readonly List<object> envelopeSamples = new List<object>();
        private const string StartEnvelopeScope = "Isolated scene and local original audio assets; actual native9/10/11/12/15/16/17, asynchronous decoding, scheduled DSP start, AudioSource gain, keep, delayed start, scaled release and retirement. Output is task-muted; gain is verified at real playing sources, not hardware wave/sample parity. No player save/preferences/device.";

        private static IEnumerator VerifyStartEnvelope()
        {
            root = new GameObject("Native sound envelope output QA"); root.AddComponent<AudioListener>();
            var template = root.AddComponent<AudioSource>(); template.playOnAwake = false; template.mute = true;
            var sink = root.AddComponent<UnityScenarioAudioSink>();
            sink.Initialize(NativeAudioVolumeSmokeTest.Document(), template); Mute(sink);
            sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .5f);
            var runtime = NativeAudioVolumeSmokeTest.Runtime(sink);
            void Call(int id, params uint[] args) => NativeAudioVolumeSmokeTest.Call(runtime, id, args);
            object[] Groups() => NativeAudioVolumeSmokeTest.Groups(sink);
            var firstId = 0x010001eeu; var secondId = 0x010001efu;
            Call(9, 1000, firstId);
            var first = Groups().Single();
            Need(Envelope(first).Frames == 60 && Query(runtime) == 127 && !sink.IsFading,
                "Start fade lost original frames/query or became a presentation wait.");
            var until = Time.realtimeSinceStartupAsDouble + 15;
            while (double.IsNaN(EnvelopeDsp(first)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(!double.IsNaN(EnvelopeDsp(first)), "Real BGM never reached its scheduled DSP start.");
            var started = EnvelopeDsp(first);
            while (AudioSettings.dspTime < started + .18) yield return null;
            SampleEnvelope("early-start", first, .5f, .03f, .4f);
            Call(9, 2000, firstId);
            Need(Groups().Length == 1 && Groups()[0] == first && EnvelopeDsp(first) == started && Envelope(first).Frames == 60,
                "Same-song keep restarted its actual gain envelope.");
            Call(15, 64); sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .7f);
            Need(EnvelopeDsp(first) == started && Query(runtime) == 64,
                "Volume/user settings restarted start-fade or changed the BGM target.");
            while (AudioSettings.dspTime < started + .5) yield return null;
            SampleEnvelope("middle-product", first, .7f, .3f, .75f);
            while (AudioSettings.dspTime < started + 1.2) yield return null;
            CheckGain(first, .7f, 64 * .007874016f);
            SampleEnvelope("complete-start", first, .7f, .999f, 1.001f);
            passed.Add("scheduled-start-zero-to-one-keep-volume-user-independent-and-complete");

            Call(12, 0); yield return null;
            Call(9, 2000, secondId);
            var second = Groups().Single(group => NativeAudioVolumeSmokeTest.Selector(group) == secondId);
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (double.IsNaN(EnvelopeDsp(second)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            Need(!double.IsNaN(EnvelopeDsp(second)), "Second BGM did not schedule.");
            started = EnvelopeDsp(second);
            while (AudioSettings.dspTime < started + .5) yield return null;
            SampleEnvelope("before-scaled-stop", second, .7f, .1f, .4f);
            Call(15, 64);
            Call(12, 1000);
            var release = Envelope(second);
            var releaseStarted = EnvelopeDsp(second);
            Need(release.Target == 0 && release.Frames == (int)(release.From * 60) && release.Frames > 0 && release.Frames < 30,
                "Stop during fade-in used the full requested duration or script volume.");
            Need(Math.Abs(EnvelopeField<double>(second, "StopReleaseDsp") - releaseStarted - release.Frames / 60d) < .00001,
                "Actual group lifetime differs from the scaled native release.");
            Call(16, 0, 64, secondId); sink.SetUserVolume(ScenarioAudioBus.BackgroundMusic, .6f);
            Need(EnvelopeDsp(second) == releaseStarted && Envelope(second).Frames == release.Frames &&
                NativeAudioVolumeSmokeTest.Volume(second) == 64 * .007874016f,
                "A volume change restarted or replaced the independent release envelope.");
            envelopeSamples.Add(new { label = "scaled-release", release.From, release.Frames, expectedRequestedFrames = 60 });
            while (AudioSettings.dspTime < releaseStarted + release.Frames / 60d + .2) yield return null;
            Need(!NativeAudioVolumeSmokeTest.Sources(second).Any(source => source != null && source.isPlaying) && !sink.IsFading,
                "Scaled release left a playing source or presentation fade.");
            passed.Add("release-duration-scaled-by-current-start-gain-with-volume-change");

            Call(10, 1500, 1000, firstId);
            Need(sink.SoundEffectPool.Slots.Any(slot => slot.State == 4 && slot.Selector == firstId),
                "Delayed producer did not enter the actual pending slot.");
            var delayedAt = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble < delayedAt + .3) yield return null;
            Need(!Groups().Any(group => NativeAudioVolumeSmokeTest.Selector(group) == firstId &&
                !EnvelopeField<bool>(group, "Stopped")), "Pending delay created an early sound handle.");
            object delayed = null;
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (delayed == null && Time.realtimeSinceStartupAsDouble < until)
            {
                delayed = Groups().LastOrDefault(group => NativeAudioVolumeSmokeTest.Selector(group) == firstId &&
                    !EnvelopeField<bool>(group, "Stopped"));
                yield return null;
            }
            Need(delayed != null, "Delayed sound never created its actual playback group.");
            while (double.IsNaN(EnvelopeDsp(delayed)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            started = EnvelopeDsp(delayed);
            while (AudioSettings.dspTime < started + .2) yield return null;
            SampleEnvelope("delayed-start", delayed, 1f, .03f, .45f);
            Need(Envelope(delayed).Frames == 60, "Pending delay consumed or replaced the fade-in duration.");
            passed.Add("pending-delay-preserves-fade-until-actual-decoding-and-scheduled-start");
            sink.ResetAtPortableBoundary();
            Call(11, 1000, secondId);
            var environment = Groups().Last(group => NativeAudioVolumeSmokeTest.Selector(group) == secondId &&
                !EnvelopeField<bool>(group, "Stopped"));
            until = Time.realtimeSinceStartupAsDouble + 15;
            while (double.IsNaN(EnvelopeDsp(environment)) && Time.realtimeSinceStartupAsDouble < until) yield return null;
            started = EnvelopeDsp(environment);
            while (AudioSettings.dspTime < started + .2) yield return null;
            Call(17, 64); sink.SetUserVolume(ScenarioAudioBus.Environment, .4f);
            SampleEnvelope("environment-product", environment, .4f, .03f, .45f);
            passed.Add("environment-shares-start-fader-and-independent-native17-user-gains");

            sink.ResetAtPortableBoundary();
            Call(10, 1000, 1000, firstId);
            sink.ResetAtPortableBoundary();
            delayedAt = Time.realtimeSinceStartupAsDouble;
            while (Time.realtimeSinceStartupAsDouble < delayedAt + 1.3) yield return null;
            Need(!Groups().Any(group => NativeAudioVolumeSmokeTest.Sources(group).Any(source => source != null && source.isPlaying)),
                "Retired pending fade created late output.");
            Call(9, 1000, firstId);
            sink.Initialize(NativeAudioVolumeSmokeTest.Document(), template); Mute(sink);
            while (Time.realtimeSinceStartupAsDouble < delayedAt + 1.6) yield return null;
            Need(Groups().Length == 0 && !sink.IsFading, "Reinitialization retained a fade or an old source.");
            passed.Add("pending-cancellation-and-reinitialization-retire-all-fade-owners");
        }

        private static T EnvelopeField<T>(object group, string name) => (T)group.GetType().GetField(name).GetValue(group);
        private static LovePlusNativeSoundEnvelope Envelope(object group) =>
            EnvelopeField<LovePlusNativeSoundEnvelope>(group, "NativeStartEnvelope");
        private static double EnvelopeDsp(object group) => EnvelopeField<double>(group, "NativeStartEnvelopeDsp");
        private static void SampleEnvelope(string label, object group, float user, float minimum, float maximum)
        {
            var sources = NativeAudioVolumeSmokeTest.Sources(group).Where(source => source != null && source.isPlaying).ToArray();
            Need(sources.Length > 0, "No actual playing source at " + label);
            var archive = EnvelopeField<float>(group, "ArchiveGain");
            var volume = NativeAudioVolumeSmokeTest.Volume(group);
            var gains = sources.Select(source => source.volume / (archive * user * volume)).ToArray();
            Need(gains.All(gain => gain >= minimum && gain <= maximum), "Rendered start/release gain outside " + label + ": " + string.Join(",", gains));
            envelopeSamples.Add(new { label, dsp = AudioSettings.dspTime, scheduled = EnvelopeDsp(group),
                Envelope(group).Frames, user, archive, volume, gains });
        }
    }
}
