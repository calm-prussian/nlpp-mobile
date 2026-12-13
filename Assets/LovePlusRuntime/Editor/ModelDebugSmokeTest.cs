using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using LovePlus.Content;
using LovePlus.Models;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ModelDebugSmokeTest
    {
        [MenuItem("LovePlus/Verify Complete Model Debugger")]
        public static async void RunFromMenu()
        {
            await RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Complete Model Debugger passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunFromCommandLineAsync();
        }

        private static async void RunFromCommandLineAsync()
        {
            try
            {
                await RunAll();
                Debug.Log("LOVEPLUS_MODEL_DEBUGGER_ALL_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static async Task RunAll()
        {
            var repository = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var contentRoot = Path.Combine(
                repository, "build", "LovePlusContentDebugScriptAll", "v1");
            var scan = LovePlusExternalContentScanner.Scan(contentRoot, true);
            Require(scan.Status == LovePlusContentScanStatus.Available, "complete content scan");
            Require(LovePlusModelDebugLibrary.TryCreate(scan, out var library, out var error),
                "model library: " + error);
            Require(library.Assets.Count == 2974, "complete model entries");
            Require(library.Assets.Count(asset => asset.IsAvailable) == 2940,
                "previewable model entries");
            Require(library.Assets.Take(3).Select(asset => asset.Entry.id).SequenceEqual(
                new[] { "manaka", "rinko", "nene" }), "character axis");

            var sequence = new[] { 0, 1, 2, 0, 2, 1 };
            foreach (var index in sequence)
            {
                await VerifyModel(library.Assets[index], true);
                Require(UnityEngine.Object.FindObjectsOfType<Animation>().All(value =>
                        !value.gameObject.name.Contains("LovePlus Scene")),
                    "no loaded animation residue after " + library.Assets[index].Entry.id);
            }
            foreach (var id in new[]
                     {
                         "Package_00087/debug__sphere",
                         "Package_00201/spot_const02",
                         "Package_00214/bg_move02_a",
                         "Package_00155/map_00_00"
                     })
            {
                await VerifyModel(library.Find(id), false);
            }
            await VerifyHairComponentMaterial(
                library,
                "Package_00252/m_00_013",
                "Textures__m_00_013_ha1",
                "Textures__m_00_013_spe",
                new Color32(38, 38, 41, 255),
                1f,
                Color.clear);
            await VerifyHairComponentMaterial(
                library,
                "Package_00937/n_00_116",
                "Textures__n_00_116_ha1",
                "Textures__n_00_116_spe",
                new Color32(76, 51, 43, 255),
                1f,
                Color.clear);
            await VerifyHairComponentMaterial(
                library,
                "Package_00243/m_00_004",
                "Textures__m_00_004_ha1",
                "Textures__m_00_004_spe",
                new Color32(38, 38, 41, 255),
                1f,
                Color.clear);
            await VerifyHairComponentMaterial(
                library,
                "Package_01518/r_00_003",
                "Textures__r_00_003_ha1",
                "Textures__r_00_003_spe",
                new Color32(38, 38, 51, 255),
                0f,
                new Color(0.18f, 0.16f, 0.28f, 0.04f));
            await VerifyHairComponentMaterial(
                library,
                "Package_00903/n_00_004",
                "Textures__n_00_004_ha1",
                "Textures__n_00_004_spe",
                new Color32(76, 51, 43, 255),
                1f,
                Color.clear);
            await VerifyHairComponentMaterial(
                library,
                "Package_00899/n_00_000",
                "Textures__n_00_000_ha1",
                "Textures__n_00_000_spe",
                new Color32(76, 51, 43, 255),
                1f,
                Color.clear);
            await VerifyNativeHairLogicalMeshAssociations(
                library,
                "Package_00246/m_00_007",
                "Package_00243/m_00_004",
                new[] { 1435, 2027, 2028 },
                new[] { 1435, 2024, 1753 });
            await VerifyNativeHairLogicalMeshAssociations(
                library,
                "Package_01570/r_00_212",
                "Package_01518/r_00_003",
                new[] { 1435, 2023 },
                new[] { 1435, 2052, 2032 });
            await VerifyNativeHairLogicalMeshAssociations(
                library,
                "Package_00931/n_00_110",
                "Package_00903/n_00_004",
                new[] { 1435, 2028, 2049 },
                new[] { 1435, 1436 });
        }

        private static async Task VerifyNativeHairLogicalMeshAssociations(
            LovePlusModelDebugLibrary library,
            string selectorAssetId,
            string fixedAssetId,
            int[] expectedSelectorIds,
            int[] expectedFixedIds)
        {
            var selectorAsset = library.Find(selectorAssetId);
            var fixedAsset = library.Find(fixedAssetId);
            Require(
                selectorAsset?.Entry.logical_mesh_ids.SequenceEqual(
                    expectedSelectorIds) == true,
                selectorAssetId + " original logical mesh IDs");
            Require(
                fixedAsset?.Entry.logical_mesh_ids.SequenceEqual(
                    expectedFixedIds) == true,
                fixedAssetId + " original logical mesh IDs");

            var parent = new GameObject(
                "Native Hair Logical Mesh Associations " + selectorAssetId);
            LovePlusLoadedDebugModel selector = null;
            LovePlusLoadedDebugModel fixedRole = null;
            try
            {
                selector = await LovePlusLoadedDebugModel.LoadAsync(
                    selectorAsset,
                    parent.transform,
                    8,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                fixedRole = await LovePlusLoadedDebugModel.LoadAsync(
                    fixedAsset,
                    parent.transform,
                    8,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                var claimed = new HashSet<int>();
                var selectorAssociations =
                    selector.RegisterLogicalMeshAssociations(claimed);
                var fixedAssociations =
                    fixedRole.RegisterLogicalMeshAssociations(claimed);

                Require(
                    selectorAssociations.AssociationZeroCount == 0 &&
                    selectorAssociations.RegisteredIds.SequenceEqual(
                        expectedSelectorIds),
                    selectorAssetId + " slot0 registers before slot3");
                Require(
                    fixedAssociations.AssociationZeroIds.SequenceEqual(
                        new[] { 1435 }) &&
                    fixedAssociations.RegisteredIds.SequenceEqual(
                        expectedFixedIds.Where(value => value != 1435)),
                    fixedAssetId + " slot3 duplicate uses association zero");
                Require(
                    fixedRole.Renderers.All(fixedRole.IsRendererVisible),
                    fixedAssetId + " association-zero draw remains visible");
            }
            finally
            {
                fixedRole?.Dispose();
                selector?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static async Task VerifyHairComponentMaterial(
            LovePlusModelDebugLibrary library,
            string assetId,
            string baseTextureName,
            string specularTextureName,
            Color expectedColor,
            float expectedStateColorBaseScale,
            Color expectedFragmentSecondary)
        {
            var asset = library.Find(assetId);
            Require(
                asset != null &&
                asset.Entry.component_role == "hair" &&
                asset.IsAvailable,
                assetId + " explicit hair component");
            var parent = new GameObject(
                "Complete Model Hair Material Smoke " + assetId);
            LovePlusLoadedDebugModel model = null;
            try
            {
                model = await LovePlusLoadedDebugModel.LoadAsync(
                    asset,
                    parent.transform,
                    8,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                var material = model.Container
                    .GetComponentsInChildren<Renderer>(true)
                    .SelectMany(value => value.sharedMaterials)
                    .Where(value => value != null)
                    .Distinct()
                    .SingleOrDefault(value =>
                        value.mainTexture != null &&
                        value.mainTexture.name == baseTextureName);
                Require(
                    material != null &&
                    material.shader.name ==
                    "LovePlus/Character Unlit Hair" &&
                    material.GetTexture("_HairSpecTex") != null &&
                    material.GetTexture("_HairSpecTex").name ==
                    specularTextureName &&
                    ColorClose(
                        material.GetColor("_HairColor"),
                        expectedColor) &&
                    ColorClose(
                        material.GetColor("_HairFragmentSecondary"),
                        expectedFragmentSecondary) &&
                    Mathf.Abs(
                        material.GetFloat("_HairStateColorBaseScale") -
                        expectedStateColorBaseScale) < 0.005f,
                    assetId +
                    " explicit hair did not consume the original " +
                    "ha1/spe/code.bin color material inputs without a " +
                    "different character's calibrated highlight");
            }
            finally
            {
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static async Task VerifyModel(
            LovePlusModelDebugAsset asset,
            bool assembledBaseline)
        {
            Require(asset.IsAvailable, asset.Entry.id + " external files");
            var parent = new GameObject("Complete Model Smoke Parent " + asset.Entry.id);
            LovePlusLoadedDebugModel model = null;
            try
            {
                model = await LovePlusLoadedDebugModel.LoadAsync(
                    asset,
                    parent.transform,
                    8,
                    CancellationToken.None,
                    new UninterruptedDeferAgent());
                var diagnostics = model.BaselineDiagnostics;
                Require(diagnostics.Matches(asset.Entry.expected),
                    asset.Entry.id + " runtime contract: " + string.Join(" | ", diagnostics.issues));
                Require(diagnostics.roles.Select(value => value.role).ToHashSet().SetEquals(
                        asset.Entry.component_roles),
                    asset.Entry.id + " component roles");
                if (assembledBaseline)
                {
                    Require(model.Animation != null && model.Animation.GetClipCount() == 50,
                        asset.Entry.id + " 50 animation clips");
                    Require(model.Animation[asset.Entry.body_pose] != null,
                        asset.Entry.id + " body reference pose");
                    Require(model.Animation[asset.Entry.eye_pose] != null,
                        asset.Entry.id + " neutral eye pose");
                    Require(model.UsesBodyReferencePose,
                        asset.Entry.id + " body reference applied");
                    if (asset.Entry.id == "rinko")
                    {
                        Require(asset.Entry.eye_pose == "r__eye__r_eye_00",
                            "Rinko effective eye pose contract");
                    }

                    var bodyRenderers = model.Renderers.Where(renderer =>
                        LovePlusModelDiagnosticsBuilder.RoleFor(renderer.transform) == "body").ToArray();
                    Require(bodyRenderers.Length > 0 && bodyRenderers.All(renderer => renderer.enabled),
                        asset.Entry.id + " body initially visible");
                    model.SetRoleVisible("body", false);
                    Require(bodyRenderers.All(renderer => !renderer.enabled),
                        asset.Entry.id + " role hide");
                    model.SetRoleVisible("body", true);
                    Require(bodyRenderers.All(renderer => renderer.enabled),
                        asset.Entry.id + " role restore");
                }

                var renderer = model.Renderers[0];
                model.SetRendererVisible(renderer, false);
                Require(!renderer.enabled, asset.Entry.id + " mesh hide");
                model.SetRendererVisible(renderer, true);
                Require(renderer.enabled, asset.Entry.id + " mesh restore");

                var materialName = diagnostics.material_rows[0].name;
                Require(model.MaterialMode == LovePlusModelMaterialMode.OriginalUnlit,
                    asset.Entry.id + " original unlit default");
                model.SetMaterialVisible(materialName, false);
                Require(model.Renderers.SelectMany(value => value.sharedMaterials)
                        .Any(material => material != null && material.shader.name == "LovePlus/Hidden Geometry"),
                    asset.Entry.id + " individual material hide");
                model.SetMaterialVisible(materialName, true);
                model.SetMaterialMode(LovePlusModelMaterialMode.OriginalUnlit);
                Require(model.Renderers.SelectMany(value => value.sharedMaterials)
                        .Where(material => material != null)
                        .All(material => material.shader.name.StartsWith("LovePlus/Character Unlit")),
                    asset.Entry.id + " original unlit conversion");
                model.SetMaterialMode(LovePlusModelMaterialMode.GltfLit);
                Require(model.Renderers.SelectMany(value => value.sharedMaterials)
                        .Where(material => material != null)
                        .All(material => !material.shader.name.StartsWith("LovePlus/Character Unlit")),
                    asset.Entry.id + " glTF lit restore");

                model.ApplyReferencePose(false);
                Require(!model.UsesBodyReferencePose, asset.Entry.id + " bind + eye pose");
                model.ApplyReferencePose(true);
                Require(model.UsesBodyReferencePose == assembledBaseline,
                    asset.Entry.id + " body pose availability");
                model.SetSkeletonVisible(true);
                model.SetBoundsVisible(true);
                model.ShowAll();
                Require(model.HiddenRoles.Count == 0 &&
                        model.HiddenRenderers.Count == 0 &&
                        model.HiddenMaterials.Count == 0,
                    asset.Entry.id + " show all cleanup");
            }
            finally
            {
                model?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static bool ColorClose(Color left, Color right) =>
            Mathf.Abs(left.r - right.r) < 0.005f &&
            Mathf.Abs(left.g - right.g) < 0.005f &&
            Mathf.Abs(left.b - right.b) < 0.005f &&
            Mathf.Abs(left.a - right.a) < 0.005f;

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException("Complete Model Debugger smoke failed: " + label);
            }
        }
    }
}
