using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Original554178 FF1 weighted voice selection, distinct from
    /// Renewal's voice catalog. Uses only the loaded original331-row bank.</summary>
    public static class LovePlusLegacyKissVoiceSelection
    {
        internal static short SelectScriptResponse(LovePlusRenewalSsbResource bank,
            LovePlusLegacyReactionState control, LovePlusLoverModeState lover, byte selector,
            Func<ushort, uint> randomBelow)
        {
            // 579ba4 leaves both caches alone when the original FF1 object is absent.
            if (bank == null) return 0;
            control.CachedReaction = -1;
            // 553c10 needs the FF1 buffer and the actual current Lover binding (+bc).
            // The separate relationship byte +40 is only a subsequent row filter.
            if ((!bank.Pending && !bank.Ready) || lover?.NativeMode != 2 || selector > 27)
                return control.CachedReaction;
            if (lover.CharacterType is not int characterType || lover.Feeling is not int feeling)
                return control.CachedReaction;
            var level = LovePlusGirlFeelingRules.Level(characterType, feeling);
            var limit = 0;
            if (selector is >= 7 and <= 16 and not 13)
            {
                // Old saves may lack this native field. Keep fixed-category
                // responses usable without fabricating a friendship rank.
                if (lover.Friendship is not int points) return control.CachedReaction;
                var friendship = LovePlusLoverFeelingTick.FriendshipLevel(unchecked((uint)points));
                limit = Math.Max(1, Math.Min(100, (level + 1) * friendship));
            }
            uint axis = 3, reaction = 9, region;
            if (selector <= 6) { axis = 1; reaction = selector < 3 ? 1u : 2u; region = (uint)selector + 1; }
            else if (selector == 7 || selector == 8)
            { axis = 1; reaction = 6; var roll = randomBelow((ushort)(limit / 33 + 1)); region = (uint)(selector == 7 ? 19 : 22) + (roll == 1 ? 1u : roll == 2 ? 2u : 0); }
            else if (selector == 9 || selector == 11 || selector == 15)
            { var roll = randomBelow((ushort)(limit / 25 + 1)); region = (uint)(selector == 9 ? 37 : selector == 11 ? 46 : 56) + (roll >= 1 && roll <= 3 ? roll : 0); }
            else if (selector == 10)
            { var roll = randomBelow((ushort)(limit / 20 + 1)); region = 41 + (roll >= 1 && roll <= 4 ? roll : 0); }
            else if (selector == 12 || selector == 14 || selector == 16)
            { var roll = randomBelow((ushort)(limit / 50 + 1)); region = (uint)(selector == 12 ? 50 : selector == 14 ? 53 : 60) + (roll == 1 ? 1u : 0); }
            else if (selector == 13) region = 52;
            else if (selector == 17) { axis = 2; reaction = 8; region = (uint)(control.KissFinishType >= 1 && control.KissFinishType <= 4 ? 37 - control.KissFinishType : 32); }
            else if (selector >= 18 && selector <= 23) region = (uint)selector + 44;
            else { axis = 4; reaction = (uint)selector - 14; region = (uint)selector + 44; }
            // A pending request still reaches the category draw above. 554178
            // rejects its rows before doing a second, weighted draw.
            control.VoiceToken = uint.MaxValue;
            if (!bank.Ready) return control.CachedReaction;
            if (lover.SharedByte40 is not byte relationship40) return control.CachedReaction;
            var rows = bank.Rows;
            var weights = Weights(rows, axis, reaction, region, (uint)characterType, relationship40 != 0, control.KissCount, level);
            var selected = Select(weights, randomBelow);
            if (selected >= 0)
            {
                control.CachedReaction = unchecked((short)rows[selected].Id);
                control.VoiceToken = rows[selected].Token;
            }
            return control.CachedReaction;
        }

        public static bool MatchesPersonality(byte filter, uint personality, bool relationship40)
        {
            if (relationship40 && (personality == 0 && filter == 16 || personality == 1 && filter == 14 ||
                personality == 2 && filter == 15 || personality == 3 && filter == 13)) return true;
            switch (personality)
            {
                case 0: return filter == 1 || filter == 2 || filter == 4 || filter == 6 || filter == 8 || filter == 12;
                case 1: return filter == 1 || filter == 2 || filter == 3 || filter == 5 || filter == 8 || filter == 10;
                case 2: return filter == 1 || filter == 2 || filter == 4 || filter == 6 || filter == 7 || filter == 11;
                case 3: return filter == 1 || filter == 2 || filter == 3 || filter == 5 || filter == 7 || filter == 9;
                default: return false;
            }
        }

        public static int[] Weights(IReadOnlyList<LovePlusRenewalSsbResource.Row> rows, uint axis,
            uint reaction, uint region, uint personality, bool relationship40, ushort? count11C, int feelingLevel)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            var weights = new int[rows.Count];
            for (var index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                if (row.Filter0 != 0 && axis != 0 && row.Filter0 != axis) continue;
                var weight = 3;
                if (row.Filter1 == 7 && reaction == 2)
                {
                    if (!count11C.HasValue) continue;
                    var count = count11C.Value;
                    var milestone = Between(row.Id, 0x222, 2) && count == 49 || Between(row.Id, 0x224, 2) && count == 99 ||
                        Between(row.Id, 0x226, 2) && count == 199 || Between(row.Id, 0x228, 2) && count == 299 ||
                        row.Id == 0x22a && count == 399 || row.Id == 0x22b && count == 499 || row.Id == 0x22c && count == 999;
                    if (!milestone) continue;
                    for (var previous = 0; previous < weights.Length; previous++)
                        if (weights[previous] < 100) weights[previous] = 0;
                    weight = 100;
                }
                else
                {
                    if (row.Filter1 != 0 && reaction != 0 && row.Filter1 != reaction) continue;
                    if (row.Filter3 != 0 && region != 0 && row.Filter3 != region) continue;
                }
                if (!MatchesPersonality(row.Filter4, personality, relationship40)) continue;
                weight++;
                if (count11C.HasValue)
                {
                    var count = count11C.Value;
                    if (reaction == 2)
                    {
                        if (Between(row.Id, 0x19b, 5) && count < 3) weight += 5;
                        if (Between(row.Id, 0x1a0, 3) && count == 3) weight += 5;
                        if (Between(row.Id, 0x1a3, 2) && count > 3) weight += 5;
                        if (Between(row.Id, 0x1a5, 2) && count < 3) weight += 5;
                        if (Between(row.Id, 0x1a7, 2) && count > 3) weight += 5;
                        if (Between(row.Id, 0x1b4, 7) && count < 3) weight += 5;
                        if (Between(row.Id, 0x1bb, 5) && count > 2) weight += 5;
                        if (Between(row.Id, 0x1da, 3) && feelingLevel > 3) weight += 5;
                        if (Between(row.Id, 0x1dd, 3) && feelingLevel > 2) weight += 5;
                        if (Between(row.Id, 0x1e0, 2) && feelingLevel < 3) weight += 5;
                    }
                    else if (reaction == 9)
                    {
                        if (Between(row.Id, 0x285, 3) && feelingLevel > 3) weight += 5;
                        if (Between(row.Id, 0x288, 3) && feelingLevel > 2) weight += 5;
                        if (Between(row.Id, 0x28b, 2) && feelingLevel < 3) weight += 5;
                    }
                }
                weights[index] = weight;
            }
            return weights;
        }

        public static int Select(int[] weights, Func<ushort, uint> randomBelow)
        {
            if (weights == null || randomBelow == null) throw new ArgumentNullException();
            var total = 0;
            foreach (var weight in weights) total += weight;
            if (total <= 0) return -1;
            var remaining = unchecked((int)randomBelow(unchecked((ushort)total)));
            for (var index = 0; index < weights.Length; index++)
                if (weights[index] > 0 && (remaining -= weights[index]) < 1) return index;
            return 0; //Original fallback when no row consumed the supplied sample.
        }
        private static bool Between(uint value, uint first, uint length) => unchecked(value - first) < length;
    }
}
