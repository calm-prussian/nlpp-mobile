using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;
using LovePlus.Models;
using LovePlus.Content;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverFoodPresentationSmokeTest
    {
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        public static void RunFromCommandLine()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.isPlaying = true;
        }

        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnPlayMode;
            Run();
        }

        private static async void Run()
        {
            var root = new GameObject("Original food presentation test");
            var cameraObject = new GameObject("Food camera");
            var lightObject = new GameObject("Food light");
            LovePlusLoverFoodPresenter presenter = null;
            LovePlusLoverFoodManagerState owner = null;
            RenderTexture render = null;
            var exit = 1;
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.12f, .14f, .18f);
                camera.transform.position = new Vector3(0, 1.4f, -.15f);
                camera.transform.LookAt(new Vector3(0, 1.04f, .5f));
                camera.nearClipPlane = .01f;
                camera.farClipPlane = 5;
                camera.fieldOfView = 42;
                lightObject.AddComponent<Light>().type = LightType.Directional;
                lightObject.transform.rotation = Quaternion.Euler(40, -30, 0);
                var inventory = LovePlusLoverItemInventory.CreateNew();
                presenter = new LovePlusLoverFoodPresenter(root.transform, null, new GLTFast.UninterruptedDeferAgent());
                owner = new LovePlusLoverFoodManagerState(inventory, 0, _ => { }, _ => { }, () => { });
                owner.BeginInitialize();
                await presenter.InitializeAsync(owner, owner.PendingTicket);
                var output = Path.GetFullPath("build/food-presentation-ui/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(output);
                render = new RenderTexture(800, 600, 24);
                camera.targetTexture = render;
                Capture(camera, render, Path.Combine(output, "preload-only.png"));
                var preloadVisible = Visible(root);
                File.WriteAllText(Path.Combine(output, "preload-report.json"), Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    initialResources = owner.InitialResources,
                    visibleRenderers = preloadVisible,
                    rendererNames = root.GetComponentsInChildren<Renderer>(true)
                        .Where(value => value.enabled && value.gameObject.activeInHierarchy).Select(value => value.name).ToArray(),
                    matchesOriginalNoScene = preloadVisible == 0,
                    probeOnly = Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_PRELOAD_PROBE_ONLY") == "1"
                }, Newtonsoft.Json.Formatting.Indented));
                if (Environment.GetEnvironmentVariable("LOVEPLUS_FOOD_PRELOAD_PROBE_ONLY") == "1")
                {
                    Debug.Log("LOVEPLUS_FOOD_PRELOAD_PROBE visible=" + preloadVisible + " output=" + output);
                    exit = 0; return;
                }
                if (preloadVisible != 0) throw new InvalidOperationException("Resource initialization rendered food before a foodset existed.");
                var cases = 0;
                foreach (var girl in new uint[] { 0, 1, 2 })
                foreach (var food in new uint[] { 1, 316, 500 })
                {
                    owner.BeginInitialize(girl);
                    await presenter.InitializeAsync(owner, owner.PendingTicket);
                    if (Visible(root) != 0) throw new InvalidOperationException("Repeated resource initialization left visible preload models.");
                    owner.BeginFoodset(food);
                    var pending = owner.PendingTicket;
                    if (pending == null || owner.Dishes.Any(d => d.PresentationReady))
                        throw new InvalidOperationException("Food reported presentation before its resources loaded.");
                    await presenter.ShowFoodsetAsync(owner, pending);
                    var expectedParts = owner.Dishes.Sum(d => (d.Parts.Any(p => !p.IsBody) ? 1 : 0) + (d.Parts.Any(p => p.IsBody) ? 1 : 0));
                    if (owner.PendingTicket != null || !owner.Dishes.All(d => d.PresentationReady) || presenter.PresentedPartCount != expectedParts)
                        throw new InvalidOperationException($"Food models did not match 0x264d94 single-part instantiation: presented={presenter.PresentedPartCount} expected={expectedParts}.");
                    var before = Visible(root);
                    Capture(camera, render, Path.Combine(output, $"girl-{girl}-food-{food}-whole.png"));
                    if (before == 0) throw new InvalidOperationException("Loaded food has no visible meshes.");
                    VerifyTableOffset(owner, presenter, girl, camera, render, output, food);
                    owner.SetFoodPartsVisible(0, false);
                    if (Visible(root) >= before) throw new InvalidOperationException("Native741 did not hide actual edible models.");
                    owner.SetFoodPartsVisible(0, true);
                    if (Visible(root) != before) throw new InvalidOperationException("Native741 did not restore actual edible models.");
                    owner.Consume(0, 1);
                    var after = Visible(root);
                    if (after >= before) throw new InvalidOperationException("Original META portion did not hide its meshes.");
                    Capture(camera, render, Path.Combine(output, $"girl-{girl}-food-{food}-bite.png"));
                    owner.Consume(0, 0xffff);
                    if (Visible(root) != before) throw new InvalidOperationException("Original reset did not restore the food portion.");
                    cases++;
                }
                // Cultural festival grilled corn (foodset 255 / element 171): descriptor keeps both
                // _00 and _10 from 0x25d898, while 0x264d94 instantiates only _00 in Foodset.
                owner.BeginInitialize(0);
                await presenter.InitializeAsync(owner, owner.PendingTicket);
                owner.BeginFoodset(255);
                await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                var cornNames = root.GetComponentsInChildren<LovePlusModelIdentity>(true).Select(v => v.gameObject.name).ToArray();
                if (owner.Dishes.Count != 1 || owner.Dishes[0].Parts.Count != 2 || presenter.PresentedPartCount != 1 ||
                    !cornNames.Any(n => n.Contains("i_food_170__00__i_food_170_00")) ||
                    cornNames.Any(n => n.Contains("i_food_170__10__i_food_170_10")))
                    throw new InvalidOperationException("Foodset 255 must instantiate only i_food_170__00 (0x264d94), got: " + string.Join(", ", cornNames));
                var cornBefore = Visible(root);
                owner.Consume(0, 1);
                if (Visible(root) >= cornBefore) throw new InvalidOperationException("Foodset 255 portion consume did not hide meshes.");
                owner.Consume(0, 0xffff);
                if (Visible(root) != cornBefore) throw new InvalidOperationException("Foodset 255 portion reset did not restore meshes.");

                // Same body geometry with the cooking-equipment texture variant.
                foreach (var item in Enumerable.Range(418, 12)) inventory.SetStatus((uint)item, 6);
                owner.BeginFoodset(316);
                await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                Capture(camera, render, Path.Combine(output, "equipment-variant.png"));
                var cloneCommands = LovePlusNativeCommands.CreateDefault(null);
                var cloneVm = new ScenarioRuntime(new ScenarioGameState(), cloneCommands) { RejectGenericPortableCommands = true };
                owner.Configure(cloneCommands, cloneVm);
                owner.BeginInitialize(0);
                await presenter.InitializeAsync(owner, owner.PendingTicket);
                owner.BeginFoodset(405); // Original genre13 container includes META1271/1272.
                ExecuteFoodNative(cloneVm, 744, 0);
                var earlyClone = owner.Dishes[0].BodyClone;
                if (earlyClone == null || earlyClone.ParentPresent || presenter.BodyCloneCount != 0)
                    throw new InvalidOperationException("Early744 must retain a body wrapper without inventing a live parent/model.");
                await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                if (!ReferenceEquals(owner.Dishes[0].BodyClone, earlyClone) || presenter.BodyCloneCount != 0)
                    throw new InvalidOperationException("Foodset loading invented a deferred render for the earlier parentless clone.");
                var beforeClone = Visible(root);
                ExecuteFoodNative(cloneVm, 744, 0);
                if (presenter.BodyCloneCount != 1 || Visible(root) <= beforeClone)
                    throw new InvalidOperationException("Native744 did not synchronously clone the loaded body model.");
                var clonedRoot = root.GetComponentsInChildren<Transform>().Single(value => value.name == "Original dish body clone");
                if (clonedRoot.parent.name != "Original foodset root" || Vector3.Distance(clonedRoot.localPosition, new Vector3(-owner.Dishes[0].Position[0], owner.Dishes[0].Position[1], owner.Dishes[0].Position[2]) * .01f) > .00001f)
                    throw new InvalidOperationException("Cloned body must snapshot current TRS under the original foodset parent.");
                var liveDishRoot = root.GetComponentsInChildren<Transform>().Single(value => value.name == "Original dish TRS");
                var clonedPosition = clonedRoot.localPosition;
                var clonedRotation = clonedRoot.localRotation;
                var originalDishPosition = owner.Dishes[0].Position.ToArray();
                var originalDishRotation = owner.Dishes[0].Rotation.ToArray();
                ExecuteFoodNative(cloneVm, 755, FloatWord(30), FloatWord(20), FloatWord(10), 0);
                ExecuteFoodNative(cloneVm, 756, FloatWord(60), FloatWord(50), FloatWord(40), 0);
                var expectedRotation = Quaternion.AngleAxis(-60, Vector3.forward) *
                    Quaternion.AngleAxis(-50, Vector3.up) * Quaternion.AngleAxis(40, Vector3.right);
                if (Vector3.Distance(liveDishRoot.localPosition, new Vector3(-.1f, .2f, .3f)) > .00001f ||
                    Quaternion.Angle(liveDishRoot.localRotation, expectedRotation) > .0001f ||
                    Vector3.Distance(clonedRoot.localPosition, clonedPosition) > .00001f ||
                    Quaternion.Angle(clonedRoot.localRotation, clonedRotation) > .0001f)
                    throw new InvalidOperationException("Native755/756 bypassed the live TRS or changed the independent clone snapshot.");
                ExecuteFoodNative(cloneVm, 755, FloatWord(originalDishPosition[2]), FloatWord(originalDishPosition[1]), FloatWord(originalDishPosition[0]), 0);
                ExecuteFoodNative(cloneVm, 756, FloatWord(originalDishRotation[2] * Mathf.Rad2Deg), FloatWord(originalDishRotation[1] * Mathf.Rad2Deg), FloatWord(originalDishRotation[0] * Mathf.Rad2Deg), 0);
                owner.SetBodyMeshVisible(0, 1271, false);
                owner.SetBodyMeshVisible(0, 1272, true);
                if (Visible(root) != beforeClone)
                    throw new InvalidOperationException("Native754 body and clone masks were not complementary.");
                Capture(camera, render, Path.Combine(output, "body-clone-complementary.png"));
                ExecuteFoodNative(cloneVm, 745, 0);
                owner.SetBodyMeshVisible(0, 1271, true);
                owner.SetBodyMeshVisible(0, 1272, true);
                if (presenter.BodyCloneCount != 0 || Visible(root) != beforeClone)
                    throw new InvalidOperationException("Native745/754 did not release clone and restore body.");
                ExecuteFoodNative(cloneVm, 744, 0); // Replacement foodset must also release any live clone.
                owner.BeginFoodset(629); // Original row629 is an empty meal, not missing resources.
                await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                if (owner.PendingTicket != null || presenter.PresentedPartCount != 0 || presenter.BodyCloneCount != 0)
                    throw new InvalidOperationException("Original empty meal did not clear the previous food.");
                var scan = LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath);
                if (!LovePlusModelDebugLibrary.TryCreate(scan, out var library, out var libraryError))
                    throw new InvalidDataException(libraryError);
                owner.TemporaryRequested += () => { }; // Explicit renderer is awaited below.
                camera.transform.position = new Vector3(0, 1.2f, 3f);
                camera.transform.LookAt(new Vector3(0, 1f, 0));
                foreach (var girl in new uint[] { 0, 1, 2 })
                {
                    using (var actor = await LovePlusLoadedDebugModel.LoadAsync(library.Find(new[] { "manaka", "rinko", "nene" }[girl]),
                        root.transform, 0, System.Threading.CancellationToken.None, new GLTFast.UninterruptedDeferAgent()))
                    {
                        var commands = LovePlusNativeCommands.CreateDefault(null);
                        var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                        owner.Configure(commands, vm);
                        //The real new Process must receive initialization/key
                        //registration after binding; old KVS slots never move.
                        owner.BeginInitialize(girl);
                        await presenter.InitializeAsync(owner, owner.PendingTicket);
                        presenter.BindCharacter(() => actor.Container);
                        owner.BindRegisteredLoadWait(_ =>
                        {
                            if (!vm.RegisteredAsyncCommands.Contains(661u))
                                throw new InvalidOperationException("Lunchbox consumer ran before original661 registration.");
                            LovePlusFoodDrawCommands.TryCreateRegisteredLoadWait(vm, out var wait); return wait;
                        });
                        if (vm.Start(LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                            LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(661, 0, 0),
                            LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(1, 1))) != ScenarioRuntimeStatus.Suspended ||
                            owner.FoodsetPresentationReady || !LovePlusFoodDrawCommands.IsFoodsetLoadPending(vm))
                            throw new InvalidOperationException("Actual661 did not wait for the existing FoodPresenter resources.");
                        var waitTicket = vm.PendingTicket;
                        await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                        var waitComplete = LovePlusFoodDrawCommands.IsRegisteredLoadWaitComplete(vm, waitTicket);
                        var resumed = waitComplete ? vm.Resume(waitTicket, 1) : vm.Status;
                        if (!waitComplete || resumed != ScenarioRuntimeStatus.Completed || vm.RegisteredAsyncCommands.Count != 0 ||
                            !owner.FoodsetPresentationReady || presenter.PresentedPartCount == 0 || Visible(root) == 0)
                            throw new InvalidOperationException("Real FoodPresenter completion did not continue661/native1: " +
                                $"girl={girl} complete={waitComplete} status={resumed} registered={vm.RegisteredAsyncCommands.Count} " +
                                $"ready={owner.FoodsetPresentationReady} parts={presenter.PresentedPartCount} visible={Visible(root)} error={vm.Error}");
                        Capture(camera, render, Path.Combine(output, $"girl-{girl}-native661-presenter-ready.png"));
                        owner.LinkFoodset(31);
                        owner.SetFoodsetTransform(0, 0, 0, 0, 0, 0);
                        var bone = root.GetComponentsInChildren<LovePlusFoodBoneAttachment>().Single(value => value.name == "Original foodset bone");
                        var dishRoot = bone.transform.Find("Original bone affine right factor/Original foodset root");
                        if (dishRoot == null || !dishRoot.gameObject.activeSelf) throw new InvalidOperationException("Lunchbox has no real bone parent.");
                        var originalPosition = dishRoot.position;
                        actor.Container.transform.position += new Vector3(.02f, 0, 0);
                        bone.Sample();
                        if (Vector3.Distance(dishRoot.position - originalPosition, new Vector3(.02f, 0, 0)) > .00001f)
                            throw new InvalidOperationException("Lunchbox did not follow the character's actual original bone.");
                        ExecuteFoodNative(vm, 625, 0);
                        if (dishRoot.gameObject.activeSelf) throw new InvalidOperationException("Native625 failed to hide the complete foodset.");
                        ExecuteFoodNative(vm, 625, 1);
                        Capture(camera, render, Path.Combine(output, $"girl-{girl}-lunchbox-attached.png"));
                        ExecuteFoodNative(vm, 698);
                        if (bone.enabled) throw new InvalidOperationException("Native698 left the foodset tracking its former character.");
                        actor.Container.transform.position -= new Vector3(.02f, 0, 0);
                        ExecuteFoodNative(vm, 697, 31);
                        owner.BeginFoodset(316);
                        if (!owner.FoodsetLinked || owner.FoodsetBone != 31)
                            throw new InvalidOperationException("Model teardown cleared697 before original state8 completion.");
                        await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                        if (owner.FoodsetLinked || owner.FoodsetBone != 31 || root.GetComponentsInChildren<LovePlusFoodBoneAttachment>(true)
                            .Any(value => value.name == "Original foodset bone" && value.enabled && value.gameObject.activeInHierarchy))
                            throw new InvalidOperationException("Original569 state8 did not unlink the newly created foodset while preserving its token.");
                        var firstDish = owner.Dishes.First(value => value.IsVisible);
                        var savedPosition = firstDish.Position.ToArray();
                        foreach (var dishBone in new[] { 31, 43 })
                        {
                            owner.SetDishParent(0, dishBone);
                            owner.SaveDishTransform(0);
                            ExecuteFoodNative(vm, 755, 0, 0, 0, 0);
                            ExecuteFoodNative(vm, 756, 0, 0, 0, 0);
                            var dishFollower = root.GetComponentsInChildren<LovePlusFoodBoneAttachment>().Single(value => value.name == "Original dish bone");
                            var attachedDish = dishFollower.transform.Find("Original bone affine right factor/Original dish TRS");
                            if (attachedDish == null) throw new InvalidOperationException("Native753 dish has no actual affine bone parent.");
                            var beforeDishPosition = attachedDish.position;
                            actor.Container.transform.position += new Vector3(.03f, 0, 0);
                            dishFollower.Sample();
                            if (Vector3.Distance(attachedDish.position - beforeDishPosition, new Vector3(.03f, 0, 0)) > .00001f)
                                throw new InvalidOperationException("Dish did not follow its actual character bone.");
                            Capture(camera, render, Path.Combine(output, $"girl-{girl}-dish-bone-{dishBone}.png"));
                            owner.SetDishParent(0, -1);
                            owner.RestoreDishTransform(0);
                            if (attachedDish.parent.name != "Original foodset root" || dishFollower.enabled || !firstDish.Position.SequenceEqual(savedPosition))
                                throw new InvalidOperationException("Native753/743 did not restore foodset parent and saved TRS.");
                            actor.Container.transform.position -= new Vector3(.03f, 0, 0);
                        }
                        foreach (var selector in new[] { 175, 185 })
                        {
                            owner.BeginFoodset(selector == 175 ? 316u : 405u);
                            await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                            LovePlus.Scenario.Editor.FoodTableOffsetFormalFlowSmokeTest.Verify(owner, girl, selector, stage =>
                            {
                                var actualRoot = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot",
                                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(presenter);
                                if (actualRoot == null || Math.Abs(actualRoot.localPosition.y - owner.FoodsetPosition[1] * .01f) > .000001f ||
                                    Quaternion.Angle(actualRoot.localRotation, Quaternion.identity) > .0001f || actualRoot.localScale != Vector3.one)
                                    throw new InvalidOperationException("Original p9701080 bypassed/doubled the real Presenter transform.");
                                Capture(camera, render, Path.Combine(output, $"girl-{girl}-{stage}.png"));
                            });
                        }
                        //The formal1080 component above deliberately binds its
                        //own VM. Restore this real presentation VM before
                        //dispatching623; the old registration must be retired.
                        commands = LovePlusNativeCommands.CreateDefault(null);
                        vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                        owner.Configure(commands, vm);
                        owner.BeginInitialize(girl);
                        await presenter.InitializeAsync(owner, owner.PendingTicket);
                        owner.BeginFoodset(316);
                        await presenter.ShowFoodsetAsync(owner, owner.PendingTicket);
                        for (var field = 0u; field < 3; field++)
                        {
                            ExecuteFoodNative(vm, 623, field, 0, 1);
                            if (vm.RegisteredAsyncCommands.Count != 0)
                                throw new InvalidOperationException("Native623 must not register a new asynchronous wait.");
                            await presenter.ShowTemporaryAsync(owner, owner.PendingTicket, () => actor.Container);
                            if (owner.PendingTicket != null || !owner.TemporaryFood.PresentationReady ||
                                presenter.TemporaryPartCount != owner.TemporaryFood.ModelIds.Count)
                                throw new InvalidOperationException("Temporary food did not bind its actual actor bones.");
                            if (presenter.TemporaryPieceVisible)
                                throw new InvalidOperationException("Original piece must start hidden.");
                            ExecuteFoodNative(vm, 624, 1);
                            if (owner.TemporaryFood.PieceModelId != 0 && !presenter.TemporaryPieceVisible)
                                throw new InvalidOperationException("Native624 did not show the original food piece.");
                            owner.SetPieceType(1);
                            owner.ChangePieceLength(18, 0);
                            Capture(camera, render, Path.Combine(output, $"girl-{girl}-temporary-{field}.png"));
                            ExecuteFoodNative(vm, 573, uint.MaxValue);
                            var retainedCount = vm.ProcessKvs.Read(LovePlusLoverFoodManagerState.RemainingPiecesHash);
                            ExecuteFoodNative(vm, 623, 0);
                            ExecuteFoodNative(vm, 573, uint.MaxValue);
                            if (presenter.TemporaryPartCount != 0 || presenter.TemporaryPieceVisible)
                                throw new InvalidOperationException("Temporary release left an attached food model.");
                            if (vm.ProcessKvs.Read(LovePlusLoverFoodManagerState.RemainingPiecesHash) != retainedCount)
                                throw new InvalidOperationException("Real623 release lost the retained temporary portion counters.");
                        }
                        //Start two real resource consumers without awaiting the
                        //first. Its cancellation/late catch must own only its
                        //resources and must never clear the replacement.
                        ExecuteFoodNative(vm, 623, 2, 0, 1);
                        var oldTemporary = presenter.ShowTemporaryAsync(owner, owner.PendingTicket, () => actor.Container);
                        ExecuteFoodNative(vm, 623, 2, 0, 1);
                        var replacement = owner.TemporaryFood;
                        await presenter.ShowTemporaryAsync(owner, owner.PendingTicket, () => actor.Container);
                        try { await oldTemporary; } catch (OperationCanceledException) { }
                        if (!ReferenceEquals(owner.TemporaryFood, replacement) || !replacement.PresentationReady ||
                            presenter.TemporaryPartCount != replacement.ModelIds.Count)
                            throw new InvalidOperationException("Late temporary load cleanup damaged the replacement renderer.");
                        Capture(camera, render, Path.Combine(output, $"girl-{girl}-temporary-replacement.png"));
                        ExecuteFoodNative(vm, 623, 0);
                    }
                }
                owner.Release();
                if (presenter.PresentedPartCount != 0 || Visible(root) != 0)
                    throw new InvalidOperationException("Food release left live renderers.");
                Debug.Log("LOVEPLUS_FOOD_PRESENTATION_OK: " + cases + " girl/meal loads, actual META bite/reset, equipment texture and release; " + output);
                exit = 0;
            }
            catch (Exception error) { Debug.LogError("LOVEPLUS_FOOD_PRESENTATION_FAILED: " + error); }
            finally
            {
                presenter?.Dispose(); owner?.Dispose();
                cameraObject.GetComponent<Camera>().targetTexture = null;
                if (render != null) { render.Release(); UnityEngine.Object.DestroyImmediate(render); }
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(lightObject);
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(exit);
            }
        }

        private static void ExecuteFoodNative(ScenarioRuntime vm, int native, params uint[] arguments)
        {
            if (vm.Start(LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Program(
                LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(native, 0, arguments))) != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Actual food native failed: " + native + ": " + vm.Error);
        }
        private static uint FloatWord(float value) => unchecked((uint)BitConverter.SingleToInt32Bits(value));

        private static void VerifyTableOffset(LovePlusLoverFoodManagerState owner, LovePlusLoverFoodPresenter presenter,
            uint girl, Camera camera, RenderTexture render, string output, uint food)
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState(); var before = state.CaptureRandomState();
            var vm = new ScenarioRuntime(state, commands) { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var scene = new LovePlusFoodTableOffsetCommands.Scene(); scene.ObserveFoodDraw(owner);
            LovePlusFoodTableOffsetCommands.Bind(vm, new LovePlusFoodTableOffsetCommands.Inputs
            { FoodDraw = () => scene.FoodDraw, CurrentGirl = () => girl, PublishCurrentGirl = scene.PublishCurrentGirl });
            var root = (Transform)typeof(LovePlusLoverFoodPresenter).GetField("foodsetRoot",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(presenter);
            if (root == null || root.GetComponentsInChildren<Renderer>().Length == 0)
                throw new InvalidOperationException("1080 graphical check has no actual loaded food renderer.");
            owner.SetFoodsetTransform(0, 7, 0, 30, 40, 50);
            root.localScale = new Vector3(2, 3, 4); //Controlled pre-command TRS, not a fake food model.
            var call = LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(1080, 0, 1);
            if (vm.Start(LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Program(call)) != ScenarioRuntimeStatus.Completed ||
                root.localPosition != Vector3.zero || Quaternion.Angle(root.localRotation, Quaternion.identity) > .0001f || root.localScale != Vector3.one)
                throw new InvalidOperationException("1080(nonzero) did not update the actual Presenter root Y/rotation/scale: " + vm.Error);
            var renderer = root.GetComponentsInChildren<Renderer>().First(r => r.enabled && r.gameObject.activeInHierarchy);
            var beforeY = renderer.bounds.center.y;
            Capture(camera, render, Path.Combine(output, $"native1080-girl-{girl}-food-{food}-ignore.png"));
            call = LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Call(1080, 0, 0);
            if (vm.Start(LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest.Program(call)) != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Original zero1080 failed in the real food presenter: " + vm.Error);
            var offset = LovePlusFoodTableOffsetCommands.OriginalTableOffset(girl) * .01f;
            if (Math.Abs(root.localPosition.y - offset) > .000001f ||
                Math.Abs(renderer.bounds.center.y - beforeY - offset) > .00001f || root.localScale != Vector3.one ||
                Quaternion.Angle(root.localRotation, Quaternion.identity) > .0001f || !before.SequenceEqual(state.CaptureRandomState()))
                throw new InvalidOperationException("Scene83 missed or doubled the actual food-renderer Y compensation.");
            Capture(camera, render, Path.Combine(output, $"native1080-girl-{girl}-food-{food}-restore.png"));
            //This output check reuses the existing loaded models. Original
            //p970175/185 qualification, character-bone motion and pixels are separate.
        }

        private static int Visible(GameObject root) => root.GetComponentsInChildren<Renderer>(true)
            .Count(value => value.enabled && value.gameObject.activeInHierarchy);

        private static void Capture(Camera camera, RenderTexture target, string path)
        {
            camera.Render();
            var previous = RenderTexture.active;
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                image.Apply();
                File.WriteAllBytes(path, image.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.DestroyImmediate(image); }
        }
    }
}
