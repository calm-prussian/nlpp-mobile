using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Models;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo.Editor
{
    public static class PhotographyReadbackLayoutSmokeTest
    {
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("PhotographyReadbackLayoutSmokeTest_PASS: " +
            Verify(Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, ".."))));

        public static int Verify(string root)
        {
            var document = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_readback_layout_native.json")));
            var source = new byte[256 * 512 * 4];
            for (var y = 0; y < 512; y++)
            for (var x = 0; x < 256; x++)
            {
                var i = (y * 256 + x) * 4;
                source[i] = (byte)x;
                source[i + 1] = (byte)y;
                source[i + 2] = (byte)((y >> 8) | ((x ^ y) << 1));
                source[i + 3] = (byte)(x + y);
            }
            foreach (var row in document["cases"])
            {
                var orientation = (int)row["orientation"];
                var actual = LovePlusPhotographyReadbackLayout.TransformBgraReadback(source, orientation);
                using (var sha = SHA256.Create())
                    Need(string.Concat(sha.ComputeHash(actual).Select(value => value.ToString("x2"))) ==
                        (string)row["output_sha256"], "Original entire-buffer orientation/crop differs.");
                foreach (var sample in row["samples"])
                {
                    var exists = LovePlusPhotographyReadbackLayout.TryGetSourcePixel(orientation,
                        (int)sample["x"], (int)sample["y"], out var x, out var y);
                    var point = sample["source"] as JArray;
                    Need(exists == (point != null) && (!exists || x == (int)point[0] && y == (int)point[1]),
                        "Original pixel source coordinate differs.");
                }
                for (var y = 0; y < 240; y++)
                for (var x = 0; x < 320; x++)
                {
                    var found = LovePlusPhotographyReadbackLayout.TryGetPhotoSourceUv(orientation,
                        (x + .5) / 320, (y + .5) / 240, out var u, out var v);
                    var direct = LovePlusPhotographyReadbackLayout.TryGetSourcePixel(orientation, x + 96, y + 8,
                        out var sx, out var sy);
                    Need(found == direct && (!found || Math.Abs(u * 256 - sx - .5) < 1e-8 &&
                        Math.Abs(v * 512 - sy - .5) < 1e-8), "Photo/mask resampling coordinate differs.");
                }
            }
            return 393216;
        }
        private static void Need(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
    }
}
