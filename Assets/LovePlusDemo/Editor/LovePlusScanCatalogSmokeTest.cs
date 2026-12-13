using System;
using System.IO;
using LovePlus.Content;
using LovePlus.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusScanCatalogSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            if (string.IsNullOrEmpty(root)) throw new InvalidOperationException("Set LOVEPLUS_EXTERNAL_CONTENT_ROOT.");
            var json = File.ReadAllText(Path.Combine(root, "catalog.json"));
            var baseline = JsonConvert.DeserializeObject<LovePlusContentCatalog>(json);
            var actual = LovePlusCatalogJson.Deserialize<LovePlusContentCatalog>(json);
            if (!JToken.DeepEquals(JToken.FromObject(baseline), JToken.FromObject(actual)))
                throw new InvalidOperationException("Static field access changed the complete scan catalog.");

            // Exercise the real scanner with each resolver, not just a DTO.
            // The ordinary path must retain package selection and validation.
            var previous = JsonConvert.DefaultSettings;
            JObject Scan()
            {
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(root,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (scan.Status != LovePlusContentScanStatus.Available)
                    throw new InvalidOperationException("Real catalog scan failed: " + scan.CatalogError);
                var value = JObject.FromObject(scan);
                value.Remove(nameof(scan.ScannedAtUtc));
                return value;
            }
            try
            {
                JsonConvert.DefaultSettings = () => new JsonSerializerSettings { ContractResolver = new DefaultContractResolver() };
                var originalScan = Scan();
                JsonConvert.DefaultSettings = null;
                if (!JToken.DeepEquals(originalScan, Scan()))
                    throw new InvalidOperationException("Static catalog reader changed scan results.");
                LovePlus.Content.Editor.ExternalContentSmokeTest.RunFromCommandLine();
            }
            finally { JsonConvert.DefaultSettings = previous; }
            LovePlusCatalogJsonGenerator.VerifyFromCommandLine();
            Debug.Log("LOVEPLUS_SCAN_CATALOG_OK: complete DTO and real scan equality; validation unchanged");
        }
    }
}
