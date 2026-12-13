using System;

namespace LovePlus.Scenario
{
    /// <summary>Original26c0d0 sets +5c experience, not the separate +48 Feeling.</summary>
    public static class LovePlusLoverFriendshipLevelRules
    {
        public static int ValueForLevel(uint level, int lower, int upper)
        {
            var requested = 0;
            if (unchecked((int)level) > 0)
                requested = level < 23 ? LovePlusLoverFeelingTickTable.Thresholds[(int)level - 1] - 1 : 0x183b2;
            //Retain the original upper-first signed comparison, including an
            //explicitly observed inverted bounds pair. Do not reorder clamps.
            return requested >= upper ? upper : requested <= lower ? lower : requested;
        }
    }
}
