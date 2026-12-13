using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Models;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Opt-in development APK regression through the real native-command UI.</summary>
    public sealed class LovePlusPresentationDeviceProbe : MonoBehaviour
    {
        private bool measuringLoad;
        private float longestLoadingFrame;
        private int measuringStartFrame;
        private bool loadingFocusLost;
        private struct LoadFrame
        {
            public int frame, collections;
            public double elapsedMs;
            public float deltaMs;
            public string lastCompletedPhase;
        }
        // Opt-in probe only. Fixed storage avoids a new allocation per sample.
        private readonly LoadFrame[] loadFrames = new LoadFrame[4096];
        private int loadFrameCount;
        private System.Diagnostics.Stopwatch loadClock;
        private string lastCompletedLoadPhase;
        private void OnApplicationFocus(bool focused)
        {
            if (measuringLoad && !focused) loadingFocusLost = true;
        }
        private void Update()
        {
            if (measuringLoad && Time.frameCount > measuringStartFrame)
            {
                longestLoadingFrame = Mathf.Max(longestLoadingFrame, Time.unscaledDeltaTime * 1000);
                if (loadFrameCount < loadFrames.Length)
                    loadFrames[loadFrameCount++] = new LoadFrame
                    {
                        frame = Time.frameCount, collections = GC.CollectionCount(0),
                        elapsedMs = loadClock.Elapsed.TotalMilliseconds,
                        deltaMs = Time.unscaledDeltaTime * 1000,
                        lastCompletedPhase = lastCompletedLoadPhase
                    };
            }
        }
        public async void Run(
            LovePlusInstructionDebugPage page,
            LovePlusExternalModelCommandSession session,
            bool recordLoadProfile = false,
            bool verifyReleaseCycles = false,
            string informationalStackTrace = null,
            bool verifyCapturedTexturesOnly = false,
            bool verifyCombinations = false,
            bool benchmarkScenarioJson = false)
        {
            var output = Path.Combine(Application.persistentDataPath,
                "PresentationProbe", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(output);
            // Separate opt-in: a profiler capture changes overhead, so it is
            // diagnostic evidence, not an unprofiled performance benchmark.
            var ownProfile = recordLoadProfile && !UnityEngine.Profiling.Profiler.enabled;
            var previousBinaryLog = UnityEngine.Profiling.Profiler.enableBinaryLog;
            var previousLogFile = UnityEngine.Profiling.Profiler.logFile;
            void StopLoadProfile()
            {
                if (!ownProfile) return;
                UnityEngine.Profiling.Profiler.enabled = false;
                UnityEngine.Profiling.Profiler.enableBinaryLog = previousBinaryLog;
                UnityEngine.Profiling.Profiler.logFile = previousLogFile;
                ownProfile = false;
            }
            var runtimeErrors = new System.Collections.Generic.List<string>();
            var previousInformationalStackTrace = Application.GetStackTraceLogType(LogType.Log);
            void CaptureError(string condition, string stackTrace, LogType type)
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                    runtimeErrors.Add(condition + "\n" + stackTrace);
            }
            Application.logMessageReceived += CaptureError;
            var loadingPhases = new System.Collections.Generic.List<string>();
            void CaptureTiming(string phase, double milliseconds)
            {
                if (measuringLoad)
                {
                    lastCompletedLoadPhase = phase;
                    loadingPhases.Add($"{phase}: {milliseconds:F1} ms, at={loadClock.Elapsed.TotalMilliseconds:F1} ms, frame={Time.frameCount}");
                }
            }
            LovePlusModelLoadTiming.Sampled += CaptureTiming;
            try
            {
                if (benchmarkScenarioJson)
                {
                    var root = LovePlus.Content.LovePlusExternalContentRoot.DefaultPath;
                    var report = await Task.Run(() => LovePlusScenarioJsonBenchmark.Run(root));
                    File.WriteAllText(Path.Combine(output, "scenario-json.json"), report);
                    File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: scenario JSON parity and timing only");
                    return;
                }
                if (verifyCapturedTexturesOnly)
                {
                    // Minimized diagnostic: explicitly NOT the full replay.
                    var inputs = Path.Combine(Application.persistentDataPath, "NativeInterpolatedTextureFixtures");
                    var results = await LovePlusCapturedTextureValidation.RunFiles(
                        Directory.GetFiles(inputs, "*.json").OrderBy(path => path).ToArray(), true, "coarse");
                    File.WriteAllText(Path.Combine(output, "native-interpolated-texture-results.json"), results.ToString());
                    Require(runtimeErrors.Count == 0, "Runtime errors during isolated texture probe");
                    File.WriteAllText(Path.Combine(output, "result.txt"), "PASS: isolated interpolated textures only; full replay NOT executed");
                    Debug.Log("LOVEPLUS_PRESENTATION_TEXTURE_PROBE_OK: " + output);
                    return;
                }
                // Diagnostic A/B within the same APK. Do not suppress log
                // messages or change warning/error/exception stack traces.
                if (informationalStackTrace == "none")
                    Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
                else if (informationalStackTrace == "script")
                    Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.ScriptOnly);
                else if (!string.IsNullOrEmpty(informationalStackTrace))
                    throw new ArgumentException("presentation_log_stack must be none or script");
                File.WriteAllText(Path.Combine(output, "log-stack-policy.txt"),
                    $"original={previousInformationalStackTrace}; active={Application.GetStackTraceLogType(LogType.Log)}; " +
                    $"warning={Application.GetStackTraceLogType(LogType.Warning)}; error={Application.GetStackTraceLogType(LogType.Error)}; " +
                    $"exception={Application.GetStackTraceLogType(LogType.Exception)}");
                void Execute(string command)
                {
                    // The visible mobile input is single-line; preserve command
                    // boundaries instead of letting InputField strip newlines.
                    foreach (var line in command.Split('\n'))
                    {
                        page.CommandText = line;
                        page.ExecuteInput();
                        Require(page.LastExecutionSucceeded, "Native command failed: " + line);
                    }
                }
                Execute("getLoverGirlId()");
                Require(page.LastReturnValue == uint.MaxValue,
                    "Fresh debug scene invented a lover instead of returning native -1");
                // Exact reported sequence: no hidden motion/equipment setup.
                // Separate on from startup's initialization frame.
                await Task.Yield();
                await Task.Yield();
                var presentationRoot = session.ActiveVisual.transform.parent;
                var previousRenderers = new System.Collections.Generic.HashSet<Renderer>(
                    presentationRoot.GetComponentsInChildren<Renderer>().Where(value => value.enabled));
                if (ownProfile)
                {
                    UnityEngine.Profiling.Profiler.logFile = Path.Combine(output, "on-cpu.raw");
                    UnityEngine.Profiling.Profiler.enableBinaryLog = true;
                    UnityEngine.Profiling.Profiler.enabled = true;
                    await Task.Yield();
                }
                loadClock = System.Diagnostics.Stopwatch.StartNew();
                loadFrameCount = 0;
                lastCompletedLoadPhase = "on/request";
                measuringLoad = true;
                measuringStartFrame = Time.frameCount;
                Execute("fashionSetCloth(clothing_selector: 0xa1, girl_selector: 1)\n" +
                    "fashionSetMP3Equip(option_0: 2)\non(option_0: 1)");
                var embeddedFallback = presentationRoot.GetComponent<LovePlusCharacterAvatarController>();
                Require(embeddedFallback != null && !embeddedFallback.ActiveVisual.activeInHierarchy,
                    "on exposed the embedded baseline while the requested outfit was loading");
                var commandMilliseconds = loadClock.Elapsed.TotalMilliseconds;
                await Until(() =>
                {
                    if (session.IsAppearanceLoading)
                    {
                        Require(!embeddedFallback.ActiveVisual.activeInHierarchy,
                            "Loading restored the embedded baseline");
                        var unexpected = presentationRoot.GetComponentsInChildren<Renderer>()
                            .Where(value => value.enabled && !previousRenderers.Contains(value)).ToArray();
                        Require(unexpected.Length == 0,
                            "Unready character was visible during on: " + string.Join("; ",
                                unexpected.Select(value => DescribeRenderer(value))) +
                            $"; phase={lastCompletedLoadPhase}; status={session.Status}");
                    }
                    return !session.IsAppearanceLoading && session.HasLoadedExternalModel;
                });
                measuringLoad = false;
                StopLoadProfile();
                Require(session.PreparedCatalogDocumentCount == 2,
                    "First appearance re-parsed unchanged startup presentation/fashion documents");
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_CATALOG_REUSE_OK: documents=" + session.PreparedCatalogDocumentCount);
                var loadingReport = $"commandMs={commandMilliseconds:F1}, readyMs={loadClock.Elapsed.TotalMilliseconds:F1}, " +
                    $"maxObservedFrameMs={longestLoadingFrame:F1}, prematureVisibleFrames=0, focusLost={loadingFocusLost}";
                File.WriteAllText(Path.Combine(output, "on-loading.txt"), loadingReport);
                File.WriteAllLines(Path.Combine(output, "on-phases.txt"), loadingPhases);
                File.WriteAllText(Path.Combine(output, "on-frames.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(loadFrames.Take(loadFrameCount)));
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_ON_READY: " + loadingReport);
                Require(!loadingPhases.Any(value => value.Contains("/embedded-switch")),
                    "External on synchronously loaded an unused embedded fallback");
                Require(!session.Status.StartsWith("ERROR:", StringComparison.Ordinal), session.Status);
                Require(string.IsNullOrEmpty(session.ActivePresentation.CurrentBodyClipName),
                    "Fashion-only commands started an unsolicited preview motion");
                Require(session.ActivePresentation.GazeState.EyeMode ==
                        LovePlusNativeGazeSolver.FacePair(session.ActivePresentation.CurrentFaceSelector) &&
                        session.ActivePresentation.GazeState.Blink.ActiveFace.HasValue,
                    "on lost the original face's eye direction/blink owner");
                Require((int)QualitySettings.skinWeights >= 4,
                    "Device import reduced the original skin weights");
                VerifyReplacementMipCounts(session, true);
                foreach (var expected in new[]
                {
                    "Package_01586/r_01_001", "Package_02007/r_04_012_06",
                    "Package_02145/r_i_hand_006_00", "Package_02422/r_i_neck_027_00"
                })
                    Require(session.ActiveFashionComponentIds.Contains(expected),
                        "Native archive descriptor missing: " + expected);
                // Capture the actual dialogue lens before debug's explicit
                // full-body framing replaces it with an orthographic camera.
                Execute("camSetType(selector: 1)\ncamSetType(selector: 0)");
                var dialogueCamera = FindObjectsOfType<Camera>().Single(value => value.name == "Character Camera");
                Require(!dialogueCamera.orthographic && Mathf.Abs(dialogueCamera.fieldOfView -
                    LovePlusCameraPresentationController.PortableVerticalFieldOfView(20, dialogueCamera.aspect)) < .001f,
                    "Device dialogue did not apply the portrait camera aperture");
                var portraitImage = Path.Combine(output, "rinko-dialogue-portrait.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                ScreenCapture.CaptureScreenshot(portraitImage.Substring(Application.persistentDataPath.Length + 1));
#else
                ScreenCapture.CaptureScreenshot(portraitImage);
#endif
                await Until(() => File.Exists(portraitImage) && new FileInfo(portraitImage).Length > 0);
                page.FrameWholeCharacter();
                if (!page.IsImmersivePreview) page.ToggleImmersivePreview();
                await Task.Delay(300);
                VerifyNativeVertexPath(session);
                var referenceImage = Path.Combine(output, "rinko-a1-mp3-2.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                ScreenCapture.CaptureScreenshot(referenceImage.Substring(Application.persistentDataPath.Length + 1));
#else
                ScreenCapture.CaptureScreenshot(referenceImage);
#endif
                await Until(() => File.Exists(referenceImage) && new FileInfo(referenceImage).Length > 0);
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_NATIVE_REPRO_OK: " + string.Join(",", session.ActiveFashionComponentIds));
                var selectors = new[] { 77, 78, 83, 83, 160, 161, 252 };
                var girls = new[] { 0, 0, 0, 0, 1, 1, 2 };
                for (var index = 0; index < selectors.Length; index++)
                {
                    var variant = index == 3 ? 1 : 0;
                    var girl = girls[index];
                    Execute($"fashionSetCloth(variant: {variant}, selector: {selectors[index]}, girl: {girl})\n" +
                            $"on(girl: {girl})\nmotion(selector: 1)\nsetFace(selector: 1)");
                    await Until(() => !session.IsAppearanceLoading && session.HasLoadedExternalModel);
                    Require(!session.Status.StartsWith("ERROR:", StringComparison.Ordinal), session.Status);
                    VerifyReplacementMipCounts(session, selectors[index] == 83 && variant == 1);
                    if (selectors[index] == 77 || selectors[index] == 78 ||
                        selectors[index] == 160 || selectors[index] == 161)
                        Require(session.ActiveFashionComponentIds.Count(
                                value => value.Contains("_04_")) == 7,
                            "Native uniform lower-slot coverage is incomplete");
                    if (selectors[index] == 83 && variant == 1)
                    {
                        var expected = "Package_00321/m_01_006_bo.png";
                        Require(session.AppliedFashionTexturePaths.Contains(expected),
                            "Variant did not bind texture " + expected);
                    }
                    Execute("setNextFace(selector: 2)\nnextMotion(selector: 2)");
                    Require(session.HasQueuedMotion, "nextMotion did not queue");
                    // A1's verified 0x1fd6ec boundary dequeues into the pending
                    // owner first, even for zero delay. Observe the body start,
                    // not merely the queue removal one update earlier.
                    await Until(() => !session.HasQueuedMotion && !session.IsMotionStartPending);
                    Require(session.ActivePresentation.CurrentFaceSelector == 2,
                        "next face was lost during motion transition");
                    await Until(() => session.IsMotionComplete);
                    page.FrameWholeCharacter();
                    page.ZoomPreviewByFactor(1.3f);
                    if (!page.IsImmersivePreview) page.ToggleImmersivePreview();
                    await Task.Delay(300);
                    VerifyNativeVertexPath(session);
                    var label = $"girl-{girl}-cloth-{selectors[index]}-v{variant}";
                    var screenshot = Path.Combine(output, label + ".png");
#if UNITY_ANDROID && !UNITY_EDITOR
                    // Android's screenshot API prepends persistentDataPath.
                    ScreenCapture.CaptureScreenshot(
                        screenshot.Substring(Application.persistentDataPath.Length + 1));
#else
                    ScreenCapture.CaptureScreenshot(screenshot);
#endif
                    await Until(() => File.Exists(screenshot) && new FileInfo(screenshot).Length > 0);
                    Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_CASE_OK: " + label +
                        " textures=" + string.Join(",", session.AppliedFashionTexturePaths));
                }
                // The preceding clothing matrix leaves Manaka in a swimsuit,
                // which has no native skirt physics part. Establish a skirted
                // fixture for each girl before testing ownership transfer.
                var skirtClothing = new[] { 78, 161, 252 };
                for (var girl = 0; girl < 3; girl++)
                {
                    Execute($"fashionSetCloth(selector: {skirtClothing[girl]}, girl: {girl})\n" +
                        $"on(girl: {girl})");
                    await Until(() => !session.IsAppearanceLoading && session.HasLoadedExternalModel);
                    Require(session.ActiveVisual.GetComponent<LovePlus.Models.LovePlusNativePhysicsController>()
                        ?.HasPart(2) == true, "Skirt test fixture has no native skirt physics part");
                    // Exercise normal -> blushing -> normal through the actual
                    // debug command owner, including publication after on.
                    var faceIndex = 0;
                    foreach (var face in new[] { 1, 9, 1 })
                    {
                        Execute($"setFace(selector: {face})");
                        var referenceColor = new LovePlusNativeFaceColorState();
                        referenceColor.SetFace((uint)face);
                        referenceColor.Tick(1000);
                        await Task.Delay(700);
                        var matches = 0;
                        // The parent also owns the hidden embedded fallback.
                        // Its independent face state must not be mistaken for
                        // the currently rendered external character.
                        foreach (var material in session.ActiveVisual
                            .GetComponentsInChildren<Renderer>(true)
                            .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct())
                        {
                            if (!material.GetTag("LovePlusComplexModel", false, "").EndsWith("_face", StringComparison.Ordinal)) continue;
                            if (!material.GetVectorArray("_NativeTevRgbSources").Any(source => source.w == 2)) continue;
                            var color = material.GetVectorArray("_NativeTevConstants")[2];
                            Require(Vector4.Distance(color, referenceColor.Constant) < .00001f,
                                $"Device face colour differs: girl={girl}, face={face}, actual={color}, expected={referenceColor.Constant}");
                            matches++;
                        }
                        Require(matches > 0, "Device face colour check found no source material");
                        page.FrameWholeCharacter();
                        page.ZoomPreviewByFactor(1.3f);
                        var faceShot = Path.Combine(output, $"girl-{girl}-face-{faceIndex++}-{face}.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                        ScreenCapture.CaptureScreenshot(faceShot.Substring(Application.persistentDataPath.Length + 1));
#else
                        ScreenCapture.CaptureScreenshot(faceShot);
#endif
                        await Until(() => File.Exists(faceShot) && new FileInfo(faceShot).Length > 0);
                    }
                    var blink = session.ActivePresentation.GazeState.Blink;
                    var blinkPeriod = new LovePlusNativeBlinkState();
                    blinkPeriod.SetFace(1);
                    Require(blink.Period == blinkPeriod.Period, "Device uses a stale eyelid period");
                    File.AppendAllText(Path.Combine(output, "face-and-blink.txt"),
                        $"girl={girl}: face 1 -> 9 -> 1 material RGBA verified; blink period={blink.Period}\n");
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_FACE_COLOR_OK: girl={girl}, blinkPeriod={blink.Period}");
                    Execute("motion(blend: 0, selector: 1)");
                    for (var region = 0; region < 2; region++)
                    {
                        var name = region == 0 ? "motionUpper" : "motionLower";
                        Execute(name + "(delay: 100, blend: 200, selector: 1)");
                        Require(session.MotionRegions?.HasPendingRequest == true,
                            "Debug-page region command did not reach the external model");
                        await Until(() => session.MotionRegions.States[region].Selector == 1 &&
                            !session.MotionRegions.States[region].Pending &&
                            !session.MotionRegions.States[region].Transitioning);
                        Require(session.MotionRegions.States[region].Descriptors[2]?.First.Resource != null,
                            "Device region did not bind its MOT");
                        if (region == 1) Require(session.MotionRegions.SkirtAnimationDriven,
                            "Device lower motion did not take ownership of the seated skirt");
                        foreach (var renderer in session.ActiveVisual.transform.parent
                            .GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        {
                            if (!renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                            Require(renderer.quality == SkinQuality.Bone4,
                                "Device renderer discarded third/fourth skin influences");
                        }
                        page.FrameWholeCharacter();
                        page.ZoomPreviewByFactor(1.3f);
                        await Task.Delay(100);
                        var screenshot = Path.Combine(output, $"girl-{girl}-region-{region}.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                        ScreenCapture.CaptureScreenshot(screenshot.Substring(Application.persistentDataPath.Length + 1));
#else
                        ScreenCapture.CaptureScreenshot(screenshot);
#endif
                        await Until(() => File.Exists(screenshot) && new FileInfo(screenshot).Length > 0);
                        Execute(name + "(delay: 0, blend: 200, selector: 2)");
                        await Until(() => session.MotionRegions.States[region].Selector == 2 &&
                            !session.MotionRegions.States[region].Pending &&
                            !session.MotionRegions.States[region].Transitioning);
                        Execute(name + "(delay: 0, blend: 200, selector: 0)");
                        await Until(() => session.MotionRegions.States[region].Descriptors[2] == null);
                        Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_REGION_OK: girl={girl}, region={region}");
                    }
                    var gaze = session.ActiveVisual.GetComponent<LovePlus.Models.LovePlusNativeGazeController>();
                    Require(gaze != null && gaze.IsBound, "Device gaze host is absent");
                    Execute("turnFaceTowardCamera(delay: 100, enabled: 1)\n" +
                        "turnEyesTowardCamera(delay: 100, enabled: 1)");
                    await Until(() => gaze.State.HeadEnabled && gaze.State.OverrideEyeMode == 18);
                    await Task.Delay(1000);
                    var gazeShot = Path.Combine(output, $"girl-{girl}-gaze.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                    ScreenCapture.CaptureScreenshot(gazeShot.Substring(Application.persistentDataPath.Length + 1));
#else
                    ScreenCapture.CaptureScreenshot(gazeShot);
#endif
                    await Until(() => File.Exists(gazeShot) && new FileInfo(gazeShot).Length > 0);
                    Execute("turnFaceTowardCamera(enabled: 0)\nturnEyesTowardCamera(enabled: 0)\n" +
                        "setEyeDirection(direction: 17)");
                    Require(gaze.State.EyeMode == (17, 0), "Device explicit eye direction was lost");
                    Execute("setEyeDirection(direction: 0xffffffff)");
                    Require(gaze.State.OverrideEyeMode == -1, "Device eye direction release failed");
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_GAZE_OK: girl={girl}, delays, overrides, screenshot");
                    var physics = session.ActiveVisual.GetComponent<LovePlus.Models.LovePlusNativePhysicsController>();
                    try
                    {
                        physics.SetExternalAcceleration(new Vector3(250, -100, 75));
                        await Task.Delay(500);
                        Require(physics.ExternalAccelerationForPart(7) == Vector3.zero,
                            "External force reached excluded part 7");
                        Require(session.ActiveVisual.GetComponentsInChildren<Transform>(true)
                            .All(bone => float.IsFinite(bone.localPosition.x) && float.IsFinite(bone.localPosition.y) &&
                                float.IsFinite(bone.localPosition.z) && float.IsFinite(bone.localRotation.w)),
                            "Nonzero force produced a nonfinite device pose");
                        physics.SetExternalAcceleration(Vector3.zero);
                        await Task.Delay(500);
                    }
                    finally { physics.UseSceneAcceleration(); }
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_FORCE_OK: girl={girl}, nonzero, clear, excluded part 7");
                    var environment = FindObjectOfType<LovePlusBackgroundPresentationController>();
                    Require(environment != null, "Device scene wind owner is absent");
                    var previousStrength = environment.WindStrength;
                    try
                    {
                        foreach (var strength in new[] { 1u, 2u, 0u })
                        {
                            var elapsed = environment.Wind.ElapsedSeconds;
                            Execute($"changeWindVelocity(option_0: {strength})");
                            Require(environment.WindStrength == strength && environment.Wind.ElapsedSeconds >= elapsed,
                                "Wind command lost strength or restarted scene time");
                            Execute("changeWindVelocity(option_0: 0xffffffff)");
                            Require(environment.WindStrength == strength, "Invalid wind command changed owner state");
                            await Task.Delay(150);
                            Require(physics.ExternalAccelerationForPart(0) == environment.Wind.Acceleration &&
                                physics.ExternalAccelerationForPart(7) == Vector3.zero,
                                "Scene wind did not reach the actual character physics owner");
                        }
                    }
                    finally { Execute($"changeWindVelocity(option_0: {previousStrength})"); }
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_WIND_OK: girl={girl}, command, clock, scene force routing");
                }
                var automaticData = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeAutoUpper").text);
                Execute("dateGetWeather()");
                Require(page.LastReturnValue == 1, "Absent date owner returned non-native default weather");
                Execute("dateChangeWeather(option_0: 3)\ngetWeather()");
                Require(page.LastReturnValue == 1, "Absent date owner incorrectly accepted a requested weather");
                var embeddedMaterials = FindObjectsOfType<LovePlusEmbeddedNativeMaterials>(true);
                Require(embeddedMaterials.Length > 0 && embeddedMaterials.All(owner => owner.MaterialCount > 0 && owner.TextureCount > 0),
                    "Embedded native material owner did not load in the APK");
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_WEATHER_EMBEDDED_OK: actual command parser and embedded raw materials");
                var dynamicBackground = FindObjectOfType<LovePlusDynamicBackgroundPresentationController>();
                Require(dynamicBackground != null, "Device moving background owner is absent");
                // The model inspector's orthographic framing does not exercise
                // scene visibility. Use the same original camera fixture as
                // the real-background editor regression, through the VM UI.
                Execute("camSetType(selector: 7)");
                foreach (var scene in LovePlusNativeNonHeadData.Database.background_scenes)
                {
                    Execute($"setBackGround(selector: {scene.selector})");
                    await Until(() => !dynamicBackground.IsLoading);
                    var expectedAnimations = LovePlusNativeNonHeadData.Database.animations.Count(animation =>
                        animation.owner != null && scene.models.Contains(animation.owner.model));
                    Require(dynamicBackground.IsReady && dynamicBackground.MaterialAnimationCount == expectedAnimations,
                        "Device background failed original MANM binding: " + dynamicBackground.LastError);
                    Execute("bgMove3DSpeed(speed: 500)\nbgMoveStop()");
                    var frames = dynamicBackground.MaterialAnimationFrames;
                    await Task.Delay(250);
                    Require(!dynamicBackground.MovementEnabled &&
                        dynamicBackground.MaterialAnimationFrames.Zip(frames, (a,b) => a != b).All(value => value),
                        "Stopping road movement also stopped material animation");
                    Execute("bgMoveStart()\nbgMove3DSpeed(speed: 0xffffffff)");
                    await Task.Delay(250);
                    var shot = Path.Combine(output, $"background-{scene.background_id}.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                    ScreenCapture.CaptureScreenshot(shot.Substring(Application.persistentDataPath.Length + 1));
#else
                    ScreenCapture.CaptureScreenshot(shot);
#endif
                    await Until(() => File.Exists(shot) && new FileInfo(shot).Length > 0);
                    // Large environment meshes can intersect the view while
                    // their centers are outside it. Inspect after owner Update
                    // and retain the rendered image even if this check fails.
                    Require(dynamicBackground.CameraVisibleRendererCount > 0,
                        "Rendered background has no frustum-intersecting geometry");
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_BACKGROUND_OK: {scene.background_id}, {expectedAnimations} native MANM owners, " +
                        $"visible={dynamicBackground.CameraVisibleRendererCount}, centers={dynamicBackground.CameraFramedRendererCenterCount}, stop/start/default speed");
                }
                Execute("setBackGround(selector: 55)");
                Require(!dynamicBackground.IsReady && dynamicBackground.MaterialAnimationCount == 0,
                    "Leaving moving background retained material animation owners");
                // Regression outfits, not runtime mappings. Exercise the
                // actually published inherited material on the Android GPU.
                foreach (var body in new[] { 78, 131 })
                {
                    Execute($"fashionSetCloth(selector: {body}, girl: 0)\n" +
                        "fashionSetCloth(selector: 745, girl: 0)\non(girl: 0)");
                    await Until(() => !session.IsAppearanceLoading && session.HasLoadedExternalModel);
                    var bindings = LovePlusNativeLighting.ResolveInheritedComposite(session.NativeLightingModelOrder());
                    Require(bindings.Count > 0, "Device inherited outfit did not exercise an inherited material");
                    var visibleMaterials = session.ActiveVisual.transform.parent.GetComponentsInChildren<Renderer>()
                        .Where(renderer => renderer.enabled).SelectMany(renderer => renderer.sharedMaterials)
                        .Where(material => material != null).Distinct().ToArray();
                    foreach (var binding in bindings)
                    {
                        var targets = visibleMaterials.Where(material =>
                            material.GetTag("LovePlusSourceModel", false) == binding.Model &&
                            material.GetTag("LovePlusSourceMaterial", false) == binding.Slot.ToString()).ToArray();
                        Require(targets.Length > 0, "Device inherited material is absent from visible assembly");
                        foreach (var material in targets)
                        {
                            Require(material.GetFloat("_NativeLighting") == 1 &&
                                material.GetTag("LovePlusLightingInheritance", false).Length > 0,
                                "Device published unresolved native fragment lighting");
                            var texture = material.GetTexture("_NativeLightingLut");
                            var previousPreset = LovePlusNativeLighting.ScenePreset;
                            LovePlusNativeLighting.SetScenePreset((previousPreset + 1) % 8);
                            Require(material.GetTexture("_NativeLightingLut") == texture,
                                "Device scene change lost inherited table");
                            LovePlusNativeLighting.SetScenePreset(previousPreset);
                        }
                    }
                    await Task.Yield();
                    var inheritedShot = Path.Combine(output, $"inherited-lighting-{body}.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                    ScreenCapture.CaptureScreenshot(inheritedShot.Substring(Application.persistentDataPath.Length + 1));
#else
                    ScreenCapture.CaptureScreenshot(inheritedShot);
#endif
                    await Until(() => File.Exists(inheritedShot) && new FileInfo(inheritedShot).Length > 0);
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_INHERITED_LIGHTING_OK: body={body}, bindings={bindings.Count}");
                }
                // Call the public inspection routes themselves, not the script
                // controller. The host compares these orders with ARM fixtures.
                var directPublications = new JArray();
                void RecordDirectPublication(string fixture)
                {
                    var models = session.ActiveVisual.transform.parent.GetComponentsInChildren<Renderer>()
                        .Where(renderer => renderer.enabled).SelectMany(renderer => renderer.sharedMaterials)
                        .Where(material => material != null)
                        .Select(material => material.GetTag("LovePlusSourceModel", false))
                        .Where(value => !string.IsNullOrEmpty(value)).Distinct().ToArray();
                    var order = session.NativeLightingModelOrder();
                    Require(models.Length > 0 && !models.Except(order).Any(),
                        "Direct preview omitted visible sources from its native material history: " + fixture);
                    directPublications.Add(new JObject { ["fixture"] = fixture,
                        ["models"] = new JArray(order), ["visibleModels"] = new JArray(models) });
                    File.WriteAllText(Path.Combine(output, "direct-cloth-publications.json"), directPublications.ToString());
                }
                await session.SelectGirlAsync(0);
                foreach (var selector in new uint[] { 131, 78, 745, 131 })
                {
                    await session.ApplyClothAsync(selector, 0);
                    RecordDirectPublication("direct-cloth-" + selector);
                }
                for (var girl = 0; girl < 3; girl++)
                {
                    await session.ApplyRoleDefaultDescriptorAsync(girl);
                    RecordDirectPublication("role-default-" + girl);
                }
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_DIRECT_CLOTH_OK: 7 public-route publications");
                var regionData = JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotionRegions").text);
                var motionCount = (int)JObject.Parse(LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeMotions").text)["selector_count"];
                for (var girl = 0; girl < 3; girl++)
                foreach (var automaticSelector in new[] { 2, 5 })
                {
                    var item = automaticData["items"].Select(row => (uint)row["selector"]).First(value =>
                        LovePlusNativeAutoUpperPolicy.SelectItems(girl, new[] { value }) == automaticSelector);
                    Execute($"fashionSetCloth(selector: {skirtClothing[girl]}, girl: {girl})\n" +
                        $"fashionClearItem(girl: {girl})\nfashionAddItem(selector: {item}, girl: {girl})\non(girl: {girl})");
                    await Until(() => !session.IsAppearanceLoading && session.HasLoadedExternalModel);
                    var resource = (string)regionData["regions"][0][automaticSelector]["animation"];
                    var motion = Enumerable.Range(0, motionCount).First(value =>
                    {
                        var target = LovePlusNativeMotionCatalog.Target((uint)value,
                            LovePlusCharacterAxes.PresentationAxisFromStoryGirl((uint)girl),
                            session.ActivePresentation.MotionModelVariantAxis);
                        return target != null && !target.native_auto_idle && session.CanPlayMotion((uint)value, girl) &&
                            target.phase_groups.All(phase => !LovePlusNativeAutoUpperPolicy.Excludes(resource,
                                LovePlusNativeSkirtState.Animation(phase.native_resource)));
                    });
                    Execute($"motion(blend: 0, selector: {motion})");
                    await Until(() => session.MotionRegions.AutomaticUpper.Ready &&
                        session.MotionRegions.AutomaticUpper.Descriptor?.First.Resource == resource);
                    page.FrameWholeCharacter();
                    await Task.Delay(100);
                    var screenshot = Path.Combine(output, $"girl-{girl}-automatic-{automaticSelector}.png");
#if UNITY_ANDROID && !UNITY_EDITOR
                    ScreenCapture.CaptureScreenshot(screenshot.Substring(Application.persistentDataPath.Length + 1));
#else
                    ScreenCapture.CaptureScreenshot(screenshot);
#endif
                    await Until(() => File.Exists(screenshot) && new FileInfo(screenshot).Length > 0);
                    Require(!session.MotionRegions.AutomaticUpper.Inactive, "Device automatic overlay stayed inactive");
                    Debug.Log($"LOVEPLUS_PRESENTATION_DEVICE_AUTOMATIC_OK: girl={girl}, item={item}, overlay={resource}, motion={motion}");
                }
                if (verifyCombinations)
                    await LovePlusPresentationCombinationValidation.Run(session, Execute, Until, EndOfFrame, output, selectors, girls);
                await VerifyInitialMotionVisibility(page, session, Execute, output);
                if (verifyReleaseCycles) await VerifyReleaseCycles(page, session, Execute, output);
                // Returning to an embedded surface must release the external
                // owner and bind that surface's own character again.
                page.GetComponentsInChildren<UnityEngine.UI.Button>(true)
                    .Single(button => button.name == "Back").onClick.Invoke();
                // Back prepares the title through RunLoadingTransition. A
                // single yield can precede ShowTitleImmediate/Hide, even when
                // resource ownership is correct; await the actual boundary.
                await Until(() => !page.IsVisible && !session.IsActive);
                Require(!page.IsVisible && !session.IsActive,
                    "Returning from external commands retained the external visual owner");
                Require(runtimeErrors.Count == 0, "Unity runtime errors during device replay:\n" +
                    string.Join("\n", runtimeErrors));
                await CompareCatalogReaders(output);
                var interpolationInputs = Path.Combine(Application.persistentDataPath, "NativeInterpolationFixtures");
                if (Directory.Exists(interpolationInputs))
                {
                    // Explicit comparison model, not a new production PICA setting.
                    var interpolation = LovePlusCapturedInterpolationValidation.RunFiles(
                        Directory.GetFiles(interpolationInputs, "*.json").OrderBy(path => path).ToArray(), "8");
                    File.WriteAllText(Path.Combine(output, "native-interpolation-results.json"), interpolation.ToString());
                    await Task.Yield();
                }
                var textureInputs = Path.Combine(Application.persistentDataPath, "NativeInterpolatedTextureFixtures");
                if (Directory.Exists(textureInputs))
                {
                    var textures = await LovePlusCapturedTextureValidation.RunFiles(
                        // Explicit model for this device investigation, not a
                        // production shader setting or a per-sample best fit.
                        Directory.GetFiles(textureInputs, "*.json").OrderBy(path => path).ToArray(), true, "coarse");
                    File.WriteAllText(Path.Combine(output, "native-interpolated-texture-results.json"), textures.ToString());
                }
                var writeGateSamples = LovePlusNativeWriteGateValidation.Run();
                File.WriteAllText(Path.Combine(output, "native-write-gate-results.json"), new JObject
                {
                    ["samples"] = writeGateSamples,
                    ["gpu"] = SystemInfo.graphicsDeviceType.ToString(),
                    ["full_frame_verified"] = false
                }.ToString());
                // Optional local fixtures are not part of the content package.
                // This runs only inside the explicitly requested device probe.
                var fragmentInputs = Path.Combine(Application.persistentDataPath, "NativeFragmentFixtures");
                if (Directory.Exists(fragmentInputs))
                {
                    var fragmentResults = new JArray();
                    foreach (var path in Directory.GetFiles(fragmentInputs, "*.json").OrderBy(value => value))
                    {
                        var report = JObject.Parse(File.ReadAllText(path));
                        foreach (var shader in LovePlusNativeFragmentValidation.ProductionShaders)
                        {
                            var samples = LovePlusNativeFragmentValidation.Run(report, shader);
                            fragmentResults.Add(new JObject { ["fixture"] = Path.GetFileName(path),
                                ["shader"] = shader, ["samples"] = samples,
                                ["gpu"] = SystemInfo.graphicsDeviceType.ToString(),
                                ["pixel_comparison_verified"] = false });
                            File.WriteAllText(Path.Combine(output, "native-fragment-results.json"), fragmentResults.ToString());
                            await Task.Yield();
                        }
                    }
                    Require(fragmentResults.Count != 0, "Native fragment fixture directory is empty");
                }
                Require(runtimeErrors.Count == 0, "Unity runtime errors during catalog comparison:\n" +
                    string.Join("\n", runtimeErrors));
                File.WriteAllText(Path.Combine(output, "result.txt"),
                    "PASS: exact Rinko MP3 reproduction + 7 presentation cases + native vertex bindings + original replacement mips + 6 regional/skirt cases + 3 gaze cases + 3 nonzero-force cases + 3 scene wind cases + native weather commands + embedded raw materials + 5 moving backgrounds with original optional MANM + 2 inherited-lighting outfits + 6 automatic clothing overlays + return to embedded title + no runtime errors\n");
                Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_PROBE_OK: " + output);
            }
            catch (Exception exception)
            {
                File.WriteAllLines(Path.Combine(output, "on-phases.txt"), loadingPhases);
                File.WriteAllText(Path.Combine(output, "on-frames.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(loadFrames.Take(loadFrameCount)));
                File.WriteAllText(Path.Combine(output, "result.txt"), "FAIL: " + exception);
                Debug.LogError("LOVEPLUS_PRESENTATION_DEVICE_PROBE_FAILED: " + exception);
            }
            finally
            {
                measuringLoad = false;
                Application.SetStackTraceLogType(LogType.Log, previousInformationalStackTrace);
                StopLoadProfile();
                Application.logMessageReceived -= CaptureError;
                LovePlusModelLoadTiming.Sampled -= CaptureTiming;
            }
        }

        private static string DescribeRenderer(Renderer renderer)
        {
            var names = new System.Collections.Generic.List<string>();
            for (var node = renderer.transform; node != null; node = node.parent) names.Add(node.name);
            names.Reverse();
            return string.Join("/", names) + $" active={renderer.gameObject.activeInHierarchy}";
        }

        private async Task VerifyInitialMotionVisibility(LovePlusInstructionDebugPage page,
            LovePlusExternalModelCommandSession session, Action<string> execute, string output)
        {
            var rows = new JArray();
            var clothing = new[] { 83, 161, 252 }; // Test fixtures, not runtime selectors.
            for (var girl = 0; girl < clothing.Length; girl++)
            foreach (var delay in new[] { 0, 200 })
            {
                page.Hide();
                await EndOfFrame();
                await EndOfFrame();
                page.Show();
                var root = session.ActiveVisual.transform.parent;
                var publications = 0;
                void CheckPublication(string phase, double milliseconds)
                {
                    if (phase != "appearance/publish-visuals") return;
                    Require(session.MotionOwner != null && !session.IsMotionStartPending,
                        "Appearance was published before the requested first motion was sampled");
                    if (session.ActiveVisual.activeInHierarchy)
                        LovePlusPresentationCombinationValidation.VerifyPublishedPalettes(session);
                    publications++;
                }
                LovePlusModelLoadTiming.Sampled += CheckPublication;
                try
                {
                    execute($"fashionSetCloth(selector: {clothing[girl]}, girl: {girl})\n" +
                        $"on(girl: {girl})\nmotion(delay: {delay}, blend: 0, selector: 1)");
                    Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "First on displayed a baseline before asynchronous assembly");
                    var waitingFrames = 0;
                    var deadline = Time.realtimeSinceStartup + 90;
                    while (session.IsAppearanceLoading || session.IsMotionStartPending)
                    {
                        await EndOfFrame();
                        Require(Time.realtimeSinceStartup < deadline, "First-pose visibility test timed out");
                        if (session.IsAppearanceLoading || session.IsMotionStartPending)
                        {
                            Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                                "A rendered frame exposed an unready outfit or first-motion bind pose");
                            waitingFrames++;
                        }
                    }
                    Require(waitingFrames > 0 && publications > 0 && session.MotionOwner != null &&
                        root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "Complete first pose was never published after hidden preparation");
                    execute("off()");
                    await EndOfFrame();
                    Require(!root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "off left a prepared character visible");
                    execute($"on(girl: {girl})");
                    await Until(() => !session.IsAppearanceLoading);
                    await EndOfFrame();
                    Require(session.MotionOwner != null && root.GetComponentsInChildren<Renderer>().Any(value => value.enabled),
                        "Repeated on lost the prepared motion");
                    rows.Add(new JObject { ["girl"] = girl, ["delay_ms"] = delay,
                        ["hidden_rendered_frames"] = waitingFrames, ["publications"] = publications });
                    File.WriteAllText(Path.Combine(output, "first-pose-visibility.json"), rows.ToString());
                }
                finally { LovePlusModelLoadTiming.Sampled -= CheckPublication; }
            }
            Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_FIRST_POSE_OK: all 3 girls, immediate/delayed motion, repeated off/on");
        }

        // Opt-in stress after the ordinary replay, so first-on timings remain
        // comparable. No forced GC, UnloadUnusedAssets or external file writes.
        private static async Task VerifyReleaseCycles(LovePlusInstructionDebugPage page,
            LovePlusExternalModelCommandSession session, Action<string> execute, string output)
        {
            var rows = new System.Collections.Generic.List<object>();
            var clothing = new[] { 83, 161, 252 }; // Existing replay fixtures, not runtime mapping.
            for (var round = 0; round < 3; round++)
            for (var girl = 0; girl < clothing.Length; girl++)
            {
                page.Hide();
                var boundary = Time.frameCount + 2;
                await Until(() => Time.frameCount >= boundary);
                page.Show();
                var timer = System.Diagnostics.Stopwatch.StartNew();
                long observedPeak = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                execute($"fashionSetCloth(selector: {clothing[girl]}, girl: {girl})\n" +
                    $"on(girl: {girl})\nmotion(selector: 1)\nsetFace(selector: 1)");
                await Until(() =>
                {
                    observedPeak = Math.Max(observedPeak,
                        UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong());
                    return !session.IsAppearanceLoading && session.HasLoadedExternalModel;
                });
                var readyMs = timer.Elapsed.TotalMilliseconds;
                var owner = session.ActiveVisual;
                var renderers = owner.GetComponentsInChildren<Renderer>(true);
                var meshes = renderers.OfType<SkinnedMeshRenderer>().Select(value => value.sharedMesh)
                    .Where(value => value != null).Distinct().ToArray();
                page.Hide();
                boundary = Time.frameCount + 2;
                await Until(() => Time.frameCount >= boundary);
                Require(!session.IsActive && !session.HasLoadedExternalModel,
                    "Release cycle retained its external session");
                Require(owner == null && renderers.All(value => value == null),
                    "Release cycle retained its imported visual objects");
                Require(meshes.All(value => value == null),
                    "Release cycle retained its imported or native skin mesh");
                rows.Add(new
                {
                    round, girl, readyMs, observedPeakAllocatedBytes = observedPeak,
                    releasedAllocatedBytes = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong(),
                    releasedReservedBytes = UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong(),
                    managedBytes = GC.GetTotalMemory(false),
                    liveMeshes = Resources.FindObjectsOfTypeAll<Mesh>().Length,
                    liveMaterials = Resources.FindObjectsOfTypeAll<Material>().Length,
                    liveTextures = Resources.FindObjectsOfTypeAll<Texture>().Length,
                    liveClips = Resources.FindObjectsOfTypeAll<AnimationClip>().Length,
                    destroyedRenderers = renderers.Length, destroyedMeshes = meshes.Length
                });
                File.WriteAllText(Path.Combine(output, "release-cycles.json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(rows, Newtonsoft.Json.Formatting.Indented));
            }
            // Restore the page so the existing real Back-button check still runs.
            page.Show();
        }

        // Probe-only, after the visual replay: equal files/readers/parser, only
        // field/constructor access differs. Does not contaminate first-on data.
        private static async Task CompareCatalogReaders(string output)
        {
            var root = LovePlus.Content.LovePlusExternalContentRoot.DefaultPath;
            var physicsJson = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativePhysics").text;
            var report = await Task.Run(() =>
            {
                var scan = LovePlus.Content.LovePlusExternalContentScanner.ScanPackagesFast(root,
                    new[] { LovePlusPerformanceLibrary.PackageId, LovePlusModelDebugLibrary.PackageId });
                var file = scan.FindFile(LovePlusPerformanceLibrary.PackageId, LovePlusPerformanceLibrary.CatalogFileId);
                var catalog = Newtonsoft.Json.JsonConvert.DeserializeObject<LovePlusPerformanceCatalog>(File.ReadAllText(file.FullPath));
                var paths = new[]
                {
                    scan.FindFile(LovePlusPerformanceLibrary.PackageId, catalog.presentation_file_id).FullPath,
                    scan.FindFile(LovePlusPerformanceLibrary.PackageId, catalog.fashion_file_id).FullPath,
                    scan.FindFile(LovePlusModelDebugLibrary.PackageId, LovePlusModelDebugLibrary.CatalogFileId).FullPath,
                    scan.FindFile(LovePlusAnimationPackLibrary.PackageId, LovePlusAnimationPackLibrary.CatalogFileId).FullPath,
                    Path.Combine(root, "images", "all", "index.json"),
                    Path.Combine(root, "catalog.json")
                };
                var types = new[] { typeof(LovePlusPresentationDocument), typeof(LovePlusFashionDocument),
                    typeof(LovePlusModelDebugCatalog), typeof(LovePlusAnimationDebugCatalog),
                    typeof(LovePlusFashionTextureLibrary.Index), typeof(LovePlus.Content.LovePlusContentCatalog) };
                var baseline = new Newtonsoft.Json.Serialization.DefaultContractResolver();
                var generated = new LovePlus.Content.LovePlusCatalogJson();
                var rows = new System.Collections.Generic.List<object>();
                for (var run = 0; run < 2; run++)
                {
                    for (var order = 0; order < 2; order++)
                    {
                        var optimized = (order + run) % 2 == 1;
                        var serializer = new Newtonsoft.Json.JsonSerializer
                        {
                            ContractResolver = optimized ? generated : baseline,
                            CheckAdditionalContent = true
                        };
                        for (var index = 0; index < paths.Length; index++)
                        {
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            using (var input = File.OpenText(paths[index]))
                            using (var reader = new Newtonsoft.Json.JsonTextReader(input))
                                GC.KeepAlive(serializer.Deserialize(reader, types[index]));
                            rows.Add(new { run, optimized, document = types[index].Name,
                                milliseconds = watch.Elapsed.TotalMilliseconds });
                        }
                        var physicsWatch = System.Diagnostics.Stopwatch.StartNew();
                        using (var input = new StringReader(physicsJson))
                        using (var reader = new Newtonsoft.Json.JsonTextReader(input))
                            GC.KeepAlive(serializer.Deserialize<LovePlusNativePhysicsDocument>(reader));
                        rows.Add(new { run, optimized, document = nameof(LovePlusNativePhysicsDocument),
                            milliseconds = physicsWatch.Elapsed.TotalMilliseconds });
                    }
                }
                return rows;
            });
            File.WriteAllText(Path.Combine(output, "catalog-reader-comparison.json"),
                Newtonsoft.Json.JsonConvert.SerializeObject(report, Newtonsoft.Json.Formatting.Indented));
            Debug.Log("LOVEPLUS_PRESENTATION_CATALOG_COMPARISON_OK");
        }

        private static void VerifyNativeVertexPath(LovePlusExternalModelCommandSession session)
        {
            var count = 0;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in session.ActiveVisual.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!renderer.enabled || !renderer.sharedMaterials.Any(material => material != null &&
                    material.shader.name.StartsWith("LovePlus/Character Unlit", StringComparison.Ordinal))) continue;
                renderer.GetPropertyBlock(block);
                Require(block.GetFloat("_NativeVertexPath") == 1,
                    "Visible device renderer bypasses native vertex lighting: " + renderer.name);
                var rows = block.GetVectorArray("_NativeVertexBoneRows");
                Require(rows.Length > 0 && rows.All(row => float.IsFinite(row.x) && float.IsFinite(row.y) &&
                    float.IsFinite(row.z) && float.IsFinite(row.w)), "Nonfinite native device skin palette");
                count++;
            }
            Require(count > 0, "No visible device native vertex bindings");
            VerifyPresentationLayoutScale(session);
            Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_VERTEX_OK: renderers=" + count);
        }

        private static void VerifyPresentationLayoutScale(LovePlusExternalModelCommandSession session)
        {
            var space = session.ActiveVisual.GetComponentInParent<LovePlusNativePresentationSpace>(true);
            Require(space != null, "Character display adapter has no native lighting boundary");
            var owners = space.GetComponentsInChildren<LovePlusNativeBoneMatrices>();
            var renderers = space.GetComponentsInChildren<SkinnedMeshRenderer>()
                .Where(renderer => renderer.enabled).ToArray();
            var block = new MaterialPropertyBlock();
            Vector4[] Rows(SkinnedMeshRenderer renderer)
            {
                renderer.GetPropertyBlock(block);
                return block.GetVectorArray("_NativeVertexBoneRows");
            }
            foreach (var owner in owners) owner.Publish();
            var before = renderers.Select(Rows).ToArray();
            var layoutScale = space.transform.localScale;
            try
            {
                // No await, render or simulation tick during this comparison.
                // Only the display adapter changes; actual poses are frozen.
                space.transform.localScale = Vector3.one;
                foreach (var owner in owners) owner.Publish();
                for (var i = 0; i < renderers.Length; i++)
                {
                    var actual = Rows(renderers[i]);
                    Require(actual.Length == before[i].Length, "Layout scale changed the native palette size");
                    for (var row = 0; row < actual.Length; row++)
                        for (var column = 0; column < 3; column++)
                            Require(Mathf.Abs(actual[row][column] - before[i][row][column]) < .00002f,
                                "Display scale leaked into original normal palette: " + renderers[i].name);
                }
            }
            finally
            {
                space.transform.localScale = layoutScale;
                foreach (var owner in owners) owner.Publish();
            }
            Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_LAYOUT_SCALE_OK: renderers=" + renderers.Length);
        }

        private static void VerifyReplacementMipCounts(LovePlusExternalModelCommandSession session, bool requireReplacement)
        {
            var materials = session.ActiveVisual.transform.parent.GetComponentsInChildren<Renderer>(true)
                .Where(renderer => renderer.enabled && renderer.gameObject.activeInHierarchy)
                .SelectMany(renderer => renderer.sharedMaterials).Where(material => material != null).Distinct().ToArray();
            var count = 0;
            foreach (var path in session.AppliedFashionTexturePaths)
            {
                var package = int.Parse(path.Split('/')[0].Substring(8));
                foreach (var change in LovePlus.Models.LovePlusNativeMaterialState.TextureChanges(package)
                    .Where(change => change.path == path))
                    foreach (var material in materials.Where(material =>
                        material.GetTag("LovePlusSourcePackage", false) == $"Package_{change.target_package:00000}"))
                        foreach (var texture in material.GetTexturePropertyNames().Select(material.GetTexture)
                            .OfType<Texture2D>().Where(texture =>
                                LovePlus.Models.LovePlusFashionTextureLibrary.NormalizeName(texture.name) == change.name))
                        {
                            Require(texture.mipmapCount == 1 + change.mip_paths.Length,
                                "Device replacement lost native TEXI levels: " + path);
                            count++;
                        }
            }
            // Not every native assembly requests tex_change: 0x201588 returns
            // no fixed-face auxiliary for default Manaka/Nene. Require actual
            // bindings whenever a replacement was applied or the fixture
            // explicitly requires one (Rinko's face / clothing variant).
            Require(count > 0 || (!requireReplacement && session.AppliedFashionTexturePaths.Count == 0),
                "Device mip check did not find applied replacement bindings: " + string.Join(",", session.AppliedFashionTexturePaths));
            Debug.Log("LOVEPLUS_PRESENTATION_DEVICE_MIPS_OK: bindings=" + count);
        }

        private Task EndOfFrame()
        {
            var completion = new TaskCompletionSource<bool>();
            StartCoroutine(CompleteFrame(completion));
            return completion.Task;
        }

        private static System.Collections.IEnumerator CompleteFrame(TaskCompletionSource<bool> completion)
        {
            yield return new WaitForEndOfFrame();
            completion.SetResult(true);
        }

        private static async Task Until(Func<bool> predicate)
        {
            var deadline = Time.realtimeSinceStartup + 90;
            while (!predicate())
            {
                Require(Time.realtimeSinceStartup < deadline, "Presentation test timed out");
                await Task.Yield();
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
