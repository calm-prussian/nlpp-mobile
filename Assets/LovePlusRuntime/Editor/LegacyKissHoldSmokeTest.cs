using System;
using System.IO;
using Newtonsoft.Json.Linq;
namespace LovePlus.Scenario.Editor
{
    public static class LegacyKissHoldSmokeTest
    {
        public static void RunFromCommandLine() => UnityEngine.Debug.Log("LegacyKissHoldSmokeTest PASS " + Verify());
        public static int Verify()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/legacy_kiss_hold_native.json"));
            var count = 0;
            foreach (var r in document["rows"])
            {
                var result = LovePlusLegacyKissHoldRules.SelectAction((int)r["task"], (int)r["region"], (short)r["count"], (long)r["age"], (long)r["since"]);
                var expected = r["action"].Type == JTokenType.Null ? -1 : (int)r["action"][0];
                if (result != expected) throw new Exception("Original55e670 differs: " + r + " got " + result);
                count++;
            }
            foreach (var r in document["actions"])
            {
                var bounds = new System.Collections.Generic.List<ushort>();
                var voice = LovePlusLegacyKissHoldRules.Voice((int)r["girl"], (int)r["action"], (short)r["count"], n => { bounds.Add(n); return (uint)r["choice"] % n; });
                uint expected = uint.MaxValue; var expectedBounds = new System.Collections.Generic.List<ushort>();
                foreach (var effect in r["observed"])
                {
                    if ((string)effect[0] == "voice") expected = (uint)effect[1];
                    if ((string)effect[0] == "rng") expectedBounds.Add((ushort)effect[1]);
                    if ((string)effect[0] == "motion" && ((int)effect[1] != 465 || (int)effect[2] != 500 || (int)effect[3] != 10)) throw new Exception("Original held MOT arguments differ.");
                }
                if (voice != expected || !System.Linq.Enumerable.SequenceEqual(bounds, expectedBounds)) throw new Exception("Original55c1d8 voice/RNG differs: " + r);
                count++;
            }
            var regular = new LovePlusMotionPlaybackRequest(465, new uint[] { 10, 1000, 465 });
            var held = new LovePlusMotionPlaybackRequest(465, new uint[] { 10, 500, 465 });
            if (regular.BlendMilliseconds != 1000 || regular.StartDelayMilliseconds != 10 || held.BlendMilliseconds != 500 || held.StartDelayMilliseconds != 10)
                throw new Exception("Original1fe804 blend/delay were transposed.");
            return count + 2;
        }
    }
}
