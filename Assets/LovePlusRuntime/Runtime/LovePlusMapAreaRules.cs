namespace LovePlus.Scenario
{
    /// <summary>35ece8 ->35ee08: map area, including detailed map aliases.
    /// These IDs are unrelated to BGParam background classifications.</summary>
    public static class LovePlusMapAreaRules
    {
        // Inclusive first/last and parent map from the original35ee08 branches.
        private static readonly int[,] DetailedMaps =
        {
            { 10001, 10001, 1 }, { 10101, 10101, 2 }, { 10201, 10206, 3 },
            { 10301, 10303, 9 }, { 10401, 10407, 101 }, { 10501, 10506, 103 },
            { 10601, 10607, 105 }, { 10701, 10707, 201 }, { 10801, 10801, 202 },
            { 10901, 10903, 205 }, { 11001, 11006, 301 }, { 11101, 11107, 302 },
            { 11201, 11202, 303 }, { 11301, 11301, 305 }, { 11401, 11404, 306 },
            { 11501, 11502, 401 }, { 11601, 11603, 403 }, { 11701, 11703, 404 },
            { 11801, 11803, 405 }, { 11901, 11904, 406 }, { 12001, 12006, 602 },
            { 12101, 12101, 608 }
        };

        public static int Area(uint rawMap)
        {
            var map = (int)unchecked((short)rawMap);
            if (map >= 10001 && map <= 12102)
            {
                var parent = -1;
                for (var index = 0; index < DetailedMaps.GetLength(0); index++)
                    if (map >= DetailedMaps[index, 0] && map <= DetailedMaps[index, 1])
                    { parent = DetailedMaps[index, 2]; break; }
                map = parent;
            }
            if (map >= 1 && map <= 21) return 0;
            if (map >= 101 && map <= 117) return 1;
            if (map >= 201 && map <= 218) return 2;
            if (map >= 301 && map <= 318) return 3;
            if (map >= 401 && map <= 416) return 4;
            if (map >= 501 && map <= 507) return 5;
            if (map >= 601 && map <= 615) return 6;
            return -1;
        }
    }
}
