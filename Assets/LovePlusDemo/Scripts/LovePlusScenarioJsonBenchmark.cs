using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace LovePlus.Demo
{
    // Opt-in development probe: compare parsers in the same IL2CPP process.
    // It loads data only and never executes or changes a scenario/save/RNG.
    public static class LovePlusScenarioJsonBenchmark
    {
        public static string Run(string root)
        {
            var scan = LovePlusExternalContentScanner.ScanFast(root);
            var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
            var rows = new List<object>();
            foreach (var id in new[] { "script/a055", "script/k001", "script/a142", "script/t051" })
            {
                var entry = catalog.RequireEntry(id);
                var path = scan.FindFile(entry.packageId, entry.fileId).FullPath;
                string json;
                using (var file = File.OpenRead(path))
                using (var source = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                    ? (Stream)new GZipStream(file, CompressionMode.Decompress) : file)
                using (var reader = new StreamReader(source)) json = reader.ReadToEnd();
                var baseline = new double[4];
                var generated = new double[4];
                for (var round = 0; round < 4; round++)
                {
                    ScenarioIrDocument original = null, optimized = null;
                    for (var step = 0; step < 2; step++)
                    {
                        var timer = Stopwatch.StartNew();
                        if ((round + step) % 2 == 0)
                        {
                            original = JsonConvert.DeserializeObject<ScenarioIrDocument>(json);
                            baseline[round] = timer.Elapsed.TotalMilliseconds;
                        }
                        else
                        {
                            optimized = LovePlusCatalogJson.Deserialize<ScenarioIrDocument>(json);
                            generated[round] = timer.Elapsed.TotalMilliseconds;
                        }
                    }
                    if (!JToken.DeepEquals(JToken.FromObject(original), JToken.FromObject(optimized)))
                        throw new InvalidDataException("Script parser mismatch: " + id);
                }
                rows.Add(new { id, characters = json.Length, baseline, generated });
            }
            return JsonConvert.SerializeObject(rows, Formatting.Indented);
        }
    }
}
