using System;

namespace LovePlus.Scenario
{
    /// <summary>55552c: one FEE decision, FF0 motion and FEF response. Selection
    /// does not apply effects; each task owns the ordering of555ef4/557ef0.</summary>
    public sealed class LovePlusLegacyReactionSelection
    {
        public int JudgeRow { get; private set; } = -1;
        public uint JudgeId { get; private set; }
        public int MotionRow { get; private set; } = -1;
        public byte Kind { get; private set; }
        public uint Reaction { get; private set; }
        public uint VoiceToken { get; private set; } = uint.MaxValue;
        public bool HasResponse { get; private set; }
        public byte[] Commands { get; } = new byte[6];
        public short[] Values { get; } = new short[6];

        public static LovePlusLegacyReactionSelection Select(LovePlusLegacySkinshipResources resources,
            byte mode, byte action, byte axis, byte region, byte variant, byte conditionMode,
            LovePlusLegacyJudgeContext context, LovePlusLegacySkinshipVoiceSelection.Input voice,
            byte mode19, uint previousReaction, int environmentClass, bool firstItem, bool secondItem,
            Func<ushort, uint> randomBelow)
        {
            if (resources == null || context == null || randomBelow == null) throw new ArgumentNullException();
            var result = new LovePlusLegacyReactionSelection();
            if (!resources.Ready) return result;
            if (region == 11 && conditionMode == 0) region = 10;
            var judge = resources.Judge;
            var row = LovePlusLegacyJudgeSelection.Select(judge, resources.JudgeCategories, mode, action,
                axis, region, conditionMode, context, randomBelow);
            if (row < 0) return result;
            var offset = row * 48;
            var category = LovePlusLegacyJudgeSelection.Category(mode, action);
            result.JudgeRow = row;
            result.JudgeId = unchecked((ushort)Read16(judge, offset));
            result.Kind = judge[offset + 27] == 0 ? judge[offset + 24] : judge[offset + 27];
            result.MotionRow = LovePlusLegacyMotionSelection.Select(resources.Motions, (uint)category,
                judge[offset + 24], region, conditionMode, variant, randomBelow);
            Array.Copy(judge, offset + 29, result.Commands, 0, 6);
            for (var index = 0; index < 6; index++) result.Values[index] = Read16(judge, offset + 36 + index * 2);
            voice = new LovePlusLegacySkinshipVoiceSelection.Input(voice.Personality, voice.RelationshipMode,
                voice.FeelingLevel, voice.Feeling, unchecked((sbyte)region));
            var weights = LovePlusLegacySkinshipVoiceSelection.Weights(resources.Reactions, resources.ReactionCategories,
                judge, row, category, voice, context.Relationship40, false, mode19, previousReaction,
                environmentClass, firstItem, secondItem);
            var total = 0;
            foreach (var weight in weights) total += weight;
            if (total <= 0) return result;
            var sample = (int)randomBelow(unchecked((ushort)total));
            for (var index = 0; index < weights.Length; index++)
            {
                if (weights[index] <= 0 || (sample -= weights[index]) >= 1) continue;
                result.HasResponse = true;
                result.Reaction = Read32(resources.Reactions, index * 20);
                result.VoiceToken = Read32(resources.Reactions, index * 20 + 16);
                break;
            }
            return result;
        }
        private static short Read16(byte[] bytes, int offset) => unchecked((short)(bytes[offset] | bytes[offset + 1] << 8));
        private static uint Read32(byte[] bytes, int offset) => (uint)(bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24);
    }
}
