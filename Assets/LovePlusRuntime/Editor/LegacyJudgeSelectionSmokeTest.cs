using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyJudgeSelectionSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_JUDGE_SELECTION_PASS checks=" + Verify());
        public static int Verify()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/legacy_judge_selection_native.json"));
            var judge = data["judge"].Select(x => (byte)x).ToArray();
            var categories = data["categories"].Select(x => (ushort)x).ToArray();
            var checks = 0;
            foreach (var row in data["rows"])
            {
                var scalar = (short)row[5]; var stage = (byte)row[7];
                var context = new LovePlusLegacyJudgeContext
                {
                    HasPlayerOwner = true, Points = new LovePlusLegacySkinshipPoints(scalar, scalar, 20, 100, 1, 1, 1),
                    CharacterType = (uint)row[6], Feeling = (short)Math.Min(scalar, (short)255), Level14 = stage, Stage108 = stage,
                    Count10A = stage, Count10C = stage, Count10E = stage, ValueEC = stage,
                    StartedMilliseconds = 100000, CurrentMilliseconds = () => 100001, DateEvaluation = scalar,
                    RandomBelow = bound => 49, IsFirstMotionPlaying = () => false, IsSecondMotionPlaying = () => false,
                    IsModelMotionPlaying = () => false, IsVoicePlaying = () => false
                };
                var candidates = LovePlusLegacyJudgeSelection.Candidates(judge, categories, (byte)row[0], (byte)row[1], (byte)row[2], (byte)row[3], (byte)row[4], context);
                if (!candidates.SequenceEqual(row[8].Select(x => (int)x)))
                    throw new InvalidOperationException("Original556390 ordered FEE candidates differ: " + row + " actual=" + string.Join(",", candidates));
                var selected = LovePlusLegacyJudgeSelection.Select(judge, categories, (byte)row[0], (byte)row[1], (byte)row[2], (byte)row[3], (byte)row[4], context, bound => 0);
                if ((selected >= 0 ? 1u : 0u) != (uint)row[9] || unchecked((uint)selected) != (uint)row[10])
                    throw new InvalidOperationException("Original556390 selected FEE row differs.");
                checks++;
            }
            return checks;
        }
    }
}
