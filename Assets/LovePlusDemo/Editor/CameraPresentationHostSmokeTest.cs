using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using LovePlus.Scenario.Editor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual CameraController/photography HUD components. Controlled
    /// preset, clock and minimal inactive Bootstrap root; no GPU pixel or natural
    /// eligibility claim, no application settings or player files are changed.</summary>
    public static class CameraPresentationHostSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            VerifyCamera(); VerifyScriptCamera(); VerifyPhotographyControls(); VerifyBootstrapRawAxis();
            VerifyBackdropAndVoiceAndShowcaseGuards();
            Debug.Log("LOVEPLUS_CAMERA_PRESENTATION_HOST_OK checks=" + checks +
                " actual-direct-selector-events/29/593-lookat-only/delay/restore/replacement/disable/9549039071037/HUD1110-hidden-and-callback-guard; controlled-owners=1 pixels=0 device=0");
        }
        private static LovePlusCameraPresetDocument Presets() => new LovePlusCameraPresetDocument
        {
            schema = LovePlusCameraPresetDocument.Schema, original_units_per_unity_unit = 100,
            selector_count = 452, entry_count = 1014, fallback = "selector_0_same_character_axis",
            entries = Enumerable.Range(0, 3).SelectMany(axis => Enumerable.Range(0, 338).Select(selector => new LovePlusCameraPresetData
            {
                selector = (uint)selector, character_axis = axis, asset = "controlled-cdb-pose",
                position_original_cm = new[] { 40f, 150f, 300f }, look_at_original_cm = new[] { 4f, 150f, 0f },
                field_of_view_degrees = 30, orientation_angle_a_degrees = 0, orientation_angle_b_degrees = 0
            })).ToArray()
        };
        private static void VerifyCamera()
        {
            var root = new GameObject("Native camera command component root");
            var cameraObject = new GameObject("Native camera");
            try
            {
                var native = cameraObject.AddComponent<Camera>(); native.aspect = .75f;
                var controller = cameraObject.AddComponent<LovePlusCameraPresentationController>();
                controller.Initialize(native, root.transform, Presets(), 0); controller.ConfigureNativeXReflection(() => false);
                var regular = 0; var direct = 0;
                controller.SelectorChanged += _ => regular++; controller.DirectSelectorChanged += _ => direct++;
                controller.SetCamera(0); regular = direct = 0;
                var state = new ScenarioGameState(); state.ReseedRandom(17);
                var commands = LovePlusNativeCommands.CreateDefault(null, camera: controller);
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
                { ProcessOwner = vm, CameraAxis = () => 0 });
                LovePlusReviewedStateQueryCommands.Bind(vm, new LovePlusReviewedStateQueryCommands.Inputs());
                Execute(vm, 28, 7);
                Need(regular == 0 && direct == 1 && (controller.CurrentSelector == 44 || controller.CurrentSelector == 45) &&
                    Execute(vm, 29) == 7, "28 did not use actual direct camera and29 reverse query.");
                var eye = native.transform.position; var initialRotation = native.transform.rotation;
                long now = 0; controller.NativeEffectClock = () => now;
                Execute(vm, 593, 0, 2, 4000, 800);
                Need(controller.HasNativeJump, "593 did not create the actual presentation effect.");
                now = 800000000; Invoke(controller, "LateUpdate");
                Need(controller.NativeJumpLookAtOffsetCentimeters == 0 && Quaternion.Angle(initialRotation, native.transform.rotation) < .0001f,
                    "593 applied displacement in the delay-reset frame.");
                now = 1050000000; Invoke(controller, "LateUpdate");
                Need(Vector3.Distance(native.transform.position, eye) < .00001f && controller.NativeJumpLookAtOffsetCentimeters < -1.4f &&
                    Quaternion.Angle(initialRotation, native.transform.rotation) > .1f, "593 moved eye/viewport rather than actual original look-at.");
                now = 4800000000; Invoke(controller, "LateUpdate");
                Need(!controller.HasNativeJump && Vector3.Distance(native.transform.position, eye) < .00001f &&
                    Quaternion.Angle(initialRotation, native.transform.rotation) < .0001f, "593 did not restore both baseline vectors.");
                Execute(vm, 593, 1000, 2, 4000, 0); now += 250000000; Invoke(controller, "LateUpdate");
                controller.SetCameraDirect(0);
                Need(!controller.HasNativeJump && Quaternion.Angle(initialRotation, native.transform.rotation) < .0001f,
                    "A direct camera replacement retained obsolete jump displacement.");
                Execute(vm, 593, 1000, 2, 4000, 0); now += 250000000; Invoke(controller, "LateUpdate");
                controller.enabled = false;
                // This entry runs in EditMode. As with the driven LateUpdate
                // above, invoke the real non-ExecuteAlways lifecycle callback.
                Invoke(controller, "OnDisable");
                Need(!controller.HasNativeJump && Quaternion.Angle(initialRotation, native.transform.rotation) < .0001f,
                    "A retired camera continued its old jump.");
            }
            finally { UnityEngine.Object.DestroyImmediate(cameraObject); UnityEngine.Object.DestroyImmediate(root); }
        }
        public static void RunScriptCameraFromCommandLine()
        {
            checks = 0;
            VerifyScriptCamera();
            Debug.Log("LOVEPLUS_SCRIPT_CAMERA_STUDIO_OK checks=" + checks);
        }

        private static void VerifyScriptCamera()
        {
            var root = new GameObject("Camera Studio effect fixture");
            var surface = new GameObject("Camera Studio component");
            try
            {
                var native = surface.AddComponent<Camera>(); native.aspect = .75f;
                var controller = surface.AddComponent<LovePlusCameraPresentationController>();
                controller.Initialize(native, root.transform, Presets(), 0);
                controller.ConfigureNativeXReflection(() => false);
                var commands = LovePlusNativeCommands.CreateDefault(null, camera: controller);
                var state = new LovePlusOrdinaryScenePresentationState();
                var process = new LovePlusLoverScriptProcessState();
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
                var inputs = new LovePlusCameraPresentationCommands.Inputs
                {
                    ProcessOwner = process, Studio = state, CameraAxis = () => 0, CanRemapOutdoorCamera = () => true,
                };
                LovePlusCameraPresentationCommands.Bind(runtime, inputs);
                LovePlusOrdinarySceneCommands.Bind(commands, state, controller.RestoreInteractionCamera, _ => { });
                Need(Execute(runtime, 1039) == 0, "A fresh C2 lost its original selector 0.");
                process.SetUmbrellaMode(2);
                Need(Execute(runtime, 26, 0x10055) == 1 && Execute(runtime, 1039) == 86,
                    "26 lost signed16, the original remap or C2 publication.");
                process.SetUmbrellaMode(1);
                Execute(runtime, 27, 0, 92);
                Execute(runtime, 28, 7);
                Need(controller.CurrentSelector != 92 && Execute(runtime, 1039) == 92,
                    "Temporary camera group overwrote the script C2 selector.");
                Execute(runtime, 516);
                Execute(runtime, 26, 93);
                Need(Execute(runtime, 815) == 92 && Execute(runtime, 1039) == 93,
                    "The C2 saved and current selectors are aliased.");
                Execute(runtime, 517, 0, 800);
                Need(!controller.IsTransitioning && controller.CurrentSelector == 92 && Execute(runtime, 1039) == 92,
                    "Two-argument restore changed duration or used the global capture.");
                inputs.Studio = null;
                Need(Execute(runtime, 26, 85) == 1 && controller.CurrentSelector == 85 &&
                    Execute(runtime, 1039) == uint.MaxValue, "Global direct fallback fabricated a C2 selector.");
                inputs.ProcessPresent = false;
                Need(Execute(runtime, 1039, 1, 2) == 2 && Execute(runtime, 26, 7) == 1 &&
                    controller.CurrentSelector == 85, "A missing Process published a camera selector.");
                inputs.ProcessPresent = true;
                inputs.Studio = state;
                var baseline = (Vector3)Get(controller, "currentLookAtWorld");
                var eye = native.transform.position;
                long now = 0; controller.NativeEffectClock = () => now;
                Need(Execute(runtime, 30) == 0 && controller.IsTransitioning, "30 did not start its zero-arity effect.");
                Invoke(controller, "LateUpdate");
                var offset = (Vector3)Get(controller, "currentLookAtWorld") - baseline;
                Need(Mathf.Abs(offset.x - .0181189919f) < .00001f && Mathf.Abs(offset.y - .0136769485f) < .00001f &&
                    Vector3.Distance(eye, native.transform.position) < .00001f && controller.CurrentViewportEffectOffset == Vector2.zero,
                    "The first original shake tick did not move only the real look-at by its sampled values.");
                Execute(runtime, 593, 1000, 2, 4000, 0);
                Need(controller.HasNativeJump, "593 failed to replace an active shake.");
                Execute(runtime, 31, 7);
                Need(controller.IsTransitioning && !controller.HasNativeJump, "31 stacked with an active jump.");
                now = 7000000; Invoke(controller, "LateUpdate");
                Need(Vector3.Distance((Vector3)Get(controller, "currentLookAtWorld"), baseline + offset) < .00001f,
                    "31 sampled in its delay-reset frame or failed to retain the replaced camera view.");
                controller.SetCamera(85);
                baseline = (Vector3)Get(controller, "currentLookAtWorld");
                Execute(runtime, 31);
                now += 666000000L; Invoke(controller, "LateUpdate");
                Need(Mathf.Abs(((Vector3)Get(controller, "currentLookAtWorld") - baseline).x - .2f) < .00001f,
                    "31 did not apply the first quarter of the original sine cycle.");
                var firstBackgroundOffset = controller.CurrentViewportEffectOffset;
                Need(Vector2.Distance(firstBackgroundOffset, new Vector2(.12f, 0f)) < .00001f,
                    "31 did not move the static background opposite to the camera turn.");
                now += 1332000000L; Invoke(controller, "LateUpdate");
                Need(Mathf.Abs(((Vector3)Get(controller, "currentLookAtWorld") - baseline).x + .2f) < .00001f,
                    "31 did not apply the third quarter of the original sine cycle.");
                Need(Vector2.Distance(controller.CurrentViewportEffectOffset, -firstBackgroundOffset) < .00001f,
                    "31 did not move the static background to the other side.");
                now += 666000000L; Invoke(controller, "LateUpdate");
                Need(!controller.IsTransitioning &&
                    controller.CurrentViewportEffectOffset == Vector2.zero &&
                    Vector3.Distance((Vector3)Get(controller, "currentLookAtWorld"), baseline) < .00001f,
                    "31 did not retire and restore the baseline at 2664ms.");
                Execute(runtime, 31);
                now += 666000000L; Invoke(controller, "LateUpdate");
                Execute(runtime, 30);
                Need(controller.CurrentViewportEffectOffset == Vector2.zero,
                    "A replacement camera effect retained the pan's background displacement.");
                Execute(runtime, 31);
                now += 666000000L; Invoke(controller, "LateUpdate");
                Invoke(controller, "OnDisable");
                Need(!controller.IsTransitioning && controller.CurrentViewportEffectOffset == Vector2.zero,
                    "A disabled camera retained the pan's background displacement.");
            }
            finally { UnityEngine.Object.DestroyImmediate(surface); UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void VerifyPhotographyControls()
        {
            var root = new GameObject("Photography actual HUD fixture", typeof(RectTransform), typeof(Canvas)); root.SetActive(false);
            var area = new GameObject("Photography safe area", typeof(RectTransform)); area.transform.SetParent(root.transform);
            LovePlusDemoBootstrap host = null;
            try
            {
                host = root.AddComponent<LovePlusDemoBootstrap>();
                Set(host, "canvas", root.GetComponent<Canvas>());
                Set(host, "safeAreaRoot", area.GetComponent<RectTransform>());
                Set(host, "uiFont", Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));
                var state = new ScenarioGameState(); LovePlusCameraWork.InitializeNewPlayer(state);
                var photo = new LovePlusPhotographySession(state); photo.InitializeSceneFilm();
                CameraPresentationCommandSmokeTest.SetPhotoFilm(photo, 8, 6);
                photo.BindPoseOwners(_ => 2, () => 0, null, false);
                var commands = LovePlusNativeCommands.CreateDefault(null); var vm = new ScenarioRuntime(state, commands);
                var driver = root.AddComponent<ScenarioRuntimeDriver>(); driver.Initialize(vm); Set(host, "scenarioDriver", driver);
                LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs { ProcessOwner = vm });
                var prepares = 0; var closed = 0;
                photo.Configure(commands, _ => { }, owner =>
                {
                    prepares++; Invoke(host, "PrepareLoverPhotography", owner); owner.MarkPresentationReady();
                }, _ => ScenarioCommandResult.Completed(), () => { closed++; Invoke(host, "StopLoverPhotography"); },
                    resetBackgroundPositions: () => { }, validate: command =>
                    { if (!ReferenceEquals(command.Runtime, vm)) throw new InvalidOperationException("foreign photography fixture VM"); });
                Execute(vm, 954, 0, 0); Execute(vm, 903, 180, 0);
                var finish = (Button)Get(host, "loverPhotographyFinishControl");
                Need(prepares == 1 && photo.IsReady && finish != null && finish.gameObject.activeSelf && photo.Remaining == 1,
                    "954/903 failed actual existing photography HUD/film setup.");
                var completed = 0; Set(host, "loverPhotographyDone", (Action)(() => completed++));
                Execute(vm, 1110, 1);
                Need(!finish.gameObject.activeSelf && photo.ExitControlRestricted, "1110 did not hide the existing Return control.");
                finish.onClick.Invoke();
                Need(completed == 0 && !photo.IsFinished, "A hidden/stale Return callback bypassed1110.");
                Execute(vm, 1110, 0);
                Need(finish.gameObject.activeSelf && !photo.ExitControlRestricted && photo.Remaining == 1,
                    "1110 disable changed film or failed to restore Return control.");
                finish.onClick.Invoke();
                Need(completed == 1 && photo.IsFinished, "Released existing Return control could not finish photography.");
                Execute(vm, 907); Execute(vm, 1037);
                Need(closed == 1 && photo.IsCreated && photo.Capacity == 6 && photo.Remaining == 6 &&
                    Get(host, "loverPhotography") == null, "907/1037 failed UI teardown/same logical camera/film restoration.");
                photo.SetSpotPhotographEndless(true);
                Need(Get(host, "loverPhotographyFinishControl") == null, "Retired HUD event recreated a former button.");
                photo.OpenStoryView(0); photo.MarkPresentationReady(); Set(host, "storyPhotographyOwner", photo);
                Invoke(host, "RequestCloseStoryPhotography");
                Need(photo.IsStoryView && ReferenceEquals(Get(host, "storyPhotographyOwner"), photo),
                    "Story Escape/long-shutter Return bypassed global1110.");
                // An actual external scene retirement remains independent of
                // the user Return control; do not make1110 block cancellation.
                Invoke(host, "CloseStoryPhotography", false);
                Need(!photo.IsStoryView && Get(host, "storyPhotographyOwner") == null,
                    "1110 blocked programmatic scene retirement.");
                photo.OpenStoryView(0); Set(host, "storyPhotographyOwner", photo);
                photo.SetSpotPhotographEndless(false); Invoke(host, "RequestCloseStoryPhotography");
                Need(!photo.IsStoryView && Get(host, "storyPhotographyOwner") == null,
                    "1110 disable failed to restore the existing Story Return callback.");
            }
            finally
            {
                if (host != null) { Invoke(host, "StopLoverPhotography"); Set(host, "scenarioDriver", null); }
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static void VerifyBootstrapRawAxis()
        {
            var root = new GameObject("Camera raw C2 actual Bootstrap fixture"); root.SetActive(false);
            var scene = new GameObject("Camera raw C2 scene");
            LovePlusDemoBootstrap host = null;
            try
            {
                host = root.AddComponent<LovePlusDemoBootstrap>();
                var camera = scene.AddComponent<Camera>(); camera.aspect = .75f;
                var controller = scene.AddComponent<LovePlusCameraPresentationController>();
                controller.Initialize(camera, scene.transform, Presets(), 2);
                Set(host, "cameraPresentation", controller);
                var mode = host.GetType().GetField("activePlayMode", Private);
                mode.SetValue(host, Enum.Parse(mode.FieldType, "LplusHome"));
                var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null, camera: controller);
                var vm = new ScenarioRuntime(state, commands);
                Invoke(host, "ConfigureCameraCommandOwners", vm, (Action)(() => { }));
                var home = (LovePlusHomeStudioPresentationOwner)Get(host, "homeStudioPresentation");
                Need(home.State.CurrentCharacterAxis == -1 && controller.CharacterAxis == 2, "Bootstrap invented C2 axis from a preceding renderer.");
                Execute(vm, 33, 1); Execute(vm, 28, 7);
                Need(home.State.CurrentCharacterAxis == 1 && (controller.CurrentSelector == 129 || controller.CurrentSelector == 130),
                    "Actual LplusHome Bootstrap28 used converted renderer axis instead of raw33.");
                Execute(vm, 33, 2); Execute(vm, 34);
                controller.CharacterAxis = 0;
                var nextCommands = LovePlusNativeCommands.CreateDefault(null, camera: controller);
                var next = new ScenarioRuntime(state, nextCommands);
                Invoke(host, "ConfigureCameraCommandOwners", next, (Action)(() => { })); Execute(next, 28, 7);
                Need(ReferenceEquals(home, Get(host, "homeStudioPresentation")) && home.State.CurrentCharacterAxis == 2 &&
                    (controller.CurrentSelector == 211 || controller.CurrentSelector == 212), "A new Home VM/off command lost shared C2+74.");
                home.Dispose();
                var failed = false;
                try { Execute(next, 28, 7); } catch (InvalidOperationException) { failed = true; }
                Need(failed, "A retired actual Home C2 still selected a camera.");
            }
            finally
            {
                if (host != null) { Set(host, "homeStudioPresentation", null); Set(host, "cameraPresentation", null); }
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(scene);
            }
        }
        private static void VerifyBackdropAndVoiceAndShowcaseGuards()
        {
            // #32: Dedicated child AudioSource channel + +7 dB soft-knee voice gain
            var boosted = LovePlusTitleVoiceOutputGain.ProcessSample(0.35f, LovePlusTitleVoiceOutputGain.TitleVoiceGain);
            Need(boosted > 0.75f && boosted < 0.85f, "Title voice gain did not boost quiet sample linearly.");
            var limited = LovePlusTitleVoiceOutputGain.ProcessSample(0.95f, LovePlusTitleVoiceOutputGain.TitleVoiceGain);
            Need(limited > 0.90f && limited < 1.0f, "Title voice soft-knee limiter exceeded 1.0.");

            var voiceHost = new GameObject("Voice Playback Test");
            var clip = AudioClip.Create("test", 256, 1, 24000, false);
            try
            {
                var template = voiceHost.AddComponent<AudioSource>();
                var gain = voiceHost.AddComponent<LovePlusTitleVoiceOutputGain>();
                gain.BoostActive = true;
                var playback = UnityScenarioVoicePlayback.GetOrCreate(template);
                playback.Enqueue(1u, 0u, 127, 0, false, _ => clip, null);
                playback.Queue.Tick(0);
                var childChannel = voiceHost.GetComponentInChildren<LovePlusTitleVoiceChannelGain>();
                Need(childChannel != null && childChannel.gameObject != voiceHost &&
                    childChannel.GetComponents<AudioSource>().Length == 1,
                    "Voice channel must spawn on a dedicated single-AudioSource child GameObject.");
                playback.Retire();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(clip);
                UnityEngine.Object.DestroyImmediate(voiceHost);
            }

            // #41, #43, #49: EffectiveSubjectDistanceCentimeters, Pyramid 20020 & Far-Camera HD framing, and Showcase Camera guard
            var root = new GameObject("Backdrop & Showcase Guard Test"); root.SetActive(false);
            var camObj = new GameObject("Backdrop Camera");
            var tex = new Texture2D(94, 167, TextureFormat.RGB24, false);
            var hdPortraitSprite = Sprite.Create(tex, new Rect(0, 0, 94, 167), new Vector2(0.5f, 0.5f), 100f);
            try
            {
                var cam = camObj.AddComponent<Camera>(); cam.aspect = 0.45f; cam.fieldOfView = 20f;
                var camCtrl = camObj.AddComponent<LovePlusCameraPresentationController>();
                var presetAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_camera_presets_v1");
                var presetDoc = LovePlusCameraPresetDocument.FromJson(presetAsset.text);
                camCtrl.Initialize(cam, camObj.transform, presetDoc, 0);
                camCtrl.SetCamera(0u); // cam_tkn_normal_mid_0.cdb (~151.3 cm)
                Need(Mathf.Abs(camCtrl.EffectiveSubjectDistanceCentimeters - 151.3f) < 2f, "Mid-shot distance mismatch.");
                camCtrl.SetCamera(428u); // cam_tkn_travel_07_0.cdb (401 cm @ 3.1° telephoto zoom)
                Need(camCtrl.EffectiveSubjectDistanceCentimeters < 80f, "Telephoto 3.1° lens should not classify as far shot.");

                var bgAsset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/unity_backgrounds_v1");
                var bgDoc = LovePlusBackgroundDocument.FromJson(bgAsset.text);
                Need(bgDoc.TryResolve(0x9cu, 0, 0, bgDoc.default_context_mask, default, out var res5120) &&
                    res5120.Resource.background_id == 10697u, "Failed to resolve shoe-locker background 10697.");
                Need(bgDoc.TryResolve(0x1398u, 0, 0, bgDoc.default_context_mask, default, out var res9200) &&
                    res9200.Resource.background_id == 20020u, "Failed to resolve pyramid camel background 20020.");

                var bgCtrl = camObj.AddComponent<LovePlusBackgroundPresentationController>();
                bgCtrl.Initialize(cam, bgDoc);
                Invoke(bgCtrl, "BindCameraSubjectDistance", (Func<float>)(() => camCtrl.EffectiveSubjectDistanceCentimeters));
                var sr = (SpriteRenderer)Get(bgCtrl, "spriteRenderer");

                // #41: At mid distance (150 cm), outpainted portrait HD stays at baseline scale & yOffset == 0
                camCtrl.SetCamera(0u);
                bgCtrl.GetType().GetProperty("Current").SetValue(bgCtrl, res5120);
                Invoke(bgCtrl, "PublishStaticImage", hdPortraitSprite, true, 10697u, true);
                var midScale = sr.transform.localScale.x;
                Need(Mathf.Abs(sr.transform.localPosition.y) < 0.001f, "Mid-shot HD background should keep zero yOffset.");

                // #41: At far distance (265 cm, selector 20 machiawase), outpainted portrait HD zooms in ~1.55x and shifts horizon down
                camCtrl.SetCamera(20u);
                bgCtrl.RefreshViewport();
                Need(sr.transform.localScale.x > midScale * 1.50f && sr.transform.localPosition.y < -0.1f,
                    "Far-shot HD background did not reframe.");

                // #41: When character approaches back to mid distance (150 cm), background restores cleanly
                camCtrl.SetCamera(0u);
                bgCtrl.RefreshViewport();
                Need(Mathf.Abs(sr.transform.localScale.x - midScale) < 0.001f &&
                    Mathf.Abs(sr.transform.localPosition.y) < 0.001f,
                    "Approaching character did not restore HD background framing.");

                // #43: Pyramid camel 20020 shifts saddle horizontally (-X) and scales to cover right margin
                bgCtrl.GetType().GetProperty("Current").SetValue(bgCtrl, res9200);
                Invoke(bgCtrl, "PublishStaticImage", hdPortraitSprite, true, 20020u, true);
                Need(sr.transform.localPosition.x < -0.5f && sr.transform.localPosition.y > 0.05f &&
                    sr.transform.localScale.x > midScale * 1.40f,
                    "Pyramid camel 20020 did not shift saddle to center.");

                // Photography zoom sync on 2D static backgrounds (code.bin 0x22e670..0x22e6ac):
                // 1) Optical zoom (5x grade 3 lens, scale 0.70) must keep static backdrop world scale
                //    invariant so shrinking worldCamera.fieldOfView magnifies backdrop 1:1 with heroine.
                // 2) Distance zoom (standard 1x lens without optical zoom) must scale static backdrop
                //    by initialDistance / currentDistance (160 / 120 = 1.3333x).
                bgCtrl.BindPhotographyBackdropScale(() => camCtrl.PhotographyBackdropScale);
                camCtrl.PoseRendered += bgCtrl.RefreshViewport;
                bgCtrl.GetType().GetProperty("Current").SetValue(bgCtrl, res5120);
                var wideTex = new Texture2D(672, 512, TextureFormat.RGB24, false);
                var wideSprite = Sprite.Create(wideTex, new Rect(0, 0, 672, 512), new Vector2(0.5f, 0.5f), 100f);
                try
                {
                    camCtrl.SetCamera(0u);
                    Invoke(bgCtrl, "PublishStaticImage", wideSprite, true, 10697u, false);
                    bgCtrl.SetBackgroundOffset(2, 1u);
                    bgCtrl.AdvanceBackgroundOffset(10_000_000ul);
                    var baseFov = cam.fieldOfView;
                    var baseWorldScale = sr.transform.localScale.x;
                    var baseFrustumHeight = 2f * 18f * Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad);
                    var baseProjectedCoverage = (wideSprite.bounds.size.y * baseWorldScale) / baseFrustumHeight;
                    var basePixelOffset = bgCtrl.StaticBackgroundPixelOffset.x;
                    Need(Mathf.Abs(basePixelOffset) > 1f, "Expected nonzero panned static background offset before zoom.");

                    var zoomSettings = new byte[11];
                    zoomSettings[4] = 3; // 5x optical zoom lens (minimum scale 0.70)
                    camCtrl.BeginPhotographyZoom(zoomSettings);
                    camCtrl.PulsePhotographyZoom(-30f); // 1.00 -> 0.70 (5x)
                    Invoke(camCtrl, "AdvancePhotographyZoom");
                    var zoomedFov = cam.fieldOfView;
                    var zoomedFrustumHeight = 2f * 18f * Mathf.Tan(zoomedFov * 0.5f * Mathf.Deg2Rad);
                    var zoomedProjectedCoverage = (wideSprite.bounds.size.y * sr.transform.localScale.x) / zoomedFrustumHeight;
                    var expectedOpticalMagnification = Mathf.Tan(baseFov * 0.5f * Mathf.Deg2Rad) /
                        Mathf.Tan(zoomedFov * 0.5f * Mathf.Deg2Rad);
                    Need(zoomedFov < baseFov - 5f &&
                        Mathf.Abs(sr.transform.localScale.x - baseWorldScale) < 0.0005f &&
                        Mathf.Abs(zoomedProjectedCoverage / baseProjectedCoverage - expectedOpticalMagnification) < 0.001f &&
                        expectedOpticalMagnification > 1.40f,
                        "Optical photography zoom shrank static background world scale instead of zooming it with camera FOV.");
                    Need(Mathf.Abs(bgCtrl.StaticBackgroundPixelOffset.x - basePixelOffset * expectedOpticalMagnification) < 0.5f,
                        "Optical photography zoom did not keep panned static background offset locked to zoom magnification.");

                    camCtrl.EndPhotographyZoom();
                    Need(Mathf.Abs(cam.fieldOfView - baseFov) < 0.001f &&
                        Mathf.Abs(sr.transform.localScale.x - baseWorldScale) < 0.0005f &&
                        Mathf.Abs(bgCtrl.StaticBackgroundPixelOffset.x - basePixelOffset) < 0.01f,
                        "Ending optical photography zoom did not restore 1x static background framing.");

                    camCtrl.BeginPhotographyDistance(1, 8); // initial/max = 160 cm
                    var distStartScale = sr.transform.localScale.x;
                    camCtrl.PulsePhotographyDistance(-20f); // 160 cm -> 120 cm (step = 2 cm)
                    Need(Mathf.Abs(camCtrl.PhotographyDistanceCentimeters.GetValueOrDefault() - 120f) < 0.001f &&
                        Mathf.Abs(sr.transform.localScale.x / distStartScale - (160f / 120f)) < 0.001f,
                        "Standard-lens distance photography zoom did not magnify static background by initialDistance/currentDistance.");
                    camCtrl.EndPhotographyDistance();
                    Need(Mathf.Abs(sr.transform.localScale.x - distStartScale) < 0.0005f,
                        "Ending distance photography zoom did not restore 1x static background scale.");
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(wideSprite);
                    UnityEngine.Object.DestroyImmediate(wideTex);
                }

                // #49: Showcase camera (selector 19 fashion_start) & bgFadeOut guard rejects Story Camera overlay
                var host = root.AddComponent<LovePlusDemoBootstrap>();
                Set(host, "cameraPresentation", camCtrl);
                Set(host, "backgroundPresentation", bgCtrl);
                camCtrl.SetCamera(0u);
                Need((bool)Invoke(host, "IsScenarioBackdropOpenForOverlayIcons"),
                    "Normal mid-shot backdrop should allow story overlay icons.");
                camCtrl.SetCamera(19u); // cam_tkn_fashion_start_0.cdb
                Need(!(bool)Invoke(host, "IsScenarioBackdropOpenForOverlayIcons"),
                    "fashion_start pan must hide story camera icon.");
                camCtrl.SetCamera(0u);
                bgCtrl.FadeBackground(true, 1u, 1u);
                bgCtrl.AdvanceBackgroundFade(0.02f);
                Need(!(bool)Invoke(host, "IsScenarioBackdropOpenForOverlayIcons"),
                    "bgFadeOut whiteout must hide story camera icon.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(hdPortraitSprite);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(camObj);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static uint Execute(ScenarioRuntime vm, int native, params uint[] args) =>
            LoverDateScriptSmokeTest.Execute(vm, LoverDateScriptSmokeTest.Call(native, args));
        private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
        private static object Invoke(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
