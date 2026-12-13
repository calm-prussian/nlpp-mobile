using System;
using System.Collections.Generic;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusEventGalleryReplaySmokeTest
    {
        private static bool nameVoiceProbe, verifyNameVoices;
        public static void RunNameVoicesFromCommandLine()
        { verifyNameVoices = true; RunFromCommandLine(); }
        private static UnityScenarioPresentationSink nameProbeSink;
        private static readonly List<object> nameProbeCalls = new List<object>();
        private static readonly HashSet<uint> nameProbeResolved = new HashSet<uint>();
        private static readonly HashSet<uint> nameProbeStarted = new HashSet<uint>();
        private static readonly HashSet<uint> nameProbeSamples = new HashSet<uint>();
        private static uint? nameProbeLastStart;
        private static Func<uint, uint?> nameProbeRetiredResolver;

        private static void BeginNameVoiceProbe(bool? enabled = null)
        {
            nameVoiceProbe = enabled ?? Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_NAME_VOICE") == "1";
            if (nameProbeSink != null)
            { nameProbeSink.NameVoiceResolved -= ObserveNameResolution; nameProbeSink.VoiceStarted -= ObserveNameStart; }
            nameProbeCalls.Clear(); nameProbeResolved.Clear(); nameProbeStarted.Clear(); nameProbeSamples.Clear();
            nameProbeLastStart = null; nameProbeRetiredResolver = null;
            nameProbeSink = Get<UnityScenarioPresentationSink>(host, "scenarioPresentation");
            if (nameVoiceProbe)
            { nameProbeSink.NameVoiceResolved += ObserveNameResolution; nameProbeSink.VoiceStarted += ObserveNameStart; }
        }

        private static void ObserveNameResolution(uint selector, uint? resolved)
        {
            nameProbeCalls.Add(new { selector, resolved });
            if (resolved.HasValue) nameProbeResolved.Add(resolved.Value);
            //QA pacing only: allow the real queue/AudioSource to consume this
            //authored cue before the next automated dialogue acknowledgement.
            nextAdvance = Math.Max(nextAdvance, EditorApplication.timeSinceStartup + .4);
        }
        private static void ObserveNameStart(uint selector)
        {
            nameProbeLastStart = selector;
            if (nameProbeResolved.Contains(selector)) nameProbeStarted.Add(selector);
        }
        private static void SampleNameVoiceProbe()
        {
            if (!nameVoiceProbe) return;
            nameProbeRetiredResolver ??= nameProbeSink.SpecialVoiceResolver;
            if (nameProbeLastStart.HasValue && nameProbeResolved.Contains(nameProbeLastStart.Value) &&
                nameProbeSink.ActiveVoiceSource?.isPlaying == true && nameProbeSink.ActiveVoiceSource.timeSamples > 0)
                nameProbeSamples.Add(nameProbeLastStart.Value);
        }
        private static void VerifyNameVoiceRetired()
        {
            if (!nameVoiceProbe) return;
            NeedCapsule(nameProbeCalls.Count > 0 && nameProbeResolved.Count > 0 && nameProbeSamples.Count > 0,
                "Actual authored name cue did not resolve/start/advance in AudioSource.");
            NeedCapsule(!ReferenceEquals(nameProbeSink.SpecialVoiceResolver, nameProbeRetiredResolver), "Capsule left its name resolver attached.");
            try { nameProbeRetiredResolver(0xffff0000); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("Retired Capsule callback still accepts names.");
        }
        private static object NameVoiceReceipt() => new
        {
            enabled = nameVoiceProbe, calls = nameProbeCalls.ToArray(),
            started = nameProbeStarted.ToArray(), samplesAdvanced = nameProbeSamples.ToArray()
        };
    }
}
