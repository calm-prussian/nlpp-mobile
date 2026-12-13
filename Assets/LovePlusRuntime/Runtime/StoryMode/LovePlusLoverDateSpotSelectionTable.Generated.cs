// Generated from original code.bin table7a352c by LovePlusLoverDateSpotSelectionNative.
namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverDateSpotSelection
    {
        private sealed class Row
        {
            public readonly short Map;
            public readonly uint Key;
            public readonly bool WetWeatherAllowed;
            public Row(short map, uint key, bool wetWeatherAllowed)
            { Map = map; Key = key; WetWeatherAllowed = wetWeatherAllowed; }
        }

        private static Row[] FindRows(short map)
        {
            switch (map)
            {
                case 602: return new[] { new Row(12001, 3, true), new Row(12002, 4, true), new Row(12003, 5, true) };
                case 103: return new[] { new Row(10501, 6, true), new Row(10502, 7, true), new Row(10503, 8, true), new Row(10504, 9, true), new Row(10505, 10, true), new Row(10506, 11, true) };
                case 105: return new[] { new Row(10601, 12, true), new Row(10602, 13, true), new Row(10603, 14, true) };
                case 201: return new[] { new Row(10704, 15, false), new Row(10705, 16, true), new Row(10706, 17, false), new Row(10701, 18, true), new Row(10702, 19, true), new Row(10703, 20, true) };
                case 205: return new[] { new Row(10901, 22, true), new Row(10902, 23, true), new Row(10903, 24, true) };
                case 306: return new[] { new Row(11401, 29, true), new Row(11403, 30, true), new Row(11404, 31, false), new Row(11402, 32, false) };
                case 302: return new[] { new Row(11101, 25, true), new Row(11103, 26, true), new Row(11102, 27, true), new Row(11104, 28, true) };
                case 403: return new[] { new Row(11601, 33, true), new Row(11602, 34, true), new Row(11603, 35, true) };
                case 405: return new[] { new Row(11801, 36, false), new Row(11802, 37, false), new Row(11803, 38, true) };
                case 406: return new[] { new Row(11901, 39, false), new Row(11902, 40, false), new Row(11903, 41, true) };
                default: return null;
            }
        }
    }
}
