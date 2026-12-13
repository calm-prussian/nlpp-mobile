using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    // Compare our save format's state projection, not its bytes, with original
    // 2693c0 -> virtual 26924c/268c48. Fixtures contain controlled valid states;
    // they do not prove those states were reached by natural gameplay.
    public static class FriendRelationshipLifecycleSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var path = Path.Combine(Application.dataPath, "..", "build",
                "friend-relationship-lifecycle-cases.json");
            var fixture = JObject.Parse(File.ReadAllText(path));
            Require((string)fixture["code_sha256"] ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Relationship fixture must use the verified original image");
            Compare(new LovePlusProgressionState(), fixture["initial"], "new game");
            var count = 0;
            foreach (var row in fixture["cases"])
            {
                var saved = LovePlusSaveCodec.Capture(new LovePlusProgressionState(),
                    new ScenarioGameState(), revision: 1,
                    savedAt: DateTimeOffset.Parse("2026-09-22T00:00:00Z"));
                foreach (var input in row["source"])
                {
                    var girl = (uint)input["girl"];
                    var relationship = saved.progression.relationships.Single(value => value.girl_selector == girl);
                    relationship.character_type = (int)input["character_type"];
                    relationship.feeling = (int)input["feeling"];
                    relationship.tokimeki = relationship.native_candidate_score = (int)input["affection"];
                    relationship.encounter_count = (int)input["encounter_count"];
                    relationship.character_type_change_state = (int)input["change_state"];
                    relationship.character_type_points = input["type_points"].Values<int>().ToArray();
                }
                // Real JSON roundtrip, not constructing a second model manually.
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(
                    LovePlusSaveCodec.Serialize(saved)));
                Compare(restored.Progression, row["restored"], "roundtrip " + count);
                count++;
            }
            Require(count == 1152, "Missing native lifecycle cases");
            Debug.Log("LOVEPLUS_FRIEND_RELATIONSHIP_LIFECYCLE_OK owners=" + count +
                " heroine_states=" + (count * LovePlusProgressionState.GirlCount));
        }

        private static void Compare(LovePlusProgressionState progression, JToken expected, string context)
        {
            foreach (var row in expected)
            {
                var relationship = progression.Relationship((uint)row["girl"]);
                Require(relationship.CharacterType == (int)row["character_type"] &&
                    relationship.Feeling == (int)row["feeling"] &&
                    relationship.Tokimeki == (int)row["affection"] &&
                    relationship.NativeCandidateScore == (int)row["affection"] &&
                    relationship.EncounterCount == (int)row["encounter_count"] &&
                    relationship.CharacterTypeChangeState == (int)row["change_state"] &&
                    relationship.CharacterTypePoints.SequenceEqual(row["type_points"].Values<int>()),
                    context + " girl " + row["girl"] + " differs from original constructor/load");
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
