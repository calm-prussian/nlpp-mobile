using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverCallingTalkSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var doc = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_calling_talk_native.json")));
            var resolver = new LovePlusLoverCallingTalkResolver(LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes"))), File.ReadAllBytes(Path.Combine(root,
                "unity-assets/content/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes")));
            var count = 0;
            foreach (var row in doc["cases"])
            {
                var visited = new JArray(); var draws = new JArray();
                var policy = (string)row["policy"];
                var candidates = resolver.Collect((string)row["family"], (int)row["girl"], p =>
                {
                    visited.Add(new JArray((uint)p.Selector, unchecked((uint)p.Operand), p.Argument, p.AuxiliaryArgument));
                    return policy == "all" || policy == "flags" && new[] { 0,13,18,19,22,23,26,27,30,31 }.Contains((int)p.Selector);
                });
                var pool = new JArray(candidates.Select(x => new JObject { ["token"] = x.Token.ToString("x16"), ["flag"] = x.NativeFlag == 0 ? 0 : 1 }));
                var selected = LovePlusLoverCallingTalkResolver.Pick(candidates, n => { draws.Add(n); return (bool)row["last"] ? n-1 : 0; });
                Require(JToken.DeepEquals(visited,row["visited"]), "Talk predicate order differs: " + row["family"] + "/" + policy);
                Require(JToken.DeepEquals(pool,row["pool"]), "Talk pool differs: " + row["family"] + "/" + policy);
                Require(JToken.DeepEquals(draws,row["draws"]) && selected.ToString("x16") == (string)row["selected"], "Talk picker differs.");
                count++;
            }
            foreach (var row in JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_home_talk_clear_native.json")))["rows"])
            {
                var state = new ScenarioGameState();
                var flags = row["flags"].Values<uint>().ToArray();
                for (var i = 0; i < flags.Length; i++) state.WriteBitFlag(flags[i], i != (int)row["missing"] ? 1u : 0u);
                LovePlusLoverDateTalkSession.ResetCompletedHomeHistory(state, (string)row["family"] == "home_player", (uint)row["girl"]);
                Require(flags.Select(flag => state.ReadBitFlag(flag)).SequenceEqual(row["values"].Values<uint>()), "Original home history cycle differs.");
            }
            foreach (var family in new[] { "walking", "cafe", "move" })
                for (var girl = 0; girl < 3; girl++)
                    Require(LovePlusLoverCallingTalkResolver.Fallback(family,girl).ToString("x16") == (string)doc["fallback"][family][girl], "Fallback differs.");
            foreach (var bank in new ulong[] { 0x1400000000000000ul,0x0b00000000000000ul,0x0100000000000000ul })
            {
                foreach (var group in new ulong[] { 0,0x14000000,0x64000000 })
                    for (var n=1;n<=3;n++) Require(LovePlusLoverCallingTalkResolver.IsNameChange(bank | 0x00360000000000ul | group | (ulong)n<<16), "Name change token missing.");
                Require(!LovePlusLoverCallingTalkResolver.IsNameChange(bank | 0x007700c8000000ul), "Unrelated archive exclusion became name change.");
            }
            Debug.Log("LOVEPLUS_LOVER_CALLING_TALK_OK: " + count + " original refinery/STAT/picker cases.");
        }
        private static void Require(bool condition,string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
