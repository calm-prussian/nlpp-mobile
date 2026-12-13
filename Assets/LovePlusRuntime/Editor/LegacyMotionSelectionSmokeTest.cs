using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyMotionSelectionSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_MOTION_SELECTION_PASS checks=" + Verify());
        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/legacy_motion_selection_native.json"));
            var motions = proof["motions"].Select(x => (byte)x).ToArray();
            var checks = 0;
            foreach (var row in proof["rows"])
            {
                var actual = LovePlusLegacyMotionSelection.Candidates(motions, (uint)row[1], (uint)row[0], (uint)row[2], (byte)row[3], (int)row[4]);
                if (!actual.SequenceEqual(row[5].Select(x => (int)x)))
                    throw new InvalidOperationException("Original556994 ordered candidates differ: " + row + " actual=" + string.Join(",", actual));
                var selected = LovePlusLegacyMotionSelection.Select(motions, (uint)row[1], (uint)row[0], (uint)row[2], (byte)row[3], (int)row[4], bound => 0);
                if (unchecked((uint)selected) != (uint)row[6]) throw new InvalidOperationException("Original556994 selection differs.");
                checks++;
            }
            return checks;
        }
    }
}
