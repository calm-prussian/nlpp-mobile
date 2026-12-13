using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Explicit predicate-owner fixtures compared with unchanged ARM, not played saves.</summary>
    public static class LoverSleepEventResolverSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_SLEEP_RESOLVER_OK");
        }

        public static void RunAll()
        {
            Verify(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        }

        public static void Verify(string root)
        {
            var database = LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")));
            var bytes = File.ReadAllBytes(Path.Combine(root,
                "Assets/LovePlusContent/LovePlusDemo/Runtime/LoverMode/sleep_refine.bytes"));
            var resolver = new LovePlusLoverSleepEventResolver(database, bytes);
            var reportPath = Path.Combine(root, "build/lover-sleep-native-report.json");
            if (!File.Exists(reportPath))
                throw new FileNotFoundException("Run tools.LovePlusLoverSleepNativeAudit with Unicorn first.", reportPath);
            var report = JObject.Parse(File.ReadAllText(reportPath));
            foreach (var fixture in (JArray)report["priority"])
            {
                var allowed = new HashSet<string>(((JArray)fixture["allowedPredicates"])
                    .Select(value => string.Join(":", value.Select(part => (uint)part))));
                bool Evaluate(LovePlusFriendConditionPredicate predicate) => allowed.Contains(Key(predicate));
                var results = resolver.Collect(Evaluate);
                var expected = (JArray)fixture["results"];
                Require(results.Count == expected.Count, "ARM result count: " + fixture["name"]);
                for (var index = 0; index < results.Count; index++)
                {
                    var actual = results[index];
                    Require(actual.Result.Token == ulong.Parse((string)expected[index]["token"], NumberStyles.HexNumber) &&
                        actual.Subtype == (byte)expected[index]["subtype"] &&
                        actual.Result.NativeFlag == (byte)expected[index]["flag"] &&
                        actual.Result.Priority == (int)fixture["priority"], "ARM typed priority: " + fixture["name"]);
                }
                var choice = resolver.Resolve(Evaluate, new[] { results[0].Result.Token },
                    _ => throw new InvalidOperationException("Single candidate must not draw RNG."));
                Require(choice.Token == results[0].Result.Token && choice.EventSubtype == results[0].Subtype,
                    "Single recent candidate remains selectable.");
                var preSleep = resolver.Resolve(Evaluate, Array.Empty<ulong>(), _ => 0, 0x23);
                Require(preSleep.EventSubtype == 0x23 && preSleep.Token == (results[0].Subtype == 3 ?
                    LovePlusLoverSleepEventResolver.PreSleepDreamToken : results[0].Result.Token),
                    "Pre-sleep normalization occurs after typed selection.");
                Require(resolver.Resolve(p => p.Selector != 35 && Evaluate(p), null, _ => 0) == null,
                    "False refine time root yields no candidate.");
            }
            // Exercise subtype21 with one exact ordinary query path from the
            // audited original graph. This is a component fixture, not eligibility.
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(root, "build/lover-sleep-contract.json")));
            var query = ((JArray)contract["queries"]).First(q => (string)q["hash"] == "b1988140");
            var predicateRows = ((JArray)query["predicates"]).ToDictionary(p => (int)p["index"]);
            var ordinaryAllowed = new HashSet<string>(((JArray)query["paths"][0]["predicatePath"])
                .Select(i => predicateRows[(int)i])
                .Select(p => string.Join(":", (uint)p["selector"], (uint)p["operand"], (uint)p["argument"], (uint)p["auxiliary"])));
            ordinaryAllowed.Add("35:0:5:0");
            ordinaryAllowed.Add("6:1:0:0");
            var bed = resolver.Resolve(p => ordinaryAllowed.Contains(Key(p)), null, _ => 0);
            Require(bed != null && bed.Candidate.Subtype == 21 && bed.Token == 0 && bed.EventSubtype == 3 && !bed.IsDream,
                "Original subtype21 winner clears the subtype3 request token.");
            bytes[0] ^= 1;
            var rejected = false;
            try { new LovePlusLoverSleepEventResolver(database, bytes); }
            catch (FormatException) { rejected = true; }
            Require(rejected, "Unknown refine revision fails closed.");
            var seen = new HashSet<string>();
            database.Evaluate("condition_042tkn_dream_lover", p => { seen.Add(Key(p)); return false; });
            database.Evaluate(LovePlusFriendConditionDatabase.NameHash("condition_042tkn_dream_lover"),
                p => { Require(seen.Contains(Key(p)), "Hash/name overload predicates agree."); return false; });
        }

        private static string Key(LovePlusFriendConditionPredicate p) =>
            string.Join(":", (uint)p.Selector, unchecked((uint)p.Operand), p.Argument, p.AuxiliaryArgument);
        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Lover sleep resolver: " + message);
        }
    }
}
