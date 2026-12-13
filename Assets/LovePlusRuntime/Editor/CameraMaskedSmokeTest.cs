using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CameraMaskedSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CAMERA_MASKED_PASS:96 complete original pipelines with independent Scene 9 input.");
        }

        public static void RunAll(string root)
        {
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/camera_masked_native.json")));
            foreach (var row in data["rows"])
            {
                var input = Swap(Convert.FromBase64String((string)row["source"]));
                var mask = Swap(Convert.FromBase64String((string)row["raw_mask"]));
                var originalInput = (byte[])input.Clone();
                var originalMask = (byte[])mask.Clone();
                var actual = Swap(LovePlusCameraMasked.Apply(input, mask, (int)row["width"], (int)row["height"], (int)row["item"]));
                var expected = Convert.FromBase64String((string)row["result"]);
                if (!actual.SequenceEqual(expected))
                {
                    var at = Enumerable.Range(0, actual.Length).First(i => actual[i] != expected[i]);
                    throw new Exception("Original masked pipeline differs at " + at + ": " + actual[at] + "/" + expected[at] + " " + row);
                }
                if (!input.SequenceEqual(originalInput) || !mask.SequenceEqual(originalMask))
                    throw new Exception("Camera filter modified a source readback.");
            }
        }

        private static byte[] Swap(byte[] value)
        {
            for (var i = 0; i < value.Length; i += 4)
            {
                var c = value[i];
                value[i] = value[i + 2];
                value[i + 2] = c;
            }
            return value;
        }
    }
}
