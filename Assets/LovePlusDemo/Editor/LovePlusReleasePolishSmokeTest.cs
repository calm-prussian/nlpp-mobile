using System;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusReleasePolishSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var host = new GameObject("Music gain isolation test");
            try
            {
                var effect = host.AddComponent<AudioSource>();
                var music = LovePlusBgmOutputGain.CreateSource(host.transform);
                var filter = music.GetComponent<LovePlusBgmOutputGain>();
                Require(filter != null && effect.GetComponent<LovePlusBgmOutputGain>() == null,
                    "Only the dedicated music source receives gain");
                var samples = new[] { 0f, .1f, -.1f, .5f, -.5f, 1f, -1f };
                typeof(LovePlusBgmOutputGain).GetMethod("OnAudioFilterRead",
                    BindingFlags.NonPublic | BindingFlags.Instance).Invoke(filter, new object[] { samples, 1 });
                Require(samples[0] == 0 && Mathf.Abs(samples[1] / .1f - Mathf.Pow(10, 2f / 20)) < .00001f,
                    "Silence stays silent and quiet music receives +2 dB");
                Require(samples[1] == -samples[2] && samples[3] == -samples[4] &&
                    samples[5] < 1 && samples[6] > -1, "Symmetric peak protection");
                music.volume = 0;
                Require(music.volume == 0 && effect.volume == 1, "Music retains independent user mute");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
            typeof(LovePlusGameSettingsSmokeTest).GetMethod("RunAll",
                BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            LovePlusDreamGalleryUiSmokeTest.RunFromCommandLine();
            LovePlusSpecialGalleryUiSmokeTest.RunFromCommandLine();
            Debug.Log("LOVEPLUS_RELEASE_POLISH_OK: music gain, settings, all recall galleries, progress preservation");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
