using System;

namespace LovePlus.Scenario
{
    /// <summary>Voice request fields from56fbb0/56f91c/56e9f4.
    /// The returned fields still pass through the original voice catalog RNG.</summary>
    public static class LovePlusRenewalInterludeRules
    {
        public readonly struct Voice
        {
            public readonly int Category, Context, Reaction;
            public Voice(int category, int context, int reaction)
            { Category = category; Context = context; Reaction = reaction; }
        }

        public static Voice? Select(int command, int context, int totalResult, int touchLevel,
            int hearts, int highestMode, int chainCount, bool shortSession, int eventKind)
        {
            var heartReaction = hearts == 5 ? 13 : hearts == 3 || hearts == 4 ? 12 : 11;
            if (command == 1153) return new Voice(9, context, heartReaction);
            if (command == 1157) return new Voice(20, 0, 0);
            if (command != 1158) return null;
            switch (totalResult)
            {
                case 0: return null;
                case 1:
                    if (touchLevel < 0 || touchLevel > 4) throw new ArgumentOutOfRangeException(nameof(touchLevel));
                    return new Voice(6, 0, touchLevel + 1);
                case 2: return new Voice(12, context, 0);
                case 3: return new Voice(13, context, heartReaction);
                case 4:
                    if (highestMode < 0 || highestMode > 2) throw new ArgumentOutOfRangeException(nameof(highestMode));
                    var category = eventKind >= 20 && eventKind <= 25 ? eventKind + 5 : 22 + highestMode;
                    var reaction = 0;
                    if (category == 22)
                        reaction = shortSession ? 25 : chainCount >= 5 || highestMode != 0 ? 26
                            : chainCount >= 3 ? 25 : chainCount > 0 ? 24 : 27;
                    else if (category >= 25)
                        reaction = chainCount >= 5 || highestMode != 0 ? 26 : chainCount >= 3 ? 25 : 24;
                    return new Voice(category, 0, reaction);
                default: throw new ArgumentOutOfRangeException(nameof(totalResult));
            }
        }
    }
}
