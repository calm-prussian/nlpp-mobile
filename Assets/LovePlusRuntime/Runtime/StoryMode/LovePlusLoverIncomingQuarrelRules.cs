using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5d9224 quarrel call scan; original heroine order0..2.</summary>
    public static class LovePlusLoverIncomingQuarrelRules
    {
        public static byte Select(ScenarioGameState state, int currentGirl)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (currentGirl < 0 || currentGirl > 2) throw new ArgumentOutOfRangeException(nameof(currentGirl));
            var record = new LovePlusLoverDateParentReturn(state);
            for (var girl = 0; girl < 3; girl++)
            {
                if (state.ReadBitFlag(0x04000397u + (uint)girl) == 0) continue;
                var level = state.ReadU8Flag(0x04000220u + (uint)girl);
                var age = state.ReadU8Flag(0x0400080du + (uint)girl);
                if (girl == currentGirl && !LovePlusLoverIncomingTelephoneState.Read(record, 21) && level > 2 && age < 6)
                    return 31;
                if (!LovePlusLoverIncomingTelephoneState.Read(record, 22 + girl) && level > 1 && age < 4)
                    return (byte)(32 + girl);
            }
            return 0;
        }
    }
}
