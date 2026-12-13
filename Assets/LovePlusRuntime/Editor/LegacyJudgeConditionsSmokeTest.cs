using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LegacyJudgeConditionsSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log("LEGACY_JUDGE_CONDITIONS_PASS checks=" + Verify());
        public static int Verify()
        {
            var data = JObject.Parse(File.ReadAllText("tools/data/legacy_judge_conditions_native.json"));
            var checks = 0;
            foreach (var row in data["rows"])
            {
                var raw = (int)row[2]; var flags = (int)row[3];
                var context = new LovePlusLegacyJudgeContext
                {
                    HasPlayerOwner = true, Points = new LovePlusLegacySkinshipPoints((short)raw, (short)raw, unchecked((sbyte)raw), (short)raw, 1, 1, 1),
                    DateSkill24 = (flags & 3) == 3, CharacterType = (uint)flags, Feeling = (short)raw,
                    Level14 = unchecked((byte)raw), Stage108 = unchecked((byte)raw), Count10A = unchecked((ushort)raw),
                    Count10C = unchecked((ushort)raw), Count10E = unchecked((ushort)raw), ValueEC = unchecked((uint)raw),
                    Relationship40 = (byte)(flags & 1), StartedMilliseconds = 100000, CurrentMilliseconds = () => 100000 + raw,
                    DateEvaluation = (flags & 1) != 0 ? (int?)raw : null, RandomBelow = bound => (uint)(flags * 33),
                    IsFirstMotionPlaying = () => (flags & 1) != 0, IsSecondMotionPlaying = () => (flags & 1) != 0,
                    IsModelMotionPlaying = () => (flags & 1) != 0, IsVoicePlaying = () => (flags >> 1) != 0
                };
                var actual = context.Evaluate((int)row[0], (short)row[1], flags);
                if (actual != (uint)row[4]) throw new InvalidOperationException("Original556e10 predicate differs: " + row + " actual=" + actual);
                checks++;
            }
            return checks;
        }
    }
}
