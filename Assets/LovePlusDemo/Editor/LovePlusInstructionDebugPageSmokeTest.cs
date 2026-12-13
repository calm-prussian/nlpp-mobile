using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusInstructionDebugPageSmokeTest
    {
        private const string ScenePath =
            "Assets/LovePlusDemo/Scenes/LovePlusDemo.unity";
        private static int stage;
        private static double nextActionTime;
        private static bool stopping;
        private static string failure;

        [MenuItem("LovePlus/Demo/Run Instruction Debug Page Smoke Test")]
        public static void Run()
        {
            ValidateParser();
            EditorSceneManager.OpenScene(ScenePath);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions =
                EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.isPlaying = true;
        }

        public static void RunFromCommandLine() => Run();

        public static void ValidateEventSpriteCropFromCommandLine()
        {
            Sprite sprite = null;
            Texture2D texture = null;
            try
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>(
                    "LovePlusDemo/Runtime/unity_event_sprites_v1");
                Require(asset != null, "Event sprite runtime data is missing.");
                var document = LovePlusEventSpriteDocument.FromJson(asset.text);
                Require(
                    document.TryResolve(0x02u, 0u, out var resolution),
                    "t000_204a event sprite did not resolve.");
                var pngPath = Path.Combine(
                    Application.dataPath,
                    "StreamingAssets",
                    "LovePlusDemo",
                    "EventSprites",
                    $"Package_{resolution.Row.physical_package:00000}",
                    resolution.Asset);
                Require(File.Exists(pngPath), "t000_204a staged PNG is missing.");

                var create = typeof(LovePlusEventSpritePresentationController).GetMethod(
                    "TryCreateSprite",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Require(create != null, "Event sprite decoder is missing.");
                var arguments = new object[]
                {
                    File.ReadAllBytes(pngPath),
                    resolution.Asset,
                    document.storage_width,
                    document.storage_height,
                    document.content_width,
                    document.content_height,
                    null,
                    null,
                };
                Require(
                    (bool)create.Invoke(null, arguments),
                    "Event sprite decoder rejected t000_204a: " + arguments[7]);
                sprite = (Sprite)arguments[6];
                texture = sprite.texture;
                Require(
                    texture.width == 512 &&
                    texture.height == 512 &&
                    texture.wrapMode == TextureWrapMode.Clamp &&
                    Mathf.Approximately(sprite.rect.x, 0f) &&
                    Mathf.Approximately(sprite.rect.y, 0f) &&
                    Mathf.Approximately(sprite.rect.width, 384f) &&
                    Mathf.Approximately(sprite.rect.height, 512f),
                    "t000_204a still exposes its 128 padded columns.");
                Debug.Log("LOVEPLUS_EVENT_SPRITE_CROP_SMOKE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
            finally
            {
                if (sprite != null)
                {
                    UnityEngine.Object.DestroyImmediate(sprite);
                }
                if (texture != null)
                {
                    UnityEngine.Object.DestroyImmediate(texture);
                }
            }
        }

        public static void ValidateParserFromCommandLine()
        {
            try
            {
                ValidateParser();
                Debug.Log("LOVEPLUS_INSTRUCTION_PARSER_SMOKE_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void ValidateParser()
        {
            var parsed = LovePlusNativeCommandTextParser.ParseMany(
                "setBackGround(context_option_mask_0: 0x10, background_selector: 0); // note\n" +
                "fadein();\n" +
                "startEventBgSprite(option_0: 48);\n" +
                "endEventBgSprite();\n" +
                "setBitFlag(value: -1, flag_id: 12)");
            Require(parsed.Count == 5, "Parser did not preserve all command lines.");
            Require(
                parsed[0].FunctionId == 55u &&
                parsed[0].Arguments.SequenceEqual(new[] { 0x10u, 0u }),
                "Parser did not decode labelled hexadecimal arguments.");
            Require(
                parsed[1].FunctionId == 7u && parsed[1].Arguments.Count == 0,
                "Parser did not decode an empty argument list.");
            Require(
                parsed[2].FunctionId == 969u &&
                parsed[2].Arguments.SequenceEqual(new[] { 48u }) &&
                parsed[3].FunctionId == 74u &&
                parsed[3].Arguments.Count == 0,
                "Parser did not map the EventBgSprite command pair.");
            Require(
                parsed[4].Arguments[0] == uint.MaxValue,
                "Parser did not preserve a negative VM value's u32 bit pattern.");

            var fashionCommands = LovePlusNativeCommandTextParser.ParseMany(
                "fashionClearItem(girl: 0)\n" +
                "fashionSetHairColor(r: 10, g: 20, b: 30, girl: 0)\n" +
                "fashionSetLockMode(mode: 7, girl: 0)\n" +
                "fashionSetOuterEquip(equip: 5, girl: 0)");
            Require(
                fashionCommands.Select(value => value.FunctionId).SequenceEqual(
                    new[] { 39u, 41u, 44u, 47u }),
                "Parser is missing recovered Fashion command names.");
            ExpectFormatException(
                () => LovePlusNativeCommandTextParser.ParseMany(
                    "fashionSetOuterEquip(equip: 1)"),
                "fashionSetOuterEquip without girl axis");
            ExpectFormatException(
                () => LovePlusNativeCommandTextParser.ParseMany(
                    "fashionInitPresentBox(option: 1)"),
                "fashionInitPresentBox without girl axis");
            ExpectFormatException(
                () => LovePlusNativeCommandTextParser.ParseMany(
                    "fashionSetPresentBoxVisible(visible: 1)"),
                "fashionSetPresentBoxVisible without ignored girl argument");

            ValidateOriginalFashionState();
        }

        private static void ExpectFormatException(Action action, string label)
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
                "Expected FormatException: " + label);
        }

        private static void ValidateOriginalFashionState()
        {
            var fashionJson = File.ReadAllText(Path.Combine(
                Application.dataPath,
                "..",
                "resource",
                "models",
                "runtime",
                "unity_fashion_v1.json"));
            var state = new LovePlusOriginalFashionState(
                LovePlusFashionDocument.FromJson(fashionJson));
            var composer = new LovePlusOriginalFashionDescriptorComposer(
                LovePlusFashionDocument.FromJson(fashionJson));
            var initialManakaDescriptor = composer.Compose(state.Capture(0));

            state.Execute(36, new uint[] { 0, 106, 0 });
            state.Execute(37, new uint[] { 389, 0 });
            state.Execute(40, new uint[] { 2, 6, 0 });
            state.Execute(41, new uint[] { 10, 20, 30, 0 });
            state.Execute(42, new uint[] { 9, 2, 0 });
            state.Execute(43, new uint[] { 19, 0 });
            state.Execute(44, new uint[] { 7, 0 });
            state.Execute(43, new uint[] { 3, 0 });
            state.Execute(46, new uint[] { 0x102, 0 });
            state.Execute(47, new uint[] { 5, 0 });
            state.Execute(48, new uint[] { 1, 0 });
            var present = state.Execute(49, new uint[] { 1, 2 });
            state.Execute(45, new uint[] { 2 });

            var manaka = state.Capture(0);
            var rinko = state.Capture(1);
            Require(
                manaka.ClothSelectors[0] == 106 &&
                manaka.ItemSelectors[4] == 389 &&
                manaka.ItemSelectors[5] == 2,
                "Original Fashion state did not preserve cloth/item slots.");
            Require(
                manaka.HairField02 == 6 && manaka.HairField04 == 2 &&
                manaka.HairSelector == 6 &&
                manaka.HairColor.SequenceEqual(new byte[] { 30, 20, 10 }),
                "Original Fashion state did not preserve reverse-stack hair fields/RGB.");
            Require(
                manaka.SuntanMode == 2 && manaka.SuntanLevel == 3 &&
                manaka.CoordinateContext == 19 && manaka.LockMode == 7,
                "Original Fashion suntan clamp or coordinate lock is incorrect.");
            Require(
                manaka.CoatEquip == 2 && manaka.OuterEquip == 1 &&
                rinko.Mp3Equip == 2,
                "Original Fashion equipment bytes are incorrect.");
            Require(
                state.PresentBoxVisible && present.ReturnValue == 2,
                "Original present-box visibility request/argc ABI is incorrect.");

            var manakaDescriptor = composer.Compose(manaka);
            Require(
                manakaDescriptor.Find("body")?.Models.Count == 0 &&
                manakaDescriptor.Find("body")?.Detail.Contains(
                    "descriptor=TEXI m_01_112_bo.texi") == true &&
                manakaDescriptor.Find("lower_06")?.Models.Contains(
                    "m_04_030_06") == true &&
                manakaDescriptor.Find("lower_06")?.Assets.Any(value =>
                    value.EndsWith("/m_04_030_06.bone", StringComparison.Ordinal)) == true,
                "Original descriptor did not resolve cloth and linked-leg components.");
            Require(
                manakaDescriptor.Find("hair.primary")?.Models.Contains("m_00_013") == true &&
                manakaDescriptor.Find("hair.fixed")?.Models.Contains("m_00_004") == true,
                "Original descriptor did not compose primary and fixed-role hair.");
            Require(
                manakaDescriptor.Find("item.slot4")?.Detail.Contains("axisHint=1") == true &&
                manakaDescriptor.Find("item.slot4")?.Models.Contains(
                    "m_i_neck_005_00") == true &&
                manakaDescriptor.Find("material.hairColor")?.Detail == "30/20/10",
                "Original descriptor confused item FSP and dense resource " +
                "selectors, or did not expose the resolved accessory model.");
            Require(
                composer.Diff(initialManakaDescriptor, manakaDescriptor).Changed,
                "Original descriptor did not report component changes.");
            var rinkoDescriptor = composer.Compose(rinko);
            Require(
                rinkoDescriptor.Find("equipment.mp3.item")?.Models.Contains(
                    "r_i_neck_005_00") == true &&
                rinkoDescriptor.Find("equipment.mp3.item")?.PhysicalPackage ==
                    2386,
                "fashionSetMP3Equip(2) did not compose original item 389.");

            var equipmentState = new LovePlusOriginalFashionState(
                LovePlusFashionDocument.FromJson(fashionJson));
            equipmentState.Execute(36, new uint[] { 0, 131, 0 });
            equipmentState.Execute(36, new uint[] { 0, 83, 0 });
            equipmentState.Execute(46, new uint[] { 2, 0 });
            var coatVisible = composer.Compose(equipmentState.Capture(0));
            equipmentState.Execute(46, new uint[] { 1, 0 });
            var coatHidden = composer.Compose(equipmentState.Capture(0));
            Require(
                coatVisible.Find("body")?.Models.Contains(
                    "m_01_504") == true &&
                coatHidden.Find("body")?.Models.Count == 0 &&
                coatHidden.Find("body")?.Detail.Contains(
                    "descriptor=TEXI m_01_010_bo.texi") == true,
                "fashionSetCoatEquip did not preserve/remove descriptor slot 3.");

            equipmentState = new LovePlusOriginalFashionState(
                LovePlusFashionDocument.FromJson(fashionJson));
            equipmentState.Execute(36, new uint[] { 0, 503, 0 });
            equipmentState.Execute(47, new uint[] { 1, 0 });
            var outerVisible = composer.Compose(equipmentState.Capture(0));
            equipmentState.Execute(47, new uint[] { 0, 0 });
            var outerBase = composer.Compose(equipmentState.Capture(0));
            Require(
                outerVisible.Find("fashion.slot0")?.Models.Count == 0 &&
                outerVisible.Find("fashion.slot0")?.Detail.Contains(
                    "descriptor=TEXI m_02_037_ar.texi") == true &&
                outerBase.Find("fashion.slot0")?.Models.Count == 0 &&
                outerBase.Find("fashion.slot0")?.Detail.Contains(
                    "descriptor=TEXI m_02_036_ar.texi") == true,
                "fashionSetOuterEquip did not preserve/normalize slot 0.");

            var neneState = new LovePlusOriginalFashionState(
                LovePlusFashionDocument.FromJson(fashionJson));
            neneState.Execute(36, new uint[] { 0, 252, 2 });
            var neneWithoutHat = composer.Compose(neneState.Capture(2));
            neneState.Execute(37, new uint[] { 8, 2 });
            var neneWithHat = composer.Compose(neneState.Capture(2));
            Require(
                neneWithoutHat.Find("accessory") == null &&
                neneWithHat.Find("item.slot4")?.Models.Contains(
                    "n_i_head_005_00") == true &&
                neneWithHat.Find("item.slot4")?.PhysicalPackage == 2309 &&
                neneWithHat.Find("accessory")?.Assets.Contains(
                    "LovePlusDemo/Characters/nene_a000_dixies_cap") == true,
                "Original descriptor did not close Nene item 8 to the verified hat.");

            state.Execute(38, new uint[] { 389, 0 });
            Require(
                !state.Capture(0).ItemSelectors.Contains((short?)389),
                "fashionRemoveItem did not scan all seven item slots.");
            state.Execute(39, new uint[] { 0 });
            Require(
                state.Capture(0).ItemSelectors.All(value => !value.HasValue),
                "fashionClearItem did not clear all seven item slots.");
        }

        private static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                stage = 0;
                stopping = false;
                failure = null;
                nextActionTime = EditorApplication.timeSinceStartup + 1.5;
                EditorApplication.update += Tick;
            }
            else if (state == PlayModeStateChange.EnteredEditMode && stopping)
            {
                EditorApplication.playModeStateChanged -= OnPlayModeChanged;
                if (failure != null)
                {
                    Debug.LogError(
                        $"LOVEPLUS_INSTRUCTION_DEBUG_PAGE_SMOKE_FAILED: {failure}");
                    if (Application.isBatchMode)
                    {
                        EditorApplication.Exit(1);
                    }
                    return;
                }
                Debug.Log("LOVEPLUS_INSTRUCTION_DEBUG_PAGE_SMOKE_COMPLETE");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(0);
                }
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < nextActionTime)
            {
                return;
            }
            try
            {
                switch (stage)
                {
                    case 0:
                        RequireButton("Touch Anywhere").onClick.Invoke();
                        Advance(0.3);
                        return;
                    case 1:
                        RequireButton("Button", "指令调试").onClick.Invoke();
                        Advance(0.3);
                        return;
                    case 2:
                        ExecuteAndValidate();
                        Advance(0.8);
                        return;
                    case 3:
                        ValidatePresentation();
                        BeginEventSpriteReuseProbe();
                        Advance(0.25);
                        return;
                    case 4:
                        ValidateEventSpriteReuseAndRequestEnd();
                        Advance(0.25);
                        return;
                    case 5:
                        ValidateEventSpriteRelease();
                        Finish();
                        return;
                }
            }
            catch (Exception exception)
            {
                failure = exception.ToString();
                Finish();
            }
        }

        private static (LovePlusInstructionDebugPage page, LovePlusEventSpritePresentationController sprite, ScenarioRuntime runtime)
            EventSpriteOwners()
        {
            var page = UnityEngine.Object.FindObjectOfType<LovePlusInstructionDebugPage>();
            var sprite = UnityEngine.Object.FindObjectOfType<LovePlusEventSpritePresentationController>();
            var runtime = (ScenarioRuntime)typeof(LovePlusInstructionDebugPage)
                .GetField("runtime", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(page);
            return (page, sprite, runtime);
        }

        private static void BeginEventSpriteReuseProbe()
        {
            var (page, sprite, runtime) = EventSpriteOwners();
            Require(sprite.IsVisible && !sprite.IsNativeEventSpriteBusy(runtime, 69),
                "The first native CG did not bind.");
            var input = RequireInputField("Command Input");
            Submit(input, page, "startEventSprite(0x53, 2, 0)");
            Require(sprite.IsNativeEventSpriteBusy(runtime, 69),
                "The same resource did not enter the native bind phase.");
            Submit(input, page, "startEventSprite(0x02, 0)");
            Submit(input, page, "endEventSprite()");
            Require(sprite.Current?.RequestedSelector == 0x53u &&
                sprite.IsNativeEventSpriteBusy(runtime, 69),
                "An in-flight request replaced or ended the original CG.");
        }

        private static void ValidateEventSpriteReuseAndRequestEnd()
        {
            var (page, sprite, runtime) = EventSpriteOwners();
            Require(sprite.IsVisible && !sprite.IsNativeEventSpriteBusy(runtime, 69) &&
                sprite.IsNativeEventSpriteBusy(runtime, 70),
                "Same-resource CG did not retain the previous display byte or ready phase.");
            var input = RequireInputField("Command Input");
            Submit(input, page, "startEventSprite(0xFFFF, 2)");
            Require(sprite.IsVisible && sprite.Current?.RequestedSelector == 0x53u,
                "An unresolved native CG request removed the existing image.");
            Submit(input, page, "endEventSprite()");
            Require(sprite.IsNativeEventSpriteBusy(runtime, 70),
                "Native CG release became ready before its presentation owner retired the asset.");
        }

        private static void ValidateEventSpriteRelease()
        {
            var (_, sprite, runtime) = EventSpriteOwners();
            Require(!sprite.IsVisible && sprite.Current == null &&
                !sprite.IsNativeEventSpriteBusy(runtime, 70),
                "Native CG did not finish releasing and return to idle.");

            var eventBackgroundSprite = UnityEngine.Object.FindObjectOfType<
                LovePlusEventBackgroundSpritePresentationController>();
            var page = UnityEngine.Object.FindObjectOfType<LovePlusInstructionDebugPage>();
            RequireButton("Back").onClick.Invoke();
            Require(page != null && !page.IsVisible,
                "Back did not close the instruction debug page.");
            Require(sprite.Current == null && !sprite.IsVisible,
                "Closing instruction debug did not clear its event sprite.");
            Require(!eventBackgroundSprite.CurrentSelector.HasValue,
                "Closing instruction debug did not stop EventBgSprite.");
        }

        private static void ExecuteAndValidate()
        {
            var page = UnityEngine.Object.FindObjectOfType<
                LovePlusInstructionDebugPage>();
            Require(page != null && page.IsVisible, "Instruction debug page is not visible.");
            var input = RequireInputField("Command Input");
            Require(
                input.lineType == InputField.LineType.SingleLine,
                "Command input is not configured as a single line.");
            Require(
                !ActiveButtonExists("Execute Commands") &&
                !ActiveButtonExists("Clear Commands"),
                "Legacy execute/clear buttons are still visible.");
            RequireLogImmediatelyAboveInput(input);
            Submit(input, page, "setBackGround(background_selector: 55)");
            Submit(input, page, "camSetType(camera_type_selector: 0x00000000)");
            Submit(input, page, "fadeout(duration_ms: 1)");
            Submit(input, page, "fadein()");
            Submit(
                input,
                page,
                "startEventSprite(event_sprite_selector: 0x00000053, girl_selector: 2)");
            Submit(input, page, "startEventBgSprite(option_0: 48)");
            Require(page.LastExecutionSucceeded, "Command batch did not succeed.");
            Require(
                page.LastExecutedCommandCount == 1,
                $"Expected one command, executed {page.LastExecutedCommandCount}.");
            Require(
                page.Status.Contains("camSetType") &&
                page.Status.Contains("fadein") &&
                page.Status.Contains("startEventSprite") &&
                page.Status.Contains("startEventBgSprite"),
                "Execution history does not identify the invoked commands.");
            Submit(
                input,
                page,
                "fashionSetCloth(variant: 0, selector: 252, girl: 2)");
            Submit(input, page, "on(girl: 2)");
            var presentation = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterPresentationController>();
            var switchedAvatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(
                presentation != null &&
                presentation.MotionCharacterAxis == 1 &&
                switchedAvatar?.ActiveResourcePath.EndsWith(
                    "nene_opening_presentation_animated",
                    StringComparison.Ordinal) == true,
                "Instruction Debug setup did not switch to Nene.");
            Submit(input, page, "on(girl: 0)");
            Require(
                presentation.MotionCharacterAxis == 0 &&
                switchedAvatar.ActiveResourcePath.EndsWith(
                    "manaka_opening_presentation_animated",
                    StringComparison.Ordinal),
                "on(girl: 0) did not switch a visible Nene base model back " +
                "to Manaka when Manaka had no pending cloth state.");
            ValidatePreviewControls(page);
            Submit(
                input,
                page,
                "fashionAddItem(selector: 30, girl: 0)");
            Require(
                switchedAvatar.TryGetItemAccessory(
                    "hand_accessory",
                    out var handSelector,
                    out var handPath) &&
                handSelector == 30 &&
                handPath.EndsWith(
                    "manaka_item_hand_005",
                    StringComparison.Ordinal) &&
                switchedAvatar.ActiveItemAccessoryCount == 1,
                "fashionAddItem(30, 0) did not attach Manaka hand005 " +
                "without a cloth command.");
            Require(
                switchedAvatar.ActiveVisual
                    .GetComponentsInChildren<Transform>(true)
                    .Single(value => value.name.StartsWith(
                        "LovePlus item hand_accessory #30",
                        StringComparison.Ordinal))
                    .parent?.name == "bone_203",
                "fashionAddItem(30, 0) attached hand005 to the wrist and " +
                "would place Manaka's hand inside the item.");
            Submit(
                input,
                page,
                "fashionRemoveItem(selector: 30, girl: 0)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0,
                "fashionRemoveItem(30, 0) retained the hand item visual.");
            Submit(
                input,
                page,
                "fashionAddItem(selector: 30, girl: 0)");
            Submit(input, page, "fashionClearItem(girl: 0)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0,
                "fashionClearItem(0) retained an item visual.");
            Submit(
                input,
                page,
                "fashionAddItem(fashion_item_selector: 0x0000007e, girl_selector: 2)");
            Submit(input, page, "on(girl: 2)");
            Require(
                switchedAvatar.TryGetItemAccessory(
                    "hand_accessory",
                    out var neneHandSelector,
                    out var neneHandPath) &&
                neneHandSelector == 126 &&
                neneHandPath.EndsWith(
                    "nene_item_hand_005",
                    StringComparison.Ordinal),
                "Item selector 126 did not preserve its own selector while " +
                "resolving the shared hand005 physical model for Nene.");
            Submit(
                input,
                page,
                "fashionRemoveItem(fashion_item_selector: 0x0000007e, girl_selector: 2)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0,
                "fashionRemoveItem(126, 2) did not remove the exact clean-session item.");
            Submit(input, page, "on(girl: 0)");
            Submit(input, page, "fashionAddItem(selector: 369, girl: 0)");
            Submit(input, page, "fashionAddItem(selector: 324, girl: 0)");
            var hand007Root = switchedAvatar.ActiveVisual
                .GetComponentsInChildren<Transform>(true)
                .Single(value => value.name.StartsWith(
                    "LovePlus item hand_accessory #369",
                    StringComparison.Ordinal));
            var neck004Root = switchedAvatar.ActiveVisual
                .GetComponentsInChildren<Transform>(true)
                .Single(value => value.name.StartsWith(
                    "LovePlus item neck_accessory #324",
                    StringComparison.Ordinal));
            var hand007Renderer = hand007Root
                .GetComponentInChildren<Renderer>(true);
            var neck004Renderer = neck004Root
                .GetComponentInChildren<Renderer>(true);
            var handVertices = BakedWorldVertices(hand007Root.gameObject);
            var neckVertices = BakedWorldVertices(neck004Root.gameObject);
            var baseHandVertices = BakedWorldVertices(
                switchedAvatar.ActiveVisual,
                renderer => renderer.name.StartsWith("hands::", StringComparison.Ordinal));
            var baseBodyVertices = BakedWorldVertices(
                switchedAvatar.ActiveVisual,
                renderer => !renderer.transform.IsChildOf(hand007Root) &&
                    !renderer.transform.IsChildOf(neck004Root));
            var handSurfaceDistance = MinimumDistance(
                handVertices,
                baseHandVertices);
            var neckSurfaceDistance = MinimumDistance(
                neckVertices,
                baseBodyVertices);
            Require(
                switchedAvatar.TryGetItemAccessory(
                    "hand_accessory",
                    out var hand007Selector,
                    out var hand007Path) &&
                hand007Selector == 369 &&
                hand007Path.EndsWith(
                    "manaka_item_hand_007",
                    StringComparison.Ordinal) &&
                switchedAvatar.TryGetItemAccessory(
                    "neck_accessory",
                    out var neck004Selector,
                    out var neck004Path) &&
                neck004Selector == 324 &&
                neck004Path.EndsWith(
                    "manaka_item_neck_004",
                    StringComparison.Ordinal) &&
                switchedAvatar.ActiveItemAccessoryCount == 2 &&
                hand007Root.parent?.name == "bone_203" &&
                hand007Root.localPosition == Vector3.zero &&
                hand007Renderer != null &&
                hand007Renderer.enabled &&
                hand007Renderer.gameObject.activeInHierarchy &&
                handSurfaceDistance < 0.005f &&
                neck004Root.parent?.name == "bone_23" &&
                neck004Root.localPosition == Vector3.zero &&
                neck004Renderer != null &&
                neck004Renderer.enabled &&
                neck004Renderer.gameObject.activeInHierarchy &&
                neckSurfaceDistance < 0.01f &&
                Vector2.Distance(
                    new Vector2(
                        neck004Renderer.bounds.center.x,
                        neck004Renderer.bounds.center.z),
                    new Vector2(
                        neck004Root.parent.position.x,
                        neck004Root.parent.position.z)) < 0.08f,
                "Distinct Manaka hand007 and neck004 item families were not " +
                "assembled together with their recovered surface offsets: " +
                $"surface: handParent={hand007Root.parent?.name}, " +
                $"handLocal={hand007Root.localPosition:F5}, " +
                $"handSurface={handSurfaceDistance:F5}, " +
                $"neckParent={neck004Root.parent?.name}, " +
                $"neckLocal={neck004Root.localPosition:F5}, " +
                $"neckSurface={neckSurfaceDistance:F5}, " +
                $"handCenter={hand007Renderer?.bounds.center:F5}, " +
                $"neckCenter={neck004Renderer?.bounds.center:F5}, " +
                $"neckHost={neck004Root.parent?.position:F5}.");
            Submit(input, page, "fashionClearItem(girl: 0)");
            Submit(input, page, "on(girl: 1)");
            Submit(input, page, "fashionAddItem(selector: 6, girl: 1)");
            Require(
                switchedAvatar.TryGetItemAccessory(
                    "hand_accessory",
                    out var hand006Selector,
                    out var hand006Path) &&
                hand006Selector == 6 &&
                hand006Path.EndsWith(
                    "rinko_item_hand_006",
                    StringComparison.Ordinal) &&
                switchedAvatar.ActiveVisual
                    .GetComponentsInChildren<Transform>(true)
                    .Single(value => value.name.StartsWith(
                        "LovePlus item hand_accessory #6",
                        StringComparison.Ordinal))
                    .parent?.name == "bone_194",
                "Rinko selector 6 did not display its distinct hand006 model.");
            Submit(input, page, "fashionClearItem(girl: 1)");
            Submit(input, page, "fashionSetMP3Equip(equip: 2)");
            Require(
                switchedAvatar.TryGetItemAccessory(
                    "neck_accessory",
                    out var mp3Selector,
                    out var mp3Path) &&
                mp3Selector == 389 &&
                mp3Path.EndsWith(
                    "rinko_k000_summer_animated",
                    StringComparison.Ordinal) &&
                switchedAvatar.ActiveVisual
                    .GetComponentsInChildren<Transform>(true)
                    .Single(value => value.name.StartsWith(
                        "LovePlus item neck_accessory #389",
                        StringComparison.Ordinal))
                    .GetComponentsInChildren<Renderer>(true)
                    .Count(value => value.enabled) == 1,
                "fashionSetMP3Equip(2) updated Rinko's descriptor but did " +
                "not attach the original player-and-lanyard MP3 visual to " +
                "the visible avatar.");
            Submit(input, page, "fashionSetMP3Equip(equip: 0)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0,
                "fashionSetMP3Equip(0) retained Rinko's MP3 item visual.");
            Submit(input, page, "on(girl: 0)");
            Submit(input, page, "fashionAddItem(selector: 30, girl: 0)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 1,
                "Instruction Debug lifecycle setup did not attach item 30.");
            page.Hide();
            var fashion = UnityEngine.Object.FindObjectOfType<
                LovePlusFashionPresentationController>();
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0 &&
                fashion != null &&
                Enumerable.Range(0, 3).All(girl =>
                    fashion.CaptureItemVisualState(checked((uint)girl))
                        .ActiveItems.Count == 0),
                "Leaving Instruction Debug leaked item visuals or Fashion " +
                "owner state into the shared character session.");
            page.Show();
            input = RequireInputField("Command Input");
            Submit(input, page, "on(girl: 0)");
            Require(
                switchedAvatar.ActiveItemAccessoryCount == 0,
                "Re-entering Instruction Debug restored an item from the " +
                "previous debug session.");
            Submit(input, page, "fashionInitPresentBox(option: 1, girl: 0)");
            Require(switchedAvatar.ActiveItemAccessoryCount == 0 &&
                fashion.CaptureItemVisualState(0).PresentBoxSelector == 2,
                "fashionInitPresentBox published rather than prepared the item.");
            Submit(input, page, "fashionSetPresentBoxVisible(visible: 1, girl: 2)");
            Require(switchedAvatar.ActiveItemAccessoryCount == 0 && !fashion.CaptureState(0).PresentBoxVisible,
                "fashionSetPresentBoxVisible created an unallocated Studio attachment.");
            Submit(input, page, "fashionClearItem(girl: 0)");
            Submit(
                input,
                page,
                "fashionSetCloth(variant: 0, selector: 131, girl: 0)");
            Submit(input, page, "on(girl: 0)");
            Require(
                switchedAvatar.ActiveFashionResourcePath != null &&
                switchedAvatar.ActiveFashionResourcePath.EndsWith(
                    "manaka_selector_131_animated",
                    StringComparison.Ordinal) &&
                switchedAvatar.ActiveFashionRoles.Contains("body"),
                "fashionSetCloth(131) updated slot 3 state without applying " +
                "the m_01_504 visual component.");
            Submit(
                input,
                page,
                "fashionSetCoatEquip(equip: 1, girl: 0)");
            Submit(
                input,
                page,
                "fashionSetCloth(variant: 0, selector: 106, girl: 0)");
            Submit(input, page, "on(girl: 0)");
            Submit(
                input,
                page,
                "fashionSetHairType(field04: 2, field02: 6, girl: 0)");
            Submit(
                input,
                page,
                "fashionSetHairColor(r: 10, g: 20, b: 30, girl: 0)");
            Submit(input, page, "fashionSetSuntan(level: 9, mode: 2, girl: 0)");
            Submit(input, page, "fashionCoordinate(context: 19, girl: 0)");
            Submit(input, page, "fashionSetLockMode(mode: 7, girl: 0)");
            Submit(input, page, "fashionCoordinate(context: 3, girl: 0)");
            Require(
                page.OriginalFashionState.Contains("RGB=30/20/10") &&
                page.OriginalFashionState.Contains("tan=2/3") &&
                page.OriginalFashionState.Contains("coord=19 lock=7"),
                "Instruction Debug did not expose the original Fashion state mirror.");
            Require(
                page.OriginalFashionDescriptor.Contains("body=m_01_112") &&
                page.OriginalFashionDescriptor.Contains("material.hairColor=30/20/10"),
                "Instruction Debug did not expose the composed Fashion descriptor.");
            RequireButton("Fashion View").onClick.Invoke();
            Require(
                page.OriginalFashionState.Contains("原版组件 descriptor") &&
                page.OriginalFashionState.Contains("组件 G0: 无变化"),
                "Instruction Debug Fashion view did not show the latest component diff.");
            var avatar = UnityEngine.Object.FindObjectOfType<
                LovePlusCharacterAvatarController>();
            Require(
                avatar != null &&
                avatar.ActiveFashionRoles.Contains("body") &&
                avatar.ActiveFashionRoles.Contains("lower_06") &&
                avatar.ActiveFashionRoles.Contains("hair") &&
                avatar.ActiveVisual.GetComponentsInChildren<Renderer>(true)
                    .Count(value =>
                        value.gameObject.activeInHierarchy &&
                        value.transform.parent != null &&
                        value.transform.parent.name.StartsWith(
                            "Fashion slot hair",
                            StringComparison.Ordinal)) == 5,
                "Instruction Debug did not compose Manaka cloth 106 and " +
                "hair selector 6 on the persistent avatar.");
        }

        private static void ValidatePreviewControls(
            LovePlusInstructionDebugPage page)
        {
            page.ResetPreviewView();
            var baselinePosition = page.PreviewCameraPosition;
            var baselineSize = page.PreviewOrthographicSize;
            page.ZoomPreviewByFactor(0.8f);
            Require(
                page.PreviewOrthographicSize < baselineSize,
                "Instruction Debug zoom-in control did not enlarge the character.");
            page.PanPreview(new Vector2(30f, -20f));
            Require(
                Vector3.Distance(page.PreviewCameraPosition, baselinePosition) > 0.001f,
                "Instruction Debug drag control did not pan the preview.");
            var baselineRotation = page.PreviewCharacterRotation;
            RequireButton("Preview Drag Mode").onClick.Invoke();
            Require(
                page.IsPreviewRotationMode,
                "Instruction Debug did not enter character rotation mode.");
            page.RotatePreview(new Vector2(30f, 0f));
            Require(
                Quaternion.Angle(page.PreviewCharacterRotation, baselineRotation) > 1f,
                "Instruction Debug rotation mode did not turn the character.");
            page.ResetPreviewView();
            Require(
                Vector3.Distance(page.PreviewCameraPosition, baselinePosition) < 0.0001f &&
                Mathf.Abs(page.PreviewOrthographicSize - baselineSize) < 0.0001f &&
                Quaternion.Angle(page.PreviewCharacterRotation, baselineRotation) < 0.01f,
                "Instruction Debug reset did not restore the camera and character facing.");

            page.FrameWholeCharacter();
            Require(
                page.PreviewOrthographicSize > 0f,
                "Instruction Debug whole-body framing did not produce a valid frame.");
            RequireButton("Immersive Preview").onClick.Invoke();
            Require(
                page.IsImmersivePreview &&
                !page.transform.Find("Execution Status").gameObject.activeSelf &&
                !page.transform.Find("Original Fashion State").gameObject.activeSelf &&
                !page.transform.Find("Command Input").gameObject.activeSelf,
                "Instruction Debug immersive mode did not hide its overlays.");
            RequireButton("Immersive Preview").onClick.Invoke();
            Require(
                !page.IsImmersivePreview &&
                page.transform.Find("Execution Status").gameObject.activeSelf &&
                page.transform.Find("Original Fashion State").gameObject.activeSelf &&
                page.transform.Find("Command Input").gameObject.activeSelf,
                "Instruction Debug did not restore its overlays after immersive mode.");
            page.ResetPreviewView();
        }

        private static void Submit(
            InputField input,
            LovePlusInstructionDebugPage page,
            string command)
        {
            page.CommandText = command;
            input.onEndEdit.Invoke(command);
            Require(
                string.IsNullOrEmpty(page.CommandText),
                "Command input was not cleared after submission.");
        }

        private static void ValidatePresentation()
        {
            var background = UnityEngine.Object.FindObjectOfType<
                LovePlusBackgroundPresentationController>();
            var camera = UnityEngine.Object.FindObjectOfType<
                LovePlusCameraPresentationController>();
            var screen = UnityEngine.Object.FindObjectOfType<UnityScenarioScreenSink>();
            var eventSprite = UnityEngine.Object.FindObjectOfType<
                LovePlusEventSpritePresentationController>();
            var eventBackgroundSprite = UnityEngine.Object.FindObjectOfType<
                LovePlusEventBackgroundSpritePresentationController>();
            Require(
                background?.Current?.RequestedSelector == 55u,
                "setBackGround did not update the real presentation controller.");
            Require(
                camera != null && camera.CurrentSelector == 0u,
                "camSetType did not update the real camera controller.");
            Require(
                screen != null && screen.OverlayAlpha < 0.01f,
                "fadein did not clear the real screen fade overlay.");
            Require(
                eventSprite?.Current?.RequestedSelector == 0x53u &&
                eventSprite.Current.Girl == 2u,
                "startEventSprite did not resolve the requested event sprite.");
            Require(
                eventBackgroundSprite?.CurrentSelector == 48u &&
                eventBackgroundSprite.CurrentAsset == "rgba8_evg_300" &&
                eventBackgroundSprite.CurrentResourceId == 0x14f70027u &&
                eventBackgroundSprite.IsVisible,
                "startEventBgSprite did not activate selector 48.");
            var eventBackgroundRoot = Resources.FindObjectsOfTypeAll<RectTransform>()
                .FirstOrDefault(candidate => candidate.gameObject.name ==
                    "Recovered LovePlus Event Background Sprite");
            var eventBackgroundBackdrop = eventBackgroundRoot?.GetComponent<Image>();
            var eventBackgroundImages = eventBackgroundRoot?
                .GetComponentsInChildren<RawImage>(true);
            var eventBackgroundImage = eventBackgroundImages?.SingleOrDefault();
            Require(
                eventBackgroundRoot != null &&
                eventBackgroundRoot.GetComponent<CanvasGroup>() != null &&
                eventBackgroundBackdrop != null &&
                eventBackgroundBackdrop.color == Color.black &&
                !eventBackgroundBackdrop.raycastTarget &&
                eventBackgroundImage != null &&
                eventBackgroundImage.texture != null &&
                eventBackgroundImage.texture.name == "rgba8_evg_300" &&
                eventBackgroundImage.texture.wrapMode == TextureWrapMode.Clamp,
                "Recovered EventBgSprite image is not renderable.");
            var nativeUv = eventBackgroundImage.uvRect;
            Require(
                Mathf.Approximately(nativeUv.x, 0f) &&
                Mathf.Approximately(nativeUv.y, 106f / 256f) &&
                Mathf.Approximately(nativeUv.width, 240f / 256f) &&
                Mathf.Approximately(nativeUv.height, 150f / 256f),
                "EventBgSprite does not crop the TEXI padding to 240x150.");
            var eventBackgroundAspect = eventBackgroundImage.GetComponent<
                AspectRatioFitter>();
            Require(
                eventBackgroundAspect != null &&
                eventBackgroundAspect.aspectMode ==
                    AspectRatioFitter.AspectMode.FitInParent &&
                Mathf.Approximately(eventBackgroundAspect.aspectRatio, 240f / 150f),
                "EventBgSprite does not preserve the original 240:150 aspect ratio.");
            var eventSpriteRoot = Resources.FindObjectsOfTypeAll<RectTransform>()
                .FirstOrDefault(candidate =>
                    candidate.gameObject.name == "Recovered LovePlus Event Sprite");
            var eventSpriteBackdrop = eventSpriteRoot?.GetComponent<Image>();
            var eventSpriteImage = eventSpriteRoot?
                .Find("Event Sprite Image")?
                .GetComponent<Image>();
            Require(
                eventSpriteImage != null &&
                eventSpriteImage.sprite != null &&
                eventSpriteImage.gameObject.activeInHierarchy,
                "Resolved event sprite is not renderable in the instruction preview.");
            Require(
                Mathf.Approximately(eventSpriteImage.sprite.rect.x, 0f) &&
                Mathf.Approximately(eventSpriteImage.sprite.rect.y, 0f) &&
                Mathf.Approximately(eventSpriteImage.sprite.rect.width, 384f) &&
                Mathf.Approximately(eventSpriteImage.sprite.rect.height, 512f) &&
                eventSpriteImage.sprite.texture.width == 512 &&
                eventSpriteImage.sprite.texture.height == 512 &&
                eventSpriteImage.sprite.texture.wrapMode == TextureWrapMode.Clamp,
                "Event sprite does not crop the TEXI padding to 384x512.");
            Require(
                eventSpriteBackdrop != null &&
                eventSpriteBackdrop.sprite == null &&
                eventSpriteBackdrop.color == Color.black &&
                !eventSpriteBackdrop.raycastTarget,
                "Event sprite does not have a non-blocking full-screen black backdrop.");
            var eventSpriteAspect = eventSpriteImage.GetComponent<AspectRatioFitter>();
            Require(eventSpriteAspect != null &&
                eventSpriteAspect.aspectMode == AspectRatioFitter.AspectMode.EnvelopeParent &&
                Mathf.Approximately(eventSpriteAspect.aspectRatio, 384f / 512f),
                "Event sprite image is not aspect-fitted across the full black viewport.");
            var dialogueRoot = Resources.FindObjectsOfTypeAll<RectTransform>()
                .FirstOrDefault(candidate => candidate.gameObject.name == "Dialogue UI");
            var eventCanvasLayer = RequireCanvasLayer(eventSpriteRoot);
            var eventBackgroundCanvasLayer = RequireCanvasLayer(eventBackgroundRoot);
            var dialogueCanvasLayer = RequireCanvasLayer(dialogueRoot);
            Require(
                eventCanvasLayer.parent == dialogueCanvasLayer.parent &&
                eventCanvasLayer.GetSiblingIndex() < dialogueCanvasLayer.GetSiblingIndex(),
                "Event sprite layer would cover the dialogue HUD.");
            Require(
                eventBackgroundCanvasLayer.parent == dialogueCanvasLayer.parent &&
                eventBackgroundCanvasLayer.GetSiblingIndex() <
                    dialogueCanvasLayer.GetSiblingIndex(),
                "Event background sprite layer would cover the dialogue HUD.");
        }

        private static Button RequireButton(string name, string parentName = null)
        {
            var result = Resources.FindObjectsOfTypeAll<Button>()
                .FirstOrDefault(candidate =>
                    candidate.name == name &&
                    candidate.gameObject.activeInHierarchy &&
                    (parentName == null || candidate.transform.parent?.name == parentName));
            return result ?? throw new InvalidOperationException(
                $"Active button not found: {parentName ?? "*"}/{name}");
        }

        private static InputField RequireInputField(string name)
        {
            var result = Resources.FindObjectsOfTypeAll<InputField>()
                .FirstOrDefault(candidate =>
                    candidate.name == name &&
                    candidate.gameObject.activeInHierarchy);
            return result ?? throw new InvalidOperationException(
                $"Active input field not found: {name}");
        }

        private static RectTransform RequireCanvasLayer(RectTransform rect)
        {
            Require(rect != null, "Expected UI layer is missing.");
            var layer = rect;
            while (layer.parent != null && layer.parent.GetComponent<Canvas>() == null)
            {
                layer = layer.parent as RectTransform;
                Require(layer != null, "UI layer is not under a RectTransform canvas.");
            }
            Require(
                layer.parent != null && layer.parent.GetComponent<Canvas>() != null,
                "UI layer is not attached to a canvas.");
            return layer;
        }

        private static bool ActiveButtonExists(string name) =>
            Resources.FindObjectsOfTypeAll<Button>()
                .Any(candidate =>
                    candidate.name == name &&
                    candidate.gameObject.activeInHierarchy);

        private static void RequireLogImmediatelyAboveInput(InputField input)
        {
            var status = Resources.FindObjectsOfTypeAll<RectTransform>()
                .FirstOrDefault(candidate =>
                    candidate.name == "Execution Status" &&
                    candidate.gameObject.activeInHierarchy);
            Require(status != null, "Execution status panel is not visible.");
            var inputCorners = new Vector3[4];
            var statusCorners = new Vector3[4];
            input.GetComponent<RectTransform>().GetWorldCorners(inputCorners);
            status.GetWorldCorners(statusCorners);
            var canvas = input.GetComponentInParent<Canvas>();
            var gap = (statusCorners[0].y - inputCorners[1].y) /
                (canvas != null ? canvas.scaleFactor : 1f);
            Require(
                gap >= -0.01f && gap <= 8f,
                $"Execution status is not immediately above input; gap={gap}.");
        }

        private static Vector3[] BakedWorldVertices(
            GameObject root,
            Func<Renderer, bool> predicate = null)
        {
            return root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
                .Where(renderer => predicate == null || predicate(renderer))
                .SelectMany(renderer =>
                {
                    var mesh = new Mesh();
                    renderer.BakeMesh(mesh, true);
                    var vertices = mesh.vertices
                        .Select(renderer.transform.TransformPoint)
                        .ToArray();
                    UnityEngine.Object.Destroy(mesh);
                    return vertices;
                })
                .ToArray();
        }

        private static float MinimumDistance(Vector3[] left, Vector3[] right)
        {
            var result = float.PositiveInfinity;
            foreach (var a in left)
            {
                foreach (var b in right)
                {
                    result = Mathf.Min(result, Vector3.Distance(a, b));
                }
            }
            return result;
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void Advance(double delay)
        {
            stage++;
            nextActionTime = EditorApplication.timeSinceStartup + delay;
        }

        private static void Finish()
        {
            EditorApplication.update -= Tick;
            stopping = true;
            EditorApplication.isPlaying = false;
        }
    }
}
