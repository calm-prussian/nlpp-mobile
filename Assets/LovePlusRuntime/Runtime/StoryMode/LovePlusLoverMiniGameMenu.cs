using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverMiniGameMenu
    {
        // 6cb4c4/72e748 read the acquired special-item bank. 32f378 lays
        // buttons out as puzzle, kung-fu, TwinBee; 32f544 returns 20,22,21.
        public static IReadOnlyList<int> Read(ScenarioGameState state, out bool complete)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            var special = new LovePlusLoverSpecialItemState(state);
            var twinKnown = special.TryOwns(0x91, out var twin);
            var kungKnown = special.TryOwns(0x93, out var kung);
            complete = twinKnown && kungKnown;
            var kinds = new List<int> { 0 };
            if (kungKnown && kung) kinds.Add(2);
            if (twinKnown && twin) kinds.Add(1);
            return kinds;
        }

        public static uint NewFlag(int kind)
        {
            if (kind < 0 || kind > 2) throw new ArgumentOutOfRangeException(nameof(kind));
            return 0x04000692u + (uint)kind;
        }
    }
}
