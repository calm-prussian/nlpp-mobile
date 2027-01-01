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

namespace LovePlus.Scenario.Editor
{
    public static class BackgroundAllGallerySmokeTest
    {
        private static readonly string[] V11ExtraWallpaperFilenames =
        {
            "WP01_LV.jpg",
            "WP01_SV.jpg",
            "WP02_LV.jpg",
            "WP02_SV.jpg",
            "WP03_LV.jpg",
            "WP03_SV.jpg",
            "WP04_SV.jpg",
        };

        [MenuItem("LovePlus/Verify Complete Background Gallery")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Complete background gallery passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_BACKGROUND_ALL_GALLERY_OK");
        }

        private static void RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var envRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT");
            var contentRoot = !string.IsNullOrWhiteSpace(envRoot)
                ? Path.GetFullPath(envRoot)
                : Path.Combine(repository, "resource", "rom");
            var scan = LovePlusExternalContentScanner.ScanPackagesFast(
                contentRoot,
                new[]
                {
                    LovePlusBackgroundContentLibrary.DataPackageId,
                    LovePlusBackgroundContentLibrary.ImagesPackageId,
                    LovePlusBackgroundContentLibrary.ExtraImagesPackageId,
                });
            Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
            Require(LovePlusBackgroundContentLibrary.TryCreate(
                    scan, out var library, out var error),
                "background library: " + error);

            var document = library.AllAssetDocument;
            Require(document != null &&
                    document.runtime_mapped_count == LovePlusBackgroundAllAssetDocument.VerifiedRuntimeMappedCount &&
                    (document.extra_candidate_count == LovePlusBackgroundAllAssetDocument.VerifiedV10ExtraCandidateCount ||
                     document.extra_candidate_count == LovePlusBackgroundAllAssetDocument.VerifiedV11ExtraCandidateCount) &&
                    document.asset_count == document.runtime_mapped_count + document.extra_candidate_count &&
                    document.assets.Length == document.asset_count,
                "manifest counts");
            Require(document.assets.Count(asset => asset.runtime_mapped) ==
                    LovePlusBackgroundAllAssetDocument.VerifiedRuntimeMappedCount &&
                    document.assets.Count(asset => !asset.runtime_mapped) == document.extra_candidate_count,
                "manifest classifications");
            var extraFilesInCatalog = scan.Files.Count(file =>
                file.PackageId == LovePlusBackgroundContentLibrary.ExtraImagesPackageId);
            Require(scan.Files.Count(file => file.PackageId ==
                    LovePlusBackgroundContentLibrary.ImagesPackageId) ==
                    LovePlusBackgroundAllAssetDocument.VerifiedRuntimeMappedCount &&
                    (extraFilesInCatalog == LovePlusBackgroundAllAssetDocument.VerifiedV10ExtraCandidateCount ||
                     extraFilesInCatalog == LovePlusBackgroundAllAssetDocument.VerifiedV11ExtraCandidateCount) &&
                    extraFilesInCatalog >= document.extra_candidate_count,
                "external catalog coverage");

            var runtimeAsset = document.assets.Single(
                asset => asset.id == "Package_00000/bg_0000_00.jpg");
            var extraAsset = document.assets.Single(
                asset => asset.id == "Package_00001/bs_0000_00_02.jpg");
            Require(runtimeAsset.runtime_mapped && !extraAsset.runtime_mapped,
                "known classifications");
            DecodeAndVerify(library, runtimeAsset, "runtime JPEG");
            DecodeAndVerify(library, extraAsset, "extra JPEG");

