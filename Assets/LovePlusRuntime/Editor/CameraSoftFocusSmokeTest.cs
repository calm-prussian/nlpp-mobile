using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CameraSoftFocusSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
            Debug.Log("LOVEPLUS_CAMERA_SOFT_FOCUS_PASS: 96 complete original pixel buffers; 2 actual filter pipelines.");
        }
        public static void RunAll(string root)
        {
            var fixture = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/camera_soft_focus_native.json")));
            for (var filter = 0; filter < 2; filter++)
            {
                var descriptor = fixture["effects"][filter + 1]["descriptors"][0];
                if ((uint)descriptor[0] != 7 || (uint)descriptor[1] != (filter == 0 ? 0x41000000u : 0x40400000u))
                    throw new InvalidOperationException("Original soft focus pipeline differs.");
            }
            foreach (var row in fixture["rows"])
            {
                var input = Convert.FromBase64String((string)row["source"]);
                var preserved = (byte[])input.Clone();
                var actual = LovePlusCameraSoftFocus.Apply(input, (int)row["width"], (int)row["height"], (int)row["radius"]);
                if (!actual.SequenceEqual(Convert.FromBase64String((string)row["result"])) || !preserved.SequenceEqual(input))
                    throw new InvalidOperationException("Original1dbc54 pixels differ: " + row);
            }
        }
    }
}
