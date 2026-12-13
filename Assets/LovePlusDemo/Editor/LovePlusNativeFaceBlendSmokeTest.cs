using System;
using System.IO;
using System.IO.Compression;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeFaceBlendSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var samples = 0;
            var packed = JObject.Parse(File.ReadAllText("build/native-motion/face-blend-fixtures-compressed.json"));
            using var bytes = new MemoryStream(Convert.FromBase64String((string)packed["gzip_base64"]));
            using var gzip = new GZipStream(bytes, CompressionMode.Decompress);
            using var reader = new StreamReader(gzip);
            foreach (var sequence in JArray.Parse(reader.ReadToEnd()))
            {
                var state = new LovePlusNativeFaceBlendState();
                foreach (var step in sequence)
                {
                    if (step["return_source"] != null) state.ReturnResource = (string)step["return_source"];
                    if (step["source"] != null) state.Request((string)step["source"], (float)step["blend"], (float?)step["hold"] ?? 0);
                    else state.Tick((float)step["milliseconds"]);
                    var expected = step["expected"];
                    if (state.Source != (string)expected["sources"][0] ||
                        (state.Destination ?? "0") != (string)expected["sources"][1] ||
                        Math.Abs(state.Weight - (float)expected["weight"]) > .000001f ||
                        Math.Abs(state.Duration - (float)expected["duration"]) > .000001f ||
                        Math.Abs(state.Elapsed - (float)expected["elapsed"]) > .000001f ||
                        state.Active != (bool)expected["active"] || state.HoldRemaining != (int)expected["hold"])
                        throw new InvalidOperationException($"Native face descriptor mismatch at {samples}: {step}");
                    samples++;
                }
            }
            Debug.Log($"LOVEPLUS_NATIVE_FACE_BLEND_OK: samples={samples}, original descriptors and interrupted clocks");
        }
    }
}
