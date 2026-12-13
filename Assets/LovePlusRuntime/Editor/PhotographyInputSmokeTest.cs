using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PhotographyInputSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_INPUT_PASS:3120 original Task88 input updates.");
        }
        public static void RunAll(string root)
        {
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_input_native.json")));
            foreach (var row in data["rows"])
            {
                var input = new LovePlusPhotographyInput((float)row["elapsed"]);
                input.ObserveRecognitionActive((int)row["active"] != 0);
                var restart = input.Update((int)row["present"] != 0, (int)row["ready"] != 0,
                    (int)row["event"], row["samples"].Values<int>().ToArray(), (float)row["delta"]);
                if (input.RecognizedEvent != (byte)row["recognized"] ||
                    input.SustainedAmplitudeSeconds != (float)row["after_elapsed"] ||
                    input.SustainedAmplitude != ((int)row["after"][1] != 0) ||
                    input.EventFifteenWithAmplitude != ((int)row["after"][2] != 0) ||
                    restart != row["calls"].Any())
                    throw new Exception("Original 1864ac differs: " + row);
            }
        }
    }
}
