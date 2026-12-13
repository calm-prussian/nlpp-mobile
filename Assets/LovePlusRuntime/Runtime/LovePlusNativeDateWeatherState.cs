using System;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusNativeDateWeatherState
    {
        // Global date owner 0x8bfa88: +458, +45c, +3c0, and date+6e.
        public uint baseline;
        public uint selected;
        public int mode;
        public bool special;

        // Literal table constructed by 0x3ac640, not a forecast/scene heuristic.
        private static readonly uint[,] Automatic =
        {
            { 0, 1, 1, 1 }, { 0, 1, 2, 3 },
            { 1, 1, 2, 3 }, { 1, 1, 2, 3 }
        };

        public uint Weather => special && (mode == 25 || mode == 29 || mode == 30 || mode == 36 || mode == 37)
            ? baseline : selected;

        public bool Change(uint selector)
        {
            var preceding = selected;
            if (selector < 4) selected = selector;
            else if (selected < 4 && baseline < 4) selected = Automatic[selected, baseline];
            return selected != preceding;
        }

        public LovePlusNativeDateWeatherState Copy() => (LovePlusNativeDateWeatherState)MemberwiseClone();
    }
}
