using System;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusNativeWeatherState
    {
        public uint weather;
        public uint wind;
        public bool enabled;
        public bool replay;
        public LovePlusNativeWeatherHistory history;
        public LovePlusNativeDateWeatherState date;

        // Date owner absence is meaningful in the original VM, not sunny/zero.
        public uint DateWeather => date?.Weather ?? 1u;

        public void ChangeDate(uint selector)
        {
            date?.Change(selector);
            ChangeWeather(DateWeather);
        }

        public void ChangeWeather(uint selector) => ChangeWeather(selector, null);

        internal bool ChangeWeather(uint selector, uint? processWind)
        {
            // 0x3ea804: invalid input does not even advance the history cursor.
            if (selector >= 4) return false;
            weather = selector;
            if (history == null || !enabled) return false;
            if (replay)
            {
                if (!history.AdvanceReplay()) return false;
                weather = history.Weather;
                wind = history.Wind;
                return true;
            }
            if (history.AllocateNext() != ushort.MaxValue) history.Write(weather, processWind ?? wind);
            return false;
        }

        public bool ChangeWind(uint selector)
        {
            if (selector >= 3) return false;
            wind = selector;
            return true;
        }

        public LovePlusNativeWeatherState Copy()
        {
            var copy = (LovePlusNativeWeatherState)MemberwiseClone();
            copy.history = history?.Copy();
            copy.date = date?.Copy();
            return copy;
        }
    }
}
