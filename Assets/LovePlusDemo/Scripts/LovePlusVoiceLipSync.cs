using System;
using System.Globalization;
using System.IO;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Original LipsyncWorker events driven by the actual voice playback cursor.
    /// </summary>
    public sealed class LovePlusVoiceLipSync : MonoBehaviour
    {
        private AudioSource source, templateSource;
        private UnityScenarioVoicePlayback voicePlayback;
        private LovePlusCharacterPresentationController character;
        private LovePlusExternalModelCommandSession externalSession;
        private AudioClip observedClip;
        private LovePlusNativeLipSyncTrack track;
        private int currentOpenType;
        private bool lipSyncEnabled = true;
        private bool titleDiagnostics;
        private uint diagnosticVoice;
        private double nextDiagnosticTime;
        public int CurrentMouthOpenType => currentOpenType;

        public void Initialize(
            AudioSource voiceSource,
            LovePlusCharacterPresentationController presentationController,
            LovePlusExternalModelCommandSession externalModelSession = null)
        {
            source = voiceSource ?? throw new ArgumentNullException(nameof(voiceSource));
            templateSource = source;
            voicePlayback = UnityScenarioVoicePlayback.Find(source);
            character = presentationController ??
                throw new ArgumentNullException(nameof(presentationController));
            externalSession = externalModelSession;
            currentOpenType = 0;
            ApplyMouthOpenType(0);
            Debug.Log(
                "LOVEPLUS_LIP_SYNC_READY: original LipsyncWorker events and timing",
                this);
        }

        public void StartVoice(uint voiceId)
        {
            ResolveSource();
            observedClip = source == null ? null : source.clip;
            track = LovePlusNativeLipSyncData.Find(voiceId);
            if (track == null)
                Debug.LogWarning($"LOVEPLUS_LIP_SYNC_MISSING: no original record for voice 0x{voiceId:x8}", this);
            // Explicit device-only observation; no actor/clock/phoneme writes.
            if (!titleDiagnostics && File.Exists(Path.Combine(Application.persistentDataPath, "TitleLipSyncProbe.enabled")))
            {
                titleDiagnostics = true;
                Camera.onPostRender += TraceTitleMouth;
            }
            diagnosticVoice = voiceId;
            nextDiagnosticTime = 0;
        }

        private void TraceTitleMouth(Camera camera)
        {
            if (camera.name != "TitleGirl Camera" || Time.realtimeSinceStartupAsDouble < nextDiagnosticTime) return;
            nextDiagnosticTime = Time.realtimeSinceStartupAsDouble + .1;
            var active = voicePlayback == null ? source : voicePlayback.CurrentSource;
            var actor = externalSession != null && externalSession.IsActive ? externalSession.ActivePresentation : character;
            var samples = active == null ? -1 : active.timeSamples;
            var frequency = active == null || active.clip == null ? 0 : active.clip.frequency;
            var elapsed = frequency == 0 ? -1 : (int)((long)samples * 1000 / frequency);
            Debug.Log($"LOVEPLUS_TITLE_LIP_TRACE: voice={diagnosticVoice} frame={Time.frameCount} " +
                $"enabled={lipSyncEnabled}/{enabled}/{gameObject.activeInHierarchy} " +
                $"source={(active == null ? "null" : active.clip == null ? "no-clip" : active.clip.name)} " +
                $"playing={(active != null && active.isPlaying)} samples={samples} hz={frequency} ms={elapsed} " +
                $"expected={(track == null ? -1 : track.MouthAt(elapsed))} actual={currentOpenType}/{actor?.MouthOpenType} " +
                $"resource={actor?.GazeState.Mouth.Selected} weight={actor?.GazeState.Mouth.Weight}", this);
        }

        public void SetEnabled(bool enabled)
        {
            lipSyncEnabled = enabled;
        }

        private void ResolveSource()
        {
            if (voicePlayback == null && templateSource != null) voicePlayback = UnityScenarioVoicePlayback.Find(templateSource);
            var active = voicePlayback == null ? null : voicePlayback.CurrentSource;
            source = active != null ? active : templateSource;
        }

        private void Update()
        {
            ResolveSource();
            if (source == null || character == null)
            {
                return;
            }
            if (source.clip != observedClip)
            {
                observedClip = source.clip;
                track = null;
                // Legacy Yarn playback names clips with the same original voice ID.
                if (observedClip != null && observedClip.name.StartsWith("voice_", StringComparison.Ordinal) &&
                    uint.TryParse(observedClip.name.Substring(6), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                    StartVoice(id);
            }
            var target = 0;
            if (source.isPlaying && source.clip != null && track != null)
            {
                var elapsed = (int)((long)source.timeSamples * 1000 / source.clip.frequency);
                var mouth = track.AdvancePlayback(elapsed);
                if (!source.mute && source.volume >= 0.001f) target = mouth;
            }
            // The worker advances independently of the actor's automatic mouth switch.
            if (!lipSyncEnabled) return;
            // The native owner requests the current phoneme every update.
            // A face command can change its resource without changing this
            // phoneme; descriptor identity suppresses redundant work instead.
            currentOpenType = target;
            ApplyMouthOpenType(target);
        }

        private void ApplyMouthOpenType(int openType)
        {
            if (externalSession != null && externalSession.IsActive)
                externalSession.SetMouthOpenType(openType);
            else character.SetMouthOpenType(openType);
        }

        private void OnDisable()
        {
            Camera.onPostRender -= TraceTitleMouth;
            titleDiagnostics = false;
            if (character != null && currentOpenType != 0)
            {
                currentOpenType = 0;
                ApplyMouthOpenType(0);
            }
        }
    }
}
