using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public static class LovePlusScenarioStatusIndicatorPolicy
    {
        public static bool TryResolveEventGirl(
            bool supportsStatusFooter,
            bool isEventPresentation,
            int openingCharacter,
            int requiredStoryCharacter,
            out uint girl) =>
            TryResolveEventGirl(
                supportsStatusFooter,
                isEventPresentation,
                activeScriptCharacter: -1,
                scriptHidCharacter: false,
                openingCharacter,
                requiredStoryCharacter,
                out girl);

        // Native MenuEventClockInfo::SetHeroine (code.bin 0x23995c -> 0x335f88):
        // Shown in all HUD footer modes (0x23970c modes 0..3: Friend + Lover RTM/Date/Travel/Skip/Diary,
        // excluding mode 4 L+ Mode) whenever ScriptProcess has an active heroine [ScriptProcess + 0x258] in 0..2
        // (0x3ec01c on 33-on, 0x3ec154 -1 on 34-off), falling back to authored scene metadata prior to 33-on/34-off.
        public static bool TryResolveEventGirl(
            bool supportsStatusFooter,
            bool isEventPresentation,
            int activeScriptCharacter,
            bool scriptHidCharacter,
            int openingCharacter,
            int requiredStoryCharacter,
            out uint girl)
        {
            girl = 0u;
            if (!supportsStatusFooter || !isEventPresentation || scriptHidCharacter)
            {
                return false;
            }

            var candidate = IsGirl(activeScriptCharacter)
                ? activeScriptCharacter
                : IsGirl(openingCharacter)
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
