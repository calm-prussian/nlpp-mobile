using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusFashionAssemblyFixesSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static async void RunFromCommandLine()
        {
            var defer = new GLTFast.UninterruptedDeferAgent();
            GLTFast.GltfImport.SetDefaultDeferAgent(defer);
            var mountedRom = false;
            try
            {
                var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                    Path.GetFullPath("Builds/tmp/LovePlusContentFull/v1");
                if (!LovePlusResources.HasRomStore && File.Exists(Path.Combine(contentRoot, "rom/rom-index.json")))
                {
                    var mount = LovePlusResources.Mount(contentRoot);
                    while (mount.MoveNext())
                    {
                        if (mount.Current is AsyncOperation op)
                            while (!op.isDone) await Task.Yield();
                        else
                            await Task.Yield();
                    }
                    mountedRom = true;
                }
                var scanRoot = !string.IsNullOrEmpty(LovePlusResources.RomRoot)
                    ? LovePlusResources.RomRoot
                    : contentRoot;
                var fashionJsonPath = Path.Combine(scanRoot, "performance/unity_fashion_v1.json");
                var fashionJson = File.Exists(fashionJsonPath)
                    ? File.ReadAllText(fashionJsonPath)
                    : LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_fashion_v1")?.text;
                var database = LovePlusFashionDocument.FromJson(fashionJson);

                VerifySpecialItemsAndRenderableCheck(database);
                VerifyHairAuxiliaryTable();
                VerifyItemOrderAndGeneratedItems(database);
                VerifyNonFspLinkedLegsWithoutBackground(database);
                VerifyFriendTitleOutfit(database);
                VerifyTitleCompositeCoverageAndSecondaryCamera();
                VerifyStagedPropMotion();
                VerifyCapsuleAndGalleryLoverScriptCoordinates(database);
                VerifyLoverAlternateContexts12To14();
                VerifyLoverAllScriptContextsAndFixedTail(database);
                VerifyNativeColorKindAndSuntanAlphaAndHairGrowthTables();
                await VerifyExternalSessionAssemblyAsync(scanRoot);
                Debug.Log("LOVEPLUS_FASHION_ASSEMBLY_FIXES_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (mountedRom) LovePlusResources.UnmountForTests();
                GLTFast.GltfImport.UnsetDefaultDeferAgent(defer);
            }
        }

        private static async Task VerifyExternalSessionAssemblyAsync(string contentRoot)
        {
            var root = new GameObject("Fashion assembly external session regression");
            try
            {
                LovePlusPerformanceLibrary.PreloadBuiltInCatalogs();
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(contentRoot,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidDataException("External performance library unavailable: " + error);

                using var session = new LovePlusExternalModelCommandSession(
                    root.transform,
                    root.AddComponent<LovePlusCharacterAvatarController>(),
                    preparedPerformance: library);

                var componentsField = typeof(LovePlusExternalModelCommandSession).GetField("fashionComponents", Private);
                var appliedTexturesField = typeof(LovePlusExternalModelCommandSession).GetField("appliedFashionTexturePaths", Private);
                var propPlayersField = typeof(LovePlusExternalModelCommandSession).GetField("itemMotionPlayers", Private);
                var hiddenBaseRolesField = typeof(LovePlusExternalModelCommandSession).GetField("baseRolesHiddenByItems", Private);

                LovePlusLoadedDebugModel[] Components() =>
                    ((IEnumerable<LovePlusLoadedDebugModel>)componentsField.GetValue(session)).ToArray();
                string[] AppliedTextures() =>
                    ((IEnumerable<string>)appliedTexturesField.GetValue(session)).ToArray();

                // 1. Shared i_obj_* prop (166 -> i_obj_037_00, character == "") + animated i_00010.mot
                //    + non-FSP special items 729 & 730.
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { 166u, 729u, 730u, null, null, null, null }, Array.Empty<uint>()));
                var loadedIds = Components().Select(value => value.Asset.Entry.id).ToArray();
                Need(loadedIds.Contains("Package_02435/i_obj_037_00"),
                    "Shared i_obj_* prop 166 was dropped during assembly. Loaded: " + string.Join(",", loadedIds));
                Need(loadedIds.Contains("Package_02423/m_i_neck_028_00"),
                    "Special non-FSP item 729 failed to assemble. Loaded: " + string.Join(",", loadedIds));
                Need(loadedIds.Contains("Package_05672/m_i_neck_032_00"),
                    "Special non-FSP item 730 failed to assemble. Loaded: " + string.Join(",", loadedIds));
                var comp729 = Components().Single(value => value.Asset.Entry.id == "Package_02423/m_i_neck_028_00");
                var comp730 = Components().Single(value => value.Asset.Entry.id == "Package_05672/m_i_neck_032_00");
                Need(comp729.Renderers.All(r => r == null || !comp729.IsRendererVisible(r)) &&
                     comp730.Renderers.All(r => r == null || !comp730.IsRendererVisible(r)),
                    "Special items 729/730 must initialize hidden by default per 0x5bdfd8/0x5be040.");
                session.SetSpecialPhotographyPropsVisible(true);
                Need(comp729.Renderers.Any(r => r != null && comp729.IsRendererVisible(r)) &&
                     comp730.Renderers.Any(r => r != null && comp730.IsRendererVisible(r)),
                    "SetSpecialPhotographyPropsVisible(true) failed to reveal 729/730 per 0x1fc87c event 8.");
                session.SetSpecialPhotographyPropsVisible(false);
                Need(comp729.Renderers.All(r => r == null || !comp729.IsRendererVisible(r)) &&
                     comp730.Renderers.All(r => r == null || !comp730.IsRendererVisible(r)),
                    "SetSpecialPhotographyPropsVisible(false) failed to re-hide 729/730 per 0x1fc87c event 9.");
                var propPlayers = (Dictionary<LovePlusLoadedDebugModel, LovePlusAnimationRuntimePlayer>)
                    propPlayersField.GetValue(session);
                Need(propPlayers.Count == 1 && propPlayers.Values.First().MappedTrackCount == 7,
                    "Animated prop 166 did not bind all 7 tracks of i_00010.mot.");
                var bikeModel = Components().Single(value => value.Asset.Entry.id == "Package_02435/i_obj_037_00");
                var bikeBones = bikeModel.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                var bikeRootPos = bikeBones[11].localPosition;
                Need(Mathf.Abs(bikeRootPos.x - 0.30085f) < 0.01f && Mathf.Abs(bikeRootPos.z - (-0.36375f)) < 0.02f,
                    $"Animated bicycle root bone 11 did not apply i_00010.mot frame 0 offset; got {bikeRootPos}.");
                var rearWheelBefore = bikeBones[981].localRotation;
                var frontWheelBefore = bikeBones[982].localRotation;
                for (var tick = 0; tick < 10; tick++) session.Tick(0.05f);
                var rearDelta = Quaternion.Angle(rearWheelBefore, bikeBones[981].localRotation);
                var frontDelta = Quaternion.Angle(frontWheelBefore, bikeBones[982].localRotation);
                Need(rearDelta > 30f && frontDelta > 30f,
                    $"Bicycle wheels did not rotate across 10x0.05s ticks: rear={rearDelta:F2}deg, front={frontDelta:F2}deg.");
                var hiddenRoles = (HashSet<string>)hiddenBaseRolesField.GetValue(session);
                Need(hiddenRoles.Contains("neck_accessory"),
                    "Neck item 729/730 did not record hidden base neck_accessory role.");

                // 2. Removing neck items must restore base neck_accessory visibility and dispose prop motion.
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { null, null, null, null, null, null, null }, Array.Empty<uint>()));
                Need(hiddenRoles.Count == 0,
                    "Removing neck items failed to restore hidden base role visibility.");
                Need(propPlayers.Count == 0,
                    "Removing animated prop 166 leaked its MOT player.");

                // 3. Multiple simultaneous item aux tex_change packages (1 -> aux 2138, 12 -> aux 2306).
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { 1u, 12u, null, null, null, null, null }, Array.Empty<uint>()));
                var multiAuxPaths = AppliedTextures();
                Need(multiAuxPaths.Any(path => path.StartsWith("Package_02138/", StringComparison.Ordinal)) &&
                     multiAuxPaths.Any(path => path.StartsWith("Package_02306/", StringComparison.Ordinal)),
                    "Multiple simultaneous item aux textures were truncated. Applied: " + string.Join(",", multiAuxPaths));
                var variantInstance = Components().Single(value => value.Asset.Entry.id == "Package_02139/m_i_hand_001_00");

                // 4. Switching same model from variant (1, aux=2138) back to base (0, aux=-1) must not reuse dirty instance.
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { 0u, null, null, null, null, null, null }, Array.Empty<uint>()));
                var baseInstance = Components().Single(value => value.Asset.Entry.id == "Package_02139/m_i_hand_001_00");
                Need(!ReferenceEquals(variantInstance, baseInstance),
                    "Switching from item color variant back to base reused the mutated instance.");

                // 5. Hair ribbon aux (0x72c5b0): Manaka hair 431 + GeneratedItems[298] -> Package_00257,
                //    then incremental GeneratedItems[299] -> Package_00259.
                var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(0u);
                var hairRecord = LovePlusCoordinateAccessories.GetHairBySelector(0u, 431);
                Need(hairRecord != null, "Failed to find Manaka tied hair 431 record.");
                Need(library.Fashion.TryResolveHair(
                    axis, (uint)hairRecord.style, (uint)hairRecord.family, out var hair431),
                    "Failed to resolve Manaka tied hair 431.");
                Need(library.Fashion.TryResolveVisibleCloth(axis, 77u, 0u, out var body77),
                    "Failed to resolve Manaka cloth 77.");
                var committed = new LovePlusCommittedFashionState(
                    0u, body77, hair431, new uint[] { 298u }, new uint[] { 38u, 38u, 41u },
                    0u, 0u, 0u, 0u, 0u, 0u, new[] { body77 }, new uint[] { 298u });
                await session.ApplyFashionStateAsync(committed);
                var hairAuxPaths1 = AppliedTextures();
                Need(hairAuxPaths1.Any(path => path.StartsWith("Package_00257/", StringComparison.Ordinal)),
                    "Hair 431 + GeneratedItems[298] did not apply Package_00257 tex_change. Applied: " +
                    string.Join(",", hairAuxPaths1));

                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[7], Array.Empty<uint>(), additionalActiveItems: new uint[] { 299u }));
                var hairAuxPaths2 = AppliedTextures();
                Need(hairAuxPaths2.Any(path => path.StartsWith("Package_00259/", StringComparison.Ordinal)),
                    "Incremental GeneratedItems[299] did not switch hair 431 ribbon to Package_00259. Applied: " +
                    string.Join(",", hairAuxPaths2));

                // 6. PresentBox async hide race (command 49 right after on(girl)):
                //    (a) Hide called while ApplyItemStateAsync is still in flight must hide the loaded box.
                var setPresentBoxVisible = typeof(LovePlusExternalModelCommandSession).GetMethod("SetPresentBoxVisible", Private);
                var isPresentBoxVisible = typeof(LovePlusExternalModelCommandSession).GetMethod("IsPresentBoxVisible", Private);
                void SetBoxVisible(bool value) => setPresentBoxVisible.Invoke(session, new object[] { value });
                bool IsBoxVisible(uint girl) => (bool)isPresentBoxVisible.Invoke(session, new object[] { girl });

                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[7], Array.Empty<uint>()));
                var boxItemLoad = session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { null, null, null, null, 0u, null, null }, Array.Empty<uint>()));
                SetBoxVisible(false);
                await boxItemLoad;
                Need(Components().Any(value => value.Asset.Entry.id == "Package_02139/m_i_hand_001_00"),
                    "PresentBox item 0 did not assemble during in-flight hide test.");
                Need(!IsBoxVisible(0u),
                    "SetPresentBoxVisible(false) during in-flight ApplyItemStateAsync was lost.");
                SetBoxVisible(true);
                Need(IsBoxVisible(0u),
                    "SetPresentBoxVisible(true) failed to reveal the previously hidden box.");

                //    (b) Hide called while ApplyFashionStateAsync (on) is in flight must hide the box.
                var committedWithBox = new LovePlusCommittedFashionState(
                    0u, body77, hair431, new uint[] { 0u }, new uint[] { 38u, 38u, 41u },
                    0u, 0u, 0u, 0u, 0u, 0u, new[] { body77 }, Array.Empty<uint>());
                var boxFashionLoad = session.ApplyFashionStateAsync(committedWithBox);
                SetBoxVisible(false);
                await boxFashionLoad;
                Need(Components().Any(value => value.Asset.Entry.id == "Package_02139/m_i_hand_001_00"),
                    "PresentBox item 0 did not assemble during ApplyFashionStateAsync hide test.");
                Need(!IsBoxVisible(0u),
                    "SetPresentBoxVisible(false) during in-flight ApplyFashionStateAsync (on) was lost.");

                //    (c) Hide called while idle BEFORE a future box load must NOT affect the future box.
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[7], Array.Empty<uint>()));
                SetBoxVisible(false);
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { null, null, null, null, 0u, null, null }, Array.Empty<uint>()));
                Need(IsBoxVisible(0u),
                    "Idle SetPresentBoxVisible(false) before on(girl) leaked onto a future box.");

                // 7. Command 1065 (setCharacterItemVisible) async hide race + BuildDrawOwners retention (t117/a117/k117):
                var cmdRuntime = new ScenarioRuntime(new ScenarioGameState(), new NativeCommandRegistry());
                var cmdContext = (NativeCommandContext)Activator.CreateInstance(
                    typeof(NativeCommandContext), Private, null,
                    new object[] { cmdRuntime, new ScenarioOperation { function_id = 1065 }, Array.Empty<uint>() }, null);
                session.BindCharacterItemCommandRuntime(() => cmdRuntime);
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[7], Array.Empty<uint>()));
                var item379Load = session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { null, null, null, null, 379u, null, null }, Array.Empty<uint>()));
                session.SetCharacterItemVisible(cmdContext, 379, false);
                await item379Load;
                var item379 = Components().SingleOrDefault(value => value.Asset.Entry.id == "Package_02295/m_i_hand_105_00");
                Need(item379 != null, "Item 379 (Package_02295/m_i_hand_105_00) failed to assemble.");
                Need(item379.Renderers.All(r => r == null || !r.enabled),
                    "SetCharacterItemVisible(false, 379) during in-flight load was dropped.");
                var drawOwnerRenderers = session.PublishedDrawOwners
                    .SelectMany(owner => owner.Renderers)
                    .ToHashSet();
                Need(item379.Renderers.Any(r => r != null && drawOwnerRenderers.Contains(r)),
                    "Hidden item 379 renderer was stripped from publishedDrawOwners, breaking later reveal.");
                session.SetCharacterItemVisible(cmdContext, 379, true);
                Need(item379.Renderers.Any(r => r != null && r.enabled),
                    "SetCharacterItemVisible(true, 379) failed to re-enable item 379.");

                //    Idle SetCharacterItemVisible(false) before a future load must NOT hide the future item.
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[7], Array.Empty<uint>()));
                session.SetCharacterItemVisible(cmdContext, 379, false);
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u, new uint?[] { null, null, null, null, 379u, null, null }, Array.Empty<uint>()));
                var item379Fresh = Components().SingleOrDefault(value => value.Asset.Entry.id == "Package_02295/m_i_hand_105_00");
                Need(item379Fresh != null && item379Fresh.Renderers.Any(r => r != null && r.enabled),
                    "Idle SetCharacterItemVisible(false, 379) leaked onto a future item load.");

                // 8. ColorKind (TEV Constant 5), SuntanMode==2 (Constant 0 Alpha=0), and HairVariant (0x5ba92c bone growth):
                var loadedField = typeof(LovePlusExternalModelCommandSession).GetField("loaded", Private);
                var committedVisual = new LovePlusCommittedFashionState(
                    0u, body77, hair431, Array.Empty<uint>(), new uint[] { 80u, 40u, 120u },
                    2u, 2u, 0u, 0u, 0u, 0u, new[] { body77 }, Array.Empty<uint>(),
                    colorKind: 3, hairVariant: 255u);
                await session.ApplyFashionStateAsync(committedVisual);
                var hairComp = Components().First(c => c.Asset.Entry.component_role == "hair");
                var hairMatWithTev = hairComp.Renderers
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.GetTag("LovePlusComplexModel", false, "").Length > 0);
                Need(hairMatWithTev != null, "Hair component lacks complex TEV material.");
                var tevConsts = hairMatWithTev.GetVectorArray("_NativeTevConstants");
                Need(tevConsts != null && tevConsts.Length >= 6 &&
                     Mathf.Approximately(tevConsts[5].x, 1.0f) &&
                     Mathf.Approximately(tevConsts[5].y, 0.55f) &&
                     Mathf.Approximately(tevConsts[5].z, 0.9f),
                    $"ColorKind=3 did not write TEV Constant 5=(1,0.55,0.9,1), got {tevConsts?[5]}.");
                var loadedModel = loadedField.GetValue(session);
                var loadedContainer = (GameObject)loadedModel.GetType().GetProperty("Container").GetValue(loadedModel);
                var skinMat = loadedContainer.GetComponentsInChildren<Renderer>(true)
                    .Concat(Components().SelectMany(c => c.Renderers))
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.HasProperty("_NativeConstant0") &&
                        m.GetTag("LovePlusConstant0Usage", false, "") is "1" or "2");
                Need(skinMat != null && Mathf.Approximately(skinMat.GetColor("_NativeConstant0").a, 0f),
                    $"SuntanMode=2 must write _NativeConstant0.a=0, got {skinMat?.GetColor("_NativeConstant0")}.");

                // 9. ApplyItemStateAsync: skin-toned item (729 -> m_i_neck_028_00) and hair-aux reload (298 -> pkg 257)
                //    must preserve cached HairColor (Constant 1), Suntan (Constant 0), and ColorKind (Constant 5).
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                    0u,
                    new uint?[] { 729u, null, null, null, null, null, null },
                    Array.Empty<uint>(),
                    additionalActiveItems: new uint[] { 298u },
                    hasCommittedFashion: true));
                var expectedTan2 = LovePlusNativeMaterialState.Constant0(0, 2u, 2u);
                var neckItemComp = Components().FirstOrDefault(c => c.Asset.Entry.id == "Package_02423/m_i_neck_028_00");
                Need(neckItemComp != null, "Skin-toned item 729 (m_i_neck_028_00) was not loaded by ApplyItemStateAsync.");
                var neckItemSkinMat = neckItemComp.Renderers
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.HasProperty("_NativeConstant0") &&
                        m.GetTag("LovePlusConstant0Usage", false, "") != "0");
                Need(neckItemSkinMat != null, "Item 729 (m_i_neck_028_00) lacks _NativeConstant0 skin material.");
                var neckActualTan = neckItemSkinMat.GetColor("_NativeConstant0");
                Need(Mathf.Abs(neckActualTan.r - expectedTan2.r) < 0.01f &&
                     Mathf.Abs(neckActualTan.g - expectedTan2.g) < 0.01f &&
                     Mathf.Abs(neckActualTan.b - expectedTan2.b) < 0.01f &&
                     Mathf.Approximately(neckActualTan.a, 0f),
                    $"ApplyItemStateAsync did not apply cached suntan Constant0 to item 729: got {neckActualTan}, expected {expectedTan2}.");
                var reloadedHairComp = Components().First(c => c.Asset.Entry.component_role == "hair");
                var reloadedHairMat = reloadedHairComp.Renderers
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.GetTag("LovePlusComplexModel", false, "").Length > 0);
                Need(reloadedHairMat != null, "Reloaded hair component lacks complex TEV material.");
                var reloadedTevConsts = reloadedHairMat.GetVectorArray("_NativeTevConstants");
                Need(reloadedTevConsts != null && reloadedTevConsts.Length >= 6 &&
                     Mathf.Approximately(reloadedTevConsts[5].x, 1.0f) &&
                     Mathf.Approximately(reloadedTevConsts[5].y, 0.55f) &&
                     Mathf.Approximately(reloadedTevConsts[5].z, 0.9f),
                    $"ApplyItemStateAsync hair-aux reload lost ColorKind=3 TEV Constant 5: got {reloadedTevConsts?[5]}.");
                Need(Mathf.Abs(reloadedTevConsts[1].x - 80f / 255f) < 0.01f &&
                     Mathf.Abs(reloadedTevConsts[1].y - 40f / 255f) < 0.01f &&
                     Mathf.Abs(reloadedTevConsts[1].z - 120f / 255f) < 0.01f,
                    $"ApplyItemStateAsync hair-aux reload lost HairColor TEV Constant 1: got {reloadedTevConsts[1]}.");
                var reloadedFaceComp = Components().FirstOrDefault(c => c.Asset.Entry.component_role == "face");
                var reloadedFaceSkinMat = reloadedFaceComp?.Renderers
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.HasProperty("_NativeConstant0") &&
                        m.GetTag("LovePlusConstant0Usage", false, "") is "1" or "2");
                Need(reloadedFaceSkinMat != null && Mathf.Approximately(reloadedFaceSkinMat.GetColor("_NativeConstant0").a, 0f),
                    $"ApplyItemStateAsync hair-aux reload lost face SuntanMode=2 Constant0.a=0: got {reloadedFaceSkinMat?.GetColor("_NativeConstant0")}.");
                hairComp = reloadedHairComp;

                Need(LovePlusNativeHairGrowth.TryGetEntries(hairComp.Asset.Entry.id, out var growthEntries) && growthEntries.Length > 0,
                    $"No hair_length entries found for {hairComp.Asset.Entry.id}.");
                var matrices = LovePlusNativeBoneMatrices.Bind(loadedContainer);
                var hostBones = loadedContainer.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                var sampleEntry = growthEntries[0];
                var sampleBone = hostBones[sampleEntry.BoneId];
                matrices.ResetPose();
                var grownLocal = matrices.Local(sampleBone);

                // Reset HairVariant to 0 -> growth offset clears and bone returns to rest translation.
                await session.ApplyAppearanceStateAsync(new LovePlusFashionAppearanceState(
                    0u, hair431, new uint[] { 38u, 38u, 41u }, 1u, 2u, Array.Empty<uint>(),
                    colorKind: 0, hairVariant: 0u));
                matrices.ResetPose();
                var restLocal = matrices.Local(sampleBone);
                var expectedGrown = restLocal * Matrix4x4.Translate(new Vector3(sampleEntry.X, sampleEntry.Y, sampleEntry.Z));
                Need(Vector3.Distance((Vector3)grownLocal.GetColumn(3), (Vector3)expectedGrown.GetColumn(3)) < 1e-3f,
                    $"HairVariant=255 bone {sampleEntry.BoneId} local translation mismatch: actual={grownLocal.GetColumn(3)}, expected={expectedGrown.GetColumn(3)}.");
                Need(Mathf.Approximately(skinMat.GetColor("_NativeConstant0").a, 1f),
                    $"SuntanMode=1 must restore _NativeConstant0.a=1, got {skinMat.GetColor("_NativeConstant0")}.");
                var resetHairComp = Components().First(c => c.Asset.Entry.component_role == "hair");
                var resetHairMat = resetHairComp.Renderers
                    .SelectMany(r => r.sharedMaterials)
                    .FirstOrDefault(m => m != null && m.GetTag("LovePlusComplexModel", false, "").Length > 0);
                Need(resetHairMat != null, "Reset hair component lacks complex TEV material.");
                var resetTevConsts = resetHairMat.GetVectorArray("_NativeTevConstants");
                Need(resetTevConsts != null && resetTevConsts.Length >= 6 &&
                     Mathf.Approximately(resetTevConsts[5].x, 1f) &&
                     Mathf.Approximately(resetTevConsts[5].y, 1f) &&
                     Mathf.Approximately(resetTevConsts[5].z, 1f),
                    $"ColorKind=0 must restore TEV Constant 5=(1,1,1,1), got {resetTevConsts?[5]}.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifySpecialItemsAndRenderableCheck(LovePlusFashionDocument database)
        {
            for (uint girl = 0; girl < 3; girl++)
            {
                Need(database.TryResolveItemVisual(girl, 729u, out var item729) &&
                     item729.status == "resolved" &&
                     item729.physical_package == 2423 &&
                     item729.portable_host_bone_slot == 21 &&
                     item729.model_base.EndsWith("_i_neck_028_00", StringComparison.Ordinal),
                    $"Special item 729 failed to resolve for girl {girl}.");
                Need(database.TryResolveItemVisual(girl, 730u, out var item730) &&
                     item730.status == "resolved" &&
                     item730.physical_package == 5672 &&
                     item730.portable_host_bone_slot == 64 &&
                     item730.model_base.EndsWith("_i_neck_032_00", StringComparison.Ordinal),
                    $"Special item 730 failed to resolve for girl {girl}.");
            }
            Need(!database.TryResolveItemVisual(0u, 728u, out _) &&
                 !database.TryResolveItemVisual(0u, 731u, out _),
                "Unexpected item visual resolution for invalid selectors 728/731.");

            var holder = new GameObject("Renderable item check");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var isRenderable = typeof(LovePlusFashionPresentationController).GetMethod("IsRenderableItem", Private);
                Need((bool)isRenderable.Invoke(fashion, new object[] { 0 }), "Item 0 must be renderable.");
                Need((bool)isRenderable.Invoke(fashion, new object[] { 727 }), "Item 727 must be renderable.");
                Need((bool)isRenderable.Invoke(fashion, new object[] { 729 }), "Special item 729 must be renderable.");
                Need((bool)isRenderable.Invoke(fashion, new object[] { 730 }), "Special item 730 must be renderable.");
                Need(!(bool)isRenderable.Invoke(fashion, new object[] { 728 }), "Invalid item 728 must not be renderable.");
                Need(!(bool)isRenderable.Invoke(fashion, new object[] { 731 }), "Invalid item 731 must not be renderable.");
                Need(!(bool)isRenderable.Invoke(fashion, new object[] { 995 }), "Cloth selector 995 must not be renderable as an item.");
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void VerifyHairAuxiliaryTable()
        {
            Need(LovePlusNativeHairAuxiliary.TryResolvePackage(431u, new uint[] { 298u }, out var p1) && p1 == 257,
                "Hair 431 + item 298 must resolve to Package_00257.");
            Need(LovePlusNativeHairAuxiliary.TryResolvePackage(431u, new uint[] { 299u }, out var p2) && p2 == 259,
                "Hair 431 + item 299 must resolve to Package_00259.");
            Need(LovePlusNativeHairAuxiliary.TryResolvePackage(443u, new uint[] { 301u }, out var p3) && p3 == 1532,
                "Hair 443 + item 301 must resolve to Package_01532.");
            Need(LovePlusNativeHairAuxiliary.TryResolvePackage(455u, new uint[] { 323u }, out var p4) && p4 == 917,
                "Hair 455 + item 323 must resolve to Package_00917.");
            Need(LovePlusNativeHairAuxiliary.TryResolvePackage(431u, new uint[] { 299u, 298u }, out var pPriority) && pPriority == 259,
                "0x72c5b0 must honor first matching GeneratedItems slot.");
            Need(!LovePlusNativeHairAuxiliary.TryResolvePackage(430u, new uint[] { 298u }, out _),
                "Untied hair 430 must not resolve a ribbon auxiliary package.");
            Need(!LovePlusNativeHairAuxiliary.TryResolvePackage(431u, Array.Empty<uint>(), out _),
                "Empty GeneratedItems must not resolve a ribbon auxiliary package.");
        }

        private static void VerifyItemOrderAndGeneratedItems(LovePlusFashionDocument database)
        {
            var slots = new uint?[] { 10u, 20u, null, null, 729u, 730u, null };
            var state = new LovePlusFashionItemVisualState(0u, slots, Array.Empty<uint>(),
                additionalActiveItems: new uint[] { 298u, 10u });
            Need(state.ActiveItems.SequenceEqual(new uint[] { 298u, 10u, 20u, 729u, 730u }),
                "GeneratedItems must precede ItemSlots in LovePlusFashionItemVisualState.ActiveItems.");
            Need(state.GeneratedItems.SequenceEqual(new uint[] { 298u, 10u }),
                "GeneratedItems property must preserve generated items.");

            Need(database.TryResolveItemVisual(0u, 80u, out var obj80) && obj80.status == "resolved" &&
                 obj80.model_base.StartsWith("i_obj_", StringComparison.Ordinal),
                "Shared i_obj_* selector 80 must resolve in fashion database.");
            Need(database.TryResolveItemVisual(0u, 166u, out var obj166) && obj166.status == "resolved" &&
                 obj166.model_base == "i_obj_037_00",
                "Animated shared prop selector 166 must resolve to i_obj_037_00.");
        }

        private static void VerifyNonFspLinkedLegsWithoutBackground(LovePlusFashionDocument database)
        {
            var holder = new GameObject("Manaka non-FSP linked leg check");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                foreach (var pair in new[]
                         {
                             (cloth: 470u, variant: 0u, leg: 660u),
                             (cloth: 470u, variant: 1u, leg: 660u),
                             (cloth: 470u, variant: 2u, leg: 660u),
                             (cloth: 474u, variant: 0u, leg: 660u),
                             (cloth: 478u, variant: 0u, leg: 660u),
                             (cloth: 486u, variant: 0u, leg: 738u)
                         })
                {
                    fashion.ResetCharacter(0u);
                    LovePlusCommittedFashionState committed = null;
                    void Capture(LovePlusCommittedFashionState value) => committed = value;
                    fashion.FashionCommitted += Capture;
                    try
                    {
                        fashion.SetCloth(pair.cloth, pair.variant, 0u);
                        fashion.Commit(0u);
                    }
                    finally { fashion.FashionCommitted -= Capture; }
                    Need(committed != null && committed.ClothResolutions.Any(value =>
                            value.Record.family == "leg" && value.Selector == pair.leg && value.Variant == 1u),
                        $"Manaka cloth {pair.cloth}/v{pair.variant} lost non-FSP linked leg {pair.leg}/v1 without background.");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void VerifyFriendTitleOutfit(LovePlusFashionDocument database)
        {
            var holder = new GameObject("Friend Title seasonal outfit check");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var state = new ScenarioGameState();
                uint ResolveBody(uint girl, int month)
                {
                    fashion.ResetCharacter(girl);
                    LovePlusCommittedFashionState committed = null;
                    void Capture(LovePlusCommittedFashionState value) => committed = value;
                    fashion.FashionCommitted += Capture;
                    try
                    {
                        fashion.ApplyFriendTitleOutfit(girl, new LovePlusFashionCoordinateEnvironment
                        {
                            CurrentDate = () => LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(new DateTime(2026, month, 15, 12, 0, 0)),
                            CurrentState = () => state,
                            CurrentLoverGirl = () => -1,
                            CurrentCharacterType = _ => 0,
                            CurrentBackground = () => -1,
                            CurrentHour = () => 12,
                            FriendStoryStage = _ => 0
                        });
                    }
                    finally { fashion.FashionCommitted -= Capture; }
                    Need(committed != null, $"Friend Title outfit failed for girl={girl} month={month}.");
                    return committed.Resolution.Selector;
                }
                for (uint girl = 0; girl < 3; girl++)
                {
                    var winter = ResolveBody(girl, 1);
                    var summer = ResolveBody(girl, 7);
                    Need(winter != summer,
                        $"Friend Title girl={girl} must switch seasonal uniform between Jan ({winter}) and Jul ({summer}).");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }

        private static void VerifyTitleCompositeCoverageAndSecondaryCamera()
        {
            var shader = Shader.Find("LovePlus/Character Unlit Cutout");
            Need(shader != null, "Character Unlit Cutout shader is missing.");
            var holder = new GameObject("TitleGirl composite coverage test");
            var character = new GameObject("Fake TitleGirl");
            var opaqueCloth = new Material(shader);
            var translucentGlass = new Material(shader);
            var worldCamGo = new GameObject("WorldCam", typeof(Camera));
            var submission = new LovePlusCharacterDrawSubmission();
            try
            {
                opaqueCloth.SetFloat("_NativeSrcBlend", (float)BlendMode.One);
                opaqueCloth.SetFloat("_NativeDstBlend", (float)BlendMode.Zero);
                opaqueCloth.SetFloat("_NativeColorMask", (float)ColorWriteMask.All);
                opaqueCloth.SetFloat("_PortraitCoverage", 0f);

                translucentGlass.SetFloat("_NativeSrcBlend", (float)BlendMode.SrcAlpha);
                translucentGlass.SetFloat("_NativeDstBlend", (float)BlendMode.OneMinusSrcAlpha);
                translucentGlass.SetFloat("_NativeColorMask", 14f);
                translucentGlass.SetFloat("_PortraitCoverage", 0f);

                var meshA = GameObject.CreatePrimitive(PrimitiveType.Quad);
                meshA.transform.SetParent(character.transform, false);
                meshA.GetComponent<Renderer>().sharedMaterial = opaqueCloth;
                var meshB = GameObject.CreatePrimitive(PrimitiveType.Quad);
                meshB.transform.SetParent(character.transform, false);
                meshB.GetComponent<Renderer>().sharedMaterial = translucentGlass;

                var image = holder.AddComponent<RawImage>();
                var composite = holder.AddComponent<LovePlusTitleGirlComposite>();
                composite.Initialize(image);
                Camera observedCamera = null;
                composite.SetCameraBindingObserver(cam =>
                {
                    observedCamera = cam;
                    submission.BindSecondaryCamera(cam);
                });
                submission.BindCamera(worldCamGo.GetComponent<Camera>());

                composite.Bind(character);
                Need(observedCamera != null && observedCamera == composite.PortraitCamera,
                    "TitleGirlComposite did not notify secondary camera binding on Bind.");
                Need(opaqueCloth.GetFloat("_PortraitCoverage") == 1f,
                    "Opaque non-face clothing material must receive _PortraitCoverage=1 on TitleGirl.");
                Need(translucentGlass.GetFloat("_PortraitCoverage") == 0f &&
                     ((int)translucentGlass.GetFloat("_NativeColorMask") & (int)ColorWriteMask.Alpha) != 0 &&
                     translucentGlass.GetFloat("_NativeSrcBlendAlpha") == (float)BlendMode.One &&
                     translucentGlass.GetFloat("_NativeDstBlendAlpha") == (float)BlendMode.OneMinusSrcAlpha,
                    "Translucent glasses/accessory material must write Porter-Duff OVER alpha on TitleGirl.");

                composite.ReleaseCharacter();
                Need(observedCamera == null, "TitleGirlComposite did not clear secondary camera on ReleaseCharacter.");
                Need(opaqueCloth.GetFloat("_PortraitCoverage") == 0f &&
                     translucentGlass.GetFloat("_NativeColorMask") == 14f,
                    "TitleGirlComposite did not restore original material coverage properties on ReleaseCharacter.");
            }
            finally
            {
                submission.Dispose();
                UnityEngine.Object.DestroyImmediate(opaqueCloth);
                UnityEngine.Object.DestroyImmediate(translucentGlass);
                UnityEngine.Object.DestroyImmediate(character);
                UnityEngine.Object.DestroyImmediate(worldCamGo);
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyStagedPropMotion()
        {
            var bytes = LovePlus.Content.LovePlusResources.LoadBytes("LovePlusDemo/Animations/i_00010");
            Need(bytes != null && bytes.Length == 1808,
                "Staged prop motion LovePlusDemo/Animations/i_00010 is missing or has unexpected length.");
            var clip = LovePlusMotClip.Parse(bytes);
            Need(clip.DurationFrames == 96 && clip.TrackCount == 7,
                $"Unexpected i_00010.mot metadata: frames={clip.DurationFrames}, tracks={clip.TrackCount}.");
        }

        private static void VerifyCapsuleAndGalleryLoverScriptCoordinates(LovePlusFashionDocument database)
        {
            var holder = new GameObject("Capsule and Gallery Lover coordinate regression");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var bootstrap = holder.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetField("fashionPresentation", Private).SetValue(bootstrap, fashion);
                var compose = typeof(LovePlusDemoBootstrap).GetMethod("ComposeScriptFashion", Private);
                Need(compose != null, "LovePlusDemoBootstrap.ComposeScriptFashion not found.");

                // 1. Nene Capsule a116 object0 (ctx 1) -> object1 (ctx 21) -> object2 (ctx 2) in December.
                var defaultNene = LovePlusCapsuleHistory.CreateNativeDefaultAppearance(2);
                Array.Fill(defaultNene.Items, -1);
                var capsuleContext = LovePlusCapsulePrivateRelationship.FromKnownEmptySlot(2, defaultNene);
                var capsuleRuntime = new ScenarioRuntime(capsuleContext.State, new NativeCommandRegistry());
                capsuleRuntime.BindScriptInputs(new DateTime(2026, 12, 1, 12, 0, 0),
                    new LovePlusPlayerProfile("高岭", "爱花", "测试", "玩家", 1, 1));
                fashion.ResetAllCharacters();
                using (fashion.BeginActivityAppearanceMode(2u, 1))
                {
                    fashion.ApplyArchivedDateAppearance(2u, defaultNene);

                    // object 0: fashionCoordinate(1, 2) -> plain winter sailor 242 + winter coat 246 (0x4209e8 activityMode=1).
                    compose.Invoke(bootstrap, new object[] { capsuleRuntime, capsuleContext.Lover, (byte)1, 2u });
                    var afterObj0 = fashion.CaptureCoordinateAppearance(2u);
                    Need(afterObj0.Cloth[0] == 242 && afterObj0.Cloth[3] == 246,
                        $"Capsule a116 object0 ctx1 expected plain winter sailor 242 + coat 246, got [{string.Join(",", afterObj0.Cloth)}].");
                    Need(fashion.CaptureLplusCasual(2u)?.Cloth[0] == 243,
                        "Capsule a116 object0 ctx1 must preserve cached default Summer Sailor 243 in Casual.");

                    // object 1: fashionCoordinate(21, 2) -> Dixie's waitress 252 + leg 887, clearing winter coat 246.
                    compose.Invoke(bootstrap, new object[] { capsuleRuntime, capsuleContext.Lover, (byte)21, 2u });
                    var afterObj1 = fashion.CaptureCoordinateAppearance(2u);
                    Need(afterObj1.Cloth[0] == 252 && afterObj1.Cloth[2] == 887 && afterObj1.Cloth[3] == -1,
                        $"Capsule a116 object1 ctx21 expected Dixie's 252/887 with coat cleared, got [{string.Join(",", afterObj1.Cloth)}].");
                    Need(fashion.CaptureLplusCasual(2u)?.Cloth[0] == 243,
                        "Capsule a116 object1 ctx21 must preserve cached Casual 243.");

                    // object 2: fashionCoordinate(2, 2) -> restores cached Summer Sailor 243/851 (not stuck in Dixie's 252!).
                    compose.Invoke(bootstrap, new object[] { capsuleRuntime, capsuleContext.Lover, (byte)2, 2u });
                    var afterObj2 = fashion.CaptureCoordinateAppearance(2u);
                    Need(afterObj2.Cloth[0] == 243 && afterObj2.Cloth[2] == 851 && afterObj2.Cloth[3] == -1,
                        $"Capsule a116 object2 ctx2 expected restored Summer Sailor 243/851, got [{string.Join(",", afterObj2.Cloth)}].");
                    Need(!afterObj2.Items.Contains(53),
                        "Capsule a116 object2 ctx2 must not retain Dixie's waitress implicit headband item.");
                }

                // 2. EventGallery non-Friend Lover mode (a037/a121 index >= 1, Inventory == null):
                //    context 1 and context 0 must resolve via Lover producers instead of unresolved-code-bin-resolver.
                var galleryState = new ScenarioGameState();
                new LovePlusPlayerAbilityState(galleryState).InitializeOriginalDefaults();
                var galleryPersonality = LovePlusNativePersonalityState.CreateFriend(2u);
                galleryPersonality.kind = 2;
                var createGalleryLover = typeof(LovePlusLoverModeState).GetMethod(
                    "CreateEventGalleryProjection", BindingFlags.NonPublic | BindingFlags.Static);
                var galleryLover = (LovePlusLoverModeState)createGalleryLover.Invoke(
                    null, new object[] { 2, galleryPersonality, false });
                var galleryRuntime = new ScenarioRuntime(galleryState, new NativeCommandRegistry());
                galleryRuntime.BindScriptInputs(new DateTime(2026, 7, 15, 12, 0, 0),
                    new LovePlusPlayerProfile("高岭", "爱花", "测试", "玩家", 1, 1));
                fashion.ResetAllCharacters();
                compose.Invoke(bootstrap, new object[] { galleryRuntime, galleryLover, (byte)1, 2u });
                var gallerySummer = fashion.CaptureCoordinateAppearance(2u);
                Need(gallerySummer.Cloth[0] == 243 && gallerySummer.Cloth[3] == -1,
                    $"EventGallery Lover ctx1 in July expected Summer Sailor 243, got [{string.Join(",", gallerySummer.Cloth)}].");
                compose.Invoke(bootstrap, new object[] { galleryRuntime, galleryLover, (byte)0, 2u });
                var galleryCtx0 = fashion.CaptureCoordinateAppearance(2u);
                Need(galleryCtx0.Cloth[0] >= 0,
                    $"EventGallery Lover ctx0 failed to resolve outfit: [{string.Join(",", galleryCtx0.Cloth)}].");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyLoverAlternateContexts12To14()
        {
            var owner = LovePlusLoverAppearanceState.CreateNew();
            owner.EnsureInitializedForFashion(0u, 0u);
            var clock = new DateTime(2026, 7, 15, 12, 0, 0); // odd month, odd day, noon (time bit 64).

            int[] EnumeratePool(int context, bool specialAvailable, uint eventMask = 0u)
            {
                uint poolSize = 0;
                LovePlusLplusAlternateCoordinate.Select(0u, clock, owner.Copy(), new LovePlusCoordinateHistory(),
                    _ => false, bound => { poolSize = bound; return 0u; }, () => eventMask, specialAvailable, context);
                var results = new int[poolSize];
                for (uint i = 0; i < poolSize; i++)
                {
                    var index = i;
                    results[i] = LovePlusLplusAlternateCoordinate.Select(0u, clock, owner.Copy(), new LovePlusCoordinateHistory(),
                        _ => false, _ => index, () => eventMask, specialAvailable, context).Selector;
                }
                return results;
            }

            // 0x41e9bc..0x41e9c4: specialContentAvailable (1004/1011/1018) applies ONLY to context 13.
            var pool12 = EnumeratePool(12, specialAvailable: true);
            var pool13 = EnumeratePool(13, specialAvailable: true);
            var pool14 = EnumeratePool(14, specialAvailable: true);
            Need(pool13.Contains(1004),
                $"Context 13 with specialContentAvailable must include 1004, got [{string.Join(",", pool13)}].");
            Need(!pool12.Contains(1004),
                $"Context 12 must NOT add specialContentAvailable 1004 (0x41e9c0), got [{string.Join(",", pool12)}].");
            Need(!pool14.Contains(1004),
                $"Context 14 must NOT add specialContentAvailable 1004 (0x41e9c0), got [{string.Join(",", pool14)}].");

            // 0x41e914..0x41e930: context 12 omits the time-of-day bit check in preferred,
            // so night-only row 492 (Flags=543, odd month/day, time=512) enters preferred at noon for ctx12 only.
            Need(pool12.Contains(492) && !pool13.Contains(492) && !pool14.Contains(492),
                $"Context 12 time-filter exemption failed: ctx12=[{string.Join(",", pool12)}], ctx13=[{string.Join(",", pool13)}], ctx14=[{string.Join(",", pool14)}].");

            // 0x41e428..0x41e470: row 108 (Flags=62: bits 1 & 2 set, bit 0 clear, EventBit=18) is eligible in ctx13/14 but not ctx12.
            var evMask = 1u << 18;
            var history = new LovePlusCoordinateHistory();
            var ownerEv = owner.Copy();
            // At 2026-07-15 09:00 (time bit 32, odd month/day), row 108 (Flags=62 = 32|16|8|4|2) matches preferred.
            var morningClock = new DateTime(2026, 7, 15, 9, 0, 0);
            int[] EnumerateMorningPool(int context)
            {
                uint poolSize = 0;
                LovePlusLplusAlternateCoordinate.Select(0u, morningClock, ownerEv.Copy(), new LovePlusCoordinateHistory(),
                    _ => false, bound => { poolSize = bound; return 0u; }, () => evMask, false, context);
                var results = new int[poolSize];
                for (uint i = 0; i < poolSize; i++)
                {
                    var index = i;
                    results[i] = LovePlusLplusAlternateCoordinate.Select(0u, morningClock, ownerEv.Copy(), new LovePlusCoordinateHistory(),
                        _ => false, _ => index, () => evMask, false, context).Selector;
                }
                return results;
            }
            var m12 = EnumerateMorningPool(12);
            var m13 = EnumerateMorningPool(13);
            var m14 = EnumerateMorningPool(14);
            Need(!m12.Contains(108) && m13.Contains(108) && m14.Contains(108),
                $"Context bitmask filter for row 108 (Flags=62) failed: m12=[{string.Join(",", m12)}], m13=[{string.Join(",", m13)}], m14=[{string.Join(",", m14)}].");

            // With all items owned, contexts 12, 13, 14 all produce valid selections for all three girls.
            for (uint girl = 0; girl < 3; girl++)
            {
                foreach (var ctx in new[] { 12, 13, 14 })
                {
                    var allOwner = LovePlusLoverAppearanceState.CreateNew();
                    allOwner.EnsureInitializedForFashion(girl, 0u);
                    var choice = LovePlusLplusAlternateCoordinate.Select(
                        girl, clock, allOwner, new LovePlusCoordinateHistory(),
                        _ => true, _ => 0u, () => 0u, specialContentAvailable: false, context: ctx);
                    Need(choice.Selector >= 0,
                        $"Context {ctx} girl {girl} failed to select a candidate with all items owned.");
                }
            }
        }

        private static void VerifyLoverAllScriptContextsAndFixedTail(LovePlusFashionDocument database)
        {
            var holder = new GameObject("Lover full script context parity check");
            try
            {
                var fashion = holder.AddComponent<LovePlusFashionPresentationController>();
                fashion.Initialize(database);
                var bootstrap = holder.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetField("fashionPresentation", Private).SetValue(bootstrap, fashion);
                var compose = typeof(LovePlusDemoBootstrap).GetMethod("ComposeScriptFashion", Private);
                Need(compose != null, "LovePlusDemoBootstrap.ComposeScriptFashion not found.");

                var state = new ScenarioGameState();
                new LovePlusPlayerAbilityState(state).InitializeOriginalDefaults();
                var createLover = typeof(LovePlusLoverModeState).GetMethod(
                    "CreateEventGalleryProjection", BindingFlags.NonPublic | BindingFlags.Static);
                var personality = LovePlusNativePersonalityState.CreateFriend(0u);
                personality.kind = 2;
                var lover = (LovePlusLoverModeState)createLover.Invoke(null, new object[] { 0, personality, false });
                lover.Appearance.EnsureInitializedForFashion(0u, 0u);
                lover.Appearance.hair_210 = 1; // family 1 -> ctx25 SpecialHair = 1001.

                var runtime = new ScenarioRuntime(state, new NativeCommandRegistry());
                runtime.BindScriptInputs(new DateTime(2026, 7, 15, 14, 0, 0),
                    new LovePlusPlayerProfile("高岭", "爱花", "测试", "玩家", 1, 1));

                var appearanceEvents = 0;
                fashion.AppearanceChanged += _ => appearanceEvents++;

                // 1. Fixed context 24 -> 529 + SpecialHair 997 + PublishAppearanceState.
                fashion.ResetAllCharacters();
                appearanceEvents = 0;
                compose.Invoke(bootstrap, new object[] { runtime, lover, (byte)24, 0u });
                var ctx24 = fashion.CaptureCoordinateAppearance(0u);
                Need(ctx24.Cloth[0] == 529 && ctx24.Hair == 997 && appearanceEvents > 0,
                    $"Lover ctx24 expected cloth=529 hair=997 with AppearanceChanged, got cloth={ctx24.Cloth[0]} hair={ctx24.Hair} events={appearanceEvents}.");

                // 2. Fixed context 25 -> 1004/1005/1006/1003 + SpecialHair (family 1 + 1000 = 1001).
                fashion.ResetAllCharacters();
                appearanceEvents = 0;
                compose.Invoke(bootstrap, new object[] { runtime, lover, (byte)25, 0u });
                var ctx25 = fashion.CaptureCoordinateAppearance(0u);
                Need(ctx25.Cloth[0] == 1004 && ctx25.Cloth[1] == 1005 && ctx25.Cloth[2] == 1006 && ctx25.Cloth[3] == 1003 &&
                     ctx25.Hair == 1001 && appearanceEvents > 0,
                    $"Lover ctx25 expected 1004/1005/1006/1003 hair=1001, got [{string.Join(",", ctx25.Cloth)}] hair={ctx25.Hair}.");

                // 3. Remaining fixed contexts 5, 7, 11, 19, 20, 21 (manaka/rinko/nene).
                foreach (var ctx in new byte[] { 5, 7, 11, 19 })
                {
                    fashion.ResetAllCharacters();
                    compose.Invoke(bootstrap, new object[] { runtime, lover, ctx, 0u });
                    var fixedOut = fashion.CaptureCoordinateAppearance(0u);
                    Need(fixedOut.Cloth[0] >= 0, $"Lover fixed ctx{ctx} produced empty body.");
                }

                // 4. Context 8 -> Title Lover coordinate (sets CoatEquip = 1).
                fashion.ResetAllCharacters();
                compose.Invoke(bootstrap, new object[] { runtime, lover, (byte)8, 0u });
                var ctx8 = fashion.CaptureCoordinateAppearance(0u);
                var statesField = typeof(LovePlusFashionPresentationController).GetField("states", Private);
                var charStates = (Array)statesField.GetValue(fashion);
                var coatEquip = (uint)charStates.GetValue(0).GetType().GetField("CoatEquip").GetValue(charStates.GetValue(0));
                Need(ctx8.Cloth[0] >= 0 && coatEquip == 1u,
                    $"Lover ctx8 expected resolved cloth and CoatEquip=1, got cloth={ctx8.Cloth[0]} coatEquip={coatEquip}.");

                // 5. Context 9 and >32 -> recurse into context 1 (July summer uniform for Manaka: 78).
                foreach (var ctx in new byte[] { 9, 99 })
                {
                    fashion.ResetAllCharacters();
                    compose.Invoke(bootstrap, new object[] { runtime, lover, ctx, 0u });
                    var rec = fashion.CaptureCoordinateAppearance(0u);
                    Need(rec.Cloth[0] == 78,
                        $"Lover ctx{ctx} expected recursion to ctx1 summer uniform 78, got cloth={rec.Cloth[0]}.");
                }

                // 6. Context 12, 13, 14 -> LovePlusLplusAlternateCoordinate (works without SpecialItem bank).
                foreach (var ctx in new byte[] { 12, 13, 14 })
                {
                    fashion.ResetAllCharacters();
                    compose.Invoke(bootstrap, new object[] { runtime, lover, ctx, 0u });
                    var alt = fashion.CaptureCoordinateAppearance(0u);
                    Need(alt.Cloth[0] >= 0, $"Lover ctx{ctx} produced empty body.");
                }

                // 7. Context 26 -> travel special coordinate (item 729 + Items[2] == -1).
                fashion.ResetAllCharacters();
                compose.Invoke(bootstrap, new object[] { runtime, lover, (byte)26, 0u });
                var ctx26 = fashion.CaptureCoordinateAppearance(0u);
                Need(ctx26.Cloth[0] >= 0 && ctx26.Items.Contains(729) && ctx26.Items[2] == -1,
                    $"Lover ctx26 expected travel special outfit with item 729 and Items[2]==-1, got cloth={ctx26.Cloth[0]} items=[{string.Join(",", ctx26.Items)}].");

                // 8. Contexts 27..32 -> travel coordinates (31/32 add item 730).
                for (byte ctx = 27; ctx <= 32; ctx++)
                {
                    fashion.ResetAllCharacters();
                    compose.Invoke(bootstrap, new object[] { runtime, lover, ctx, 0u });
                    var tr = fashion.CaptureCoordinateAppearance(0u);
                    Need(tr.Cloth[0] >= 0 && tr.Items[2] == -1,
                        $"Lover ctx{ctx} expected travel outfit with Items[2]==-1, got cloth={tr.Cloth[0]}.");
                    if (ctx >= 31)
                        Need(tr.Items.Contains(730),
                            $"Lover ctx{ctx} (Hokkaido) must include special item 730, got [{string.Join(",", tr.Items)}].");
                }

                // 9. Contexts 3, 22, 4 passthrough of script SuntanOverride (mode 2, strength 3).
                foreach (var ctx in new byte[] { 3, 22, 4 })
                {
                    fashion.ResetAllCharacters();
                    fashion.SetSuntan(2u, 3u, 0u);
                    compose.Invoke(bootstrap, new object[] { runtime, lover, ctx, 0u });
                    var tanOut = fashion.CaptureCoordinateAppearance(0u);
                    Need(tanOut.SuntanMode == 2 && tanOut.SuntanStrength == 3,
                        $"Lover ctx{ctx} lost SuntanOverride(2,3): got mode={tanOut.SuntanMode}, strength={tanOut.SuntanStrength}.");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        private static void VerifyNativeColorKindAndSuntanAlphaAndHairGrowthTables()
        {
            var c0 = LovePlusNativeMaterialState.Constant5(0);
            var c2 = LovePlusNativeMaterialState.Constant5(2);
            var c4 = LovePlusNativeMaterialState.Constant5(4);
            var c19 = LovePlusNativeMaterialState.Constant5(19);
            var cInvalid = LovePlusNativeMaterialState.Constant5(255);
            Need(c0 == Color.white && cInvalid == Color.white,
                $"ColorKind 0/invalid must be white, got c0={c0}, cInvalid={cInvalid}.");
            Need(Mathf.Approximately(c2.r, 0.3f) && Mathf.Approximately(c2.g, 0.95f) && Mathf.Approximately(c2.b, 1.0f),
                $"ColorKind 2 mismatch: {c2}.");
            Need(Mathf.Approximately(c4.r, 1.0f) && Mathf.Approximately(c4.g, 0.9f) && Mathf.Approximately(c4.b, 0.0f),
                $"ColorKind 4 mismatch: {c4}.");
            Need(Mathf.Approximately(c19.r, 1.0f) && Mathf.Approximately(c19.g, 0.4f) && Mathf.Approximately(c19.b, 1.0f),
                $"ColorKind 19 mismatch: {c19}.");

            var tan1 = LovePlusNativeMaterialState.Constant0(0, 1u, 2u);
            var tan2 = LovePlusNativeMaterialState.Constant0(0, 2u, 2u);
            var tanOverflow = LovePlusNativeMaterialState.Constant0(0, 1u, 9u);
            Need(Mathf.Approximately(tan1.a, 1f) && Mathf.Approximately(tan2.a, 0f) &&
                 Mathf.Approximately(tan1.r, tan2.r) && Mathf.Approximately(tan1.g, tan2.g) && Mathf.Approximately(tan1.b, tan2.b),
                $"SuntanMode 1 vs 2 Constant0 alpha contract failed: tan1={tan1}, tan2={tan2}.");
            Need(tanOverflow == tan1,
                $"0x5bbc60 SuntanStrength > 3 must clamp to 2: got {tanOverflow}, expected {tan1}.");

            Need(LovePlusNativeHairGrowth.GrowthFactor(0u) == 0f &&
                 LovePlusNativeHairGrowth.GrowthFactor(255u) == 1f &&
                 LovePlusNativeHairGrowth.GrowthFactor(500u) == 1f &&
                 LovePlusNativeHairGrowth.GrowthFactor(unchecked((uint)(short)-10)) == 0f &&
                 Mathf.Approximately(LovePlusNativeHairGrowth.GrowthFactor(128u), 128f / 255f),
                "HairVariant GrowthFactor clamp contract failed.");
            Need(LovePlusNativeHairGrowth.TryGetEntries("Package_00239/m_00_000", out var entries) && entries.Length > 0 &&
                 LovePlusNativeHairGrowth.TryGetEntries("m_00_000", out var stemEntries) && stemEntries.Length == entries.Length,
                "HairGrowth lookup by full key and stem failed for m_00_000.");
        }

        public static async void RunBicyclePropMotionSmokeFromCommandLine()
        {
            var defer = new GLTFast.UninterruptedDeferAgent();
            GLTFast.GltfImport.SetDefaultDeferAgent(defer);
            var mountedRom = false;
            try
            {
                var contentRoot = Environment.GetEnvironmentVariable("LOVEPLUS_EXTERNAL_CONTENT_ROOT") ??
                    Path.GetFullPath("Builds/tmp/LovePlusContentFull/v1");
                if (!LovePlusResources.HasRomStore && File.Exists(Path.Combine(contentRoot, "rom/rom-index.json")))
                {
                    var mount = LovePlusResources.Mount(contentRoot);
                    while (mount.MoveNext())
                    {
                        if (mount.Current is AsyncOperation op)
                            while (!op.isDone) await Task.Yield();
                        else
                            await Task.Yield();
                    }
                    mountedRom = true;
                }
                VerifyStagedPropMotion();
                var scanRoot = !string.IsNullOrEmpty(LovePlusResources.RomRoot)
                    ? LovePlusResources.RomRoot
                    : contentRoot;
                LovePlusPerformanceLibrary.PreloadBuiltInCatalogs();
                var scan = LovePlusExternalContentScanner.ScanPackagesFast(scanRoot,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                if (!LovePlusPerformanceLibrary.TryCreate(scan, out var library, out var error))
                    throw new InvalidDataException("External performance library unavailable: " + error);

                var cases = new (uint Girl, uint Selector, string ExpectedId)[]
                {
                    (0u, 166u, "Package_02435/i_obj_037_00"),
                    (1u, 167u, "Package_02436/i_obj_038_00"),
                    (2u, 168u, "Package_02437/i_obj_039_00")
                };
                var componentsField = typeof(LovePlusExternalModelCommandSession).GetField("fashionComponents", Private);
                var propPlayersField = typeof(LovePlusExternalModelCommandSession).GetField("itemMotionPlayers", Private);
                foreach (var entry in cases)
                {
                    var root = new GameObject($"Bicycle prop motion regression ({entry.Girl}:{entry.Selector})");
                    try
                    {
                        using var session = new LovePlusExternalModelCommandSession(
                            root.transform,
                            root.AddComponent<LovePlusCharacterAvatarController>(),
                            preparedPerformance: library);
                        await session.ActivateAsync((int)entry.Girl);
                        await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                            entry.Girl,
                            new uint?[] { entry.Selector, null, null, null, null, null, null },
                            Array.Empty<uint>()));
                        var components = ((IEnumerable<LovePlusLoadedDebugModel>)componentsField.GetValue(session)).ToArray();
                        var bike = components.SingleOrDefault(value => value.Asset.Entry.id == entry.ExpectedId);
                        Need(bike != null, $"Bicycle prop {entry.Selector} ({entry.ExpectedId}) did not assemble for girl {entry.Girl}.");
                        var propPlayers = (Dictionary<LovePlusLoadedDebugModel, LovePlusAnimationRuntimePlayer>)
                            propPlayersField.GetValue(session);
                        Need(propPlayers.Count == 1 && propPlayers.Values.First().MappedTrackCount == 7,
                            $"Bicycle prop {entry.Selector} did not bind all 7 tracks of i_00010.mot (count={propPlayers.Count}).");
                        var bikeBones = bike.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                        var bikeRootPos = bikeBones[11].localPosition;
                        Need(Mathf.Abs(bikeRootPos.x - 0.30085f) < 0.01f && Mathf.Abs(bikeRootPos.z - (-0.36375f)) < 0.02f,
                            $"Bicycle prop {entry.Selector} root bone 11 did not apply i_00010.mot frame 0 offset; got {bikeRootPos}.");
                        var rearBefore = bikeBones[981].localRotation;
                        var frontBefore = bikeBones[982].localRotation;
                        for (var tick = 0; tick < 10; tick++) session.Tick(0.05f);
                        var rearDelta = Quaternion.Angle(rearBefore, bikeBones[981].localRotation);
                        var frontDelta = Quaternion.Angle(frontBefore, bikeBones[982].localRotation);
                        Need(rearDelta > 30f && frontDelta > 30f,
                            $"Bicycle prop {entry.Selector} wheels did not rotate: rear={rearDelta:F2}deg, front={frontDelta:F2}deg.");
                        await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(
                            entry.Girl, new uint?[7], Array.Empty<uint>()));
                        Need(propPlayers.Count == 0, $"Removing bicycle prop {entry.Selector} leaked its MOT player.");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                }
                Debug.Log("LOVEPLUS_BICYCLE_PROP_MOTION_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (mountedRom) LovePlusResources.UnmountForTests();
                GLTFast.GltfImport.UnsetDefaultDeferAgent(defer);
            }
        }

        private static void Need(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
