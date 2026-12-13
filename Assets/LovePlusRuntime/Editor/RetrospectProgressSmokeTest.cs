using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class RetrospectProgressSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var evidence = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/retrospect_progress_native.json")));
            Require((string)evidence["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Wrong Retrospect evidence identity.");
            var progression = new LovePlusProgressionState();
            foreach (var row in evidence["entries"])
            {
                var state = Input((uint)row["active"], (uint)row["count"]);
                var owner = new LovePlusRetrospectProgress(state);
                Require(owner.BeginAfterReset() == ((uint)row["active"] == 0), "Retrospect entry repeated its reset boundary.");
                Check(owner, row);
                Require(!owner.BeginAfterReset(), "Resuming Retrospect incremented its entry count.");
                Check(owner, row);
                var loaded = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, state, 1, DateTimeOffset.UnixEpoch))));
                Check(new LovePlusRetrospectProgress(loaded.ScenarioState), row);
            }
            foreach (var row in evidence["finishes"])
            {
                var state = Input((uint)row["active"], 123);
                var owner = new LovePlusRetrospectProgress(state);
                owner.CompleteSaveBoundary((int)row["completed"] != 0, (int)row["ended"] != 0);
                Check(owner, row);
            }
            foreach (var row in evidence["predicates"])
                Require(LovePlusRetrospectProgress.EvaluateSavedByte(unchecked((sbyte)(byte)row["active"]),
                    (int)row["argument"] == 1 ? 1 : 0, (short)row["operand"]) == (bool)row["result"],
                    "Original signed-byte/boolean comparator differs: " + row);
            var legacy = new ScenarioGameState();
            Require(!new LovePlusRetrospectProgress(legacy).TryRead(out _, out _), "Unknown old Retrospect progress was invented.");
            var caught = false;
            try { new LovePlusRetrospectProgress(legacy).BeginAfterReset(); }
            catch (InvalidOperationException) { caught = true; }
            Require(caught, "Legacy progress started without its owner.");
            var current = new ScenarioGameState();
            var progress = new LovePlusRetrospectProgress(current);
            progress.InitializeNewSave();
            var database = LovePlusFriendConditionDatabase.LoadFromResources();
            var gate = database.Predicates.Single(value => value.Selector == 114 && value.Argument == 1);
            LovePlusFriendConditionContext Context() => new LovePlusFriendConditionContext(progression, current,
                new LovePlusPlayerAbilityState(current), 1, 0, 2, -1);
            Require(!Context().Evaluate(gate), "Fresh Friend save has Retrospect enabled.");
            progress.BeginAfterReset();
            Require(Context().Evaluate(gate), "Original selector114 ignored saved Retrospect progress.");
            progress.CompleteSaveBoundary(false, false);
            Require(Context().Evaluate(gate), "Ordinary save cleared unfinished Retrospect.");
            progress.CompleteSaveBoundary(true, false);
            Require(!Context().Evaluate(gate), "Completion did not clear selector114.");
            Debug.Log("LOVEPLUS_RETROSPECT_PROGRESS_OK: 16 original entries,24 save-finish branches,72 original predicates, saturation/idempotence/save restore and live selector114. Full reset/Retrospect UI remains separate.");
        }

        private static ScenarioGameState Input(uint active, uint count)
        {
            var state = new ScenarioGameState();
            new LovePlusRetrospectProgress(state).InitializeNewSave();
            state.WriteNativeValue(0x52540001, active);
            state.WriteNativeValue(0x52540002, count);
            return state;
        }
        private static void Check(LovePlusRetrospectProgress owner, JToken row)
        {
            Require(owner.TryRead(out var active, out var count) && active == (uint)row["expected_active"] &&
                count == (uint)row["expected_count"], "Original Retrospect progress differs: " + row);
        }
        private static void Require(bool valid, string message)
        {
            if (!valid) throw new InvalidOperationException(message);
        }
    }
}
