using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    // Used only by the isolated codec validation scene; absent from game scenes.
    public sealed class LovePlusVorbisSmokeProbe : MonoBehaviour
    {
        private IEnumerator Start()
        {
            var storage = Application.persistentDataPath;
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var files = activity.Call<AndroidJavaObject>("getFilesDir"))
                storage = files.Call<string>("getAbsolutePath");
#endif
            var root = Path.Combine(storage, "trial");
            while (!File.Exists(Path.Combine(root, "voice-test.json"))) yield return new WaitForSeconds(1);
            try
            {
                var result = Run(root);
                File.WriteAllText(Path.Combine(storage, "vorbis-unity-results.json"), result);
                UnityEngine.Debug.Log("LOVEPLUS_VORBIS_UNITY_OK: " + result);
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(storage, "vorbis-unity-results.json"),
                    JsonConvert.SerializeObject(new { success = false, error = error.ToString() }));
                UnityEngine.Debug.LogException(error);
            }
        }

        public static string Run(string root)
        {
            var rows = JArray.Parse(File.ReadAllText(Path.Combine(root, "voice-test.json")));
            var host = new GameObject("VorbisValidation");
            var sink = host.AddComponent<UnityScenarioPresentationSink>();
            var loader = host.AddComponent<LovePlusExternalScenarioVoiceLoader>();
            var measurements = new List<object>();
            double maximumError = 0;
            try
            {
                loader.PrepareIndexAsync(root).GetAwaiter().GetResult();
                loader.Initialize(sink);
                foreach (var row in rows)
                {
                    var id = row.Value<uint>("id");
                    var timer = Stopwatch.StartNew();
                    var clip = sink.VoiceResolver(id);
                    timer.Stop();
                    if (clip == null || clip.samples != row.Value<int>("frames") ||
                        clip.channels != row.Value<int>("channels") || clip.frequency != row.Value<int>("sampleRate"))
                        throw new InvalidDataException("Packed voice metadata mismatch: " + id);
                    if (sink.VoiceResolver(id) != clip) throw new Exception("Voice cache miss: " + id);
                    var pcm = new float[clip.samples * clip.channels];
                    if (!clip.GetData(pcm, 0)) throw new Exception("Cannot read AudioClip PCM.");
                    var reference = File.ReadAllBytes(Path.Combine(root, row.Value<string>("reference")));
                    // Fixtures contain raw PCM16 produced by official oggdec.
                    if (reference.Length != pcm.Length * 2) throw new Exception("Reference length mismatch.");
                    for (var i = 0; i < pcm.Length; i++)
                    {
                        var value = (short)(reference[i * 2] | reference[i * 2 + 1] << 8) / 32768.0;
                        maximumError = Math.Max(maximumError, Math.Abs(value - pcm[i]));
                    }
                    measurements.Add(new { id, resolveMs = timer.Elapsed.TotalMilliseconds,
                        frames = clip.samples, channels = clip.channels, sampleRate = clip.frequency });
                }
                if (maximumError > 0.0001) throw new Exception("PCM differs from reference: " + maximumError);
                var rejected = false;
                try { LovePlusVorbisDecoder.Decode(new byte[] { 0, 1, 2 }, "invalid", 1, 1, 32000); }
                catch (InvalidDataException) { rejected = true; }
                if (!rejected) throw new Exception("Malformed codec input accepted.");
                return JsonConvert.SerializeObject(new { success = true, device = SystemInfo.deviceModel,
                    unityVersion = Application.unityVersion, samples = rows.Count, maximumError,
                    scope = "Packed voice resolver + native libvorbis + AudioClip.SetData/GetData + cache; no speaker or scene lip-sync claim",
                    measurements }, Formatting.Indented);
            }
            finally
            {
                if (Application.isPlaying) Destroy(host);
                else DestroyImmediate(host);
            }
        }
    }
}
