using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.AI;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusAiDemoSmokeTest
    {
        private static int speechRunMode, speechStage, speechVoiceIndex;
        private static int[] speechGirls;
        private static bool speechSeen, speechCursor, speechMouth, speechCaptured;
        private static bool speechClosed, speechReopened, speechClosedCaptured;
        private static LovePlusVoiceLipSync speechOriginalLip;
        private static bool speechOriginalEnabled;
        private static int speechLastCursor;
        private static LovePlusAiSpeechAudio speechLastAudio;
        private static List<object> speechResults = new List<object>();
        public static void RunSpeechPlaybackFromCommandLine()
        { liveText = false; speechRunMode = 1; BeginUi(); }
        public static void RunLiveSpeechFromCommandLine()
        { liveText = true; speechRunMode = 2; BeginUi(); }
        public static void RunRecordedSpeechFromCommandLine()
        {
            SpeechContracts();
            var recordings = Environment.GetEnvironmentVariable("LOVEPLUS_AI_SPEECH_RECORDINGS");
            Need(!string.IsNullOrWhiteSpace(recordings) && Enumerable.Range(0, 3).All(girl => File.Exists(Path.Combine(recordings, "girl-" + girl + ".wav"))),
                "Recorded speech fixture requires three local WAV files.");
            liveText = false; speechRunMode = 3; speechGirls = new[] { 0, 1, 2 }; BeginUi();
        }

        private static void TickSpeech(LovePlusAiPanel panel)
        {
            if (panel == null || !Get<bool>("aiReady") || Get<LovePlusScreenTransition>("aiTransition").IsRunning) return;
            Need(speechOriginalLip == null || !speechOriginalLip.enabled, "Original mouth owner competes with AI playback.");
            var player = Get<LovePlusAiAudioPlayer>("aiAudio");
            var source = player.GetComponent<AudioSource>();
            var models = Get<LovePlusExternalModelCommandSession>("scenarioFashionSession");
            if (speechStage == 0)
            {
                if (speechRunMode >= 2 && Get<int>("aiGirl") != speechGirls[speechVoiceIndex])
                {
                    Click(panel, "AI Settings"); Click(panel, "AI Option 0"); Click(panel, "AI Option " + speechGirls[speechVoiceIndex]); return;
                }
                speechSeen = speechCursor = speechMouth = speechCaptured = false; speechLastCursor = -1;
                speechClosed = speechReopened = speechClosedCaptured = false;
                if (speechRunMode == 1)
                {
                    // Quiet, isolated PCM fixture: verifies non-24kHz stereo timing, never presented as cloned speech.
                    var samples = new float[16000];
                    for (var frame = 0; frame < 8000; frame++)
                        samples[frame * 2] = samples[frame * 2 + 1] = frame < 6400 ? .1f * Mathf.Sin(frame * 2 * Mathf.PI * 440 / 16000) : 0;
                    source.volume = .05f; source.mute = false;
                    player.Play(new LovePlusAiSpeechAudio(samples, 16000, 2));
                }
                else if (speechRunMode == 3)
                {
                    var path = Path.Combine(Environment.GetEnvironmentVariable("LOVEPLUS_AI_SPEECH_RECORDINGS"), "girl-" + speechGirls[speechVoiceIndex] + ".wav");
                    source.volume = .05f; source.mute = false;
                    player.Play(LovePlusAiSpeechAudio.FromWave(File.ReadAllBytes(path)));
                }
                else
                {
                    panel.Input.text = "请简短地向我问好，再提醒我休息一下。";
                    Click(panel, "AI Send");
                }
                speechStage = 1; return;
            }
            if (speechStage == 1)
            {
                if (player.IsPlaying)
                {
                    Need(source.clip != null && !source.mute && source.volume > .001f, "Speech playback is muted or has no clip.");
                    if (!speechSeen)
                    {
                        var data = new float[source.clip.samples * source.clip.channels]; source.clip.GetData(data, 0);
                        Need(data.Any(value => Mathf.Abs(value) > .012f), "Speech audio contains no usable voice signal.");
                        speechLastAudio = new LovePlusAiSpeechAudio(data, source.clip.frequency, source.clip.channels);
                        if (speechRunMode == 2) ExportSpeech(Path.Combine(output, "girl-" + speechGirls[speechVoiceIndex] + ".wav"), speechLastAudio);
                    }
                    speechSeen = true;
                    if (speechLastCursor >= 0 && source.timeSamples > speechLastCursor) speechCursor = true;
                    speechLastCursor = source.timeSamples;
                    if (models.ActivePresentation.MouthOpenType != 0)
                    { speechMouth = true; if (speechClosed) speechReopened = true; }
                    else if (speechMouth) speechClosed = true;
                    var mouthSettled = !models.ActivePresentation.GazeState.Mouth.Active;
                    if (speechMouth && !speechCaptured && (speechRunMode != 3 || models.ActivePresentation.MouthOpenType != 0 && mouthSettled))
                    { Capture("speech-" + Get<int>("aiGirl") + "-playing", 720, 1600); speechCaptured = true; }
                    if (speechRunMode == 3 && speechClosed && models.ActivePresentation.MouthOpenType == 0 && mouthSettled && !speechClosedCaptured)
                    { Capture("speech-" + Get<int>("aiGirl") + "-closed", 360, 800); speechClosedCaptured = true; }
                    return;
                }
                if (panel.Busy) return;
                Need(speechSeen && speechCursor && speechMouth, "Speech did not play, advance its sample cursor or drive the mouth.");
                if (speechRunMode == 3) Need(speechClosed && speechReopened && speechCaptured && speechClosedCaptured,
                    "Recorded AI speech did not reach stable open/closed poses and reopen during playback.");
                player.Stop();
                Need(models.ActivePresentation.MouthOpenType == 0, "Mouth did not close after audio stopped.");
                Need(SourceState() == baseline, "Speech changed the source save.");
                string displayText = null, spokenText = null;
                if (speechRunMode == 2)
                {
                    var conversation = Get<LovePlusAiConversation>("aiConversation");
                    var history = (List<LovePlusAiMessage>)typeof(LovePlusAiConversation).GetField("history", Private).GetValue(conversation);
                    var reply = LovePlusAiReply.Parse(history.Last().content);
                    displayText = reply.text; spokenText = reply.text_ja;
                    Need(panel.Transcript.Contains(displayText) && !panel.Transcript.Contains(spokenText) &&
                        System.Text.RegularExpressions.Regex.IsMatch(spokenText, @"[\u3040-\u30ff]"), "Display is not Chinese-only or voice text is not Japanese.");
                    string fingerprint;
                    using (var sha = System.Security.Cryptography.SHA256.Create())
                        fingerprint = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(spokenText))).Replace("-", "").ToLowerInvariant();
                    Need(Get<LovePlusAiDiagnostics>("aiDiagnostics").Text.Contains(fingerprint), "TTS received a different text from the Japanese reply.");
                    Need(Get<LovePlusAiSettings>("aiSettings").speech.language == "ja", "TTS language is not Japanese.");
                }
                speechResults.Add(new { girl = Get<int>("aiGirl"), sampleRate = speechLastAudio.SampleRate, channels = speechLastAudio.Channels,
                    duration = speechLastAudio.Duration, played = speechSeen, cursor = speechCursor, mouth = speechMouth,
                    closedDuringSpeech = speechClosed, reopenedDuringSpeech = speechReopened,
                    display_zh = displayText, speech_ja = spokenText });
                if (speechRunMode >= 2 && ++speechVoiceIndex < speechGirls.Length) { speechStage = 0; return; }
                // Stop/cancel is tested with the existing decoded audio, without an extra paid cloud request.
                player.Play(speechLastAudio); Invoke("CancelAiTurn");
                Need(!player.IsPlaying && source.clip == null && models.ActivePresentation.MouthOpenType == 0, "Cancel retained voice/clip/mouth.");
                if (speechRunMode == 3)
                {
                    var root = new GameObject("AI mouth retirement fixture");
                    try
                    {
                        var writes = 0; var probe = root.AddComponent<LovePlusAiAudioPlayer>();
                        probe.Initialize(source, value => writes++); probe.Play(speechLastAudio); probe.Stop();
                        var stoppedWrites = writes;
                        typeof(LovePlusAiAudioPlayer).GetMethod("LateUpdate", Private).Invoke(probe, null);
                        probe.enabled = false; probe.Stop();
                        Need(writes == stoppedWrites, "Retired AI player still writes over the original mouth owner.");
                    }
                    finally { UnityEngine.Object.Destroy(root); }
                }
                Capture("speech-completed", 720, 1600); Invoke("ExitAiGirlfriend"); uiStage = 9;
            }
        }
        private static void ExportSpeech(string path, LovePlusAiSpeechAudio audio)
        {
            using var stream = File.Create(path); using var writer = new BinaryWriter(stream);
            void Id(string value) => writer.Write(System.Text.Encoding.ASCII.GetBytes(value));
            Id("RIFF"); writer.Write(36 + audio.Samples.Length * 2); Id("WAVEfmt "); writer.Write(16);
            writer.Write((short)1); writer.Write((short)audio.Channels); writer.Write(audio.SampleRate);
            writer.Write(audio.SampleRate * audio.Channels * 2); writer.Write((short)(audio.Channels * 2)); writer.Write((short)16);
            Id("data"); writer.Write(audio.Samples.Length * 2);
            foreach (var sample in audio.Samples) writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(sample * 32768), -32768, 32767));
        }
    }
}
