using System;
using System.IO;

namespace LovePlus.Scenario
{
    // Original55552c FEF weighting after the actual FEE judge has been chosen.
    public static class LovePlusLegacySkinshipVoiceSelection
    {
        private static readonly int[] FeelingMinimum = { 4, 0, 1, 2, 3, 4 };
        private static readonly byte[] RegionContext = { 0, 3, 5, 6, 3, 7, 10, 11, 12, 7, 8, 13, 0 };
        public readonly struct Input
        {
            public readonly uint Personality, RelationshipMode, FeelingLevel;
            public readonly ushort Feeling;
            public readonly sbyte Region;
            public Input(uint personality, uint relationshipMode, uint feelingLevel, ushort feeling, sbyte region)
            { Personality = personality; RelationshipMode = relationshipMode; FeelingLevel = feelingLevel; Feeling = feeling; Region = region; }
        }
        public static int[] Weights(byte[] reactions, ushort[] starts, byte[] judge, int judgeIndex, int category,
            Input input, byte relationship40, bool specialRelationship, byte mode19, uint previousReaction,
            int environmentClass, bool hasFirstItem, bool hasSecondItem)
        {
            if (reactions == null || reactions.Length % 20 != 0 || starts == null || starts.Length != 48 ||
                judge == null || judgeIndex < 0 || judgeIndex * 48 + 48 > judge.Length) throw new InvalidDataException("Actual FEE/FEF rows are required.");
            var weights = new int[reactions.Length / 20];
            var j = judgeIndex * 48; var voiceCategory = judge[j + 25];
            if (voiceCategory >= 48) return weights;
            var start = starts[voiceCategory];
            var end = voiceCategory == 0 || voiceCategory == 47 ? weights.Length : starts[voiceCategory + 1];
            if (voiceCategory == 0) start = 0;
            if (start > weights.Length || end > weights.Length) throw new InvalidDataException("Actual FEF category extent exceeds its bank.");
            for (var index = start; index < end; index++)
            {
                var p = index * 20;
                if (voiceCategory == 0 && judge[j + 26] == 0 || reactions[p + 5] == 0 && reactions[p + 6] == 0 || reactions[p + 5] != voiceCategory) continue;
                var subtype = reactions[p + 6];
                if (!(relationship40 != 0 && subtype == 12 || specialRelationship && subtype == 11 || subtype == judge[j + 26])) continue;
                var weight = 2;
                if (judge[j + 28] != 0)
                {
                    if (reactions[p + 7] != judge[j + 28]) continue;
                    weight = 3;
                }
                var relationGate = true;
                var target = reactions[p + 8]; var comparator = reactions[p + 9];
                if (target != 0 && comparator != 0)
                {
                    var value = unchecked((short)input.Feeling);
                    var match = comparator == 1 ? target == input.Feeling : comparator == 2 ? target <= value : comparator == 3 ? value <= target : comparator == 4 && value < target;
                    if (!match) continue;
                    relationGate = false; weight++;
                }
                var grade = reactions[p + 10];
                if (mode19 == 2 ? grade != 6 : mode19 == 3 ? grade != 5 : grade >= FeelingMinimum.Length || FeelingMinimum[grade] > input.RelationshipMode) continue;
                weight += 1 + (int)input.RelationshipMode;
                if ((subtype < 1 || subtype > 5) && relationGate)
                {
                    var kind = reactions[p + 12]; var mode = input.FeelingLevel; weight = (int)mode;
                    if (mode == 5 || !(kind == 0 || kind == 1 || kind == 2 && mode == 4 || kind == 3 && mode > 2 ||
                        kind == 4 && mode > 1 || kind == 5 && mode < 3 || kind == 6 && mode < 2 || kind == 7 && mode == 0)) continue;
                }
                var context = reactions[p + 11]; var region = input.Region;
                if (region >= 1 && region <= 12)
                {
                    var regionMatch = context == 1 || context == 2;
                    if (context == 9 || context == 15 || context == 19) regionMatch = region == 5 || region == 10;
                    else if (context == 14 || context == 22 || context == 25) regionMatch = region == 12;
                    else if (context == 16 || context == 21 || context == 24) regionMatch = region == 7;
                    else if (context == 17 || context == 18) regionMatch = region == 5 || region == 6 || region == 10;
                    else if (context == 20 || context == 23) regionMatch = region == 6;
                    else if (context != 0 && context != 26 && !regionMatch) regionMatch = RegionContext[region] == context;
                    if (!regionMatch) continue;
                }
                if (context == 15 && environmentClass != 1 || (context == 16 || context == 17) && environmentClass != 2) continue;
                if (context >= 19 && context <= 22 && !hasFirstItem || context >= 23 && context <= 25 && !hasSecondItem) continue;
                if (!LovePlusLegacyKissVoiceSelection.MatchesPersonality(reactions[p + 13], input.Personality, relationship40 != 0)) continue;
                if (category != 6 && category != 7 && category != 8 && U32(reactions, p) == previousReaction) continue;
                weights[index] = weight + 2;
            }
            return weights;
        }
        //578fd0/555078: script response category; original local operands retain
        //the observed mode/level order, including its different grade comparison.
        public static int SelectScript(byte[] rows, ushort[] starts, uint personality, uint relationshipMode,
            uint feelingLevel, int category, int subtype, byte relationship40, bool specialRelationship,
            byte mode19, Func<ushort, uint> randomBelow)
        {
            if (category < 0 || category >= 48) return 0;
            var start = category == 0 ? 0 : starts[category];
            var end = category == 0 || category == 47 ? rows.Length / 20 : starts[category + 1];
            if (start >= end) return 0;
            var weights = new int[end - start]; var total = 0;
            for (var i = start; i < end; i++)
            {
                var p = i * 20; var grade = rows[p + 10]; var type = rows[p + 6];
                if (category == 0 && subtype == 0 || rows[p + 5] != category ||
                    !(type == subtype || relationship40 != 0 && type == 12 || specialRelationship && type == 11)) continue;
                if (mode19 == 2 ? grade != 6 : mode19 == 3 ? grade != 5 : grade >= 6 || FeelingMinimum[grade] > relationshipMode) continue;
                var mode = feelingLevel; var kind = rows[p + 12];
                if (mode == 5 || !(kind == 0 || kind == 1 || kind == 2 && mode == 4 || kind == 3 && mode > 2 || kind == 4 && mode > 1 || kind == 5 && mode < 3 || kind == 6 && mode < 2 || kind == 7 && mode == 0)) continue;
                if (!LovePlusLegacyKissVoiceSelection.MatchesPersonality(rows[p + 13], personality, relationship40 != 0)) continue;
                var weight = (int)feelingLevel + 1;
                if (weight > 0) { weights[i - start] = weight; total += weight; }
            }
            if (total <= 0) return -1;
            var sample = (int)randomBelow(unchecked((ushort)total));
            for (var i = 0; i < weights.Length; i++)
                if ((sample -= weights[i]) < 1) return unchecked((int)U32(rows, (start + i) * 20));
            return unchecked((int)U32(rows, start * 20));
        }
        private static uint U32(byte[] value, int p) => (uint)(value[p] | value[p + 1] << 8 | value[p + 2] << 16 | value[p + 3] << 24);
    }
}
