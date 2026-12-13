using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverActionLocationSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_action_location_native.json")));
            foreach (var row in proof["normal"])
                Need(LovePlusLoverActionLocation.Resolve(new LovePlusScheduleAction((byte)row["category"], (ushort)row["variant"], (ushort)row["extra"])) == (int)row["location"],
                    "Ordinary action location differs from original200e78.");
            foreach (var row in proof["bindings"])
                Need((int)row["ownerLocation"] == (int)row["spot"] && (int)row["eventLocation"] == (int)row["spot"] &&
                    (int)row["backendLocation"] == (int)row["spot"] && (int)row["backendRawVariant"] == (int)row["variant"] &&
                    (int)row["eventRawVariant"] == (int)row["variant"], "Original binder lost location/variant separation.");
            foreach (var row in proof["outings"])
                Need(LovePlusLoverActionLocation.Resolve(new LovePlusScheduleAction(2, (ushort)row["variant"], (ushort)row["extra"])) == (int)row["location"],
                    "Full outing tuple differs from original location conversion.");
            var state = new ScenarioGameState(); var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var progression = new LovePlusProgressionState(); var previousMismatches = 0;
            foreach (var row in proof["conditions"])
            {
                var action = new LovePlusScheduleAction(2, (ushort)row["variant"], (ushort)row["extra"]);
                var input = new LovePlusLoverDreamProgressionInput(progression, new DateTime(2026, 10, 25, 8, 0, 0))
                    { CurrentActionCategory = 2, CurrentActionLocation = LovePlusLoverActionLocation.Resolve(action) };
                Need(new LovePlusLoverDreamConditionContext(state, input).Evaluate(197, (uint)row["argument"], 77, (short)row["operand"]) == (bool)row["result"],
                    "Current condition197 read the action option instead of its location.");
                if (LovePlusOriginalLocationPredicate.Matches((uint)row["argument"], unchecked((short)action.Variant), (short)row["operand"]) != (bool)row["result"])
                    previousMismatches++;
            }
            Need(JsonConvert.SerializeObject(state.CaptureSnapshot()) == before, "Read-only action-location queries mutated state/RNG.");
            var rejected = false;
            try { LovePlusLoverActionLocation.Resolve(new LovePlusScheduleAction(2, 65535, 65535)); }
            catch (NotSupportedException) { rejected = true; }
            Need(rejected, "Unknown outing tuple was guessed.");
            LoverOutingSmokeTest.RunFromCommandLine();
            SkipSessionSmokeTest.RunFromCommandLine();
            LoverPartialShopSmokeTest.RunFromCommandLine();
            LoverSchedulePlanningSmokeTest.RunFromCommandLine();
            SkipActionSmokeTest.RunFromCommandLine();
            Debug.Log("LOVER_ACTION_LOCATION_OK normal=" + proof["normal"].Count() + " outings=" + proof["outings"].Count() +
                " actualBindings=" + proof["bindings"].Count() + " nativeConditions=" + proof["conditions"].Count() +
                " previousRawVariantMismatches=" + previousMismatches + " currentMismatches=0");
        }
        private static void Need(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
