using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverActionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../tools/data/lover_action_native.json")));
            foreach (var row in proof["sources"])
            {
                foreach (var variant in new ushort[] { 0, 1, ushort.MaxValue })
                {
                    var action = new LovePlusScheduleAction((byte)row["category"], variant, variant);
                    Require(LovePlusLoverActionResolver.Supports(action), "Missing RTM scheduled category.");
                    Require(LovePlusLoverActionResolver.SourceEffects(action).SequenceEqual(
                        row["expected"].Values<int>()), "Original RTM source differs: " + row);
                }
            }
            foreach (var row in proof["grades"])
            {
                var raw = (uint)row["raw"];
                var snapshot = new ScenarioGameState().CaptureSnapshot();
                // Invert x ^ (x >> 19) to supply precisely the original raw RNG word.
                snapshot.random_state_words = new[] { 0u, 1u, 0u, raw ^ (raw >> 19) };
                var state = ScenarioGameState.FromSnapshot(snapshot);
                var before = state.CaptureRandomState();
                var actual = LovePlusLoverActionResolver.ResolveGrade(state, (int)row["existing"]);
                Require(actual == (int)row["expected"], "Original RTM grade differs: " + row);
                Require(state.CaptureRandomState().SequenceEqual((int)row["existing"] == 5
                    ? new[] { 1u, 0u, before[3], raw } : before), "RTM grade RNG guard differs.");
            }
            foreach (var row in proof["actions"])
            {
                var state = new ScenarioGameState();
                var abilities = new LovePlusPlayerAbilityState(state);
                var current = (int)row["current"];
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, current);
                LovePlusOriginalAbilityEffectResolver.SetModifierCount(
                    state, (int)row["modifier"], (int)row["count"]);
                var before = state.CaptureSnapshot();
                var result = LovePlusLoverActionResolver.ApplyAbilities(
                    new LovePlusScheduleAction((byte)row["category"]), (int)row["grade"], state);
                Require(result.ResultingAbilities.SequenceEqual(row["expected"].Values<int>()),
                    "Original RTM settlement differs: " + row);
                Require(result.AbilityDeltas.SequenceEqual(result.ResultingAbilities.Select(v => v - current)),
                    "RTM result delta differs from actual writeback.");
                // Revert just the ability values: every other saved owner must be identical.
                for (var axis = 0; axis < 4; axis++) abilities.Set(axis, current);
                Require(Newtonsoft.Json.JsonConvert.SerializeObject(before) ==
                    Newtonsoft.Json.JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "RTM ability settlement changed an unrelated owner.");
            }
            Require(!LovePlusLoverActionResolver.Supports(new LovePlusScheduleAction(2)),
                "RTM outing requires its own source, not Friend outing effects.");
            foreach (var category in new byte[] { 26, 38, 39, 40 })
                Require(!LovePlusLoverActionResolver.Supports(new LovePlusScheduleAction(category)),
                    "A separate Date/travel lifecycle was treated as an ordinary scheduled event.");
            Debug.Log("LOVEPLUS_LOVER_ACTION_OK sources=" + proof["sources"].Count() +
                " grades=" + proof["grades"].Count() + " actions=" + proof["actions"].Count());
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
