using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class BackgroundAllGallerySmokeTest
    {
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
            var contentRoot = Path.Combine(
                repository, "build", "LovePlusContentDebugScriptAll", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, false);
            Require(scan.Status == LovePlusContentScanStatus.Available, "content scan");
            Require(LovePlusBackgroundContentLibrary.TryCreate(
                    scan, out var library, out var error),
                "background library: " + error);

            var document = library.AllAssetDocument;
            Require(document != null &&
                    document.asset_count == 1439 &&
                    document.runtime_mapped_count == 1310 &&
                    document.extra_candidate_count == 129 &&
                    document.assets.Length == 1439,
                "manifest counts");
            Require(document.assets.Count(asset => asset.runtime_mapped) == 1310 &&
                    document.assets.Count(asset => !asset.runtime_mapped) == 129,
                "manifest classifications");
            Require(scan.Files.Count(file => file.PackageId ==
                    LovePlusBackgroundContentLibrary.ImagesPackageId) == 1310 &&
                    scan.Files.Count(file => file.PackageId ==
                    LovePlusBackgroundContentLibrary.ExtraImagesPackageId) == 129,
                "external catalog coverage");

            var runtimeAsset = document.assets.Single(
                asset => asset.id == "Package_00000/bg_0000_00.jpg");
            var extraAsset = document.assets.Single(
                asset => asset.id == "Package_00001/bs_0000_00_02.jpg");
            Require(runtimeAsset.runtime_mapped && !extraAsset.runtime_mapped,
                "known classifications");
            DecodeAndVerify(library, runtimeAsset, "runtime JPEG");
            DecodeAndVerify(library, extraAsset, "extra JPEG");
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
