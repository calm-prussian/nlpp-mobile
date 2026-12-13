using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Content.Editor
{
    public static class ExternalContentSmokeTest
    {
        [MenuItem("LovePlus/Verify External Content v1")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "External content v1 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_EXTERNAL_CONTENT_V1_OK");
        }

        private static void RunAll()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-content-" + Guid.NewGuid());
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "scenarios"));
                var scenarioPath = Path.Combine(root, "scenarios", "opening.json");
                File.WriteAllText(scenarioPath, "{\"commands\":[]}");
                WriteCatalog(root, scenarioPath);

                var progress = new List<LovePlusContentScanProgress>();
                var first = LovePlusExternalContentScanner.Scan(root, true, progress.Add);
                Require(first.Status == LovePlusContentScanStatus.Available, "valid content");
                Require(first.Files.Count == 1 && !first.Files[0].HashCameFromCache, "first hash");
                VerifyProgress(progress, originalBytes: File.ReadAllBytes(scenarioPath).LongLength);
                var second = LovePlusExternalContentScanner.Scan(root);
                Require(second.Files[0].HashCameFromCache, "cached hash");

                var updatedCatalogPath = Path.Combine(root, "catalog.json");
                var updatedCatalog = JsonConvert.DeserializeObject<LovePlusContentCatalog>(
                    File.ReadAllText(updatedCatalogPath));
                updatedCatalog.contentVersion = "m1-smoke-updated";
                File.WriteAllText(
                    updatedCatalogPath,
                    JsonConvert.SerializeObject(updatedCatalog, Formatting.Indented));
                var afterCatalogUpdate = LovePlusExternalContentScanner.Scan(root);
                Require(
                    afterCatalogUpdate.Files[0].HashCameFromCache,
                    "cache survives catalog metadata change");

                string resolved;
                string error;
                var resolver = new LovePlusExternalContentResolver(afterCatalogUpdate);
                Require(resolver.TryResolve("core", "opening", out resolved, out error), "resolve");
                Require(resolved == scenarioPath, "resolved path");

                var original = File.ReadAllBytes(scenarioPath);
                File.WriteAllBytes(scenarioPath, Encoding.UTF8.GetBytes(new string('x', original.Length)));
                File.SetLastWriteTimeUtc(scenarioPath, DateTime.UtcNow.AddSeconds(2));
                var changed = LovePlusExternalContentScanner.Scan(root);
                Require(
                    changed.Files[0].Status == LovePlusContentFileStatus.HashMismatch,
                    "hash mismatch");

                File.Delete(scenarioPath);
                var missing = LovePlusExternalContentScanner.Scan(root, false);
                Require(
                    missing.Files[0].Status == LovePlusContentFileStatus.Missing,
                    "missing file");

                var fallback = Path.Combine(root, "smoke-fallback.json");
                File.WriteAllText(fallback, "{}");
                bool usedFallback;
                Require(
                    new LovePlusExternalContentResolver(missing).TryResolveWithSmokeFallback(
                        "core",
                        "opening",
                        fallback,
                        true,
                        out resolved,
                        out usedFallback,
                        out error) && usedFallback,
                    "explicit smoke fallback");

                WriteUnsafeCatalog(root);
                Require(
                    LovePlusExternalContentScanner.Scan(root, false).Status ==
                    LovePlusContentScanStatus.InvalidCatalog,
                    "unsafe path");
                WriteVersionMismatchCatalog(root);
                Require(
                    LovePlusExternalContentScanner.Scan(root, false).Status ==
                        LovePlusContentScanStatus.VersionMismatch,
                    "runtime version mismatch");
                WriteDependencyCycleCatalog(root);
                var cycle = LovePlusExternalContentScanner.Scan(root, false);
                Require(
                    cycle.Status == LovePlusContentScanStatus.InvalidCatalog &&
                    cycle.CatalogError.IndexOf("cycle", StringComparison.OrdinalIgnoreCase) >= 0,
                    "dependency cycle");
                VerifyPackageScope(Path.Combine(root, "scoped"));
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static void VerifyPackageScope(string root)
        {
            Directory.CreateDirectory(root);
            var bytes = Encoding.UTF8.GetBytes("fixture");
            var catalog = new LovePlusContentCatalog
            {
                schema = LovePlusContentCatalog.SupportedSchema,
                runtimeVersion = LovePlusContentCatalog.SupportedRuntimeVersion,
                contentVersion = "scoped-smoke"
            };
            foreach (var id in new[] { "core", "presentation", "unrelated" })
            {
                var package = new LovePlusContentPackage { id = id };
                package.files.Add(new LovePlusContentFile { id = "data", path = id + ".bin",
                    size = bytes.Length, sha256 = Sha256(bytes) });
                if (id == "presentation") package.dependencies.Add("core");
                if (id != "unrelated") File.WriteAllBytes(Path.Combine(root, id + ".bin"), bytes);
                catalog.packages.Add(package);
            }
            var path = Path.Combine(root, "catalog.json");
            File.WriteAllText(path, JsonConvert.SerializeObject(catalog));
            Require(LovePlusExternalContentScanner.ScanFast(root).Status == LovePlusContentScanStatus.Unavailable,
                "Full validation must still detect an unrelated missing package");
            var scoped = LovePlusExternalContentScanner.ScanPackagesFast(root, new[] { "presentation" });
            Require(scoped.Status == LovePlusContentScanStatus.Available && scoped.Files.Count == 2 &&
                scoped.FindPackage("core") != null && scoped.FindPackage("unrelated") == null,
                "Presentation scan must include its dependencies without scanning unrelated files");
            Require(Directory.GetFiles(root).Length == 3, "Scoped fast scan must not write a cache or modify content");
            File.Delete(Path.Combine(root, "core.bin"));
            scoped = LovePlusExternalContentScanner.ScanPackagesFast(root, new[] { "presentation" });
            Require(scoped.Status == LovePlusContentScanStatus.Unavailable &&
                scoped.FindPackage("presentation").Status == LovePlusContentPackageStatus.MissingDependency,
                "Missing transitive dependency must still block presentation");
            Require(LovePlusExternalContentScanner.ScanPackagesFast(root, new[] { "unknown" }).Status ==
                LovePlusContentScanStatus.InvalidCatalog, "Unknown requested package must not silently succeed");
            catalog.packages[2].files[0].path = "../outside.bin";
            File.WriteAllText(path, JsonConvert.SerializeObject(catalog));
            Require(LovePlusExternalContentScanner.ScanPackagesFast(root, new[] { "presentation" }).Status ==
                LovePlusContentScanStatus.InvalidCatalog, "Scope filtering must not bypass catalogue path validation");
        }

        private static void VerifyProgress(
            IReadOnlyList<LovePlusContentScanProgress> progress,
            long originalBytes)
        {
            Require(progress.Count >= 4, "progress report count");
            Require(
                progress.Any(value => value.Stage == LovePlusContentScanStage.ReadingCatalog),
                "progress reads catalog");
            Require(
                progress.Any(value => value.Stage == LovePlusContentScanStage.VerifyingFiles),
                "progress verifies files");
            Require(
                progress.Any(value => value.Stage == LovePlusContentScanStage.WritingCache),
                "progress writes cache");
            var final = progress[progress.Count - 1];
            Require(final.Stage == LovePlusContentScanStage.Complete, "progress completes");
            Require(final.TotalFileCount == 1 && final.CompletedFileCount == 1,
                "progress file counts");
            Require(final.TotalBytes == originalBytes && final.CompletedBytes == originalBytes,
                "progress byte counts");
            Require(Math.Abs(final.Percentage - 100d) < 0.001d,
                "progress final percentage");
            for (var index = 1; index < progress.Count; index++)
            {
                Require(
                    progress[index].CompletedFileCount >= progress[index - 1].CompletedFileCount,
                    "progress file monotonic");
                Require(
                    progress[index].CompletedBytes >= progress[index - 1].CompletedBytes,
                    "progress byte monotonic");
            }
        }

        private static void WriteCatalog(string root, string scenarioPath)
        {
            var bytes = File.ReadAllBytes(scenarioPath);
            var catalog = new LovePlusContentCatalog
            {
                schema = LovePlusContentCatalog.SupportedSchema,
                runtimeVersion = LovePlusContentCatalog.SupportedRuntimeVersion,
                contentVersion = "m1-smoke",
                packages = new List<LovePlusContentPackage>
                {
                    new LovePlusContentPackage
                    {
                        id = "core",
                        files = new List<LovePlusContentFile>
                        {
                            new LovePlusContentFile
                            {
                                id = "opening",
                                path = "scenarios/opening.json",
                                size = bytes.Length,
                                sha256 = Sha256(bytes)
                            }
                        }
                    }
                }
            };
            File.WriteAllText(
                Path.Combine(root, "catalog.json"),
                JsonConvert.SerializeObject(catalog, Formatting.Indented));
        }

        private static void WriteUnsafeCatalog(string root)
        {
            var catalog = new LovePlusContentCatalog
            {
                schema = LovePlusContentCatalog.SupportedSchema,
                runtimeVersion = LovePlusContentCatalog.SupportedRuntimeVersion,
                contentVersion = "unsafe",
                packages = new List<LovePlusContentPackage>
                {
                    new LovePlusContentPackage
                    {
                        id = "core",
                        files = new List<LovePlusContentFile>
                        {
                            new LovePlusContentFile
                            {
                                id = "escape",
                                path = "../outside.bin",
                                size = 0,
                                sha256 = new string('0', 64)
                            }
                        }
                    }
                }
            };
            File.WriteAllText(
                Path.Combine(root, "catalog.json"),
                JsonConvert.SerializeObject(catalog));
        }

        private static void WriteVersionMismatchCatalog(string root)
        {
            var catalog = new LovePlusContentCatalog
            {
                schema = LovePlusContentCatalog.SupportedSchema,
                runtimeVersion = 99,
                contentVersion = "future",
                packages = new List<LovePlusContentPackage>
                {
                    new LovePlusContentPackage { id = "core" }
                }
            };
            File.WriteAllText(
                Path.Combine(root, "catalog.json"),
                JsonConvert.SerializeObject(catalog));
        }

        private static void WriteDependencyCycleCatalog(string root)
        {
            var catalog = new LovePlusContentCatalog
            {
                schema = LovePlusContentCatalog.SupportedSchema,
                runtimeVersion = LovePlusContentCatalog.SupportedRuntimeVersion,
                contentVersion = "cycle",
                packages = new List<LovePlusContentPackage>
                {
                    new LovePlusContentPackage
                    {
                        id = "one",
                        dependencies = new List<string> { "two" }
                    },
                    new LovePlusContentPackage
                    {
                        id = "two",
                        dependencies = new List<string> { "one" }
                    }
                }
            };
            File.WriteAllText(
                Path.Combine(root, "catalog.json"),
                JsonConvert.SerializeObject(catalog));
        }

        private static string Sha256(byte[] bytes)
        {
            using (var algorithm = SHA256.Create())
            {
                return BitConverter.ToString(algorithm.ComputeHash(bytes))
                    .Replace("-", string.Empty)
                    .ToLowerInvariant();
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("External content smoke failed: " + label);
            }
        }
    }
}
