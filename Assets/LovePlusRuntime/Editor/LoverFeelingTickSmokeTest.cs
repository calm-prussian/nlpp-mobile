using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverFeelingTickSmokeTest
    {
        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_LOVER_FEELING_TICK_OK");
        }
        public static void RunAll()
        {
            var rows = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                "../build/lover-feeling-tick-native.json")))["cases"];
            var index = 0;
            foreach (var row in rows)
            {
                var flags = row["flags"].Select(flag => (uint)flag).ToArray();
                var input = new LovePlusLoverFeelingTickInput((uint)row["stat_a4"],
                    (uint)row["stat_e0"], (uint)row["stat_f4"], (int)row["date_days"],
                    (bool)row["date_present"], (ushort)row["player_days"], (int)row["player_type"],
                    (flag, hour) => flags.Contains(flag));
                var result = LovePlusLoverFeelingTick.Evaluate((int)row["feeling"],
                    (uint)row["friendship"], (int)row["girl"], (int)row["unit"], input);
                if (result != (int)row["result"])
                    throw new InvalidOperationException("Original feeling tick mismatch: " + index + " " + row);
                index++;
            }
        }
    }
}
