using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScenarioReuseSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            foreach (var id in new[] { "script/a055", "script/k001" })
            {
                var entry = catalog.RequireEntry(id);
                var file = scan.FindFile(entry.packageId, entry.fileId);
                string json;
                using (var input = File.OpenRead(file.FullPath))
                using (var source = file.FullPath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                    ? (Stream)new GZipStream(input, CompressionMode.Decompress) : input)
                using (var reader = new StreamReader(source)) json = reader.ReadToEnd();
                var parseTimer = Stopwatch.StartNew();
                var original = JsonConvert.DeserializeObject<ScenarioIrDocument>(json);
                var originalMs = parseTimer.Elapsed.TotalMilliseconds;
                parseTimer.Restart();
                var optimized = LovePlusCatalogJson.Deserialize<ScenarioIrDocument>(json);
                var optimizedMs = parseTimer.Elapsed.TotalMilliseconds;
                if (!JToken.DeepEquals(JToken.FromObject(original), JToken.FromObject(optimized)))
                    throw new InvalidDataException("Optimized IR parsing changed script semantics: " + id);
                UnityEngine.Debug.Log($"LOVEPLUS_SCENARIO_PARSE_TIMING: {id}, reflection={originalMs:F1}ms generated={optimizedMs:F1}ms");
                var timer = Stopwatch.StartNew();
                var first = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry);
                var cold = timer.Elapsed.TotalMilliseconds;
                timer.Restart();
                var second = LovePlusScenarioPlayerLoader.Load(scan, catalog, entry);
                UnityEngine.Debug.Log($"LOVEPLUS_SCENARIO_REUSE_TIMING: {id}, cold={cold:F1}ms warm={timer.Elapsed.TotalMilliseconds:F1}ms");
                if (!ReferenceEquals(first.Document, second.Document) || !ReferenceEquals(first.SceneData, second.SceneData))
                    throw new InvalidDataException("Repeated script loading reparsed immutable content: " + id);
                if (ReferenceEquals(first.Presentations.RequirePresentationBinding(first.ScenarioObject),
                    second.Presentations.RequirePresentationBinding(second.ScenarioObject)))
                    throw new InvalidDataException("Independent script runs shared a presentation cursor.");
                var sceneJson = JsonConvert.SerializeObject(first.SceneData);
                if (!JToken.DeepEquals(JToken.FromObject(JsonConvert.DeserializeObject<SceneDataDocument>(sceneJson)),
                    JToken.FromObject(LovePlusCatalogJson.Deserialize<SceneDataDocument>(sceneJson))))
                    throw new InvalidDataException("Optimized SceneData parsing changed dialogue data: " + id);
            }
            UnityEngine.Debug.Log("LOVEPLUS_SCENARIO_REUSE_OK: parsed data reused, playback cursors independent");
        }
    }
}
