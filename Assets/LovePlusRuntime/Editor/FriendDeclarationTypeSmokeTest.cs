using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Component fixtures for every original ordinary declaration TYPE route.
    // Explicit advanced inputs are NOT natural new-game reachability evidence.
    public static class FriendDeclarationTypeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            try
            {
                var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                var proof = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-declaration-evidence-v1.json")));
                var contract = JObject.Parse(File.ReadAllText(Path.Combine(root,
                    "docs/learning/friend-mode-native-contract-v1.json")));
                var stages = contract["tables"]["affection_stage_flags"]["values"];
                var refusals = contract["tables"]["friend_contact"]["refusal_flags"].Values<uint>().ToArray();
                var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"), false);
                var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
                var database = LovePlusFriendConditionDatabase.LoadFromResources();
                var resolver = new LovePlusFriendScheduleEventResolver(database);
                var rows = new List<object>();
                foreach (var row in proof["cases"])
                {
                    var girl = (uint)row["girl"];
                    var type = (int)row["character_type"];
                    var progression = new LovePlusProgressionState(originalDate:
                        new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                    progression.OpeningProfile.SetCharacter((int)girl);
                    progression.Relationship(girl).SetCharacterType(type);
                    progression.Relationship(girl).SetNativeCandidateScores(250, 0);
                    var state = new ScenarioGameState();
                    state.WriteBitFlag(stages[(int)girl][0][0].Value<uint>(), 1);
                    var abilities = new LovePlusPlayerAbilityState(state);
                    var dream = resolver.ResolveSleepDream(progression, state, abilities, 1);
                    Require(dream != null, "Original advanced fixture lacks dream");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(dream.Token, state, progression, scan, catalog, 0, 3);
                    // Explicit legal component inputs (club/committee/job),
                    // not a new runtime heroine/category dispatch table.
                    var category = new byte[] { 0x0c, 0x0d, 0x0e }[girl];
                    var after = resolver.ResolveBeforeActionEvent(progression, state, abilities, 1, 0,
                        new LovePlusScheduleAction(category));
                    Require(after != null, "Original dream did not lead to after-dream route");
                    FriendModeHeadlessReplaySmokeTest.RunRoute(after.Token, state, progression, scan, catalog, 1, 0);
                    var saved = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                        progression, state, 1, DateTimeOffset.UnixEpoch));
                    var token = Convert.ToUInt64(((string)row["token"]).Substring(2), 16);
                    foreach (var choice in new[] { "accept", "refuse", "last-refusal" })
                    {
                        var copy = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(saved));
                        if (choice == "last-refusal")
                            for (var other = 0; other < refusals.Length; other++)
                                if (other != girl) copy.ScenarioState.WriteBitFlag(refusals[other], 1);
                        var context = new LovePlusFriendConditionContext(copy.Progression, copy.ScenarioState,
                            new LovePlusPlayerAbilityState(copy.ScenarioState), 1, 2, category, -1);
                        var route = database.Evaluate((string)row["condition_query"], context.Evaluate).Single();
                        Require(route.Token == token, "Unity declaration differs from original TYPE identity");
                        FriendModeHeadlessReplaySmokeTest.RunRoute(token, copy.ScenarioState, copy.Progression,
                            scan, catalog, 1, 2, (_, count) => choice == "accept" ? 0 : count - 1);
                        var ended = copy.Progression.FriendMode;
                        if (choice == "accept")
                            Require(ended.IsCompleted && ended.LoverGirlId == girl, "Accepted declaration failed");
                        else
                        {
                            Require(copy.ScenarioState.ReadBitFlag(refusals[girl]) != 0,
                                "Original refusal flag not written");
                            Require(ended.LoverGirlId == -1 &&
                                (choice == "refuse" ? ended.IsActive : ended.IsCompleted &&
                                 ended.RawGameOverValue == uint.MaxValue), "Refusal ending mode mismatch");
                        }
                        var result = LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            copy.Progression, copy.ScenarioState, 2, DateTimeOffset.UnixEpoch));
                        var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(result));
                        Require(result == LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(
                            restored.Progression, restored.ScenarioState, 2, DateTimeOffset.UnixEpoch)),
                            "Ending state changed after complete save restore");
                        rows.Add(new { girl, type, choice, token = "0x" + token.ToString("x16"),
                            completed = ended.IsCompleted, partner = ended.LoverGirlId, save_restore = true });
                    }
                }
                var output = Path.Combine(root, "build/friend-declaration-types");
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "report.json"), JsonConvert.SerializeObject(new {
                    scope = "Explicit advanced component fixtures, not natural full playthroughs", rows
                }, Formatting.Indented));
                Require(rows.Count == 27, "Declaration TYPE matrix incomplete");
                Debug.Log("LOVEPLUS_FRIEND_DECLARATION_TYPE_OK identities=9 endings=27 restores=27");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
