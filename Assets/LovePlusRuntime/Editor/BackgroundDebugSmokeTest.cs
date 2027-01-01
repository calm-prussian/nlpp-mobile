using System;
using System.IO;
using System.Linq;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class BackgroundDebugSmokeTest
    {
        [MenuItem("LovePlus/Verify Background Debugger M4")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Background Debugger M4 passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_BACKGROUND_DEBUGGER_M4_OK");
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
                });
            Require(scan.Status == LovePlusContentScanStatus.Available, "M4 content scan");
            Require(scan.FindPackage(LovePlusBackgroundContentLibrary.DataPackageId)?.Status ==
                    LovePlusContentPackageStatus.Available &&
                    scan.FindPackage(LovePlusBackgroundContentLibrary.ImagesPackageId)?.Status ==
                    LovePlusContentPackageStatus.Available,
                "M4 package availability");
            Require(LovePlusBackgroundContentLibrary.TryCreate(
                    scan, out var library, out var error),
                "background library: " + error);
            Require(library.Document.selection_rows.Length == 1212 &&
                    library.Document.resource_rows.Length == 1273 &&
                    library.Document.image_resource_overrides.Length == 315 &&
                    library.AssetDocument.assets.Length == 1310,
                "background contract counts");

            var state = new LovePlusBackgroundRuntimeState(0, 0, 0, 0);
            var ordinary = library.Inspect(55, 0, 0x11, state);
            Require(ordinary.Status == LovePlusBackgroundAssetStatus.Available &&
                    ordinary.Resolution.SelectionRow == 221 &&
                    ordinary.Resolution.LogicalSelector == 55 &&
                    ordinary.Resolution.ContextPriority == "exact_context" &&
                    ordinary.Resolution.Resource.asset == "bs_1031_90_01.jpg" &&
                    File.Exists(ordinary.FullPath),
                "ordinary selector resolution");
            var texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                Require(texture.LoadImage(File.ReadAllBytes(ordinary.FullPath)) &&
                        texture.width > 0 && texture.height > 0,
                    "ordinary JPEG decode");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(texture);
            }

            Require(library.Document.TryResolve(
                        11, 0x02, 0x10, 0x11, state, out var confirmedResolution) &&
                    confirmedResolution.SelectionRow == 174 &&
                    confirmedResolution.LogicalSelector == 11 &&
                    confirmedResolution.ContextMask == 0x12 &&
                    confirmedResolution.Resource.background_id == 10175 &&
                    confirmedResolution.Resource.asset == "bs_0022_90_00.jpg",
                "user-confirmed setBackGround(0x02,0x10,0x0b) resolution");
            var confirmedAsset = library.Inspect(11, 0x02 | 0x10, 0x11, state);
            Require(confirmedAsset.Status == LovePlusBackgroundAssetStatus.Available &&
                    File.Exists(confirmedAsset.FullPath),
                "user-confirmed setBackGround JPEG content");

            var expectedRoomIds = new uint[] { 11034, 11038, 11042, 11046 };
            var expectedRoomAssets = new[] {
                "bg_0001_02.jpg", "bg_0001_12.jpg", "bg_0001_22.jpg", "bg_0001_32.jpg"
            };
            for (var season = 0; season < 4; season++)
            {
                var inspection = library.Inspect(
                    489, 0x40, 0x10u | (1u << season),
                    new LovePlusBackgroundRuntimeState(1, 0, 0, 0));
                Require(inspection.Status == LovePlusBackgroundAssetStatus.Available &&
                        inspection.Resolution.Resource.background_id == expectedRoomIds[season] &&
                        inspection.Resolution.Resource.asset == expectedRoomAssets[season],
                    "four-season room variant " + season);
            }

            var roomStyleIds = new uint[] { 11018, 11034, 11050 };
            for (var style = 0; style < 3; style++)
            {
                var inspection = library.Inspect(
                    489, 0x40, 0x11,
                    new LovePlusBackgroundRuntimeState(style, 0, 0, 0));
                Require(inspection.Status == LovePlusBackgroundAssetStatus.Available &&
                        inspection.Resolution.Resource.background_id == roomStyleIds[style],
                    "room style " + style);
            }

            for (var stateValue = 0; stateValue < 3; stateValue++)
            {
                var inspection = library.Inspect(
                    37, 0, 0x11,
                    new LovePlusBackgroundRuntimeState(0, stateValue, 0, 0));
                Require(inspection.Status == LovePlusBackgroundAssetStatus.Available &&
                        inspection.Resolution.Resource.background_id == 10110u + stateValue,
                    "state byte selector " + stateValue);
            }

            var generated = library.Inspect(10015, 0, 0x48, state);
            Require(generated.Status == LovePlusBackgroundAssetStatus.Available &&
                    generated.Resolution.ContextPriority == "generated_id" &&
                    generated.Resolution.Resource.asset == "bs_0050_00_00.jpg",
                "generated ID direct path");
            var dynamicSpecial = library.Inspect(467, 0, 0x11, state);
            Require(dynamicSpecial.Status == LovePlusBackgroundAssetStatus.DynamicSpecial &&
                    dynamicSpecial.Resolution.ContextPriority == "script_special" &&
                    dynamicSpecial.Resolution.Resource.background_id == 11078 &&
                    dynamicSpecial.FullPath == null,
                "dynamic special classification");
            Require(library.Inspect(10247, 0, 0x11, state).Status ==
                    LovePlusBackgroundAssetStatus.NoStaticImage &&
                    library.Inspect(11076, 0, 0x11, state).Status ==
                    LovePlusBackgroundAssetStatus.DynamicSpecial,
                "non-static resource classifications");
            Require(
                LovePlusBackgroundContentLibrary.AssetStatusForFileStatus(
                    LovePlusContentFileStatus.Missing) == LovePlusBackgroundAssetStatus.Missing &&
                LovePlusBackgroundContentLibrary.AssetStatusForFileStatus(
                    LovePlusContentFileStatus.SizeMismatch) == LovePlusBackgroundAssetStatus.Corrupt &&
                LovePlusBackgroundContentLibrary.AssetStatusForFileStatus(
                    LovePlusContentFileStatus.HashMismatch) == LovePlusBackgroundAssetStatus.Corrupt,
                "missing/corrupt file classification");
            Require(scan.Files.Count(file => file.PackageId ==
                    LovePlusBackgroundContentLibrary.ImagesPackageId) == 1310,
                "individual JPEG catalog coverage");
        }

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Background Debugger M4 smoke failed: " + label);
            }
        }
    }
}
