using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissTimingSmokeTest
    {
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("LegacyKissTimingSmokeTest PASS " + Verify());
        public static int Verify()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_timing_native.json"));
            var count = 0;
            foreach (var r in document["timers"])
            {
                var timer = new LovePlusLegacyKissTiming { First = (bool)r["first"], CountIndex = (short)r["index"], EventIndex = (short)r["index"], NeutralCount = (short)r["count"], BadCount = (short)r["count"], ObservedAt = 100000 - (long)r["age"] };
                byte special = 4;
                var result = timer.Poll(0, (byte)r["mode"], (byte)r["approach"], (byte)r["refrain"], 100000, false, ref special);
                if (result != ((int)r["result"] != 0) || special != (byte)r["special"] || timer.CountIndex != (short)r["nextCount"] || timer.EventIndex != (short)r["nextEvent"] || timer.NeutralCount != (short)r["neutral"] || timer.BadCount != (short)r["bad"] || timer.ObservedAt != (long)r["clock"])
                    throw new Exception("Original55cc78 differs at " + r);
                count++;
            }
            foreach (var r in document["advances"])
            {
                var timer = new LovePlusLegacyKissTiming { EventIndex = (short)r["index"], ObservedAt = 90000 };
                timer.Advance((byte)r["mode"], (byte)r["approach"], (byte)r["refrain"], 100000);
                if (timer.EventIndex != (short)r["nextEvent"] || timer.ObservedAt != (long)r["clock"]) throw new Exception("Original55d494 differs: " + r);
                count++;
            }
            foreach (var r in document["bonuses"])
            {
                if (LovePlusLegacyKissTiming.Bonus((byte)r["mode"], (byte)r["approach"], (byte)r["special"], (ushort)r["count"]) != (int)r["result"]) throw new Exception("Original670898 differs: " + r);
                count++;
            }
            foreach (var r in document["motions"])
            {
                if (LovePlusLegacyKissTiming.Motion((int)r["girl"], (uint)r["character"], (byte)r["region"]) != (int)r["selector"] || (int)r["speed"] != 1000 || (int)r["blend"] != 10) throw new Exception("Original571a94 motion differs: " + r);
                count++;
            }
            return count;
        }
    }
}
