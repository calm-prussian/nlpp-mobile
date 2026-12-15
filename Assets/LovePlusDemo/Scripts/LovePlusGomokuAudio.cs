using System.Collections;
using UnityEngine;

namespace LovePlus.Demo
{
    internal sealed class LovePlusGomokuAudio : MonoBehaviour
    {
        internal enum Cue { Black, White, Undo, Win, Loss, Draw }

        private const int SampleRate = 24000;
        private readonly AudioClip[] clips = new AudioClip[(int)Cue.Draw + 1];
        private AudioSource source;

        internal void Play(Cue cue, float volume, float delaySeconds = 0f)
        {
            if (!Application.isPlaying || volume <= 0f)
                return;

            if (delaySeconds > 0f)
                StartCoroutine(PlayAfterDelay(cue, volume, delaySeconds));
            else
                PlayNow(cue, volume);
        }

        private IEnumerator PlayAfterDelay(Cue cue, float volume, float delaySeconds)
        {
            yield return new WaitForSecondsRealtime(delaySeconds);
            PlayNow(cue, volume);
        }

        private void PlayNow(Cue cue, float volume)
        {
            if (!source)
            {
                source = gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
            }

            int index = (int)cue;
            if (!clips[index])
                clips[index] = CreateClip(cue);
            source.PlayOneShot(clips[index], Mathf.Clamp01(volume));
        }

        private void OnDestroy()
        {
            foreach (var clip in clips)
                if (clip)
                    Destroy(clip);
        }

        private static AudioClip CreateClip(Cue cue)
        {
            float[] frequencies = cue switch
            {
                Cue.Black => new[] { 770f },
                Cue.White => new[] { 1040f },
                Cue.Undo => new[] { 620f, 440f },
                Cue.Win => new[] { 523.25f, 659.25f, 783.99f, 1046.50f },
                Cue.Loss => new[] { 523.25f, 415.30f, 349.23f },
                _ => new[] { 523.25f, 587.33f, 523.25f },
            };
            bool stone = cue == Cue.Black || cue == Cue.White;
            bool undo = cue == Cue.Undo;
            int spacing = SampleRate * (undo ? 45 : 110) / 1000;
            int length = SampleRate * (stone ? 64 : undo ? 68 : 205) / 1000;
            var samples = new float[(frequencies.Length - 1) * spacing + length];
            for (int note = 0; note < frequencies.Length; note++)
            {
                float step = frequencies[note] * 2f * Mathf.PI / SampleRate;
                for (int i = 0; i < length; i++)
                {
                    float t = (float)i / length;
                    float envelope = Mathf.Clamp01(t * 48f) * Mathf.Exp(-5f * t)
                        * Mathf.Clamp01((1f - t) * 12f);
                    float phase = i * step;
                    float overtone = stone ? 2.63f : 2f;
                    float amplitude = stone ? 0.44f : 0.30f;
                    samples[note * spacing + i] += amplitude * envelope *
                        (Mathf.Sin(phase) + 0.28f * Mathf.Sin(phase * overtone));
                }
            }

            var clip = AudioClip.Create($"Gomoku {cue}", samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
