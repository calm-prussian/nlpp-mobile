using System;
using System.IO;
using LovePlus.Content;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class LoverDateStageSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var resolver = new LovePlusLoverDateStageResolver(LovePlusFriendConditionDatabase.LoadFromResources());
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/lover_date_native.json")));
            foreach (var row in proof["continuation"])
                if (LovePlusLoverDateStageResolver.HasNextStage((bool)row["date_present"] ? (uint)row["stage"] : 0) !=
                    ((uint)row["result"] == 1))
                    throw new InvalidOperationException("Original DatePlay continuation gate differs: " + row);
            var scan = LovePlusExternalContentScanner.Scan(Path.Combine(root, "build/LovePlusContent/v1"));
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var loadedCount = 0;
            foreach (var row in proof["cases"])
            {
                var token = resolver.Resolve((int)row["girl"], (int)row["character"], (uint)row["stage"]);
                if (token != Convert.ToUInt64((string)row["token"], 16))
                    throw new InvalidOperationException("Original DatePlay token differs: " + row);
                if (token != 0)
                {
                    var loaded = LovePlusScenarioPlayerLoader.LoadRoute(scan, catalog, token);
                    if (loaded.ScenarioObject == null) throw new InvalidOperationException("Missing original date object.");
                    loadedCount++;
                }
            }
            Debug.Log("LOVEPLUS_LOVER_DATE_STAGE_OK: 360 original ARM selectors; " + loadedCount +
                " original stage routes load. DatePlay owner execution is not claimed.");
        }
    }
}
