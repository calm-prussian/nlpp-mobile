namespace LovePlus.Scenario
{
    /// <summary>Native1085→35f030 classifies background/spot IDs. These ranges
    /// are separate from native59's appointment map areas and aliases.</summary>
    public static class LovePlusSpotAreaRules
    {
        //Native60→360ad0 takes an AREA signed byte, not a destination ID.
        public static int StationBackground(uint rawArea)
        {
            switch (unchecked((sbyte)rawArea))
            {
                case 0: case 5: return 0;
                case 1: return 47;
                case 2: return 72;
                case 3: return 97;
                case 4: return 120;
                case 6: return 408;
                case 7: return 177;
                default: return -1;
            }
        }

        public static int Area(uint rawSpot)
        {
            var spot = (int)unchecked((short)rawSpot);
            if ((spot >= 0 && spot <= 46) || (spot >= 167 && spot <= 169) ||
                (spot >= 213 && spot <= 249)) return 0;
            if ((spot >= 47 && spot <= 71) || (spot >= 250 && spot <= 276)) return 1;
            if ((spot >= 72 && spot <= 96) || (spot >= 277 && spot <= 299)) return 2;
            if ((spot >= 97 && spot <= 119) || spot == 170 || (spot >= 300 && spot <= 340)) return 3;
            if ((spot >= 120 && spot <= 132) || (spot >= 341 && spot <= 378)) return 4;
            if ((spot >= 133 && spot <= 166) || (spot >= 171 && spot <= 175) ||
                (spot >= 379 && spot <= 407) || spot == 490) return 5;
            if (spot >= 408 && spot <= 452) return 6;
            if (spot >= 176 && spot <= 212) return 7;
            return -1;
        }
    }
}
