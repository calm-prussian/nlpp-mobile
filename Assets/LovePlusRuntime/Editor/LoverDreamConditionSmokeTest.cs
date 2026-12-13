using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDreamConditionSmokeTest
    {
        [MenuItem("LovePlus/Verify Lover Dream Conditions")]
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_DREAM_CONDITIONS_OK");
        }

        public static void RunAll()
        {
            var evidence = JObject.Parse(File.ReadAllText("docs/learning/dream-natural-owner-native-v1.json"));
            Require((string)evidence["code_sha256"] == LovePlusFriendSpotCountTable.CodeSha256, "Wrong original code fixture");
            var tested = 0;
            foreach (var row in (JArray)evidence["predicate_cases"])
            {
                var state = new ScenarioGameState();
                for (uint group = 0; group < 7; group++) LovePlusFriendSpotCounts.Clear(state, group);
                var input = new Input();
                input.Set(LovePlusLoverDreamField.SpotCountsAvailable, 1);
                var context = new LovePlusLoverDreamConditionContext(state, input);
                var selector = (short)row["selector"];
                foreach (var observation in (JArray)row["observations"])
                {
                    Require(context.Evaluate(selector, (uint)row["argument"], (uint)row["auxiliary"],
                        (short)row["operand"]) == (bool)observation["eligible"], "Original predicate mismatch: " + row);
                    if (selector == 221)
                        LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(state, -1,
                            (int)row["argument"] + 3, false, false);
                    else LovePlusFriendSpotCounts.Increment(state, (uint)row["group"], (int)row["spot"]);
                }
                tested++;
            }
            Require(tested == 51, "All authored count predicates must run");
            foreach (var row in (JArray)evidence["aging_cases"])
            {
                var state = new ScenarioGameState();
                state.WriteNativeValue(0xa5f60100u, (uint)row["record"]);
                state.WriteNativeValue(0xa5f61fffu, 118);
                LovePlusFriendSpotCounts.AdvanceNativeOwner(state, (int)row["days"], false, true);
                Require(LovePlusFriendSpotHistory.ReadRecord(state, 0) == (uint)row["expected"],
                    "Original aging mismatch: " + row);
                Require(LovePlusFriendSpotCounts.ReadDateCooldown(state) == (byte)row["cooldown"], "Cooldown mismatch");
            }
            foreach (var row in (JArray)evidence["selector117_date_cases"])
            {
                var input = new Input();
                var anchor = new DateTime(2020, 1, 1);
                input.Set(LovePlusLoverDreamField.Owner20Date38Ticks, anchor.Ticks);
                input.Set(LovePlusLoverDreamField.CurrentDateTicks, anchor.AddDays((int)row["elapsed_days"]).Ticks);
                input.Set(LovePlusLoverDreamField.Owner28Counter38, (int)row["floor"]);
                Require(new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input)
                    .Evaluate(117, 365, 0, 2) == (bool)row["eligible"], "Original date/floor mismatch");
            }
            VerifyUnknownAndDateWrite();
            VerifyLiveInputs((JObject)evidence["selector217_epoch"]);
        }

        private static void VerifyLiveInputs(JObject epoch)
        {
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(1, progression.Relationship(1), progression.Calendar.OriginalDate);
            var input = new LovePlusLoverDreamProgressionInput(progression, new DateTime(2020, 1, 1, 23, 0, 0));
            Require(input.TryRead(LovePlusLoverDreamField.SelectedGirl, 0, out var girl) && girl == 1,
                "Active owner must provide the selected girl.");
            Require(input.TryRead(LovePlusLoverDreamField.RelationshipFeeling, 1, out var feeling) && feeling == 128,
                "Selected Lover feeling must use the independent initialized record.");
            Require(input.TryRead(LovePlusLoverDreamField.TransientCounter, 0, out var counter) && counter == 0,
                "Native constructor counters should be available.");
            var context = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input);
            foreach (short selector in new short[] { 18, 55, 81, 117, 146, 150, 151, 186, 203, 204, 220, 229 })
                Require(!context.TryEvaluate(selector, 0, 0, 0, out _, out _),
                    "Live adapter manufactured missing owner for selector " + selector);
            foreach (var row in (JArray)epoch["predicate_cases"])
            {
                var date = DateTime.ParseExact((string)row["date"], "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture);
                var dated = new LovePlusLoverDreamConditionContext(new ScenarioGameState(),
                    new LovePlusLoverDreamProgressionInput(progression, date));
                Require(dated.Evaluate(217, (uint)row["argument"], (uint)row["auxiliary"],
                    (short)row["operand"]) == (bool)row["eligible"], "Original epoch boundary mismatch.");
            }
            progression.LoverMode.SuspendForFriendReplay();
            Require(input.TryRead(LovePlusLoverDreamField.SelectedGirl, 0, out girl) && girl == -1,
                "Retained mode3 Lover record must not become an active partner.");
            Require(input.TryRead(LovePlusLoverDreamField.RelationshipFeeling, 1, out feeling) &&
                feeling == progression.Relationship(1).Feeling, "Mode3 must read the Friend relationship.");
        }

        private static void VerifyUnknownAndDateWrite()
        {
            var input = new Input();
            var context = new LovePlusLoverDreamConditionContext(new ScenarioGameState(), input);
            foreach (short selector in new short[] { 55, 81, 117, 150, 151, 185, 186, 203, 204, 217, 220 })
            {
                Require(!context.TryEvaluate(selector, 0, 0, 0, out var result, out var diagnostic), "Unknown owner silently evaluated");
                Require(!result && !string.IsNullOrWhiteSpace(diagnostic), "Missing original owner diagnostic");
            }
            input.Set(LovePlusLoverDreamField.CurrentDateTicks, new DateTime(2020, 1, 1).Ticks);
            input.Set(LovePlusLoverDreamField.Owner20Date38Ticks, new DateTime(2020, 1, 2).Ticks);
            input.Set(LovePlusLoverDreamField.Owner28Counter38, 0);
            Require(context.Evaluate(117, 7, 0, 0), "Negative original date must establish floor7");
            Require(input.TryRead(LovePlusLoverDreamField.Owner28Counter38, 0, out var floor) && floor == 7,
                "117 must write its real mutable floor");
            input.Set(LovePlusLoverDreamField.CurrentHour, 23);
            Require(context.Evaluate(35, 10, 0, 0), "Lover night checks hours21..23, not Friend slot+2");
            input.Set(LovePlusLoverDreamField.CurrentHour, 20);
            Require(!context.Evaluate(35, 10, 0, 0), "20h is outside original night range");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private sealed class Input : ILovePlusLoverDreamConditionInput
        {
            private readonly Dictionary<Tuple<LovePlusLoverDreamField, int>, long> fields =
                new Dictionary<Tuple<LovePlusLoverDreamField, int>, long>();
            public void Set(LovePlusLoverDreamField field, long value) => TryWrite(field, 0, value);
            public bool TryRead(LovePlusLoverDreamField field, int index, out long value) =>
                fields.TryGetValue(Tuple.Create(field, index), out value);
            public bool TryWrite(LovePlusLoverDreamField field, int index, long value)
            {
                fields[Tuple.Create(field, index)] = value;
                return true;
            }
        }
    }
}
