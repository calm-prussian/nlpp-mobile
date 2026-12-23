using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public static class LovePlusScenarioStatusIndicatorPolicy
    {
        public static bool TryResolveEventGirl(
            bool isFriendMode,
            bool isEventPresentation,
            int openingCharacter,
            int requiredStoryCharacter,
            out uint girl)
        {
            girl = 0u;
            if (!isFriendMode || !isEventPresentation)
            {
                return false;
            }

            var candidate = IsGirl(openingCharacter)
                ? openingCharacter
                : requiredStoryCharacter;
            if (!IsGirl(candidate))
            {
                return false;
            }

            girl = checked((uint)candidate);
            return true;
        }

        // Native MenuEventClockInfoFooter (code.bin 0x335ce0..0x335d44, 0x335b14):
        // TYPE icon index = FUN_0026a72c(girl, characterType) - 1 (0=TYPE-A, 1=TYPE-B, 2=TYPE-C).
        // FEEL icon index = 4 - GirlFeelingFiveLevel(characterType, rawFeeling) (00=best..04=worst).
        public static void ResolveFooterIconIndices(
            uint girl,
            int characterType,
            int rawFeeling,
            out int typeIndex,
            out int feelingIndex)
        {
            var clampedType = characterType < 0 ? 0 : characterType > 3 ? 3 : characterType;
            var scriptNumber = LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(girl, clampedType);
            typeIndex = scriptNumber < 1 ? 0 : scriptNumber > 3 ? 2 : scriptNumber - 1;
            var level = LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(clampedType, rawFeeling);
            feelingIndex = level < 0 ? 4 : level > 4 ? 0 : 4 - level;
        }

        private static bool IsGirl(int character)
        {
            return character >= 0 && character < LovePlusProgressionState.GirlCount;
        }
    }
}
