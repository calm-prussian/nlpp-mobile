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

        private static bool IsGirl(int character)
        {
            return character >= 0 && character < LovePlusProgressionState.GirlCount;
        }
    }
}
