using System;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateQuestHistorySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var proof = JObject.Parse(File.ReadAllText("tools/data/lover_date_quest_history_native.json"));
            Require((string)proof["schema"] == "loveplus-lover-date-quest-history-native-v1", "Wrong quest history fixture");
            foreach (var row in proof["writes"])
            {
                var game = Seed(row["before"]);
                var owner = new LovePlusQuestOutcomeHistory(game);
                owner.Record((uint)row["index"], (uint)row["value"]);
                Compare(owner, row["after"]);
            }
            foreach (var row in proof["returns"])
            {
                var game = Seed(row["before"]);
                var owner = new LovePlusQuestOutcomeHistory(game);
                var date = new LovePlusLoverDateScriptState().CaptureSnapshot();
                date.waypoint = (short)row["counter"];
                var flags = new[] { 1, 15, 16, 17, 18 };
                for (var i = 0; i < flags.Length; i++) date.flags[flags[i]] = (byte)row["flags"][i];
                var evaluation = new LovePlusLoverDateEvaluationState();
                evaluation.Add((int)row["points"], 100);
                owner.RecordDateReturn(LovePlusLoverDateScriptState.Restore(date), evaluation);
                Compare(owner, row["after"]);
                var beforeReplay = JsonConvert.SerializeObject(game.CaptureSnapshot());
                date.replay = true;
                owner.RecordDateReturn(LovePlusLoverDateScriptState.Restore(date), evaluation);
                Require(JsonConvert.SerializeObject(game.CaptureSnapshot()) == beforeReplay, "Replay changed quest outcomes");
            }
            VerifyLegacyAndDiskSave(proof["initialized"]);
            Debug.Log("LOVEPLUS_LOVER_DATE_QUEST_HISTORY_OK: original32 writer +480 return cases; replay, legacy bits, atomic corruption rejection, disk save.");
        }

        private static ScenarioGameState Seed(JToken values)
        {
            var game = new ScenarioGameState();
            new LovePlusQuestOutcomeHistory(game).InitializeNewSave();
            for (uint i = 0; i < 11; i++) game.WriteNativeValue(LovePlusQuestOutcomeHistory.ValueKey + i, (uint)values[(int)i]);
            return game;
        }

        private static void Compare(LovePlusQuestOutcomeHistory owner, JToken values)
        {
            for (uint i = 0; i < 11; i++)
                Require(owner.TryRead(i, out var value) && value == (ushort)values[(int)i], "Original quest history differs at " + i);
        }

        private static void VerifyLegacyAndDiskSave(JToken initialized)
        {
            var game = new ScenarioGameState();
            var owner = new LovePlusQuestOutcomeHistory(game);
            Require(!owner.TryRead(2, out _) && owner.KnownBits(2) == 0, "Unknown history became empty");
            for (var i = 0; i < 7; i++) owner.Record(2, 1);
            Require(!owner.TryRead(2, out var partial) && partial == 127 && owner.KnownBits(2) == 127,
                "Partial observation invented old results");
            var directory = Path.Combine(Application.dataPath, "../build/lover-implementation-20261024/date-quest-history-save");
            var store = new LovePlusJsonSaveStore(directory);
            store.Save("history", LovePlusSaveCodec.Capture(new LovePlusProgressionState(), game, 1));
            Require(store.TryLoad("history", out var document), "Quest history save missing");
            var restored = LovePlusSaveCodec.Restore(document).ScenarioState;
            var loaded = new LovePlusQuestOutcomeHistory(restored);
            Require(!loaded.TryRead(2, out partial) && partial == 127 && loaded.KnownBits(2) == 127,
                "Save/load changed unknown history bits");
            for (var i = 0; i < 9; i++) loaded.Record(2, 0);
            Require(loaded.TryRead(2, out var complete) && complete == 65024, "Sixteen observations failed to establish history");
            var date = new LovePlusLoverDateScriptState();
            var evaluation = new LovePlusLoverDateEvaluationState();
            restored.WriteNativeValue(LovePlusQuestOutcomeHistory.KnownKey + 10, 65536);
            var before = JsonConvert.SerializeObject(restored.CaptureSnapshot());
            var rejected = false;
            try { loaded.RecordDateReturn(date, evaluation); } catch (FormatException) { rejected = true; }
            Require(rejected && JsonConvert.SerializeObject(restored.CaptureSnapshot()) == before,
                "Invalid history caused partial return writes");
            var session = new LovePlusPersistentSession(store, "new-player", () => new DateTime(2012, 4, 15));
            Compare(new LovePlusQuestOutcomeHistory(session.ScenarioState), initialized);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new InvalidOperationException(message); }
    }
}
