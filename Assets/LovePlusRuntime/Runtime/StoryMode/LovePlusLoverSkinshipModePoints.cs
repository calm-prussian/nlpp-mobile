using System;

namespace LovePlus.Scenario
{
    public static class LovePlusLoverSkinshipModePoints
    {
        //579988 ->72fba0 reads Renewal+4/+6 signed16 and +8 signed8.
        //Date skill24 floors modes1/2 and the negative-mode magnitude at127.
        public static int Read(uint selector, short first, short second, sbyte signedMode, bool dateSkill24)
        {
            switch (unchecked((byte)selector))
            {
                case 1: return dateSkill24 ? Math.Max(127, (int)first) : first;
                case 2: return dateSkill24 ? Math.Max(127, (int)second) : second;
                case 3: return Math.Max(0, (int)signedMode);
                case 4: return dateSkill24 ? 127 : Math.Max(0, -(int)signedMode);
                default: return 0;
            }
        }
    }
}
