// Generated from code.bin 405944 -> 8a5c00 and verified by actual 40590c.
// tools/LovePlusFriendEncounterSituation.py; no guide-derived rules.
namespace LovePlus.Scenario
{
    internal static class LovePlusFriendEncounterSituationTable
    {
        private static readonly byte[] Categories =
        {
            0, 0, 0, 0, 0, 7, 12, 0, 7, 0, 0, 0, 7, 0, 0, 0, 9, 0, 0, 2, 0, 0, 12, 0, 7, 0, 2, 0,
            0, 0, 0, 0, 8, 0, 0, 0, 0, 8, 2, 0, 0, 8, 13, 0, 7, 0, 0, 0, 0, 0, 0, 2, 8, 0, 13, 0,
            0, 0, 0, 0, 0, 8, 0, 2, 0, 10, 14, 0, 0, 0, 2, 0, 0, 10, 0, 0, 10, 9, 0, 0, 0, 14, 0, 0,
            0, 0, 0, 0, 0, 0, 12, 0, 0, 0, 2, 0, 0, 7, 0, 0, 7, 0, 0, 2, 0, 0, 0, 0, 0, 12, 0, 0,
            0, 0, 0, 0, 0, 8, 2, 0, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 13, 0, 0, 0, 0, 0, 0, 0, 13, 2,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 9, 0, 0, 2, 0, 0, 14, 0, 0, 10, 2, 0, 0, 14, 0, 0,
            0, 2, 0, 0, 7, 0, 2, 0, 0, 0, 0, 0, 0, 7, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12, 0, 0,
            0, 13, 0, 0, 0, 0, 0, 0, 8, 0, 0, 2, 0, 0, 0, 0, 0, 8, 13, 0, 0, 0, 2, 0, 0, 0, 0, 0,
            0, 0, 2, 0, 0, 0, 0, 0, 0, 0, 14, 0, 0, 0, 14, 0, 0, 0, 2, 0, 0, 10, 0, 0, 8, 0, 0, 0,
        };

        internal static byte Lookup(int route, int girl, int weekday, int slot)
        {
            if ((uint)route >= 3 || (uint)girl >= 3 || (uint)weekday >= 7 || (uint)slot >= 4) return 0;
            return Categories[((route * 3 + girl) * 7 + weekday) * 4 + slot];
        }
    }
}
