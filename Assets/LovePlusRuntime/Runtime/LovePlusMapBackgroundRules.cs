namespace LovePlus.Scenario
{
    /// <summary>Original57/58 map and background ID domains. These are distinct
    /// from map areas, background areas and the displayed dynamic scene ID.</summary>
    public static partial class LovePlusMapBackgroundRules
    {
        //1115 ->35ec7c: valid background-selector domains, not map membership.
        //The VM narrows its final argument to signed16 before the unsigned test.
        public static bool IsValidSpot(uint rawBackground)
        {
            var value = unchecked((uint)(short)rawBackground);
            return value <= 490 || value - 5000 <= 170 || value - 8000 <= 5 || value == 9000;
        }

        public static int Background(uint rawMap) => Lookup(MapBackgroundRuns, unchecked((short)rawMap));
        public static int MainMap(uint rawBackground) => Lookup(BackgroundMapRuns, unchecked((short)rawBackground));

        private static int Lookup(int[,] runs, int value)
        {
            var first = 0;
            var last = runs.GetLength(0) - 1;
            while (first < last)
            {
                var middle = (first + last) / 2;
                if (value <= runs[middle, 0]) last = middle;
                else first = middle + 1;
            }
            return runs[first, 1];
        }
    }
}