            // Day 1 Scene 1 (p000 on winter morning 0x18: selector 0 -> 10004 -> variant 1 bs_0130_20_01.jpg, Issue #48)
            var dayOneInspection = library.Inspect(
                0, 0, 0x18, new LovePlusBackgroundRuntimeState(0, 0, 0, 0));
            Require(dayOneInspection.Status == LovePlusBackgroundAssetStatus.Available &&
                    dayOneInspection.Resolution?.Resource?.background_id == 10004u &&
                    library.Document.TryResolveImageVariant(10004u, 1u, out var dayOneVariant) &&
                    dayOneVariant.asset == "bs_0130_20_01.jpg" &&
                    library.TryGetVerifiedImagePath(
                        dayOneVariant.image_resource_id,
                        out var dayOnePath) &&
                    File.Exists(dayOnePath),
                "Day 1 opening station background resolution");

            VerifyV10AndV11ManifestParityAndFallback(library);
        }

        private static void VerifyV10AndV11ManifestParityAndFallback(
            LovePlusBackgroundContentLibrary baselineLibrary)
        {
            var tempRoot = Path.Combine(
                Path.GetTempPath(),
                "lp-bg-all-gallery-smoke-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);
            var sampleTex = new Texture2D(2, 2, TextureFormat.RGB24, false);
            byte[] sampleJpg;
            try
            {
                sampleTex.SetPixels(new[] { Color.white, Color.gray, Color.gray, Color.white });
                sampleTex.Apply();
                sampleJpg = sampleTex.EncodeToJPG();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sampleTex);
            }

            try
            {
                var sampleSha = Sha256Hex(sampleJpg);
                var sampleLen = sampleJpg.LongLength;

                // Stage synthetic 1,310 runtime JPEGs + 129 v1.0.0 extra JPEGs + 7 v1.1.0 Package_05349 wallpapers
                var mainAssets = new List<LovePlusBackgroundAssetData>(
                    baselineLibrary.AssetDocument.assets.Length);
                var allV10Assets = new List<LovePlusBackgroundAllAssetData>(1439);
                var imageCatalogFiles = new List<LovePlusContentFile>(1310);
                var extraV10CatalogFiles = new List<LovePlusContentFile>(129);

                foreach (var src in baselineLibrary.AssetDocument.assets)
                {
                    var rel = LovePlusBackgroundContentLibrary.ContentPathFor(src);
                    var full = Path.Combine(tempRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllBytes(full, sampleJpg);
                    var parts = rel.Split('/');

                    mainAssets.Add(new LovePlusBackgroundAssetData
                    {
                        resource_id = src.resource_id,
                        resource_id_hex = src.resource_id_hex,
                        path = src.path,
                        bytes = sampleLen,
                        sha256 = sampleSha,
                    });
                    var id = parts[2] + "/" + parts[3];
                    allV10Assets.Add(new LovePlusBackgroundAllAssetData
                    {
                        id = id,
                        filename = parts[3],
                        source = "Image/" + id,
                        content_package_id = LovePlusBackgroundContentLibrary.ImagesPackageId,
                        content_path = rel,
                        bytes = sampleLen,
                        sha256 = sampleSha,
                        runtime_mapped = true,
                        resource_id = src.resource_id,
                        resource_id_hex = src.resource_id_hex,
                    });
                    imageCatalogFiles.Add(new LovePlusContentFile
                    {
                        id = "background-" + parts[2] + "-" + parts[3],
                        path = rel,
                        size = sampleLen,
                        sha256 = sampleSha,
                    });
                }

                var v10ExtraSeeds = baselineLibrary.AllAssetDocument.assets
                    .Where(a => !a.runtime_mapped && !a.id.StartsWith("Package_05349/", StringComparison.Ordinal))
                    .Take(LovePlusBackgroundAllAssetDocument.VerifiedV10ExtraCandidateCount)
                    .ToArray();
                Require(v10ExtraSeeds.Length == LovePlusBackgroundAllAssetDocument.VerifiedV10ExtraCandidateCount,
                    "v1.0.0 129 extra seed rows");

                foreach (var extra in v10ExtraSeeds)
                {
                    var full = Path.Combine(tempRoot, extra.content_path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllBytes(full, sampleJpg);
                    var parts = extra.content_path.Split('/');
                    allV10Assets.Add(new LovePlusBackgroundAllAssetData
                    {
                        id = extra.id,
                        filename = extra.filename,
                        source = extra.source,
                        content_package_id = LovePlusBackgroundContentLibrary.ExtraImagesPackageId,
                        content_path = extra.content_path,
                        bytes = sampleLen,
                        sha256 = sampleSha,
                        runtime_mapped = false,
                        resource_id = 0,
                        resource_id_hex = null,
                    });
                    extraV10CatalogFiles.Add(new LovePlusContentFile
                    {
                        id = "background-extra-" + parts[2] + "-" + parts[3],
                        path = extra.content_path,
                        size = sampleLen,
                        sha256 = sampleSha,
                    });
                }

                var allV11Assets = new List<LovePlusBackgroundAllAssetData>(allV10Assets);
                var extraV11CatalogFiles = new List<LovePlusContentFile>(extraV10CatalogFiles);
                foreach (var fn in V11ExtraWallpaperFilenames)
                {
                    var id = "Package_05349/" + fn;
                    var rel = LovePlusBackgroundContentLibrary.ExtraContentPathPrefix + id;
                    var full = Path.Combine(tempRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllBytes(full, sampleJpg);
                    allV11Assets.Add(new LovePlusBackgroundAllAssetData
                    {
                        id = id,
                        filename = fn,
                        source = "Image/" + id,
                        content_package_id = LovePlusBackgroundContentLibrary.ExtraImagesPackageId,
                        content_path = rel,
                        bytes = sampleLen,
                        sha256 = sampleSha,
                        runtime_mapped = false,
                        resource_id = 0,
                        resource_id_hex = null,
                    });
                    extraV11CatalogFiles.Add(new LovePlusContentFile
                    {
                        id = "background-extra-Package_05349-" + fn,
                        path = rel,
                        size = sampleLen,
                        sha256 = sampleSha,
                    });
                }

                var assetsJsonPath = Path.Combine(tempRoot, "backgrounds", "background_assets_v1.json");
                Directory.CreateDirectory(Path.GetDirectoryName(assetsJsonPath));
                var assetsBytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new LovePlusBackgroundAssetDocument
                {
                    schema = LovePlusBackgroundAssetDocument.Schema,
                    asset_count = mainAssets.Count,
                    total_bytes = mainAssets.Count * sampleLen,
                    orientation = "upright",
                    source_contract_schema = LovePlusBackgroundDocument.Schema,
                    assets = mainAssets.ToArray(),
                }));
                File.WriteAllBytes(assetsJsonPath, assetsBytes);
                var assetsSha = Sha256Hex(assetsBytes);

                string BuildAllJson(List<LovePlusBackgroundAllAssetData> rows, int extraCount) =>
                    JsonConvert.SerializeObject(new LovePlusBackgroundAllAssetDocument
                    {
                        schema = LovePlusBackgroundAllAssetDocument.Schema,
                        asset_count = rows.Count,
                        runtime_mapped_count = LovePlusBackgroundAllAssetDocument.VerifiedRuntimeMappedCount,
                        extra_candidate_count = extraCount,
                        total_bytes = rows.Count * sampleLen,
                        orientation = "upright",
                        selection_rule = "Image/Package_*/bg_*.jpg and bs_*.jpg",
                        assets = rows.ToArray(),
                    });

                // 1) Direct FromJson checks: v1.0.0 (1439/129), v1.1.0 (1446/136), and negative rejections
                var v10Json = BuildAllJson(allV10Assets, 129);
                var v11Json = BuildAllJson(allV11Assets, 136);
                var parsedV10 = LovePlusBackgroundAllAssetDocument.FromJson(v10Json);
                Require(parsedV10.asset_count == 1439 && parsedV10.extra_candidate_count == 129,
                    "v1.0.0 FromJson (1439/129)");
                var parsedV11 = LovePlusBackgroundAllAssetDocument.FromJson(v11Json);
                Require(parsedV11.asset_count == 1446 && parsedV11.extra_candidate_count == 136,
                    "v1.1.0 FromJson (1446/136)");

                var badCountRows = allV10Assets.Concat(allV11Assets.Skip(1439).Take(1)).ToList();
                var badCountJson = BuildAllJson(badCountRows, 130);
                RequireThrowsFormat(() => LovePlusBackgroundAllAssetDocument.FromJson(badCountJson),
                    "reject unverified extra_candidate_count=130");

                void WriteCatalogAndAllJson(string allJsonPayload, List<LovePlusContentFile> extraFiles)
                {
                    var allPath = Path.Combine(tempRoot, "backgrounds", "background_all_assets_v1.json");
                    var allBytes = Encoding.UTF8.GetBytes(allJsonPayload);
                    File.WriteAllBytes(allPath, allBytes);
                    var catalog = new LovePlusContentCatalog
                    {
                        schema = LovePlusContentCatalog.SupportedSchema,
                        runtimeVersion = LovePlusContentCatalog.SupportedRuntimeVersion,
                        contentVersion = "1.1.0",
                        generatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                        packages = new List<LovePlusContentPackage>
                        {
                            new LovePlusContentPackage
                            {
                                id = LovePlusBackgroundContentLibrary.DataPackageId,
                                dependencies = new List<string>(),
                                files = new List<LovePlusContentFile>
                                {
                                    new LovePlusContentFile
                                    {
                                        id = LovePlusBackgroundContentLibrary.AssetsFileId,
                                        path = "backgrounds/background_assets_v1.json",
                                        size = assetsBytes.LongLength,
                                        sha256 = assetsSha,
                                    },
                                    new LovePlusContentFile
                                    {
                                        id = LovePlusBackgroundContentLibrary.AllAssetsFileId,
                                        path = "backgrounds/background_all_assets_v1.json",
                                        size = allBytes.LongLength,
                                        sha256 = Sha256Hex(allBytes),
                                    },
                                },
                            },
                            new LovePlusContentPackage
                            {
                                id = LovePlusBackgroundContentLibrary.ImagesPackageId,
                                dependencies = new List<string> { LovePlusBackgroundContentLibrary.DataPackageId },
                                files = imageCatalogFiles,
                            },
                            new LovePlusContentPackage
                            {
                                id = LovePlusBackgroundContentLibrary.ExtraImagesPackageId,
                                dependencies = new List<string> { LovePlusBackgroundContentLibrary.DataPackageId },
                                files = extraFiles,
                            },
                        },
                    };
                    File.WriteAllText(
                        Path.Combine(tempRoot, "catalog.json"),
                        JsonConvert.SerializeObject(catalog));
                }

                // 2) Full TryCreate with v1.1.0 (1446 / 1310 / 136, Issue #48 exact reproduction)
                WriteCatalogAndAllJson(v11Json, extraV11CatalogFiles);
                var scanV11 = LovePlusExternalContentScanner.ScanFast(tempRoot);
                Require(scanV11.Status == LovePlusContentScanStatus.Available, "v1.1.0 scan");
                Require(LovePlusBackgroundContentLibrary.TryCreate(scanV11, out var libV11, out var errV11),
                    "v1.1.0 TryCreate: " + errV11);
                Require(libV11.AllAssetDocument != null &&
                        libV11.AllAssetDocument.asset_count == 1446 &&
                        libV11.AllAssetDocument.extra_candidate_count == 136,
                    "v1.1.0 AllAssetDocument loaded");
                var wpAsset = libV11.AllAssetDocument.assets.Single(
                    a => a.id == "Package_05349/WP01_LV.jpg");
                DecodeAndVerify(libV11, wpAsset, "v1.1.0 Package_05349 wallpaper");
                var v11DayOne = libV11.Inspect(
                    0, 0, 0x18, new LovePlusBackgroundRuntimeState(0, 0, 0, 0));
                Require(v11DayOne.Status == LovePlusBackgroundAssetStatus.Available &&
                        v11DayOne.Resolution?.Resource?.background_id == 10004u &&
                        libV11.Document.TryResolveImageVariant(10004u, 1u, out var v11Variant) &&
                        v11Variant.asset == "bs_0130_20_01.jpg" &&
                        libV11.TryGetVerifiedImagePath(v11Variant.image_resource_id, out var v11DayOnePath) &&
                        File.Exists(v11DayOnePath),
                    "v1.1.0 Day 1 station background available");

                // 3) Defense-in-depth: unexpected/corrupt background_all_assets_v1.json degrades AllAssetDocument to null
                //    while preserving all 1,310 runtime gameplay backgrounds.
                WriteCatalogAndAllJson(badCountJson, extraV11CatalogFiles);
                var scanDegraded = LovePlusExternalContentScanner.ScanFast(tempRoot);
                Require(scanDegraded.Status == LovePlusContentScanStatus.Available, "degraded scan");
                Require(LovePlusBackgroundContentLibrary.TryCreate(scanDegraded, out var libDegraded, out var errDegraded),
                    "degraded TryCreate must still succeed: " + errDegraded);
                Require(libDegraded.AllAssetDocument == null,
                    "degraded AllAssetDocument falls back to null");
                var degradedDayOne = libDegraded.Inspect(
                    0, 0, 0x18, new LovePlusBackgroundRuntimeState(0, 0, 0, 0));
                Require(degradedDayOne.Status == LovePlusBackgroundAssetStatus.Available &&
                        libDegraded.Document.TryResolveImageVariant(10004u, 1u, out var degradedVariant) &&
                        libDegraded.TryGetVerifiedImagePath(
                            degradedVariant.image_resource_id,
                            out var degradedPath) &&
                        File.Exists(degradedPath),
                    "degraded library keeps 1,310 gameplay backgrounds working");

                // 4) Defense-in-depth in ValidateBindings: valid FromJson (1446) against a 129-extra catalog degrades cleanly too.
                WriteCatalogAndAllJson(v11Json, extraV10CatalogFiles);
                var scanBindingDegraded = LovePlusExternalContentScanner.ScanFast(tempRoot);
                Require(scanBindingDegraded.Status == LovePlusContentScanStatus.Available, "binding-degraded scan");
                Require(LovePlusBackgroundContentLibrary.TryCreate(
                            scanBindingDegraded, out var libBindingDegraded, out var errBindingDegraded),
                    "binding-divergent TryCreate: " + errBindingDegraded);
                Require(libBindingDegraded.AllAssetDocument == null &&
                        libBindingDegraded.Inspect(0, 0, 0x18, new LovePlusBackgroundRuntimeState(0, 0, 0, 0)).Status ==
                        LovePlusBackgroundAssetStatus.Available,
                    "binding-divergent AllAssetDocument degrades cleanly");
            }
            finally
            {
                if (Directory.Exists(tempRoot))
                {
                    Directory.Delete(tempRoot, true);
                }
            }
        }

        private static string Sha256Hex(byte[] bytes)
        {
            using (var sha = SHA256.Create())
            {
                var digest = sha.ComputeHash(bytes);
                var sb = new StringBuilder(digest.Length * 2);
                foreach (var b in digest) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        private static void RequireThrowsFormat(Action action, string label)
        {
            try
            {
                action();
            }
            catch (FormatException)
            {
                return;
            }
            throw new InvalidOperationException(
                "Complete background gallery smoke expected FormatException: " + label);
        }

        private static void DecodeAndVerify(
            LovePlusBackgroundContentLibrary library,
            LovePlusBackgroundAllAssetData asset,
            string label)
        {
            var inspection = library.InspectAll(asset);
            Require(inspection.Status == LovePlusBackgroundAssetStatus.Available &&
                    File.Exists(inspection.FullPath),
                label + " availability");
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                Require(texture.LoadImage(File.ReadAllBytes(inspection.FullPath)) &&
                        texture.width > 0 && texture.height > 0,
                    label + " decode");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Complete background gallery smoke failed: " + label);
            }
        }
    }
}
