#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class NativeSoundEnvelopeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/sound_envelope_native.json"));
            var checks = 0;
            foreach (var row in document["rows"])
            {
                var start = new LovePlusNativeSoundEnvelope();
                var volume = new LovePlusNativeSoundEnvelope();
                var kind = (string)row["kind"];
                start.BeginFadeIn(kind == "start" ? (int)row["frames"] : 30);
                if (kind == "independent-volume") volume.Retarget(.5f, 10, 0);
                if (row["volume_gain"] != null) volume.Retarget((float)row["volume_gain"], 0, 0);
                if (kind == "release")
                {
                    var age = (int)row["start_age"];
                    Check(start, volume, age, row["before"], ref checks);
                    if ((int)row["frames"] == 0)
                    {
                        Need((int)row["steps"][0]["state"]["immediate_stops"] == 1,
                            "Original zero-frame release did not retire through its virtual callback.");
                        start.BeginRelease(0, age);
                        Need(start.AtFrame(0) == 0, "Retired voice still exposes nonzero output.");
                        continue;
                    }
                    start.BeginRelease((int)row["frames"], age);
                }
                foreach (var step in row["steps"])
                    Check(start, volume, (int)step["at_frame"], step["state"], ref checks);
            }
            Need(document["rows"].Count() == 44, "Original envelope case matrix changed.");
            Debug.Log("LOVEPLUS_NATIVE_SOUND_ENVELOPE_OK cases=44 checks=" + checks);
        }

        private static void Check(LovePlusNativeSoundEnvelope start, LovePlusNativeSoundEnvelope volume,
            int frame, JToken state, ref int checks)
        {
            void Record(LovePlusNativeSoundEnvelope envelope, string key)
            {
                var native = state[key];
                Need(Bits(envelope.From) == (uint)native["from_bits"] &&
                    Bits(envelope.Target) == (uint)native["target_bits"] && envelope.Frames == (int)native["frames"],
                    "Original " + key + " envelope fields differ at frame " + frame);
            }
            Record(start, "start"); Record(volume, "volume");
            Need(Bits(start.AtFrame(frame) * volume.AtFrame(frame)) == (uint)state["output_bits"],
                "Original independent envelope output bits differ at frame " + frame +
                ": actual=" + Bits(start.AtFrame(frame) * volume.AtFrame(frame)).ToString("x8") + " original=" +
                ((uint)state["output_bits"]).ToString("x8") + " state=" + state);
            checks += 7;
        }
        private static uint Bits(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
#endif
