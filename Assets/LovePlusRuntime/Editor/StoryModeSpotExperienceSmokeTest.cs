using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class StoryModeSpotExperienceSmokeTest
    {
        public static void RunNativeParityFromCommandLine()
        {
            try
            {
                var doc = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath,
                    "..", "build", "friend-spot-experience-cases.json")));
                if ((string)doc["code_sha256"] != LovePlusFriendSpotExperienceTable.CodeSha256)
                    throw new InvalidOperationException("Unverified experience fixture");
                var baseline = ((JArray)doc["baseline"]).Select(x => (byte)x).ToArray();
                foreach (var row in (JArray)doc["cases"])
                {
                    var state = new ScenarioGameState();
                    var expected = row["zero_base"] != null ? new byte[baseline.Length] : (byte[])baseline.Clone();
                    var index = (int)row["index"];
                    if (index >= 0 && index < expected.Length / 3)
                        for (var b = 0; b < 3; b++) expected[index * 3 + b] = (byte)((uint)row["record"] >> (b * 8));
                    for (var i = 0; i < expected.Length / 3; i++)
                        state.WriteNativeValue(0xa5f60100u + (uint)i, Pack(expected, i));
                    foreach (var change in (JArray)row["changes"]) expected[(int)change[0]] = (byte)change[1];
                    LovePlusFriendSpotHistory.ApplyVisitExperience(state, (int)row["spot"],
                        (int)row["grade"], (int)row["extra"] != 0);
                    for (var i = 0; i < expected.Length / 3; i++)
                        if (LovePlusFriendSpotHistory.ReadRecord(state, i) != Pack(expected, i))
                            throw new InvalidOperationException($"Experience mismatch spot={row["spot"]}, grade={row["grade"]}, record={row["record"]}, index={i}");
                }
                Debug.Log("LOVEPLUS_SPOT_EXPERIENCE_NATIVE_PARITY_OK cases=" + ((JArray)doc["cases"]).Count);
                EditorApplication.Exit(0);
            }
            catch (Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
        }

        private static uint Pack(byte[] data, int index) =>
            (uint)(data[index * 3] | data[index * 3 + 1] << 8 | data[index * 3 + 2] << 16);
    }
}
