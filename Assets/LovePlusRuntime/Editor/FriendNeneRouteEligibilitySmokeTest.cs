using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Investigation only: captured owners and alternative query contexts.
    // Original QA saves remain read-only. No claim of a new-game replay.
    public static class FriendNeneRouteEligibilitySmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var folder = Path.Combine(root, "build/friend-nene-route-investigation");
                var proof = JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_NENE_ROUTE_FIXTURE") ??
                    Path.Combine(folder, "original/qualification.json")));
                Require((string)proof["schema"] == "loveplus-friend-nene-route-audit-v1", "fixture schema");
                Require((string)proof["stat_sha256"] ==
                    "9f1c35f96bedc875e5d99709912dcb3ad31131ed27878d03e5a28ddb04cf5996", "STAT hash");
                Require((string)proof["code_sha256"] ==
                    "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "code hash");
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var observations = new JArray();
                foreach (var row in proof["cases"].Concat(proof["ability_sensitivity"]))
                {
                    var bytes = File.ReadAllBytes((string)row["input"]);
                    using (var sha = SHA256.Create())
                        Require(string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))) ==
                            (string)row["input_sha256"], "input changed");
                    var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                        System.Text.Encoding.UTF8.GetString(bytes)));
                    var abilities = new LovePlusPlayerAbilityState(loaded.ScenarioState);
                    if (row["axis"] != null) abilities.Set((int)row["axis"], (int)row["value"]);
                    var context = row["context"];
                    var owner = new LovePlusFriendConditionContext(loaded.Progression, loaded.ScenarioState,
                        abilities, (int)context["dayKind"],
                        (int)context["slot"], (byte)context["category"], -1,
                        context["grades"].ToObject<int[]>(), (byte)context["previousCategory"]);
                    var results = database.Evaluate((string)row["query"], owner.Evaluate);
                    Require(results.Select(r => (int)r.Index).SequenceEqual(row["expected"]["indices"].Values<int>()),
                        (string)row["name"] + " full original query");
                    Require(loaded.ScenarioState.CaptureRandomState().SequenceEqual(
                        row["expected"]["rngAfter"].Values<uint>()), "query RNG");
                    Require(loaded.Progression.Relationship(2).NativeCandidateScore == 60 &&
                        LovePlusFriendModeNativeRules.AffectionCap(2, loaded.ScenarioState) == 60 &&
                        LovePlusFriendModeNativeRules.ApplyFriendModeAffectionDelta(60, 20, 2,
                            loaded.ScenarioState) == 60, "actual mainline cap");
                    observations.Add(new JObject { ["name"] = row["name"],
                        ["indices"] = new JArray(results.Select(r => r.Index)), ["parity"] = true });
                }

                // Run the actual missing script, then restore its produced owner.
                var input = (string)proof["cases"][0]["input"];
                var save = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(File.ReadAllText(input)));
                Require(save.ScenarioState.ReadBitFlag(0x81000009) == 0, "unread before actual script");
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                FriendModeHeadlessReplaySmokeTest.RunRoute(0x0100010032040000UL,
                    save.ScenarioState, save.Progression, scan, catalog, (int)save.Progression.Calendar.Day, 2);
                Require(save.ScenarioState.ReadBitFlag(0x81000009) == 1 &&
                    LovePlusFriendModeNativeRules.AffectionCap(2, save.ScenarioState) == 70,
                    "real a001 object5 must produce next stage");
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(save.Progression,
                        save.ScenarioState, 1, DateTimeOffset.UnixEpoch))));
                Require(restored.ScenarioState.ReadBitFlag(0x81000009) == 1 &&
                    LovePlusFriendModeNativeRules.AffectionCap(2, restored.ScenarioState) == 70 &&
                    LovePlusFriendModeNativeRules.ApplyFriendModeAffectionDelta(60, 20, 2,
                        restored.ScenarioState) == 70, "stage/cap restore");
                Directory.CreateDirectory(Path.Combine(folder, "runtime"));
                File.WriteAllText(Path.Combine(folder, "runtime/report.json"), new JObject {
                    ["scope"] = "Saved owners, full-query ARM parity, actual missing script and restore; not a full alternative playthrough",
                    ["contexts"] = observations, ["script"] = "a001/object5", ["after_cap"] = 70,
                    ["restored"] = true }.ToString());
                Debug.Log("LOVEPLUS_NENE_ROUTE_ELIGIBILITY_OK contexts=" + observations.Count +
                    " script=a001/5 cap=60->70 restore=1");
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static void Require(bool value, string message)
        {
            if (!value) throw new InvalidOperationException("Nene route investigation: " + message);
        }
    }
}
