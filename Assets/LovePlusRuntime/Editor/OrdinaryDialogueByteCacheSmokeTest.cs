using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class OrdinaryDialogueByteCacheSmokeTest
    {
        public static void RunFromCommandLine()
        {
            OrdinaryDialogueCacheSmokeTest.RunFromCommandLine();
            var document = JObject.Parse(File.ReadAllText("tools/data/dialogue_cache_native.json"));
            var count = 0;
            foreach (var row in document["byte_bounds"])
            {
                var body = Convert.FromBase64String((string)row["text_base64"]);
                var name = Convert.FromBase64String((string)row["name_base64"]);
                var text = new SceneDataText { index = 0, value = Encoding.UTF8.GetString(body),
                    native_utf8_base64 = Convert.ToBase64String(body), native_utf8_byte_length = body.Length };
                var speaker = new SceneDataText { index = 1, value = Encoding.UTF8.GetString(name),
                    native_utf8_base64 = Convert.ToBase64String(name), native_utf8_byte_length = name.Length };
                var obj = LovePlus.Content.LovePlusCatalogJson.Deserialize<SceneDataObject>(
                    Newtonsoft.Json.JsonConvert.SerializeObject(new SceneDataObject { texts = new[] { text, speaker } }));
                var line = Line(text.value, speaker.value, obj.NativeTextBytesAt(0), obj.NativeTextBytesAt(1));
                var cache = new LovePlusOrdinaryDialogueCache();
                cache.Capture(line);
                var expectedBody = Convert.FromBase64String((string)row["captured"]["text"]["prefix_base64"]);
                var expectedName = Convert.FromBase64String((string)row["captured"]["name"]["prefix_base64"]);
                Require(cache.NativeTextPrefix.SequenceEqual(expectedBody) && cache.NativeSpeakerPrefix.SequenceEqual(expectedName),
                    "Native cache prefix/NUL differs from the original ARM copy.");
                if (line.NativeTextUtf8.Length > 0) line.NativeTextUtf8[0] ^= 0xff;
                if (line.NativeSpeakerUtf8.Length > 0) line.NativeSpeakerUtf8[0] ^= 0xff;
                var returnedPrefix = cache.NativeTextPrefix; returnedPrefix[0] ^= 0xff;
                Require(cache.NativeTextPrefix.SequenceEqual(expectedBody) && cache.NativeSpeakerPrefix.SequenceEqual(expectedName),
                    "Native cache bytes alias their source or a returned prefix.");
                var sink = new Sink();
                Require(cache.Replay(sink), "Known byte cache did not replay.");
                Require(sink.Line.Text == text.value && sink.Line.Speaker == speaker.value &&
                    sink.Line.NativeTextUtf8.SequenceEqual(body) && sink.Line.NativeSpeakerUtf8.SequenceEqual(name),
                    "Native byte evidence truncated the Unicode display adaptation or lost its source bytes.");
                cache.Disable(); cache.Capture(Line("ignored", "", null, null));
                Require(cache.NativeTextPrefix.SequenceEqual(expectedBody), "Disabled capture replaced native bytes.");
                cache.Enable();
                var silent = Line("silent", "", null, null); Set(silent, "VoiceCues", Array.Empty<SceneVoiceCue>());
                cache.Capture(silent);
                Require(!cache.Ready && cache.NativeTextPrefix == null && cache.NativeSpeakerPrefix == null,
                    "Silent dialogue retained an active native payload.");
                cache.Capture(Line("legacy Unicode", "名字", null, null));
                Require(cache.Ready && cache.NativeTextPrefix == null && cache.NativeSpeakerPrefix == null,
                    "Legacy Unicode-only data manufactured native bytes.");
                count++;
            }
            VerifyRejectedMetadata();
            VerifyActualPack();
            Debug.Log("LOVEPLUS_ORDINARY_DIALOGUE_BYTES_OK: " + count +
                " original ARM byte boundaries; strict raw identity, copied payload isolation, unchanged full Unicode and actual enhanced SceneData pack.");
        }

        private static void VerifyRejectedMetadata()
        {
            foreach (var text in new[]
            {
                new SceneDataText { value = "a", native_utf8_byte_length = 1 },
                new SceneDataText { value = "a", native_utf8_base64 = "YQ==" },
                new SceneDataText { value = "a", native_utf8_base64 = "YQ==", native_utf8_byte_length = 2 },
                new SceneDataText { value = "b", native_utf8_base64 = "YQ==", native_utf8_byte_length = 1 },
                new SceneDataText { value = "a", native_utf8_base64 = "!invalid!", native_utf8_byte_length = 1 },
                new SceneDataText { value = "a", native_utf8_base64 = "/w==", native_utf8_byte_length = 1 }
            })
            {
                var rejected = false;
                try { new SceneDataObject { texts = new[] { text } }.NativeTextBytesAt(0); }
                catch (FormatException) { rejected = true; }
                Require(rejected, "Malformed native byte metadata was accepted.");
            }
        }

        private static void VerifyActualPack()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_CACHE_NATIVE_SCENE_ROOT") ??
                "build/dbin2-bytes-20261031/scene-data";
            using var reader = new SceneDataPackReader(File.ReadAllText(Path.Combine(root, "scene_data_index_v1.json")),
                Path.Combine(root, "loveplus_scene_data_v1.pack"));
            var obj = reader.ReadScene("lp2:script:t095").RequireObject(0);
            var actual = new SceneDataPresentationBinding(obj).RequireDialogueRecord(0);
            Require(actual.NativeTextUtf8 != null && actual.NativeSpeakerUtf8 != null &&
                Encoding.UTF8.GetString(actual.NativeTextUtf8) == actual.Text &&
                Encoding.UTF8.GetString(actual.NativeSpeakerUtf8) == actual.Speaker,
                "Actual raw DBIN2/SceneData binding lost its matched byte identity.");
            var cache = new LovePlusOrdinaryDialogueCache(); cache.Capture(actual);
            var sink = new Sink(); Require(cache.Replay(sink), "Actual prepared SceneData line did not replay.");
            Require(sink.Line.Text == actual.Text && sink.Line.Speaker == actual.Speaker,
                "Actual translated line changed during byte-aware cache replay.");
        }

        private static SceneDialogueLine Line(string body, string name, byte[] bodyBytes, byte[] nameBytes)
        {
            var line = new SceneDialogueLine();
            Set(line, "Text", body); Set(line, "Speaker", name);
            Set(line, "NativeTextUtf8", bodyBytes); Set(line, "NativeSpeakerUtf8", nameBytes);
            var cue = new SceneVoiceCue(); Set(cue, "VoiceId", 1u);
            Set(line, "VoiceCues", new[] { cue });
            return line;
        }
        private static void Set(object owner, string property, object value) =>
            owner.GetType().GetProperty(property).SetValue(owner, value);
        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private sealed class Sink : IScenarioPresentationSink, IScenarioVoiceSequenceSink
        {
            public SceneDialogueLine Line;
            public void ShowDialogue(SceneDialogueLine line) { Line = line; }
            public void PlayVoiceSequence(IReadOnlyList<SceneVoiceCue> cues) { }
            public void StopVoiceSequence() { }
            public void PlayVoice(uint id) { }
            public void PlayMotion(uint selector, bool queued) { }
            public void SetFace(uint selector, bool queued) { }
            public void SetBackground(uint selector) { }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
        }
    }
}
