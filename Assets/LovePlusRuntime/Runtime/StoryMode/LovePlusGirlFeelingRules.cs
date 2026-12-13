using System;

namespace LovePlus.Scenario
{
    /// <summary>The shared relationship +48 scalar. Caller supplies its actual
    /// bounds: a new Lover uses0..255, while a new Friend uses81..255.</summary>
    public static class LovePlusGirlFeelingRules
    {
        public static int Level(int characterType, int rawFeeling) //726a30
        {
            if (characterType < 0 || characterType >= 4) return 0;
            var value = unchecked((short)rawFeeling);
            for (var level = 0; level < 4; level++)
                if (value < LovePlusFriendModeNativeContract.GirlFeelingFiveLevelThresholds[characterType, level]) return level;
            return 4;
        }

        //26aaa8 writes the previous value separately, then sets the requested
        //level's LOWER threshold. It does not add a fixed number of points.
        public static int ValueForLevel(int characterType, uint level, short lower, short upper)
        {
            if (characterType < 0 || characterType >= 4) throw new ArgumentOutOfRangeException(nameof(characterType));
            var value = level >= 1 && level <= 4
                ? LovePlusFriendModeNativeContract.GirlFeelingFiveLevelThresholds[characterType, (int)level - 1] : 0;
            return value >= upper ? upper : value <= lower ? lower : value;
        }
    }
}
