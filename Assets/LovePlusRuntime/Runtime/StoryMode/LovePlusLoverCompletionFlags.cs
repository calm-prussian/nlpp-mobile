using System;

namespace LovePlus.Scenario
{
    /// <summary>4d0e50's 259254 completion-bit repair; not an invented cuisine reward.</summary>
    public static class LovePlusLoverCompletionFlags
    {
        private static readonly uint[] GirlBanks = { 0x94000000u, 0x8b000000u, 0x81000000u };

        public static void ApplyObservedCompletionFlags(ScenarioGameState state)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            for (uint category = 0; category < 3; category++)
            {
                var target = 0x0400020au + category;
                if (state.ReadU8Flag(target) != 0) continue;
                var found = false;
                foreach (var bank in GirlBanks)
                {
                    for (uint item = 0; item < 6; item++)
                    {
                        if (state.ReadBitFlag(bank + 0x5c1u + category * 6u + item) == 0) continue;
                        found = true;
                        break;
                    }
                    if (found) break;
                }
                if (found) state.WriteU8Flag(target, 1);
            }
        }
    }
}
