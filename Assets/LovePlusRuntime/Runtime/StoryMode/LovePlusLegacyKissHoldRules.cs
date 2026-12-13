using System;
namespace LovePlus.Scenario
{
    /// <summary>55e670 phase2 decision prefix. No response/score is manufactured here.</summary>
    public static class LovePlusLegacyKissHoldRules
    {
        public static int SelectAction(int task, int region, short count, long age, long sincePulse)
        {
            if (task != 5 && task != 8 || region < 1 || region > 23 || count > 10 || age < 100) return -1;
            if (age > 4000 && count >= 1) return 2;
            if (region != 3 && region != 4 || sincePulse <= 400) return -1;
            return count == 0 ? 0 : count == 10 ? 2 : 1;
        }
        //55c1d8 consumes RNG even when the two startup entries are identical.
        public static uint Voice(int girl, int action, short count, Func<ushort, uint> randomBelow)
        {
            if (girl < 0 || girl > 2) throw new ArgumentOutOfRangeException(nameof(girl));
            if (action == 0) { randomBelow(2); return Start[girl]; }
            if (action == 1) return count == 4 ? Middle[girl] + randomBelow(2) : uint.MaxValue;
            if (action == 2) return Finish[girl] + randomBelow(3);
            throw new ArgumentOutOfRangeException(nameof(action));
        }
        private static readonly uint[] Start = { 0x5f35, 0xcd30, 0x13b0c };
        private static readonly uint[] Middle = { 0x5f37, 0xcd32, 0x13b0e };
        private static readonly uint[] Finish = { 0x5f39, 0xcd34, 0x13b10 };
    }
}
