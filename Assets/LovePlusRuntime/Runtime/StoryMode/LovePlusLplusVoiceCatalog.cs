using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Standalone LoveplusModeHome idle fallback1f5ce4, distinct from
    /// Renewal's scene-token voice catalog. Values are original sound IDs.</summary>
    public static class LovePlusLplusVoiceCatalog
    {
        //7269fc: three ranges of the shared +48 Feeling, not friendship+5c
        //and not the five-category726a30 used by ordinary Touch.
        public static int FeelingCategory(int characterType, int rawFeeling)
        {
            if (characterType < 0 || characterType > 3) throw new ArgumentOutOfRangeException(nameof(characterType));
            var value = unchecked((short)rawFeeling);
            return value < LovePlusLplusVoiceRows.Thresholds[characterType * 2] ? 1 :
                value < LovePlusLplusVoiceRows.Thresholds[characterType * 2 + 1] ? 2 : 3;
        }

        public static IReadOnlyList<uint> EligibleIdleVoices(int girl, int characterType, int rawFeeling)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            var category = FeelingCategory(characterType, rawFeeling);
            var rows = LovePlusLplusVoiceRows.Girls[girl];
            var result = new List<uint>();
            for (var row = 0; row < rows.Length; row += 3)
                if (rows[row + 1] == category || (category == 3 && rows[row + 1] == 2))
                    result.Add(rows[row + 2]);
            return result.AsReadOnly();
        }

        //6ebc5c receives the eligible count, rather than drawing from all
        //voices and then rerolling. The task owns its RNG; no clock/random
        //seed or persistent-player RNG is invented inside this catalog.
        public static uint SelectIdleVoice(LovePlusLoverModeState lover, Func<int, int> chooseIndex)
        {
            if (lover == null || !lover.IsActive || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("L+ idle selection requires its actual Lover record.");
            if (chooseIndex == null) throw new ArgumentNullException(nameof(chooseIndex));
            var eligible = EligibleIdleVoices(lover.GirlId, lover.CharacterType.Value, lover.Feeling.Value);
            if (eligible.Count == 0) throw new InvalidOperationException("Original L+ idle voice table has no eligible row.");
            var selected = chooseIndex(eligible.Count);
            if (selected < 0 || selected >= eligible.Count) throw new ArgumentOutOfRangeException(nameof(chooseIndex));
            return eligible[selected];
        }
    }
}
