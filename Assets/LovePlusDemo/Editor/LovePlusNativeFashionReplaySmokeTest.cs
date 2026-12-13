using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeFashionReplaySmokeTest
    {
        private static int result;
        private static bool verifySkinSeam;
        private static bool verifyReadiness;
        private static bool verifyScriptFirstPoseGate;
        private static bool verifyFaceResources;
        private static bool verifyMouthReference;
        private static bool verifyBlinkParity;
        private static bool verifyInheritedLighting;
        private static bool verifyDirectClothLighting;
        private static bool verifyDrawSubmission;
        private static bool candidateDrawSubmission;
        private static bool verifyAttachmentIdentity;
        private static bool verifyItemOwners;
        private static bool verifyMp3Transitions;
        private static bool verifyOwnerSubmission;
        private static bool productionDrawSubmission;
        private static bool verifyDepthBoundaryOnly;

        public static void RunDepthBoundaryFromCommandLine()
        {
            //Batch graphics do not support Unity's local FrameDebugger trace.
            //Keep the existing production trace test strict; this separate
            //entry verifies actual pixels/clip lifecycle at its narrower seam.
            PhotographyNativeOutlineSmokeTest.RunFromCommandLine();
            PhotographySceneAlignmentSmokeTest.RunFromCommandLine();
            PhotographyPreviewOutlineSmokeTest.RunFromCommandLine();
            verifyDepthBoundaryOnly = true;
            RunProductionSubmissionFromCommandLine();
        }

        public static void RunProductionSubmissionFromCommandLine()
        {
            productionDrawSubmission = true;
            verifyOwnerSubmission = true;
            RunDrawSubmissionFromCommandLine();
        }
        private static bool verifyHandReplacement;

        public static void RunHandReplacementFromCommandLine()
        {
            verifyHandReplacement = true;
            RunFromCommandLine();
        }

        public static void RunOwnerSubmissionCandidateFromCommandLine()
        {
            verifyOwnerSubmission = true;
            RunDrawSubmissionCandidateFromCommandLine();
        }

        public static void RunOwnerSubmissionFromCommandLine()
        {
            verifyOwnerSubmission = true;
            RunDrawSubmissionFromCommandLine();
        }

        public static void RunMp3TransitionsFromCommandLine()
        {
            verifyMp3Transitions = true;
            RunFromCommandLine();
        }

        public static void RunItemOwnersFromCommandLine()
        {
            verifyItemOwners = true;
            RunFromCommandLine();
        }

        public static void RunAttachmentIdentityFromCommandLine()
        {
            verifyAttachmentIdentity = true;
            RunFromCommandLine();
        }

        public static void RunDrawSubmissionCandidateFromCommandLine()
        {
            candidateDrawSubmission = true;
            RunDrawSubmissionFromCommandLine();
        }

        public static void RunDrawSubmissionFromCommandLine()
        {
            verifyDrawSubmission = true;
            RunFromCommandLine();
        }

        public static void RunDirectClothLightingFromCommandLine()
        {
            verifyDirectClothLighting = true;
            RunFromCommandLine();
        }

        public static void RunInheritedLightingFromCommandLine()
        {
            verifyInheritedLighting = true;
            RunFromCommandLine();
        }

        public static void RunFaceResourcesFromCommandLine()
        {
            verifyFaceResources = true;
            RunFromCommandLine();
        }

        public static void RunMouthReferenceFromCommandLine()
        {
            verifyMouthReference = true;
            RunFromCommandLine();
        }

        public static void RunBlinkParityFromCommandLine()
        {
            verifyBlinkParity = true;
            RunFromCommandLine();
        }

        public static void RunReadinessFromCommandLine()
        {
            verifyReadiness = true;
            RunFromCommandLine();
        }

        public static void RunScriptFirstPoseGateFromCommandLine()
        {
            verifyScriptFirstPoseGate = true;
            RunFromCommandLine();
        }

        public static void RunSkinSeamFromCommandLine()
        {
            verifySkinSeam = true;
            RunFromCommandLine();
        }

        public static void RunFromCommandLine()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static async void OnPlayMode(PlayModeStateChange mode)
        {
            if (mode == PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.playModeStateChanged -= OnPlayMode;
                EditorApplication.Exit(result);
                return;
            }
            if (mode != PlayModeStateChange.EnteredPlayMode) return;
            var root = new GameObject("Native fashion replay regression");
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            var controller = root.AddComponent<LovePlusFashionPresentationController>();
            var session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            void VerifyPreparedPublication(string phase, double milliseconds)
            {
                if (!verifyReadiness || phase != "appearance/publish-visuals") return;
                var properties = new MaterialPropertyBlock();
                foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!renderer.enabled || !renderer.sharedMaterials.Any(material => material != null &&
                        material.shader.name.StartsWith("LovePlus/Character Unlit", StringComparison.Ordinal))) continue;
                    renderer.GetPropertyBlock(properties);
                    Require(properties.GetFloat("_NativeVertexPath") == 1,
                        "Visible publication deferred native vertex preparation until LateUpdate: " + renderer.name);
                }
            }
            LovePlusModelLoadTiming.Sampled += VerifyPreparedPublication;
            try
            {
                if (verifyFaceResources || verifyMouthReference || verifyBlinkParity)
                {
                    await VerifyFaceResources(session);
                    return;
                }
                var database = LovePlusFashionDocument.FromJson(File.ReadAllText(Path.Combine(
                    LovePlusExternalContentRoot.DefaultPath, "performance/unity_fashion_v1.json")));
                controller.Initialize(database);
                if (verifyHandReplacement)
                {
                    var fixtures = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-draw-order/hand-replacements.json"));
                    Require((string)fixtures["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                        "Unverified hand replacement fixture");
                    var count = 0;
                    var previousGirl = -1;
                    GameObject previousBase = null;
                    foreach (var row in fixtures["cases"])
                    {
                        var girl = (uint)row["girl"];
                        var changedGirl = previousGirl != (int)girl;
                        if (changedGirl)
                        {
                            await session.ApplyRoleDefaultDescriptorAsync((int)girl);
                            previousGirl = (int)girl;
                        }
                        var slots = row["slots"].ToObject<int[]>().Select(value => value < 0 ? (uint?)null : (uint)value).ToArray();
                        if ((string)row["path"] == "committed")
                        {
                            var axis = LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl);
                            var resolutions = new System.Collections.Generic.List<LovePlusFashionResolution>();
                            foreach (var key in new[] { "body", "outer", "leg", "coat" })
                            {
                                var selector = (int)row[key];
                                if (selector < 0) continue;
                                Require(database.TryResolveCloth(axis, (uint)selector, 0, out var resolution), "Missing original fixture FSP record");
                                resolutions.Add(resolution);
                            }
                            await session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(girl, resolutions[0], null,
                                slots.Where(value => value.HasValue).Select(value => value.Value), new uint[3], 0, null, 0,
                                0, (int)row["coat"] < 0 ? 0u : 1u, (int)row["outer"] < 0 ? 0u : 1u, resolutions));
                        }
                        else
                            await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(girl, slots, Array.Empty<uint>()));
                        var expected = row["models"].ToObject<string[]>();
                        Require(session.NativeLightingModelOrder().SequenceEqual(expected),
                            "Original hand replacement model order differs: case=" + count +
                            "; actual=" + string.Join(",", session.NativeLightingModelOrder()) +
                            "; expected=" + string.Join(",", expected));
                        var actual = session.PublishedDrawOwners[0].Renderers.Select(renderer =>
                            renderer.sharedMaterial.GetTag("LovePlusSourceModel", false)).Distinct();
                        Require(new System.Collections.Generic.HashSet<string>(expected).SetEquals(actual),
                            "Original hand replacement left stale or missing visible models");
                        var currentBase = session.PublishedDrawOwners[0].Transform.gameObject;
                        if (!changedGirl && (string)row["path"] == "item")
                            Require(previousBase == currentBase, "Item-only hands replacement unnecessarily reloaded the baseline");
                        previousBase = currentBase;
                        session.Tick(.025f);
                        await Task.Yield();
                        count++;
                    }
                    Debug.Log("LOVEPLUS_NATIVE_HAND_REPLACEMENT_OK: cases=" + count);
                    result = 0;
                    return;
                }
                if (verifyMp3Transitions)
                {
                    var fixture = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText("build/native-draw-order/mp3-state.json"));
                    Require((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                        "Unverified MP3 assembly expectations");
                    controller.InitializeCharacter(1);
                    LovePlusCommittedFashionState pending = null;
                    controller.FashionCommitted += value => pending = value;
                    var count = 0;
                    foreach (var row in fixture["commands"])
                    {
                        pending = null;
                        var value = (uint)row["value"];
                        switch ((string)row["operation"])
                        {
                            case "cloth": controller.SetCloth(value, 0, 1); break;
                            case "equip": controller.SetMp3Equip(value, 1); break;
                            case "add": controller.AddItem(value, 1); break;
                            case "commit": controller.Commit(1); break;
                            default: throw new InvalidDataException("Unknown original sequence operation.");
                        }
                        if (pending == null) continue;
                        await session.ApplyFashionStateAsync(pending);
                        var components = (System.Collections.Generic.List<LovePlusLoadedDebugModel>)typeof(LovePlusExternalModelCommandSession)
                            .GetField("fashionComponents", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                        var registered = (System.Collections.IDictionary)typeof(LovePlusExternalModelCommandSession)
                            .GetField("itemComponents", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                        var items = components.Where(model => registered.Contains(model)).OrderBy(model => model.Container.transform.parent == root.transform ? 0 : 1).ToArray();
                        var actual = items.Select(model => model.Asset.Entry.id + "/" +
                            (model.Container.transform.parent == root.transform ? "skinned" : model.Container.transform.parent.name));
                        var expected = row["assembled_items"].Select(item => (string)item["model"] + "/" +
                            ((int)item["host"] < 0 ? "skinned" : "bone_" + (int)item["host"]));
                        Require(actual.SequenceEqual(expected), "MP3 published models differ from native assembly: " + row + "; actual=" + string.Join(",", actual));
                        Require(registered.Count == items.Length, "MP3 transition retained stale item ownership");
                        session.Tick(.025f);
                        await Task.Yield();
                        count++;
                    }
                    Debug.Log("LOVEPLUS_NATIVE_MP3_ASSEMBLY_OK: publications=" + count);
                    result = 0;
                    return;
                }
                if (verifyAttachmentIdentity || verifyItemOwners)
                {
                    var fixtures = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-draw-order/attachment-identities.json"));
                    Require((string)fixtures["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                        "Unverified attachment expectations");
                    var checks = 0;
                    LovePlusCommittedFashionState template = null;
                    controller.FashionCommitted += value => template = value;
                    foreach (var committedPath in new[] { false, true })
                    {
                        foreach (var row in fixtures[verifyItemOwners ? "owner_cases" : "cases"])
                        {
                            var girl = (uint)row["girl"];
                            var slots = row["slots"].ToObject<int[]>().Select(value => value < 0 ? (uint?)null : (uint)value).ToArray();
                            var components = (System.Collections.Generic.List<LovePlusLoadedDebugModel>)typeof(LovePlusExternalModelCommandSession)
                                .GetField("fashionComponents", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                            var registered = (System.Collections.IDictionary)typeof(LovePlusExternalModelCommandSession)
                                .GetField("itemComponents", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session);
                            string Identity(LovePlusLoadedDebugModel value) => value.Asset.Entry.id + "/" +
                                (value.Container.transform.parent == root.transform ? "skinned" : value.Container.transform.parent.name);
                            var previous = components.Where(value => registered.Contains(value))
                                .ToDictionary(Identity, value => value);
                            if (committedPath)
                            {
                                controller.InitializeCharacter(girl);
                                controller.ResetCharacter(girl);
                                controller.SetCloth((uint)row["body"], 0, girl);
                                controller.Commit(girl);
                                Require(template != null && template.StoryGirlAxis == girl, "Missing committed outfit fixture");
                                await session.ApplyFashionStateAsync(new LovePlusCommittedFashionState(girl,
                                    template.Resolution, template.HairResolution, slots.Where(value => value.HasValue).Select(value => value.Value),
                                    template.HairColor, template.SuntanMode, template.SuntanStrength, template.CoordinateContext,
                                    0, template.CoatEquip, template.OuterEquip, template.ClothResolutions));
                            }
                            else
                                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState(girl, slots, Array.Empty<uint>()));
                            var items = components.Where(value => registered.Contains(value))
                                .OrderBy(value => value.Container.transform.parent == root.transform ? 0 : 1).ToArray();
                            var actual = items.Select(Identity).ToArray();
                            var expectedRows = verifyItemOwners ? row["main"].Concat(row["attached"]) : row["expected"];
                            var expected = expectedRows.Select(value => (string)value["model"] + "/" +
                                ((int)value["host"] < 0 ? "skinned" : "bone_" + (int)value["host"])).ToArray();
                            Require(actual.SequenceEqual(expected), "Independent attachment identity differs from original: committed=" + committedPath + "; girl=" + girl +
                                "; actual=" + string.Join(",", actual) + "; expected=" + string.Join(",", expected));
                            if (!committedPath)
                                foreach (var item in items)
                                    if (previous.TryGetValue(Identity(item), out var retained))
                                        Require(ReferenceEquals(item, retained), "Unchanged attachment was unnecessarily reloaded");
                            session.Tick(.025f);
                            await Task.Yield();
                            foreach (var old in previous.Values.Where(value => !items.Contains(value)))
                                Require(old.Container == null, "Removed attachment survived completed publication");
                            Require(registered.Count == expected.Length, "Attachment bookkeeping retained a removed owner");
                            if (verifyItemOwners)
                            {
                                var main = row["main"].Select(value => (string)value["model"]).ToArray();
                                var order = session.NativeLightingModelOrder();
                                Require(order.Skip(order.Length - main.Length).SequenceEqual(main),
                                    "Native main-owner material history omitted or reordered item slots c..f");
                            }
                            var drawOwners = session.PublishedDrawOwners;
                            var expectedChildren = verifyItemOwners ? row["attached"] : row["expected"];
                            Require(drawOwners.Count == expectedChildren.Count() + 1,
                                "Published owner graph merged or lost independent attachments");
                            Require(drawOwners[0].Parent == -1 && drawOwners[0].Models.SequenceEqual(session.NativeLightingModelOrder()),
                                "Published main composite order differs from native assembly");
                            for (var child = 1; child < drawOwners.Count; child++)
                            {
                                var expectedChild = expectedChildren.ElementAt(child - 1);
                                Require(drawOwners[child].Parent == 0 && drawOwners[child].HostBoneSlot == (int)expectedChild["host"] &&
                                    drawOwners[child].Models.SequenceEqual(new[] { (string)expectedChild["model"] }),
                                    "Published attachment owner differs from original constructor/assembly");
                            }
                            var ownedRenderers = drawOwners.SelectMany(owner => owner.Renderers).ToArray();
                            Require(ownedRenderers.Length == ownedRenderers.Distinct().Count(), "Renderer belongs to multiple native owners");
                            var visibleRenderers = root.GetComponentsInChildren<Renderer>().Where(renderer => renderer.enabled).ToArray();
                            string RendererIdentity(Renderer renderer) => renderer.name + ":" + renderer.enabled + ":" +
                                renderer.gameObject.activeInHierarchy + ":" + string.Join(",", renderer.sharedMaterials.Select(material =>
                                    material == null ? "null" : material.GetTag("LovePlusSourceModel", false)));
                            Require(new System.Collections.Generic.HashSet<Renderer>(ownedRenderers).SetEquals(
                                visibleRenderers),
                                "Published owner graph omitted visible renderers or retained retired renderers; committed=" + committedPath +
                                "; girl=" + girl + "; missing=" + string.Join(";", visibleRenderers.Except(ownedRenderers).Select(RendererIdentity)) +
                                "; extra=" + string.Join(";", ownedRenderers.Except(visibleRenderers).Select(RendererIdentity)));
                            foreach (var owner in drawOwners)
                                Require(owner.Renderers.SelectMany(renderer => renderer.sharedMaterials)
                                    .All(material => owner.Models.Contains(material.GetTag("LovePlusSourceModel", false))),
                                    "Attachment materials leaked into a different native composite");
                            checks++;
                        }
                    }
                    Debug.Log((verifyItemOwners ? "LOVEPLUS_ITEM_OWNERS_OK" : "LOVEPLUS_ATTACHMENT_IDENTITY_OK") + ": cases=" + checks);
                    result = 0;
                    return;
                }
                if (verifyDrawSubmission)
                {
                    var ownerFixtures = verifyOwnerSubmission ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-draw-order/scene-queue.json")) : null;
                    var attachmentFixtures = verifyOwnerSubmission ? Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-draw-order/attachment-identities.json")) : null;
                    if (verifyOwnerSubmission)
                        foreach (var fixture in new[] { ownerFixtures, attachmentFixtures })
                            Require((string)fixture["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                                "Unverified original owner submission fixture");
                    for (var caseIndex = 0; caseIndex < (productionDrawSubmission ? 4 : 3); caseIndex++)
                    {
                        var girl = caseIndex % 3;
                        await session.ActivateAsync(girl);
                        await session.ApplyRoleDefaultDescriptorAsync(girl);
                        // Original direct-cloth fixture with a dependent FR
                        // sampler; default outfits alone do not exercise it.
                        if (caseIndex == 3) await session.ApplyClothAsync(745, 0);
                        if (verifyOwnerSubmission)
                        {
                            var row = attachmentFixtures["cases"].First(value => (int)value["girl"] == girl &&
                                value["expected"].Count() == 2 &&
                                value["expected"].Select(item => (string)item["model"]).Distinct().Count() == 1 &&
                                value["expected"].Select(item => (int)item["host"]).Distinct().Count() == 2);
                            await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState((uint)girl,
                                row["slots"].ToObject<int[]>().Select(value => value < 0 ? (uint?)null : (uint)value).ToArray(), Array.Empty<uint>()));
                            if (productionDrawSubmission)
                            {
                                VerifyAssembledSkinPalette(root, session, true);
                                LovePlusCompositeQueueProbe.VerifyProductionLifecycle(session);
                                LovePlusCharacterClipSmokeTest.VerifyPublication(root, session);
                                if (verifyDepthBoundaryOnly) continue;
                                foreach (var otherSide in new[] { false, true })
                                foreach (var reverse in new[] { false, true })
                                    await LovePlusCompositeQueueProbe.CapturePublishedSubmission(root, session,
                                        reverseTags: reverse, captureName: (caseIndex == 3 ? "-inherited" : "-owners") +
                                            "-girl" + girl + "-side" + (otherSide ? 1 : 0),
                                        productionOrder: true, cameraFromOtherSide: otherSide);
                                continue;
                            }
                            var fixtureIndex = 0;
                            foreach (var queueFixture in ownerFixtures["publication_cases"])
                            {
                                foreach (var reverse in new[] { false, true })
                                    await LovePlusCompositeQueueProbe.CapturePublishedSubmission(root, session,
                                        candidateDrawSubmission, reverseTags: reverse,
                                        captureName: "-owners-girl" + girl + "-pass" + fixtureIndex, ownerQueueFixture: queueFixture);
                                fixtureIndex++;
                            }
                            continue;
                        }
                        await LovePlusCompositeQueueProbe.CapturePublishedSubmission(root, session,
                            candidateDrawSubmission, captureName: "-girl" + girl);
                        await LovePlusCompositeQueueProbe.CapturePublishedSubmission(root, session,
                            candidateDrawSubmission, reverseTags: true, captureName: "-girl" + girl);
                    }
                    if (verifyDepthBoundaryOnly) Debug.Log("LOVEPLUS_NATIVE_DEPTH_BOUNDARY_MATRIX_OK cases=4; three girls plus inherited cloth; local FrameDebugger tracing is a separate test.");
                    result = 0;
                    return;
                }
                if (verifyDirectClothLighting)
                {
                    await session.ActivateAsync(0);
                    var fixtures = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-lighting/inheritance-fixtures.json"))["fixtures"];
                    void VerifyPublishedSources(string fixtureName)
                    {
                        var publishedModels = root.GetComponentsInChildren<Renderer>()
                            .Where(renderer => renderer.enabled).SelectMany(renderer => renderer.sharedMaterials)
                            .Where(material => material != null)
                            .Select(material => material.GetTag("LovePlusSourceModel", false))
                            .Where(value => !string.IsNullOrEmpty(value)).Distinct().ToArray();
                        var order = session.NativeLightingModelOrder();
                        Require(publishedModels.Length > 0, "Direct clothing regression published no materials");
                        Require(!publishedModels.Except(order).Any(),
                            "Direct clothing publication omitted active sources from material history: " + fixtureName +
                            "; omitted=" + string.Join(",", publishedModels.Except(order)) +
                            "; history=" + string.Join(",", order));
                        var fixture = fixtures.Single(value => (string)value["name"] == fixtureName);
                        var expected = fixture["models"].ToObject<string[]>();
                        Require(order.SequenceEqual(expected), "Direct publication differs from original ARM assembly: " +
                            fixtureName + "; actual=" + string.Join(",", order) + "; expected=" + string.Join(",", expected));
                        Require(!publishedModels.Except(expected).Any(), "Direct publication retained out-of-capacity baseline lower meshes");
                        foreach (var binding in fixture["bindings"])
                        {
                            var targets = root.GetComponentsInChildren<Renderer>()
                                .Where(renderer => renderer.enabled).SelectMany(renderer => renderer.sharedMaterials)
                                .Where(material => material != null &&
                                    material.GetTag("LovePlusSourceModel", false) == (string)binding["model"] &&
                                    material.GetTag("LovePlusSourceMaterial", false) == ((int)binding["slot"]).ToString())
                                .Distinct().ToArray();
                            Require(targets.Length > 0 && targets.All(material => material.GetFloat("_NativeLighting") == 1 &&
                                material.GetTag("LovePlusLightingInheritance", false).Length > 0),
                                "Direct preview did not configure its live inherited material: " + fixtureName);
                        }
                    }
                    foreach (var selector in new uint[] { 131, 78, 745, 131 })
                    {
                        await session.ApplyClothAsync(selector, 0);
                        VerifyPublishedSources("direct-cloth-" + selector);
                    }
                    foreach (var girl in new[] { 0, 1, 2 })
                    {
                        await session.ApplyRoleDefaultDescriptorAsync(girl);
                        VerifyPublishedSources("role-default-" + girl);
                    }
                    Debug.Log("LOVEPLUS_NATIVE_DIRECT_CLOTH_LIGHTING_OK: 4 real replacements and 3 role defaults match ARM assembly");
                    result = 0;
                    return;
                }
                if (verifyInheritedLighting)
                {
                    controller.InitializeCharacter(0);
                    LovePlusCommittedFashionState lightingState = null;
                    controller.FashionCommitted += value => lightingState = value;
                    var fixtures = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(
                        "build/native-lighting/inheritance-fixtures.json"))["fixtures"];
                    foreach (var body in new uint[] { 78, 131, 79, 78 })
                    {
                        // Reset the script descriptor, not the loaded session:
                        // selecting a body does not implicitly remove a coat.
                        controller.ResetCharacter(0);
                        controller.SetOuterEquip(1, 0);
                        controller.SetCloth(body, 0, 0);
                        if (body == 79) controller.SetCloth(144, 0, 0);
                        controller.SetCloth(745, 0, 0);
                        controller.Commit(0);
                        Require(lightingState != null, "No committed original lighting outfit");
                        await session.ApplyFashionStateAsync(lightingState);
                        var fixture = fixtures.Single(value => (string)value["name"] ==
                            $"original-outfit-body-{body}-leg-745-skip-False" + (body == 79 ? "-outer-144" : ""));
                        Require(session.NativeLightingModelOrder().SequenceEqual(fixture["models"].ToObject<string[]>()),
                            "Production composite order differs from executed native assembly: " + body +
                            "; actual=" + string.Join(",", session.NativeLightingModelOrder()) +
                            "; expected=" + string.Join(",", fixture["models"].ToObject<string[]>()));
                        foreach (var binding in fixture["bindings"])
                        {
                            var materials = root.GetComponentsInChildren<Renderer>()
                                .Where(renderer => renderer.enabled).SelectMany(renderer => renderer.sharedMaterials)
                                .Where(material => material != null && material.GetTag("LovePlusSourceModel", false) == (string)binding["model"] &&
                                    material.GetTag("LovePlusSourceMaterial", false) == ((int)binding["slot"]).ToString()).Distinct().ToArray();
                            Require(materials.Length > 0, "Inherited target missing from actual published outfit");
                            foreach (var material in materials)
                            {
                                Require(material.GetFloat("_NativeLighting") == 1 &&
                                    material.GetTag("LovePlusLightingInheritance", false).Length > 0,
                                    "Published outfit still uses unresolved/fallback fragment lighting");
                                var texture = material.GetTexture("_NativeLightingLut");
                                LovePlusNativeLighting.SetScenePreset(5);
                                Require(material.GetTexture("_NativeLightingLut") == texture,
                                    "Published inherited LUT changed with scene lighting");
                                LovePlusNativeLighting.SetScenePreset(0);
                            }
                        }
                    }
                    Debug.Log("LOVEPLUS_NATIVE_INHERITED_FASHION_PUBLICATION_OK: original order and live materials; 4 replacements including type-4 body plus outer");
                    result = 0;
                    return;
                }
                if (verifyScriptFirstPoseGate)
                {
                    controller.InitializeCharacter(0);
                    LovePlusCommittedFashionState komakiCommitted = null;
                    controller.FashionCommitted += value => komakiCommitted = value;
                    controller.SetCloth(0x1e7, 0, 0);
                    controller.Commit(0);
                    Require(komakiCommitted != null, "t116 obj 2 Manaka cloth 0x1e7 did not commit");
                    await VerifyEmbeddedFallbackDuringLoad(komakiCommitted);
                    await VerifyScriptOnBeforeMotionAndOffReentry(komakiCommitted, motionSelector: 0x10c);
                    Debug.Log("LOVEPLUS_SCRIPT_FIRST_POSE_GATE_OK: t116 obj 2 (0x1e7 + 0x10c) zero T-pose and zero post-off flash");
                    result = 0;
                    return;
                }
                controller.InitializeCharacter(1);
                LovePlusCommittedFashionState committed = null;
                controller.FashionCommitted += value => committed = value;
                var registry = LovePlusNativeCommands.CreateDefault(null, fashion: controller);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                const string commands = "fashionSetCloth(clothing_selector: 0xa1, girl_selector: 1)\n" +
                    "fashionSetMP3Equip(option_0: 2)\non(option_0: 1)";
                foreach (var call in LovePlusNativeCommandTextParser.ParseMany(commands))
                    registry.Execute((NativeCommandContext)Activator.CreateInstance(
                        typeof(NativeCommandContext), BindingFlags.Instance | BindingFlags.NonPublic,
                        null, new object[] { runtime, new ScenarioOperation
                    {
                        op = "call_native", function_id = call.FunctionId,
                        function = call.Function, argument_count = call.Arguments.Count
                    }, call.Arguments }, null));
                Require(committed != null && committed.Mp3Equip == 2,
                    "Exact native command replay did not commit MP3 equip 2");
                if (verifyReadiness)
                {
                    await VerifyEmbeddedFallbackDuringLoad(committed);
                    await VerifyScriptOnBeforeMotionAndOffReentry(committed);
                    await VerifyLoadingFrames(root, session, committed);
                    VerifyAssembledSkinPalette(root, session);
                    await VerifyLoadingFrames(root, session, committed, true);
                    session.ApplyFace(0, false);
                    session.ActivePresentation.GazeState.AdvanceBlink(1000);
                    session.SetVisible(false);
                    session.SetMouthOpenType(1);
                    session.ActivePresentation.GazeState.Mouth.Tick(25);
                    var retainedMouth = session.ActivePresentation.GazeState.Mouth;
                    var retainedMouthResource = retainedMouth.Selected;
                    var retainedMouthSource = retainedMouth.Source;
                    Require(retainedMouth.Active && retainedMouth.Selected != retainedMouth.ReturnResource,
                        "Mouth rebind regression requires a genuinely different open-mouth resource");
                    await session.ApplyFashionStateAsync(committed);
                    Require(ReferenceEquals(retainedMouth, session.ActivePresentation.GazeState.Mouth) &&
                        retainedMouth.Selected == retainedMouthResource && retainedMouth.Source == retainedMouthSource &&
                        retainedMouth.Elapsed >= 25,
                        "Appearance rebind restarted or replaced a retained mouth descriptor");
                    Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "off left a separately assembled fashion component visible");
                    var hiddenLoad = session.ApplyFashionStateAsync(committed);
                    session.PlayMotion(1, false);
                    session.ApplyFace(new LovePlusFaceCommand(9, false, new uint[] { 25, 0, 9 }));
                    Require(session.FaceCommands.PendingSelector == 9,
                        "A loading model sent its face command to the retained outgoing visual");
                    await hiddenLoad;
                    Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "A completed async load reversed off");
                    session.SetVisible(true);
                    Require(!string.IsNullOrEmpty(session.CurrentMotion) && session.ActivePresentation.CurrentFaceSelector == 9 &&
                        session.ActivePresentation.GazeState.FaceColor.Target == .25f,
                        "First published frame lost a pending motion or face");
                    session.ApplyFace(new LovePlusFaceCommand(9, true, new uint[] { 75, 9 }));
                    session.PlayMotion(2, true, new uint[] { 100, 50, 2 });
                    for (var frame = 0; session.HasQueuedMotion && frame < 500; frame++) session.Tick(.05f);
                    Require(!session.HasQueuedMotion && session.FaceCommands.PendingSelector == 9,
                        "External queued body did not prepare its face at schedule time");
                    session.ApplyFace(new LovePlusFaceCommand(1, true, new uint[] { 25, 1 }));
                    session.Tick(0);
                    Require(session.ActivePresentation.CurrentFaceSelector == 9 &&
                        session.ActivePresentation.GazeState.FaceColor.Target == .75f &&
                        session.FaceCommands.QueuedSelector == 1,
                        "A later next-face request replaced the external body's already prepared face");
                    session.SetVisible(false);
                    var baselineImports = 0;
                    void CountBaselineImports(string phase, double milliseconds)
                    {
                        if (phase.EndsWith("-baseline/identity-and-gltf-decode", StringComparison.Ordinal)) baselineImports++;
                    }
                    LovePlusModelLoadTiming.Sampled += CountBaselineImports;
                    var pendingFirst = session.ApplyFashionStateAsync(committed);
                    var pendingSecond = session.ApplyFashionStateAsync(committed);
                    try { await Task.WhenAll(pendingFirst, pendingSecond); }
                    finally { LovePlusModelLoadTiming.Sampled -= CountBaselineImports; }
                    Require(baselineImports == 1,
                        "Same-frame complete appearance snapshots imported a superseded baseline: " + baselineImports);
                    await Task.Yield(); // Let Unity destroy the never-activated intermediate owner.
                    session.ActivePresentation.GazeState.AdvanceBlink(25);
                    session.SetVisible(true);
                    var cancelled = session.ApplyFashionStateAsync(committed);
                    session.ApplyFace(new LovePlusFaceCommand(9, false, new uint[] { 75, 1000, 9 }));
                    session.ApplyFace(new LovePlusFaceCommand(1, true, new uint[] { 25, 1 }));
                    session.Deactivate();
                    await cancelled;
                    await Task.Yield();
                    Require(!session.HasLoadedExternalModel &&
                        !root.GetComponentsInChildren<Renderer>(true).Any(), "Cancelled load leaked a model");
                    Require(!session.FaceCommands.Current.HasValue && !session.FaceCommands.PendingSelector.HasValue &&
                        !session.FaceCommands.QueuedSelector.HasValue && session.FaceCommands.DelayRemainingMilliseconds == 0,
                        "Cancelled load leaked pending face state into a new character owner");
                    await session.ApplyFashionStateAsync(committed);
                    session.PlayMotion(1, false, new uint[] { 0, 1 });
                    session.ApplyFace(new LovePlusFaceCommand(9, false, new uint[] { 25, 0, 9 }));
                    Require(session.MotionOwner == null && session.FaceCommands.PendingSelector == 9,
                        "First zero-delay command did not retain its pre-update state");
                    await session.ApplyFashionStateAsync(committed);
                    Require(session.MotionOwner != null && session.ActivePresentation.CurrentFaceSelector == 9 &&
                        session.ActivePresentation.GazeState.FaceColor.Target == .25f && session.HasMotionReached(0),
                        "Replacement before the first owner update lost the scheduled motion or face");
                    Debug.Log("LOVEPLUS_NATIVE_FASHION_READINESS_OK");
                    return;
                }
                await session.ApplyFashionStateAsync(committed);
                var output = Path.Combine(Application.dataPath, "../build/fashion-native-parity");
                Directory.CreateDirectory(output);
                var snapshot = new
                {
                    commands,
                    committed.StoryGirlAxis,
                    committed.Mp3Equip,
                    committed.ActiveItems,
                    cloth = committed.ClothResolutions.Select(value => new
                    {
                        value.Selector, value.Variant,
                        value.Resource.resource_id, value.Resource.descriptor_name,
                        value.Resource.model_components
                    }).ToArray(),
                    components = session.ActiveFashionComponentIds,
                    textures = session.AppliedFashionTexturePaths,
                    session.Status
                };
                File.WriteAllText(Path.Combine(output, "unity-replay.json"),
                    JsonConvert.SerializeObject(snapshot, Formatting.Indented));
                Debug.Log("LOVEPLUS_NATIVE_FASHION_REPLAY: " + JsonConvert.SerializeObject(snapshot));
                Require(session.HasLoadedExternalModel, "External model did not load");
                Require(session.AppliedFashionTexturePaths.Contains("Package_01512/r_face_02.png") &&
                        session.AppliedFashionTexturePaths.Contains("Package_01512/r_face_col.png"),
                    "Native fixed-face tex_change failed to replace the mask and detail channels");
                VerifyReplacementMips(root, session.AppliedFashionTexturePaths);
                VerifyPhysics(root);
                if (verifySkinSeam) VerifySkinSeam(root, committed);
                var preview = session.ActivePresentation;
                Require(string.IsNullOrEmpty(preview.CurrentBodyClipName) &&
                        string.IsNullOrEmpty(preview.CurrentSkirtClip),
                    "Fashion-only commands started an unsolicited preview motion: " + preview.CurrentBodyClipName);
                foreach (var source in committed.Resolution.Resource.model_components)
                {
                    var expected = Path.GetFileName(Path.GetDirectoryName(source)) + "/" +
                        Path.GetFileNameWithoutExtension(source);
                    Require(session.ActiveFashionComponentIds.Contains(expected),
                        "Native MDL resource was replaced by an unrelated portable model: " + expected);
                }
                await VerifyAutomaticClothingOverlay(session, database);
                await VerifyIndependentHand(session, database);
                Debug.Log("LOVEPLUS_NATIVE_FASHION_REPLAY_OK");
                result = 0;
            }
            catch (Exception exception)
            {
                result = 1;
                Debug.LogError("LOVEPLUS_NATIVE_FASHION_REPLAY_FAILED: " + exception);
            }
            finally
            {
                LovePlusModelLoadTiming.Sampled -= VerifyPreparedPublication;
                session.Dispose();
                UnityEngine.Object.Destroy(root);
                EditorApplication.isPlaying = false;
            }
        }

        private static async Task VerifyEmbeddedFallbackDuringLoad(LovePlusCommittedFashionState state)
        {
            // The real bootstrap already owns an embedded avatar when on turns
            // its parent on. An empty avatar misses the baseline flash entirely.
            const string resource = "LovePlusDemo/Characters/manaka_presentation_animated";
            var root = new GameObject("Initial visibility with real embedded fallback");
            root.SetActive(false);
            var presentation = root.AddComponent<LovePlusCharacterPresentationController>();
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            avatar.Initialize(presentation, null);
            Require(avatar.LoadBaseVisual(LovePlus.Content.LovePlusResources.Load<GameObject>(resource), resource,
                LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resource)), "Embedded fallback fixture failed to load");
            using var session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            Task loading = null;
            try
            {
                loading = session.ApplyFashionStateAsync(state);
                session.PlayMotion(1, false, new uint[] { 200, 0, 1 });
                root.SetActive(true);
                Require(!avatar.ActiveVisual.activeInHierarchy,
                    "Embedded baseline is visible after appearance request while the real outfit is loading");
                Require(avatar.LoadBaseVisual(LovePlus.Content.LovePlusResources.Load<GameObject>(resource), resource,
                    LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resource)) && !avatar.ActiveVisual.activeInHierarchy,
                    "Rebuilding the embedded avatar lost external presentation's hidden state");
                await loading;
                Require(!avatar.ActiveVisual.activeInHierarchy,
                    "Publishing the complete outfit restored the embedded baseline");
                Require(session.IsMotionStartPending && session.MotionOwner == null,
                    "Delayed first-motion fixture did not retain its startup deadline");
                Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Completed outfit displayed the bind pose before the requested first motion started");
                session.SetVisible(true);
                Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "on bypassed the pending first-motion visibility gate");
                session.Tick(.1f);
                Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "First-motion delay exposed the bind pose");
                session.Tick(.1f);
                Require(session.MotionOwner != null &&
                    root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Sampling the requested first motion did not publish the complete outfit");
                // Observe publication immediately, without repairing it by a
                // test-side Publish or waiting for a subsequent LateUpdate.
                LovePlusPresentationCombinationValidation.VerifyPublishedPalettes(session);
            }
            finally
            {
                session.Deactivate();
                if (loading != null) await loading;
                UnityEngine.Object.Destroy(root);
            }
        }

        private static async Task VerifyScriptOnBeforeMotionAndOffReentry(
            LovePlusCommittedFashionState state,
            uint motionSelector = 1)
        {
            const string resource = "LovePlusDemo/Characters/manaka_presentation_animated";
            var root = new GameObject("Script on before motion and off re-entry visibility gate");
            root.SetActive(false);
            var presentation = root.AddComponent<LovePlusCharacterPresentationController>();
            var avatar = root.AddComponent<LovePlusCharacterAvatarController>();
            avatar.Initialize(presentation, null);
            Require(avatar.LoadBaseVisual(LovePlus.Content.LovePlusResources.Load<GameObject>(resource), resource,
                LovePlus.Content.LovePlusResources.LoadAll<AnimationClip>(resource)), "Embedded fallback fixture failed to load");
            using var session = new LovePlusExternalModelCommandSession(root.transform, avatar);
            Task loading = null;
            try
            {
                // 1. Native `33 on` waits for appearance load BEFORE `50 motion` executes (e.g. t116 obj 2).
                //    Completing the load while delayedMotion == null must keep the model hidden, not flash T-pose.
                loading = session.ApplyFashionStateAsync(state);
                session.BeginScriptFirstMotionGate();
                root.SetActive(true);
                session.SetVisible(true);
                while (!loading.IsCompleted)
                {
                    Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "Script on exposed renderers while loading");
                    await Task.Yield();
                }
                await loading;
                Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Script on exposed bind/T-pose before the following motion command arrived");
                session.SetVisible(true);
                Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Post-load SetVisible(true) bypassed script first-motion visibility gate");

                session.PlayMotion(motionSelector, false, new uint[] { 0, motionSelector });
                session.Tick(1f / 60f);
                Require(session.MotionOwner != null && session.HasVisiblePublishedAppearance &&
                    root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Following motion did not publish the gated script actor");
                LovePlusPresentationCombinationValidation.VerifyPublishedPalettes(session);

                // 2. Native `34 off` retires the previous pose/motion (0x1fc468 -> 0x1fdd30) so a subsequent
                //    `33 on` -> `50 motion(enter)` cannot flash the retired standing pose before entering.
                session.RetireScriptActor();
                Require(session.MotionOwner == null && !session.HasVisiblePublishedAppearance &&
                    !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "RetireScriptActor left the retired motion or renderers visible");

                // 2a. Cached/same-outfit `33 on` before `50 motion` must remain hidden.
                session.BeginScriptFirstMotionGate();
                session.SetVisible(true);
                Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Cached post-off script on flashed the retired pose before motion");

                // 2b. Async reload on `33 on` before `50 motion` must also remain hidden.
                loading = session.ApplyFashionStateAsync(state);
                while (!loading.IsCompleted)
                {
                    Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "Reloaded post-off script on flashed renderers while loading");
                    await Task.Yield();
                }
                await loading;
                session.SetVisible(true);
                Require(!session.HasVisiblePublishedAppearance && !root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Reloaded post-off script on flashed before the new motion started");

                // 2c. Re-playing the same motion selector after `34 off` must restart cleanly and publish.
                session.PlayMotion(motionSelector, false, new uint[] { 0, motionSelector });
                session.Tick(1f / 60f);
                Require(session.MotionOwner != null && session.HasVisiblePublishedAppearance &&
                    root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                    "Post-off motion did not restart and publish cleanly");
                LovePlusPresentationCombinationValidation.VerifyPublishedPalettes(session);
            }
            finally
            {
                session.Deactivate();
                if (loading != null) await loading;
                UnityEngine.Object.Destroy(root);
            }
        }

        private static async Task VerifyLoadingFrames(GameObject root,
            LovePlusExternalModelCommandSession session, LovePlusCommittedFashionState state, bool warm = false)
        {
            var previousRenderers = root.GetComponentsInChildren<Renderer>().Where(value => value.enabled).ToArray();
            var oldSet = new System.Collections.Generic.HashSet<Renderer>(previousRenderers);
            var previousSkin = previousRenderers.OfType<SkinnedMeshRenderer>().ToDictionary(value => value, value => value.bones);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var operation = session.ApplyFashionStateAsync(state);
            var prematureFrames = 0;
            var first = string.Empty;
            var longestFrame = 0d;
            var previous = 0d;
            while (!operation.IsCompleted)
            {
                await Task.Yield();
                var now = clock.Elapsed.TotalMilliseconds;
                longestFrame = Math.Max(longestFrame, now - previous);
                previous = now;
                if (!operation.IsCompleted)
                {
                    var visible = root.GetComponentsInChildren<Renderer>()
                        .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy && !oldSet.Contains(renderer)).ToArray();
                    if (warm) Require(previousRenderers.All(value => value != null && value.gameObject.activeInHierarchy),
                        "Previous complete character disappeared before replacement was ready");
                    if (warm) Require(previousSkin.All(pair => pair.Key.bones.SequenceEqual(pair.Value)),
                        "Loading replacement reverted the published character's final skin matrices");
                    if (visible.Length > 0)
                    {
                        prematureFrames++;
                        if (first.Length == 0) first = string.Join(",", visible.Select(value => value.name).Take(5));
                    }
                }
            }
            await operation;
            Debug.Log($"LOVEPLUS_FASHION_LOADING_FRAMES: warm={warm}, totalMs={clock.Elapsed.TotalMilliseconds:F1}, " +
                $"maxYieldMs={longestFrame:F1}, prematureFrames={prematureFrames}, first={first}");
            Require(root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                "Completed fashion never became visible");
            Require(prematureFrames == 0, "Unready character rendered during native fashion command: " + first);
        }

        private static async Task VerifyFaceResources(LovePlusExternalModelCommandSession session)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var checks = 0;
            var clipsChecked = 0;
            foreach (var girl in verifyMouthReference ? new[] { 2, 0, 1 } : new[] { 0, 1, 2 })
            {
                session.Deactivate(); // Initial-owner check must not inherit the preceding colour replay's queued eyelid transition.
                await session.ActivateAsync(girl);
                var loaded = (LovePlusLoadedPerformanceModel)typeof(LovePlusExternalModelCommandSession)
                    .GetField("loaded", flags).GetValue(session);
                var animations = (LovePlusAnimationPackLibrary)typeof(LovePlusExternalModelCommandSession)
                    .GetField("animationLibrary", flags).GetValue(session);
                var performance = (LovePlusPerformanceLibrary)typeof(LovePlusExternalModelCommandSession)
                    .GetField("performanceLibrary", flags).GetValue(session);
                if (verifyMouthReference)
                {
                    Require(loaded.ActiveControllerBones != null, "Mouth reference test needs the published slot-zero controller.");
                    VerifyMouthMidpoints(loaded, performance);
                    continue;
                }
                if (verifyBlinkParity)
                {
                    VerifyEyeMidpoints(loaded, performance);
                    VerifyBlinkHighlight(loaded, girl);
                    continue;
                }
                var expectedEyeMode = LovePlusNativeGazeSolver.FacePair(loaded.Presentation.CurrentFaceSelector);
                Require(loaded.Presentation.GazeState.EyeMode == expectedEyeMode &&
                    loaded.Presentation.GazeState.Blink.ActiveFace == loaded.Presentation.CurrentFaceSelector,
                    $"Published face lost its gaze/blink owner: girl={girl}, face={loaded.Presentation.CurrentFaceSelector}, " +
                    $"mode={loaded.Presentation.GazeState.EyeMode}, expected={expectedEyeMode}, " +
                    $"activeFace={loaded.Presentation.GazeState.Blink.ActiveFace}");
                loaded.RestoreReferencePose();
                VerifyNativeVertexBindings(loaded.Container);
                using (var stream = File.OpenRead(loaded.Asset.ModelFile.FullPath))
                {
                    var full = LovePlusModelIdentity.ReadDocument(stream, false);
                    var metadata = loaded.Container.GetComponent<LovePlusModelIdentity>().Document;
                    Require(metadata.Properties().All(property => property.Name == "nodes" || property.Name == "extras") &&
                        Newtonsoft.Json.Linq.JToken.DeepEquals(metadata["nodes"], full["nodes"]) &&
                        Newtonsoft.Json.Linq.JToken.DeepEquals(metadata["extras"], full["extras"]),
                        "Runtime identity metadata changed original BONE/source fields or retained duplicate animation tables");
                }
                // Real owner -> assembled material, not only an extracted table.
                VerifyBrowMidpoint(loaded, performance);
                VerifyEyeMidpoints(loaded, performance);
                VerifyBlinkHighlight(loaded, girl);
                VerifyMouthMidpoints(loaded, performance);
                foreach (var faceSelector in new uint[] { 1, 9, 1 })
                {
                    session.ApplyFace(faceSelector, false);
                    if (faceSelector == 9)
                        Require(loaded.Presentation.GazeState.FaceColor.Duration == 100f,
                            "Immediate script face must use the original 0x1fc714 100 ms blend, not the delayed-owner 500 ms blend.");
                    await Task.Delay(700); // Exercise the actual LateUpdate clock, not a manual state advance.
                    foreach (var material in loaded.Container.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct())
                    {
                        var sources = material.GetVectorArray("_NativeTevRgbSources");
                        if (!sources.Any(source => source.w == 2)) continue;
                        var color = material.GetVectorArray("_NativeTevConstants")[2];
                        var expectedAlpha = faceSelector == 9 ? 127f / 255 : 25f / 255;
                        Require(Math.Abs(color.w - expectedAlpha) < .00001f,
                            $"Native face constant 2 was not published: girl={girl}, material={material.name}, alpha={color.w}");
                    }
                }
                Debug.Log($"LOVEPLUS_ASSEMBLED_FACE_COLOR_OK: girl={girl}, face 1 -> 9 -> 1");
                var commandHost = new GameObject("Assembled face VM regression");
                try
                {
                    var sink = commandHost.AddComponent<UnityScenarioPresentationSink>();
                    sink.FaceCommandRequested += session.ApplyFace;
                    sink.FaceColorUnlockRequested += session.UnlockFaceColor;
                    sink.MotionCommandRequested += session.PlayMotion;
                    sink.MotionQueueRequested += session.EnqueueMotion;
                    var registry = LovePlusNativeCommands.CreateDefault(sink);
                    var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                    var faceColor = loaded.Presentation.GazeState.FaceColor;
                    var faceMaterials = loaded.Container.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct()
                        .Where(material => material.GetVectorArray("_NativeTevRgbSources").Any(source => source.w == 2)).ToArray();
                    Require(faceMaterials.Length > 0, "Assembled face has no constant-2 target");
                    var skinColors = faceMaterials.Select(material => material.GetVectorArray("_NativeTevConstants")[0]).ToArray();
                    foreach (var palette in Enumerable.Range(0, 7))
                    {
                        faceColor.ColorMode = palette;
                        faceColor.LockStrength(.75f, 100f);
                        LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 1);
                        Require(faceColor.Locked && faceColor.Target == .75f,
                            "Regular face command overwrote the locked native strength");
                        await Task.Delay(160);
                        for (var i = 0; i < faceMaterials.Length; i++)
                        {
                            var constants = faceMaterials[i].GetVectorArray("_NativeTevConstants");
                            Require(constants[2] == faceColor.Constant && constants[0] == skinColors[i],
                                $"Locked palette did not reach actual material or changed skin constant 0: girl={girl}, palette={palette}");
                        }
                        var elapsed = faceColor.Elapsed;
                        LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1162);
                        Require(!faceColor.Locked && faceColor.Elapsed == elapsed && faceColor.Target == .75f,
                            "Actual VM unlock changed the in-progress face-color clock");
                    }
                    faceColor.ColorMode = 0;
                    Debug.Log($"LOVEPLUS_ASSEMBLED_FACE_LOCK_OK: girl={girl}, 7 palettes, lock -> setFace -> VM unlock, preserved skin");
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 25, 0, 9);
                    Require(loaded.Presentation.GazeState.FaceColor.Target == .25f &&
                        loaded.Presentation.GazeState.FaceColor.Duration == 100f,
                        $"Immediate face optional strength was lost: girl={girl}");
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 1);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 75, 200, 9);
                    Require(loaded.Presentation.CurrentFaceSelector == 1, "Delayed face appeared before its deadline");
                    session.Tick(.19f);
                    Require(loaded.Presentation.CurrentFaceSelector == 1, "Face delay used the animation blend clock");
                    session.Tick(.02f);
                    Require(loaded.Presentation.CurrentFaceSelector == 9 &&
                        loaded.Presentation.GazeState.FaceColor.Target == .75f &&
                        loaded.Presentation.GazeState.FaceColor.Duration == 500f,
                        "Delayed face lost its strength or native 500 ms blend");
                    await Task.Delay(700);
                    foreach (var material in loaded.Container.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct())
                    {
                        if (!material.GetVectorArray("_NativeTevRgbSources").Any(source => source.w == 2)) continue;
                        Require(Math.Abs(material.GetVectorArray("_NativeTevConstants")[2].w - 191f / 255) < .00001f,
                            "Non-default native face strength did not reach the rendered material");
                    }
                    Debug.Log($"LOVEPLUS_ASSEMBLED_FACE_COMMAND_OK: girl={girl}, VM strength=25/75, delay=200, blends=100/500");
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 50, 0, 1);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 25, 0, 9);
                    Require(session.FaceCommands.PendingSelector == 9 &&
                        loaded.Presentation.GazeState.FaceColor.Target == .75f,
                        "External zero-delay motion bypassed the same-batch pending face");
                    session.Tick(0);
                    Require(loaded.Presentation.GazeState.FaceColor.Target == .25f &&
                        loaded.Presentation.GazeState.FaceColor.Duration == 500f,
                        "External zero-delay body/face lost its native update boundary");
                    session.Tick(0); // Native clears +d0 on the following non-body-start update.
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 50, 0, 1);
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 53, 75, 0, 9);
                    Require(!session.FaceCommands.PendingSelector.HasValue &&
                        loaded.Presentation.GazeState.FaceColor.Target == .75f &&
                        loaded.Presentation.GazeState.FaceColor.Duration == 100f,
                        "External same-resource motion incorrectly deferred the following face");
                    Debug.Log($"LOVEPLUS_ASSEMBLED_FACE_BATCH_OK: girl={girl}, zero-delay and same-resource branches");
                }
                finally { UnityEngine.Object.Destroy(commandHost); }
                // Colour replay sampled facial poses. Reset before constructing
                // the independent raw-MOT reference (unkeyed channels use bind).
                loaded.RestoreReferencePose();
                var bones = loaded.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms();
                var pose = bones.ToDictionary(pair => pair.Key, pair =>
                    (pair.Value.localPosition, pair.Value.localRotation, pair.Value.localScale));
                var referenceRoot = new GameObject("Raw facial MOT reference");
                referenceRoot.SetActive(false);
                var reference = bones.ToDictionary(pair => pair.Key, pair =>
                {
                    var transform = new GameObject(pair.Value.name).transform;
                    transform.SetParent(referenceRoot.transform, false);
                    return transform;
                });
                try
                {
                    var character = loaded.Asset.Character.id;
                    var names = performance.Presentation.face_presets.SelectMany(preset =>
                    {
                        var face = preset.assets_by_character[character];
                        return new[] { face.brow }.Concat(face.eye_pose_pair).Concat(face.mouth_open_type_0_to_5);
                    }).Distinct().ToArray();
                    foreach (var name in names)
                    {
                        var clip = loaded.AnimationClips.Single(value => value.name == name);
                        var entry = animations.Entries.Single(value => value.name == name && value.format == "MOT");
                        foreach (var pair in pose)
                        {
                            foreach (var bone in new[] { bones[pair.Key], reference[pair.Key] })
                            {
                                bone.localPosition = pair.Value.localPosition;
                                bone.localRotation = pair.Value.localRotation;
                                bone.localScale = pair.Value.localScale;
                            }
                        }
                        clip.SampleAnimation(loaded.Container.GetComponentInChildren<Animation>(true).gameObject, 0);
                        using (var player = LovePlusAnimationRuntimePlayer.Create(entry, animations.ReadEntryBytes(entry)))
                        {
                            player.Bind(reference);
                            player.SamplePose(0, (bone, position, rotation, scale) =>
                            {
                                var id = reference.Single(pair => pair.Value == bone).Key;
                                var actual = bones[id];
                                Require(Vector3.Distance(actual.localPosition, position) < .00005f &&
                                    Quaternion.Angle(actual.localRotation, rotation) < .05f &&
                                    Vector3.Distance(actual.localScale, scale) < .0001f,
                                    $"Facial GLB differs from raw MOT: girl={girl}, clip={name}, bone={id}, " +
                                    $"position={Vector3.Distance(actual.localPosition, position)}, " +
                                    $"rotation={Quaternion.Angle(actual.localRotation, rotation)}, " +
                                    $"scale={Vector3.Distance(actual.localScale, scale)}");
                                checks++;
                            });
                        }
                        clipsChecked++;
                    }
                }
                finally { UnityEngine.Object.Destroy(referenceRoot); }
            }
            if (!verifyMouthReference && !verifyBlinkParity)
                Debug.Log($"LOVEPLUS_NATIVE_FACIAL_RESOURCE_PARITY_OK: clips={clipsChecked}, bones={checks}");
            if (verifyBlinkParity)
                Debug.Log("LOVEPLUS_NATIVE_BLINK_PARITY_OK: girls=3, eye midpoint Slerp + Constant 4 highlight + HeadManm preservation");
        }

        private static void VerifyBrowMidpoint(LovePlusLoadedPerformanceModel loaded, LovePlusPerformanceLibrary performance)
        {
            var presentation = loaded.Presentation;
            presentation.RequestFace(0, false);
            presentation.GazeState.AdvanceBlink(1000);
            presentation.SamplePresentationPose();
            var bones = loaded.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms().Values.ToArray();
            var before = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();
            var preset = performance.Presentation.face_presets.Single(face => face.selector == 15);
            var clipName = preset.assets_by_character[loaded.Asset.Character.id].brow;
            if (!loaded.TrySampleFacialPose(clipName))
                loaded.AnimationClips.Single(clip => clip.name == clipName).SampleAnimation(
                    loaded.Container.GetComponentInChildren<Animation>(true).gameObject, 0);
            var target = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();
            var changed = Enumerable.Range(0, bones.Length).Where(index =>
                Vector3.Distance(before[index].localPosition, target[index].localPosition) > .0001f ||
                Quaternion.Angle(before[index].localRotation, target[index].localRotation) > .1f).ToArray();
            Require(changed.Length > 0, "Brow midpoint test has no distinct original poses");
            for (var index = 0; index < bones.Length; index++)
            {
                bones[index].localPosition = before[index].localPosition;
                bones[index].localRotation = before[index].localRotation;
                bones[index].localScale = before[index].localScale;
            }
            presentation.RequestFace(15, false);
            presentation.GazeState.AdvanceBlink(50);
            presentation.SamplePresentationPose();
            foreach (var index in changed)
            {
                var expected = LovePlusNativePoseBlend.Rotation(before[index].localRotation, target[index].localRotation, .5f);
                Require(Quaternion.Angle(bones[index].localRotation, expected) < .08f &&
                    Vector3.Distance(bones[index].localPosition,
                        Vector3.LerpUnclamped(before[index].localPosition, target[index].localPosition, .5f)) < .0001f,
                    "Brow midpoint skipped original dual-input interpolation: " + bones[index].name);
            }
            Debug.Log("LOVEPLUS_ASSEMBLED_BROW_MIDPOINT_OK: " + loaded.Asset.Character.id);
        }

        private static void VerifyEyeMidpoints(LovePlusLoadedPerformanceModel loaded, LovePlusPerformanceLibrary performance)
        {
            var presentation = loaded.Presentation;
            var bones = loaded.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms().Values.ToArray();
            var animationRoot = loaded.Container.GetComponentInChildren<Animation>(true).gameObject;
            var preset = performance.Presentation.face_presets.Single(face => face.selector == 0);
            var pair = preset.assets_by_character[loaded.Asset.Character.id].eye_pose_pair;
            var primaryClip = loaded.AnimationClips.Single(clip => clip.name == pair[0]);
            var secondaryClip = loaded.AnimationClips.Single(clip => clip.name == pair[1]);
            var ownedBones = AnimationUtility.GetCurveBindings(primaryClip)
                .Concat(AnimationUtility.GetCurveBindings(secondaryClip))
                .Select(binding => binding.path.Split('/').Last()).ToHashSet();

            // Capture open (primary) and closed (secondary) reference poses on controller bind pose.
            loaded.RestoreReferencePose();
            if (!loaded.TrySampleFacialPose(pair[0])) primaryClip.SampleAnimation(animationRoot, 0f);
            var openPose = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();

            loaded.RestoreReferencePose();
            if (!loaded.TrySampleFacialPose(pair[1])) secondaryClip.SampleAnimation(animationRoot, 0f);
            var closedPose = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();

            var rotated = Enumerable.Range(0, bones.Length).Where(index => ownedBones.Contains(bones[index].name) &&
                QuaternionComponentDistance(openPose[index].localRotation, closedPose[index].localRotation) > .01f).ToArray();
            Require(rotated.Length >= 8, $"Eye midpoint test expected rotating eyelid bones, found {rotated.Length} for {loaded.Asset.Character.id}");

            var originalGaze = presentation.GazeState;
            var checkedCount = 0;
            try
            {
                foreach (var weight in new[] { .25f, .5f, .75f })
                {
                    var gaze = new LovePlusNativeGazeState();
                    gaze.SetFace(0);
                    gaze.Blink.Requested = true;
                    gaze.AdvanceBlink(0f); // Phase 0 -> Phase 1 (weight = 0)
                    gaze.AdvanceBlink(gaze.Blink.Period * weight);
                    Require(Math.Abs(gaze.Blink.Weight - weight) < .0001f,
                        $"Unexpected blink weight {gaze.Blink.Weight} for target {weight}");
                    presentation.UseGazeState(gaze);
                    presentation.SamplePresentationPose();
                    foreach (var index in rotated)
                    {
                        var expectedRotation = LovePlusNativePoseBlend.Rotation(openPose[index].localRotation, closedPose[index].localRotation, weight);
                        var expectedPosition = Vector3.LerpUnclamped(openPose[index].localPosition, closedPose[index].localPosition, weight);
                        Require(QuaternionComponentDistance(bones[index].localRotation, expectedRotation) < .0002f &&
                            Vector3.Distance(bones[index].localPosition, expectedPosition) < .0002f,
                            $"Eyelid midpoint snapped instead of blending: girl={loaded.Asset.Character.id}, weight={weight}, bone={bones[index].name}, " +
                            $"actualRot={bones[index].localRotation:F6}, expectedRot={expectedRotation:F6}, closedRot={closedPose[index].localRotation:F6}");
                        checkedCount++;
                    }
                }
            }
            finally
            {
                presentation.UseGazeState(originalGaze);
            }
            Debug.Log($"LOVEPLUS_ASSEMBLED_EYE_MIDPOINT_OK: {loaded.Asset.Character.id}, rotatingBones={rotated.Length}, checks={checkedCount}");
        }

        private static void VerifyBlinkHighlight(LovePlusLoadedPerformanceModel loaded, int girl)
        {
            var eyeMaterials = loaded.Container.GetComponentsInChildren<Renderer>(true)
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null && material.HasProperty("_NativeTevRgbSources") &&
                    material.GetVectorArray("_NativeTevRgbSources").Any(source => (int)source.w == 4))
                .Distinct().ToArray();
            Require(eyeMaterials.Length == 1, $"Expected one eye material using TEV Constant 4 for girl={girl}, found {eyeMaterials.Length}");
            var eyeMaterial = eyeMaterials[0];
            var gaze = loaded.Presentation.GazeState;

            void CheckConstant4(Vector4 expected, string label)
            {
                var actual = eyeMaterial.GetVectorArray("_NativeTevConstants")[4];
                Require(Vector4.Distance(actual, expected) < .0001f,
                    $"Eye highlight Constant 4 mismatch ({label}): girl={girl}, actual={actual:F5}, expected={expected:F5}");
            }

            if (girl == 1)
            {
                // Native 0x223de0 skips Rinko (girl 1), leaving static SMAT Constant 4 [255,0,0,255].
                gaze.SetFace(0);
                gaze.Blink.Requested = true;
                gaze.AdvanceBlink(0f);
                gaze.AdvanceBlink(60f); // weight = 0.75
                CheckConstant4(new Vector4(1f, 0f, 0f, 1f), "rinko-unchanged");
                Debug.Log("LOVEPLUS_ASSEMBLED_BLINK_HIGHLIGHT_OK: girl=1 (native skip)");
                return;
            }

            var expected0 = LovePlusNativeBlinkState.HighlightConstant(0);
            var expected1 = LovePlusNativeBlinkState.HighlightConstant(1);
            var expected2 = LovePlusNativeBlinkState.HighlightConstant(2);

            // Pair 0 (open): weight 0 -> state 0, 0.25 -> state 1, 0.75 -> state 2.
            gaze.SetFace(0);
            gaze.AdvanceBlink(0f);
            CheckConstant4(expected0, "pair0-open");
            gaze.Blink.Requested = true;
            gaze.AdvanceBlink(0f); // phase 0 -> 1 (weight 0)
            gaze.AdvanceBlink(20f); // weight 0.25
            CheckConstant4(expected1, "pair0-half");
            gaze.AdvanceBlink(40f); // weight 0.75
            CheckConstant4(expected2, "pair0-closed");
            gaze.AdvanceBlink(20f); // phase 1 -> 2 (weight 1)
            CheckConstant4(expected2, "pair0-closed-peak");
            gaze.AdvanceBlink(80f); // phase 2 -> 0 (weight 0)
            CheckConstant4(expected0, "pair0-reopened");

            // Pair 2 (face 3, half-lidded): Pending keeps previous Constant 4 until closed handoff,
            // then weight 1 -> state 2, and reopened weight 0 -> state 1.
            gaze.SetFace(3);
            gaze.AdvanceBlink(0f); // pending -> starts blink (phase 0 -> 1), keeps state 0
            CheckConstant4(expected0, "pair2-pending-hold");
            gaze.AdvanceBlink(80f); // phase 1 -> 2, clears Pending, weight 1 -> state 2
            CheckConstant4(expected2, "pair2-switch-closed");
            gaze.AdvanceBlink(80f); // phase 2 -> 0, weight 0 -> state 1
            CheckConstant4(expected1, "pair2-open");

            // Pair 7 (face 34): always state 0 even at closed peak (weight 1).
            gaze.SetFace(34);
            gaze.AdvanceBlink(0f); // phase 0 -> 1
            gaze.AdvanceBlink(80f); // phase 1 -> 2, clears Pending, pair 7 -> state 0
            CheckConstant4(expected0, "pair7-closed");
            gaze.AdvanceBlink(80f); // phase 2 -> 0

            // Head MANM step (face 9 wet eye) must update Constant 3 without clobbering Constant 4.
            var manm = loaded.Container.GetComponent<LovePlusNativeHeadManm>();
            Require(manm != null, $"Missing head MANM for girl={girl}");
            gaze.SetFace(9);
            gaze.AdvanceBlink(0f); // phase 0 -> 1
            gaze.AdvanceBlink(80f); // phase 1 -> 2, weight 1, pair 0 -> state 2
            CheckConstant4(expected2, "before-head-manm");
            manm.SetFace(9);
            manm.StepFrames(10f);
            CheckConstant4(expected2, "after-head-manm");
            manm.SetFace(0);
            gaze.AdvanceBlink(80f); // phase 2 -> 0, weight 0 -> state 0
            CheckConstant4(expected0, "restored-open");

            Debug.Log($"LOVEPLUS_ASSEMBLED_BLINK_HIGHLIGHT_OK: girl={girl}");
        }

        private static void VerifyMouthMidpoints(LovePlusLoadedPerformanceModel loaded, LovePlusPerformanceLibrary performance)
        {
            var presentation = loaded.Presentation;
            var bones = loaded.Container.GetComponent<LovePlusModelIdentity>().BoneTransforms().Values.ToArray();
            var animationRoot = loaded.Container.GetComponentInChildren<Animation>(true).gameObject;
            var samples = 0;
            foreach (var preset in performance.Presentation.face_presets)
            for (var open = 0; open < 6; open++)
            foreach (var blendWeight in new[] { .25f, .5f, .75f })
            {
                presentation.RequestFace(preset.selector, false);
                presentation.GazeState.AdvanceBlink(1000);
                presentation.SetMouthOpenType((open + 1) % 6);
                presentation.GazeState.AdvanceBlink(100);
                presentation.SamplePresentationPose();
                var before = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();
                var targetClip = preset.assets_by_character[loaded.Asset.Character.id].mouth_open_type_0_to_5[open];
                var sourceClip = loaded.AnimationClips.Single(clip => clip.name == presentation.GazeState.Mouth.Selected);
                var destinationClip = loaded.AnimationClips.Single(clip => clip.name == targetClip);
                var ownedBones = AnimationUtility.GetCurveBindings(sourceClip)
                    .Concat(AnimationUtility.GetCurveBindings(destinationClip))
                    .Select(binding => binding.path.Split('/').Last()).ToHashSet();
                // 0x6a17b0 falls back to the original BONE pose, not the old
                // mouth's channel, when the destination has no such track.
                loaded.RestoreReferencePose();
                if (!loaded.TrySampleFacialPose(targetClip))
                    loaded.AnimationClips.Single(clip => clip.name == targetClip).SampleAnimation(animationRoot, 0);
                var target = bones.Select(bone => (bone.localPosition, bone.localRotation, bone.localScale)).ToArray();
                var changed = Enumerable.Range(0, bones.Length).Where(index => ownedBones.Contains(bones[index].name) &&
                    (Vector3.Distance(before[index].localPosition, target[index].localPosition) > .0001f ||
                    QuaternionComponentDistance(before[index].localRotation, target[index].localRotation) > .00002f)).ToArray();
                for (var index = 0; index < bones.Length; index++)
                {
                    bones[index].localPosition = before[index].localPosition;
                    bones[index].localRotation = before[index].localRotation;
                    bones[index].localScale = before[index].localScale;
                }
                presentation.SetMouthOpenType(open);
                // Isolate the mouth clock: another blink during these 50 ms
                // can legitimately modify other channels on the same bone.
                presentation.GazeState.Mouth.Tick(100 * blendWeight);
                presentation.SamplePresentationPose();
                foreach (var index in changed)
                {
                    // Native slerp deliberately does not normalize its result.
                    // Quaternion.Angle assumes unit inputs and can report an
                    // angle for identical near-unit values; compare components.
                    Require(QuaternionComponentDistance(bones[index].localRotation,
                            LovePlusNativePoseBlend.Rotation(before[index].localRotation, target[index].localRotation, blendWeight)) < .00002f &&
                        Vector3.Distance(bones[index].localPosition,
                            Vector3.LerpUnclamped(before[index].localPosition, target[index].localPosition, blendWeight)) < .0001f,
                        $"Mouth midpoint differs: {loaded.Asset.Character.id}, face={preset.selector}, open={open}, bone={bones[index].name}, " +
                        $"source={presentation.GazeState.Mouth.Source}, destination={presentation.GazeState.Mouth.Destination}, weight={presentation.GazeState.Mouth.Weight}, " +
                        $"before={before[index]}, target={target[index]}, actual=({bones[index].localPosition:F6}, {bones[index].localRotation:F6}), " +
                        $"angle={Quaternion.Angle(bones[index].localRotation, LovePlusNativePoseBlend.Rotation(before[index].localRotation, target[index].localRotation, blendWeight))}");
                    samples++;
                }
            }
            Require(samples > 0, "Mouth blend regression did not exercise any changing bones");
            Debug.Log($"LOVEPLUS_ASSEMBLED_MOUTH_MIDPOINT_OK: {loaded.Asset.Character.id}, faces=64, phonemes=6, weights=.25/.5/.75, bones={samples}");
        }

        private static float QuaternionComponentDistance(Quaternion first, Quaternion second)
        {
            var sign = Quaternion.Dot(first, second) < 0 ? -1f : 1f;
            return Mathf.Max(Mathf.Abs(first.x - second.x * sign), Mathf.Abs(first.y - second.y * sign),
                Mathf.Abs(first.z - second.z * sign), Mathf.Abs(first.w - second.w * sign));
        }

        private static void VerifyNativeVertexBindings(GameObject root)
        {
            var owner = root.GetComponent<LovePlusNativeBoneMatrices>();
            Require(owner != null, "Actual character has no native matrix owner");
            owner.Publish();
            var count = 0;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!renderer.sharedMaterials.Any(m => m != null && m.shader.name.StartsWith("LovePlus/Character Unlit", StringComparison.Ordinal))) continue;
                renderer.GetPropertyBlock(block);
                Require(block.GetFloat("_NativeVertexPath") == 1, "Actual character bypasses native vertex lighting: " + renderer.name);
                var mesh = renderer.sharedMesh;
                var indices = new System.Collections.Generic.List<Vector4>();
                var normals = new System.Collections.Generic.List<Vector3>();
                var first = new System.Collections.Generic.List<Vector3>();
                mesh.GetUVs(1, normals);
                mesh.GetUVs(2, indices);
                mesh.GetUVs(4, first);
                Require(normals.Count == mesh.vertexCount && indices.Count == mesh.vertexCount && first.Count == mesh.vertexCount,
                    "Actual character lost immutable vertex streams: " + renderer.name);
                var bones = renderer.bones;
                var weights = mesh.boneWeights;
                var binds = mesh.bindposes;
                var rows = block.GetVectorArray("_NativeVertexBoneRows");
                for (var v = 0; v < mesh.vertexCount; v++)
                {
                    var index = (int)indices[v].x;
                    var expected = owner.SkinWorld(bones[weights[v].boneIndex0]) * binds[weights[v].boneIndex0];
                    for (var r = 0; r < 3; r++)
                        Require(Vector4.Distance(rows[index*3+r], expected.GetRow(r)) < .0001f,
                            "Actual native vertex palette differs from the final gaze/physics matrix: " + renderer.name);
                }
                foreach (var submesh in Enumerable.Range(0, mesh.subMeshCount))
                {
                    var triangles = mesh.GetIndices(submesh);
                    for (var i = 0; i < triangles.Length; i++)
                        Require(first[triangles[i]] == normals[triangles[i-i%3]],
                            "Actual character lost original first-corner quaternion ownership");
                }
                count += mesh.vertexCount;
            }
            Require(count > 0, "No actual native vertex lighting bindings were checked");
            Debug.Log("LOVEPLUS_ASSEMBLED_NATIVE_VERTEX_OK: vertices=" + count);
        }

        private static void VerifyAssembledSkinPalette(GameObject root, LovePlusExternalModelCommandSession session, bool compositeOnly = false)
        {
            var matrices = session.ActiveVisual.GetComponent<LovePlusNativeBoneMatrices>();
            matrices.Publish();
            var originals = (System.Collections.Generic.Dictionary<Transform, Transform>)typeof(LovePlusNativeBoneMatrices)
                .GetField("originals", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(matrices);
            var count = 0;
            var reference = new System.Collections.Generic.Dictionary<Transform, Matrix4x4>();
            var baseSkins = session.ActiveVisual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool ControllerBound(SkinnedMeshRenderer skin) =>
                skin.GetComponent<LovePlusControllerSkinMesh>()?.HasControllerReference == true;
            var sources = baseSkins.Any(ControllerBound)
                ? session.PublishedDrawOwners[0].Renderers.OfType<SkinnedMeshRenderer>()
                    .Where(source => LovePlusModelDiagnosticsBuilder.RoleFor(source.transform) == "hair")
                : baseSkins.Where(source => !ControllerBound(source));
            foreach (var source in sources)
            {
                var inverse = source.sharedMesh.bindposes;
                var palette = source.bones;
                for (var i = 0; i < palette.Length; i++)
                    if (palette[i] != null && !reference.ContainsKey(palette[i]))
                        reference.Add(palette[i], inverse[i] * source.transform.worldToLocalMatrix);
            }
            var referenceChecks = 0;
            foreach (var renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled) continue;
                if (compositeOnly && !ControllerBound(renderer)) continue;
                var bones = renderer.bones;
                if (ControllerBound(renderer))
                {
                    var inverse = renderer.sharedMesh.bindposes;
                    for (var i = 0; i < bones.Length; i++)
                    {
                        Require(reference.TryGetValue(bones[i], out var expected),
                            "Mapped component bone is absent from its controller reference.");
                        var actual = inverse[i] * renderer.transform.worldToLocalMatrix;
                        for (var element = 0; element < 16; element++)
                            Require(Mathf.Abs(actual[element] - expected[element]) < .0001f,
                                "Component retained donor inverse reference: " + renderer.name + " bone=" + i);
                        referenceChecks++;
                    }
                }
                using (var weights = renderer.sharedMesh.GetAllBoneWeights())
                    foreach (var weight in weights)
                    {
                        if (weight.weight <= 0) continue;
                        Require(originals.ContainsKey(bones[weight.boneIndex]),
                            "Assembled mesh bypassed native gaze/physics matrix palette: " + renderer.name);
                        count++;
                    }
            }
            Require(count > 0, "No weighted visible vertices verified");
            Require(referenceChecks > 0, "No composite controller inverse references verified");
            Debug.Log("LOVEPLUS_ASSEMBLED_SKIN_PALETTE_OK: weights=" + count + ", controllerReferences=" + referenceChecks);
        }

        private static async Task VerifyAutomaticClothingOverlay(LovePlusExternalModelCommandSession session,
            LovePlusFashionDocument database)
        {
            var table = Newtonsoft.Json.Linq.JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotionRegions").text);
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            foreach (var selector in new[] { 2, 5 })
            {
                var item = database.item_visual_variants.First(row => row.story_girl_axis == girl &&
                    row.status == "resolved" && LovePlusNativeAutoUpperPolicy.SelectItems(girl,
                        new[] { (uint)row.selector }) == selector);
                var slots = new uint?[7];
                slots[0] = (uint)item.selector;
                await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState((uint)girl, slots, Array.Empty<uint>()));
                for (var frame = 0; frame < 5; frame++) session.Tick(.025f);
                var automatic = session.MotionRegions.AutomaticUpper;
                var expected = (string)table["regions"][0][selector]["animation"];
                Require(automatic.Ready && automatic.Descriptor?.First.Resource == expected,
                    "Actual item assembly did not bind automatic overlay: girl=" + girl + ", item=" + item.selector);
                var visual = session.ActiveVisual;
                var poses = visual.GetComponentsInChildren<Transform>(true).ToDictionary(bone => bone,
                    bone => (bone.localPosition, bone.localRotation, bone.localScale));
                var create = typeof(LovePlusExternalModelCommandSession).GetMethod("CreateRegionMotionPlayer",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                using (var reference = (LovePlusAnimationRuntimePlayer)create.Invoke(session, new object[] { expected }))
                {
                    reference.SamplePose(automatic.Descriptor.First.Frame, (bone, position, rotation, scale) =>
                    {
                        var actual = poses[bone];
                        Require(Vector3.Distance(actual.localPosition, position) < .00001f &&
                            Quaternion.Angle(actual.localRotation, rotation) < .05f &&
                            Vector3.Distance(actual.localScale, scale) < .00001f,
                            "Actual automatic overlay pose differs: " + bone.name);
                        checks++;
                    });
                }
                foreach (var pair in poses)
                {
                    pair.Key.localPosition = pair.Value.localPosition;
                    pair.Key.localRotation = pair.Value.localRotation;
                    pair.Key.localScale = pair.Value.localScale;
                }
            }
            Require(checks > 0, "No actual automatic overlay tracks were sampled");
            Debug.Log("LOVEPLUS_NATIVE_AUTO_UPPER_REPLAY_OK: girls=3, selectors=2/5, sampledBones=" + checks);
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static async Task VerifyIndependentHand(LovePlusExternalModelCommandSession session,
            LovePlusFashionDocument database)
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var candidates = database.item_visual_variants.Where(row => row.story_girl_axis == girl && row.status == "resolved")
                    .Select(row => new { row.selector, Hand = LovePlusNativeAutoUpperPolicy.SelectLayers(girl,
                        new[] { (uint)row.selector }).Hand }).Where(row => row.Hand != null)
                    .GroupBy(row => row.Hand).Select(group => group.First());
                foreach (var item in candidates)
                {
                    var slots = new uint?[7]; slots[0] = (uint)item.selector;
                    await session.ApplyItemStateAsync(new LovePlusFashionItemVisualState((uint)girl, slots, Array.Empty<uint>()));
                    for (var frame = 0; frame < 5; frame++) session.Tick(.025f);
                    Require(session.MotionRegions.HandDescriptor?.First.Resource == item.Hand &&
                        session.MotionRegions.HandDescriptor.First.Frame == 0, "Native hand request/clock");
                    var poses = session.ActiveVisual.GetComponentsInChildren<Transform>(true).ToDictionary(bone => bone,
                        bone => (bone.localPosition, bone.localRotation, bone.localScale));
                    var create = typeof(LovePlusExternalModelCommandSession).GetMethod("CreateRegionMotionPlayer",
                        BindingFlags.Instance | BindingFlags.NonPublic);
                    using (var reference = (LovePlusAnimationRuntimePlayer)create.Invoke(session, new object[] { item.Hand }))
                    {
                        reference.SamplePose(0, (bone, position, rotation, scale) =>
                        {
                            var actual = poses[bone];
                            Require(Vector3.Distance(actual.localPosition, position) < .00001f &&
                                Quaternion.Angle(actual.localRotation, rotation) < .05f &&
                                Vector3.Distance(actual.localScale, scale) < .00001f,
                                $"Hand pose differs: girl={girl}, item={item.selector}, bone={bone.name}");
                            checks++;
                        });
                    }
                    foreach (var pair in poses)
                    {
                        pair.Key.localPosition = pair.Value.localPosition;
                        pair.Key.localRotation = pair.Value.localRotation;
                        pair.Key.localScale = pair.Value.localScale;
                    }
                }
            }
            Require(checks > 0, "No real hand tracks checked");
            Debug.Log("LOVEPLUS_NATIVE_HAND_REPLAY_OK: girls=3, sampledBones=" + checks);
        }

        private static void VerifyPhysics(GameObject root)
        {
            var owner = root.GetComponentInChildren<LovePlusNativePhysicsController>(true);
            Require(owner != null && owner.GroupCount == 4, "Original Rinko cloth groups were not bound");
            owner.enabled = false;
            var bones = owner.GetComponent<LovePlusModelIdentity>().BoneTransforms().Values.ToArray();
            var positions = bones.Select(bone => bone.localPosition).ToArray();
            var rotations = bones.Select(bone => bone.localRotation).ToArray();
            var matrices = owner.GetComponent<LovePlusNativeBoneMatrices>();
            var initialWorld = bones.Select(matrices.World).ToArray();
            var moved = false;
            for (var frame = 0; frame < 180; frame++)
            {
                owner.RestoreAnimatedPose();
                owner.SetExternalAcceleration(frame < 60 ? Vector3.zero : frame < 120 ?
                    new Vector3(250, -100, 75) : Vector3.zero);
                owner.Sample(1f / 60f);
                for (var index = 0; index < bones.Length; index++)
                {
                    var world = matrices.World(bones[index]);
                    var delta = Vector3.Distance(world.GetColumn(3), initialWorld[index].GetColumn(3));
                    Require(float.IsFinite(delta) && delta < 50f, "Physics translation diverged: " + bones[index].name);
                    for (var element = 0; element < 16; element++)
                    {
                        Require(float.IsFinite(world[element]), "Physics produced a non-finite matrix");
                        moved |= Mathf.Abs(world[element] - initialWorld[index][element]) > .00001f;
                    }
                }
            }
            Require(moved, "Physics never changed the native skeleton");
            owner.RestoreAnimatedPose();
            for (var index = 0; index < bones.Length; index++)
                Require(Vector3.Distance(bones[index].localPosition, positions[index]) < 0.000001f &&
                        Quaternion.Angle(bones[index].localRotation, rotations[index]) < 0.05f,
                    "Physics fed its output back into the animated pose: " + bones[index].name);
            owner.enabled = true;
            owner.UseSceneAcceleration();
            Debug.Log("LOVEPLUS_NATIVE_PHYSICS_REPLAY_OK:180 frames, nonzero-force/clear, exact animated-pose restoration");
        }

        private static void VerifyReplacementMips(GameObject root, System.Collections.Generic.IReadOnlyList<string> paths)
        {
            var library = new LovePlusFashionTextureLibrary(LovePlusExternalContentRoot.DefaultPath);
            var tested = 0;
            foreach (var path in paths)
            {
                var package = int.Parse(path.Split('/')[0].Substring(8));
                foreach (var change in LovePlusNativeMaterialState.TextureChanges(package).Where(change => change.path == path))
                {
                    var textures = root.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null)
                        .Where(material => material.GetTag("LovePlusSourcePackage", false) == $"Package_{change.target_package:00000}")
                        .SelectMany(material => material.GetTexturePropertyNames().Select(material.GetTexture))
                        .OfType<Texture2D>().Where(texture => LovePlusFashionTextureLibrary.NormalizeName(texture.name) == change.name)
                        .Distinct().ToArray();
                    foreach (var texture in textures)
                    {
                        var levels = new[] { change.path }.Concat(change.mip_paths).ToArray();
                        Require(texture.mipmapCount == levels.Length, $"Replacement dropped original mips: {path}, actual={texture.mipmapCount}, expected={levels.Length}");
                        for (var level = 0; level < levels.Length; level++)
                        {
                            var png = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                            try
                            {
                                Require(png.LoadImage(library.Read(new LovePlus.Scenario.LovePlusFashionTextureOverrideData
                                    { path = levels[level] }), false), "Invalid source mip");
                                Require(texture.GetPixels32(level).SequenceEqual(png.GetPixels32()),
                                    "Replacement regenerated or altered original mip texels: " + levels[level]);
                                tested++;
                            }
                            finally { UnityEngine.Object.DestroyImmediate(png); }
                        }
                    }
                }
            }
            Require(tested > 0, "No actual replacement texture was checked");
            Debug.Log("LOVEPLUS_NATIVE_REPLACEMENT_MIPS_OK: levels=" + tested);
        }

        private static void VerifySkinSeam(GameObject root, LovePlusCommittedFashionState state)
        {
            Require(state.SuntanMode == 0, "Neutral skin seam fixture unexpectedly enabled suntan");
            var materials = root.GetComponentsInChildren<Renderer>(true)
                .Where(value => value.enabled && value.gameObject.activeInHierarchy)
                .SelectMany(value => value.sharedMaterials)
                .Where(value => value != null && value.HasProperty("_FragmentPrimary"))
                .Distinct().ToArray();
            var output = Path.Combine(Application.dataPath, "../build/skin-seam");
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(output, "materials.json"), JsonConvert.SerializeObject(
                materials.Select(value => new
                {
                    value.name,
                    shader = value.shader.name,
                    texture = value.mainTexture == null ? null : value.mainTexture.name,
                    primary = ColorArray(value.GetColor("_FragmentPrimary")),
                    secondary = ColorArray(value.GetColor("_FragmentSecondary")),
                    tint = ColorArray(value.color)
                }), Formatting.Indented));
            // Model/texture names here identify the reported regression fixture,
            // never the production classification or colour policy.
            var arm = materials.Where(value => value.mainTexture != null &&
                value.mainTexture.name.EndsWith("r_01_001_ar", StringComparison.Ordinal)).ToArray();
            var hand = materials.Single(value => value.mainTexture != null &&
                value.mainTexture.name.EndsWith("r_hand", StringComparison.Ordinal));
            Require(arm.Length > 0, "The native short-sleeve arm material was not loaded");
            foreach (var material in arm.Append(hand))
                Require(material.GetColor("_FragmentPrimary") == Color.white &&
                        material.GetColor("_FragmentSecondary") == Color.clear &&
                        material.color == (material.GetTag("LovePlusConstant0Usage", false) == "1"
                            ? LovePlusNativeMaterialState.Constant0(1, 0, null) : Color.white),
                    "Neutral skin acquired an unverified per-character/per-material tint: " + material.name +
                    " primary=" + material.GetColor("_FragmentPrimary"));
            foreach (var level in new uint[] { 0, 1, 2, 3 })
            {
                LovePlusDemoBootstrap.ApplyFashionMaterialState(root,
                    state.HairColor, 1, level);
                var expected = LovePlusNativeMaterialState.Constant0(1, 1, level);
                Require(hand.color == expected, "Native hand constant_0 did not reach renderer");
                Require(arm.Any(value => value.color == expected),
                    "Bare arm did not receive the same native constant_0 as hand");
                Require(arm.Any(value => value.color == Color.white),
                    "Suntan incorrectly recolored the cloth sleeve sharing the arm texture");
            }
            LovePlusDemoBootstrap.ApplyFashionMaterialState(root, state.HairColor, 0, null);
            CaptureSkinPreview(root, output);
            Debug.Log("LOVEPLUS_SKIN_SEAM_SMOKE_OK");
        }

        private static float[] ColorArray(Color value) => new[] { value.r, value.g, value.b, value.a };

        private static void CaptureSkinPreview(GameObject root, string output)
        {
            foreach (var matrices in root.GetComponentsInChildren<LovePlusNativeBoneMatrices>(true)) matrices.Publish();
            var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(value => value.enabled && value.gameObject.activeInHierarchy).ToArray();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
            var cameraObject = new GameObject("Skin seam regression camera");
            var camera = cameraObject.AddComponent<Camera>();
            var target = new RenderTexture(1024, 1024, 24);
            var pixels = new Texture2D(1024, 1024, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.76f, 0.93f, 0.92f);
                camera.orthographic = true;
                camera.orthographicSize = Mathf.Max(bounds.extents.x, bounds.extents.y) * 1.1f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = bounds.size.magnitude * 4f + 1f;
                camera.targetTexture = target;
                foreach (var side in new[] { 1f, -1f })
                {
                    camera.transform.position = bounds.center + Vector3.forward * side * bounds.size.magnitude;
                    camera.transform.LookAt(bounds.center);
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 1024, 1024), 0, 0);
                    pixels.Apply();
                    File.WriteAllBytes(Path.Combine(output, side > 0 ? "preview-positive-z.png" : "preview-negative-z.png"),
                        pixels.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.Destroy(target);
                UnityEngine.Object.Destroy(pixels);
                UnityEngine.Object.Destroy(cameraObject);
            }
        }
    }
}
