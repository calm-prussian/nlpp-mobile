using System;
using System.Collections.Generic;
using LovePlus.AI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusAiDemoSmokeTest
    {
        private static void LipSyncContracts()
        {
            // Repro: the old fixed .012 RMS gate stays open across the quiet syllable valleys.
            // Require a visible close/reopen while retaining the same pattern across voice gain/rate/channels.
            foreach (var rate in new[] { 16000, 24000, 44100 })
            foreach (var channels in new[] { 1, 2 })
            {
                LovePlusAiLipSyncTrack baselineTrack = null;
                foreach (var gain in new[] { .05f, .4f, .9f })
                {
                    var samples = new float[rate * channels];
                    for (var frame = 0; frame < rate; frame++)
                    {
                        var time = (double)frame / rate;
                        var amplitude = time < .1 || time >= .8 ? 0 : time < .3 || time >= .5 && time < .7 ? 1 : .15;
                        var signal = (float)(gain * amplitude * Math.Sin(2 * Math.PI * 200 * time));
                        for (var channel = 0; channel < channels; channel++) samples[frame * channels + channel] = channel == 0 ? signal : -signal;
                    }
                    var track = new LovePlusAiLipSyncTrack(new LovePlusAiSpeechAudio(samples, rate, channels));
                    Need(track.MouthAt(rate / 20) == 0 && track.MouthAt(rate / 5) == 3 &&
                        track.MouthAt(rate * 4 / 10) == 0 && track.MouthAt(rate * 6 / 10) == 3 && track.MouthAt(rate * 9 / 10) == 0,
                        "AI mouth remained open through syllable valleys or lost speech/silence timing.");
                    Need(track.MouthAt(-1) == 0 && track.MouthAt(rate) == 0, "AI mouth stayed open outside audio.");
                    if (baselineTrack != null)
                        for (var frame = 0; frame < rate; frame++)
                            Need(track.MouthAt(frame) == baselineTrack.MouthAt(frame), "Voice gain changed AI mouth timing.");
                    baselineTrack = track;
                }
            }
            var silence = new LovePlusAiLipSyncTrack(new LovePlusAiSpeechAudio(new float[8001], 8000), "おはよう");
            Need(silence.MouthAt(0) == 0 && silence.MouthAt(8000) == 0, "Silence or partial analysis window opened the mouth.");
            var chatter = new float[24000];
            for (var i = 0; i < chatter.Length; i++) chatter[i] = i / 480 % 2 == 0 ? .4f : 0;
            var restrained = new LovePlusAiLipSyncTrack(new LovePlusAiSpeechAudio(chatter));
            var lastChange = -2400; var previous = 0;
            for (var frame = 0; frame < chatter.Length; frame++)
            {
                var next = restrained.MouthAt(frame);
                if (next == previous) continue;
                Need(frame - lastChange >= 2400, "AI mouth chatters faster than the face transition.");
                lastChange = frame; previous = next;
            }
            var sustained = new float[24000]; Array.Fill(sustained, .2f);
            var held = new LovePlusAiLipSyncTrack(new LovePlusAiSpeechAudio(sustained));
            Need(held.MouthAt(12000) == 3 && held.MouthAt(23999) == 3, "Sustained audio acquired an artificial talking rhythm.");

            // Hybrid Japanese 5-vowel lip-sync contracts (AI Demo only):
            const int jpRate = 24000;
            var jpSamples = new float[jpRate * 2]; // 2.0s mono
            for (var frame = 0; frame < jpSamples.Length; frame++)
            {
                var t = (double)frame / jpRate;
                // Clause 1: 0.12s..0.92s ("あいうえお"), Pause: 0.92s..1.12s, Clause 2: 1.12s..1.80s ("まったね")
                var active = (t >= 0.12 && t < 0.92) || (t >= 1.12 && t < 1.80);
                jpSamples[frame] = active ? (float)(0.35 * Math.Sin(2 * Math.PI * 220 * t)) : 0f;
            }
            var jpTrack = new LovePlusAiLipSyncTrack(new LovePlusAiSpeechAudio(jpSamples, jpRate, 1), "あいうえお、まったね！");
            Need(jpTrack.MouthAt((int)(0.04 * jpRate)) == 0 &&
                 jpTrack.MouthAt((int)(1.02 * jpRate)) == 0 &&
                 jpTrack.MouthAt((int)(1.92 * jpRate)) == 0,
                 "Japanese lip-sync moved during leading, comma, or trailing silence.");

            var seenVowels = new HashSet<int>();
            for (var frame = (int)(0.14 * jpRate); frame < (int)(0.90 * jpRate); frame += jpRate / 50)
            {
                var m = jpTrack.MouthAt(frame);
                Need(m >= 0 && m <= 5, "Mouth index exceeded native 0..5 range.");
                if (m > 0) seenVowels.Add(m);
            }
            Need(seenVowels.Contains(1) && seenVowels.Contains(2) && seenVowels.Contains(3) &&
                 seenVowels.Contains(4) && seenVowels.Contains(5),
                 "Japanese 5-vowel track did not articulate all five native vowels (1..5): count=" + seenVowels.Count);

            var hasSokuonClose = false;
            for (var frame = (int)(1.25 * jpRate); frame < (int)(1.60 * jpRate); frame += jpRate / 50)
                if (jpTrack.MouthAt(frame) == 0) hasSokuonClose = true;
            Need(hasSokuonClose, "Sokuon (っ) in continuous speech did not close the mouth.");
        }
    }
}
