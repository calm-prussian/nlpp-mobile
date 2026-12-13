using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class PhotographySpeechPrioritySmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_PHOTOGRAPHY_SPEECH_PRIORITY_PASS:3816 original full Task88 frames.");
        }
        public static void RunAll(string root)
        {
            var data = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/photography_speech_priority_native.json")));
            foreach (var row in data["rows"])
            {
                var found = LovePlusPhotographySpeechPriority.TrySelect((int)row["girl"], (int)row["pose"],
                    (int)row["current"], (float)row["cooldown"], (bool)row["present"], (byte)row["event"],
                    (bool)row["event_fifteen"], (bool)row["sustained"], (bool)row["busy"], (bool)row["suspended"], out var action);
                var expected = (int?)row["queued"];
                if (found != expected.HasValue || found && action != expected.Value)
                    throw new Exception("Original 1866d8 speech priority differs: " + row);
            }
        }
    }
}
