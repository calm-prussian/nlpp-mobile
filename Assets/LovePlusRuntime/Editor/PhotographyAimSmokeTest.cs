using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PhotographyAimSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_AIM_PASS:192 original animated-region ray cases.");
        }
        public static void RunAll(string root)
        {
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_aim_native.json")));
            foreach (var row in data["rows"])
            {
                var actual = LovePlusPhotographyAim.Observe(row["position"].Values<float>().ToArray(),
                    row["target"].Values<float>().ToArray(), row["bones"].Select(m => m.Values<float>().ToArray()).ToArray());
                if (!actual.SequenceEqual(row["hits"].Values<int>().Select(x => x != 0)))
                    throw new Exception("Original 1ce458 ray differs: " + row);
            }
        }
    }
}
