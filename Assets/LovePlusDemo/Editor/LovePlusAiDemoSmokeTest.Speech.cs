using System;
using System.IO;
using System.Text;
using LovePlus.AI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusAiDemoSmokeTest
    {
        private static byte[] SpeechWave(int rate = 16000, int channels = 2)
        {
            using var stream = new MemoryStream(); using var writer = new BinaryWriter(stream);
            void Id(string value) => writer.Write(Encoding.ASCII.GetBytes(value));
            Id("RIFF"); writer.Write(0); Id("WAVE");
            Id("JUNK"); writer.Write(1); writer.Write((byte)7); writer.Write((byte)0);
            Id("fmt "); writer.Write(16); writer.Write((short)1); writer.Write((short)channels);
            writer.Write(rate); writer.Write(rate * channels * 2); writer.Write((short)(channels * 2)); writer.Write((short)16);
            Id("data"); writer.Write(8); writer.Write(short.MinValue); writer.Write(short.MaxValue); writer.Write((short)0); writer.Write((short)4096);
            writer.Flush(); stream.Position = 4; writer.Write((int)stream.Length - 8); writer.Flush(); return stream.ToArray();
        }
        private static void SpeechContracts()
        {
            LipSyncContracts();
            var settings = new LovePlusAiSpeechSettings { enabled = true, protocol = "tencent-mps", endpoint = "https://mps.tencentcloudapi.com/",
                engine = "another-engine", model = "another-speech-model", secret_id = "fixture-id", secret_key = "fixture-secret-key",
                voice_ids = new[] { "fixture-manaka", "fixture-rinko", "fixture-nene" },
                extra_body = JObject.Parse("{\"Text\":\"stale\",\"VoiceId\":\"wrong\",\"ExtParam\":{\"engine\":\"wrong\",\"synExt\":{\"model\":\"wrong\",\"speed\":0.8}}}") };
            var config = new LovePlusAiSettings { chat = new LovePlusAiChatSettings { base_url = "http://localhost:1234/v1", model = "test" }, speech = settings };
            config.Validate();
            for (var girl = 0; girl < 3; girl++)
            {
                var body = LovePlusTencentMpsSpeech.BuildRequest(settings, girl, "你好");
                var ext = JObject.Parse((string)body["ExtParam"]);
                Need((string)body["Text"] == "你好" && (string)body["VoiceId"] == settings.voice_ids[girl] &&
                    (string)body["Output"]?["Type"] == "data" && (string)ext["engine"] == settings.engine &&
                    (string)ext["synExt"]?["model"] == settings.model && (double)ext["synExt"]["speed"] == .8,
                    "Speech provider configuration or girl mapping was not authoritative.");
            }
            var headers = LovePlusTencentMpsSpeech.Sign(settings.endpoint, "{\"Text\":\"你好\"}", settings.secret_id, settings.secret_key, null, 1551113065);
            // Independently calculated using Python's hmac/hashlib and Tencent's TC3 canonical request rules.
            Need(headers["Authorization"].EndsWith("Signature=7db53c59f15b439642ed34cae2b1a7017f479961767d816d2a5538495aacbdc7") &&
                headers["Authorization"].Contains("/2019-02-25/mps/tc3_request") && !headers.ContainsKey("X-TC-Token"), "TC3 signature or UTC day is wrong.");
            Need(LovePlusTencentMpsSpeech.Sign(settings.endpoint, "{}", "id", "key", "fixture-token", 1551113065)["X-TC-Token"] == "fixture-token", "Temporary credentials unsupported.");
            var wave = SpeechWave(); var audio = LovePlusAiSpeechAudio.FromWave(wave);
            Need(audio.SampleRate == 16000 && audio.Channels == 2 && audio.Samples[0] == -1 && audio.Samples[1] > .99f &&
                Math.Abs(audio.Duration - .000125) < .000001, "WAV channels, sample rate or PCM sign were lost.");
            var json = JsonConvert.SerializeObject(new { Response = new { ErrorCode = 0, AudioData = Convert.ToBase64String(wave) } });
            Need(LovePlusTencentMpsSpeech.Decode(json).Samples.Length == 4, "Tencent base64 WAV did not decode.");
            Reject(() => LovePlusAiSpeechAudio.FromWave(new byte[44]));
            var truncated = (byte[])wave.Clone(); Array.Resize(ref truncated, truncated.Length - 1);
            Reject(() => LovePlusAiSpeechAudio.FromWave(truncated));
            var malformed = (byte[])wave.Clone(); malformed[30] = 3;
            Reject(() => LovePlusAiSpeechAudio.FromWave(malformed));
            Reject(() => new LovePlusAiSpeechAudio(new[] { float.NaN }));
            Reject(() => new LovePlusAiSpeechAudio(new float[8000 * 61], 8000));
            Reject(() => LovePlusTencentMpsSpeech.Decode("{\"Response\":{\"ErrorCode\":0,\"AudioUrl\":\"https://example.invalid/audio.wav\"}}"));
            try { LovePlusTencentMpsSpeech.Decode("{\"Response\":{\"Error\":{\"Code\":\"AuthFailure\",\"Message\":\"fixture-secret-key\"}}}"); throw new Exception("Provider error accepted."); }
            catch (LovePlusAiServiceException error) { Need(!error.Message.Contains(settings.secret_key), "Provider error echoed credentials."); }
            var diagnostic = new LovePlusAiDiagnostics(settings.secret_id, settings.secret_key, "fixture-token");
            diagnostic.Add("request", new { SecretId = settings.secret_id, SecretKey = settings.secret_key, session_token = "fixture-token" });
            Need(!diagnostic.Text.Contains(settings.secret_id) && !diagnostic.Text.Contains(settings.secret_key) && !diagnostic.Text.Contains("fixture-token"), "Speech credentials leaked in diagnostics.");
        }
    }
}
