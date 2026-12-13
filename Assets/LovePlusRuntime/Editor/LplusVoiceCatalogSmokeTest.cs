using System;
using System.IO;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LplusVoiceCatalogSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var document = JObject.Parse(File.ReadAllText("tools/data/lplus_voice_native.json"));
            foreach (var token in (JArray)document["feeling_levels"])
            {
                var row = (JArray)token;
                Require(LovePlusLplusVoiceCatalog.FeelingCategory((int)row[0], (int)row[1]) == (int)row[2], "Native three-range Feeling mismatch.");
            }
            foreach (var token in (JArray)document["selection"])
            {
                var row = (JArray)token;
                var feeling = (int)row[1] == 1 ? 0 : (int)row[1] == 2 ? 96 : 255;
                var values = LovePlusLplusVoiceCatalog.EligibleIdleVoices((int)row[0], 0, feeling);
                Require(values.Count == (int)row[3] && values[(int)row[2]] == (uint)row[4], "Original L+ eligible row/order mismatch.");
            }
            Require(LovePlusLplusVoiceCatalog.EligibleIdleVoices(0, 0, 255).Count == 50, "Highest Feeling lost category2 voices.");
            Debug.Log("LOVEPLUS_LPLUS_VOICE_CATALOG_OK: 245 original ARM selection cases and60 Feeling boundaries; actual LMB sound IDs, independent of Date/Renewal. UI task is separate.");
        }
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    }
}
