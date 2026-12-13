using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacySkinshipPointsSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_SKINSHIP_POINTS_PASS checks=" + Verify());
        public static int Verify()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/legacy_skinship_points_native.json"));
            var checks = 0;
            foreach (var row in proof["rows"])
            {
                var before = row["before"];
                var owner = new LovePlusLegacySkinshipPoints((short)before["first"], (short)before["second"],
                    (sbyte)before["signed"], (short)before["reserve"], (float)row["scale"],
                    (byte)before["grades"][0], (byte)before["grades"][1]);
                var result = owner.Apply((uint)row["mode"], (short)row["delta"], (bool)row["skill"]);
                Require(result == (uint)row["result"], "Apply return differs.");
                Compare(owner, row["after"], row);
                Require(unchecked((uint)owner.KissCount((bool)row["skill"])) == (uint)row["count"], "Kiss count differs: " + row);
                owner.Clear((uint)row["mode"]);
                Compare(owner, row["cleared"], row);
                checks++;
            }
            return checks;
        }
        private static void Compare(LovePlusLegacySkinshipPoints owner, JToken expected, JToken row)
        {
            Require(owner.First == (short)expected["first"] && owner.Second == (short)expected["second"] &&
                owner.Signed == (sbyte)expected["signed"] && owner.Reserve == (short)expected["reserve"] &&
                owner.FirstGrade == (byte)expected["grades"][0] && owner.SecondGrade == (byte)expected["grades"][1] &&
                owner.PreviousFirstGrade == (byte)expected["grades"][2] && owner.PreviousSecondGrade == (byte)expected["grades"][3],
                "Original55fa80/55ff10 state differs: " + row);
        }
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException(message);
        }
    }
}
