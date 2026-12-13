using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusBackgroundMotionCommandSmokeTest
    {
        [MenuItem("LovePlus/Verify Background Motion Commands")]
        public static void Run()
        {
            VerifyNativeCommandContract();
            VerifyFadeSelectionByProcess();
            VerifyOriginalVibrationProfiles();
            VerifySecondaryBackground();
            Debug.Log("LOVEPLUS_BACKGROUND_MOTION_COMMANDS_OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void VerifyNativeCommandContract()
        {
            var background = new RecordingBackgroundMotionSink();
            var commands = LovePlusNativeCommands.CreateDefault(
                null, background: background);

            Require(Execute(commands, NativeCall(65, "bgMoveStart", Constant(3), Constant(4))) == 2 &&
                    Execute(commands, NativeCall(64, "bgMoveStop")) == 0 &&
                    Execute(commands, NativeCall(68, "bgSetVibration", Constant(4), Constant(0x101))) == 2 &&
                    Execute(commands, NativeCall(68, "bgSetVibration")) == 0 &&
                    Execute(commands, NativeCall(1171, "bgMove3DSpeed", Constant(80), Constant(uint.MaxValue))) == 2 &&
                    Execute(commands, NativeCall(1171, "bgMove3DSpeed")) == 0 &&
                    Execute(commands, NativeCall(1176, "bgMove3DResetOffset", Constant(4))) == 1 &&
                    Execute(commands, NativeCall(1176, "bgMove3DResetOffset")) == 0,
                "background movement commands did not preserve the original argc result");
            Require(background.Movement.SequenceEqual(new[] { true, false }) &&
                    background.Vibration.SequenceEqual(new uint[] { 1 }) &&
                    background.Speed.SequenceEqual(new[] { -1 }) && background.ResetCount == 2,
                "background movement commands did not route their original arguments and no-ops");
            foreach (var id in new uint[] { 64, 65, 68, 1171, 1176 })
                Require(commands.GetImplementationStatus(id) == NativeCommandImplementationStatus.Verified,
                    "background motion requires a dedicated default handler for native " + id);
        }

        private static void VerifyFadeSelectionByProcess()
        {
            var background = new RecordingBackgroundMotionSink();
            var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
            var first = new LovePlusLoverScriptProcessState(0);
            var second = new LovePlusLoverScriptProcessState(2);
            var restored = new List<uint>();
            first.BindBackgroundFadeAtRoot(restored.Add);
            Require(Execute(commands, NativeCall(66, "bgFadeOut", Constant(9), Constant(0)), first) == 2 &&
                    Execute(commands, NativeCall(67, "bgFadeIn"), second) == 0 &&
                    Execute(commands, NativeCall(67, "bgFadeIn", Constant(4), Constant(1)), first) == 2 &&
                    Execute(commands, NativeCall(66, "bgFadeOut", Constant(15), Constant(uint.MaxValue)), second) == 2,
                "background fade did not preserve the original argc result");
            Require(background.Fades.SequenceEqual(new[]
                {
                    (true, 9u, 1u, 2u), (false, 0u, 500u, 0u),
                    (false, 4u, 1u, 2u), (true, 0u, 500u, 1u)
                }) && restored.SequenceEqual(new uint[] { 0, 2 }),
                "background fade targets must be local to the actual ScriptProcess and shared across its roots");
        }

        private static void VerifyOriginalVibrationProfiles()
        {
            var root = new GameObject("Original background vibration smoke");
            try
            {
                var background = root.AddComponent<LovePlusBackgroundPresentationController>();
                var camera = root.AddComponent<Camera>();
                background.Initialize(camera, LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "resource/animations/runtime/unity_backgrounds_v1.json")));

                background.SetBackgroundVibration(1);
                Require(
                    background.BackgroundVibrationPreset == 1 &&
                    background.BackgroundVibrationOffset == Vector2.zero,
                    "preset one did not reset the original vibration phase");
                background.AdvanceBackgroundVibration(0f);
                Require(background.BackgroundVibrationOffset == new Vector2(1f, 2f),
                    "the first original cosine sample at elapsed zero must land at the positive amplitudes");
                background.AdvanceBackgroundVibration(0.25f);
                Require(
                    background.BackgroundVibrationOffset == new Vector2(0f, -2f),
                    "preset one did not reproduce the original 60/110 cpm profile");

                background.SetBackgroundVibration(2);
                Require(background.BackgroundVibrationOffset == new Vector2(0f, -2f),
                    "changing the original vibration preset wrote the current offset before the next tick");
                background.AdvanceBackgroundVibration(0.0625f);
                Require(
                    background.BackgroundVibrationOffset == new Vector2(0f, 1f),
                    "preset two did not reproduce the original 240/120 cpm profile");

                background.SetBackgroundVibration(3);
                background.AdvanceBackgroundVibration(0.25f);
                Require(background.BackgroundVibrationOffset == new Vector2(1f, -1f),
                    "preset three did not reproduce the original 10/90 cpm profile");

                background.SetBackgroundVibration(4);
                background.AdvanceBackgroundVibration(1f);
                Require(background.BackgroundVibrationOffset == new Vector2(0f, -1f),
                    "preset four did not preserve its zero-X, 30-cpm Y profile");

                background.SetBackgroundVibration(0x1ff);
                Require(background.BackgroundVibrationPreset == 0xff &&
                    background.BackgroundVibrationOffset == new Vector2(0f, -1f),
                    "invalid preset did not preserve the current offset until the next tick");
                background.AdvanceBackgroundVibration(0.0625f);
                Require(background.BackgroundVibrationOffset == Vector2.zero,
                    "invalid preset retained the previous vibration offset after the next tick");
                background.SetBackgroundVibration(1);
                background.AdvanceBackgroundVibration(0.25f);
                background.SetBackgroundVibration(0);
                background.AdvanceBackgroundVibration(0.0625f);
                Require(background.BackgroundVibrationOffset == Vector2.zero,
                    "preset zero did not disable background vibration at the next tick");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void VerifySecondaryBackground()
        {
            var root = new GameObject("Original lower background command smoke");
            try
            {
                var background = root.AddComponent<LovePlusBackgroundPresentationController>();
                var document = LovePlusBackgroundDocument.FromJson(File.ReadAllText(
                    "resource/animations/runtime/unity_backgrounds_v1.json"));
                // Exercise the real selector and sprite owner without requiring the external JPEG in batch mode.
                document.resource_rows.Single(row => row.background_id == 11015).status = "no_static_image";
                var camera = root.AddComponent<Camera>();
                background.Initialize(camera, document);
                var scenarioActive = true;
                var safeArea = new GameObject("Safe area", typeof(RectTransform));
                safeArea.transform.SetParent(root.transform, false);
                ((RectTransform)safeArea.transform).sizeDelta = new Vector2(240, 534);
                background.BindSecondaryBackground((RectTransform)safeArea.transform, () => scenarioActive, 32f);
                var companion = safeArea.transform.Find("Scenario Companion Background");
                var picture = companion.Find("Background plane").GetComponent<RawImage>();
                var ground = companion.Find("Ground layer").GetComponent<RawImage>();
                var commands = LovePlusNativeCommands.CreateDefault(null, background: background);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, commands);
                uint Call(uint id, params uint[] args) =>
                    LovePlusNativeWeatherSmokeTest.Execute(commands, runtime, id, args).ReturnValue;
                var layer = background.SecondaryBackground;

                background.SetBackground(11015, 0);
                var primary = background.Current;
                Require(primary?.Resource.background_id == 11015, "The primary 972 fixture did not select 11015.");
                Require(Call(1111, 11104) == 1 && layer.Kind == LovePlusSecondaryBackgroundKind.SolidBlack &&
                    ReferenceEquals(background.Current, primary), "1111 changed the main 11015 frame.");
                Require(Call(1111) == 0 && Call(1111, 0x10000 + 11104) == 1 && layer.Selector == 11104,
                    "Zero arguments or a wrapped solid selector changed the secondary frame.");
                background.AdvanceSecondaryBackground(16666667UL);
                Require(!companion.gameObject.activeSelf, "1111 presented before the first resource-ready tick.");
                background.AdvanceSecondaryBackground(16666667UL);
                Require(layer.PresentedKind == LovePlusSecondaryBackgroundKind.SolidBlack && !companion.gameObject.activeSelf &&
                    camera.rect == new Rect(0f, 0f, 1f, 1f) && !picture.raycastTarget && !ground.raycastTarget,
                    "The native companion solid covered the main camera or intercepted input.");
                Require(Call(1111, 777, 0x10000 + 11076) == 2 && layer.Kind == LovePlusSecondaryBackgroundKind.ScrollingPattern &&
                    LovePlusSecondaryBackgroundState.ScrollingPatternTexture == 0x14f80005 &&
                    ReferenceEquals(background.Current, primary), "The 972 scroll-pattern transition changed the main owner.");

                background.AdvanceSecondaryBackground(16666667UL);
                Require(layer.PresentedKind == LovePlusSecondaryBackgroundKind.SolidBlack,
                    "The change to the resident bank was synchronous.");
                background.AdvanceSecondaryBackground(16666667UL);
                Require(companion.GetComponent<CanvasGroup>().alpha is > 0f and < 1f &&
                    picture.texture?.name == "Scr_Pettern" && ground.texture?.name == "BG_Grd_Parts_00" &&
                    picture.uvRect == new Rect(0f, 0f, 1024f / 72f, 768f / 72f),
                    "The real companion did not publish the two original textures with native UV extents.");
                scenarioActive = false;
                background.AdvanceSecondaryBackground(1000999999UL);
                Require(!companion.gameObject.activeSelf && layer.PatternX == 30f && layer.PatternY == -30f,
                    "Hiding the secondary background stopped the native clock.");
                scenarioActive = true;
                Call(1111, 11076);
                background.AdvanceSecondaryBackground(1000000UL);
                Require(layer.PatternX > 30f, "Selecting the same pattern reset phase one tick too early.");
                background.AdvanceSecondaryBackground(1000000UL);
                Require(layer.PatternX == 0f && layer.PatternY == 0f && companion.gameObject.activeSelf,
                    "Rebinding the same visible secondary texture failed to restart its phase.");
                Call(68, 1);
                background.AdvanceBackgroundVibration(0);
                background.AdvanceSecondaryBackground(0);
                Require(background.SecondaryBackgroundVibrationOffset == new Vector2(1, 2) &&
                    picture.rectTransform.anchoredPosition == new Vector2(1, 2) &&
                    ground.rectTransform.anchoredPosition == new Vector2(1, 2),
                    "The secondary background did not render the E9 vibration sample on both images.");
                Require(Call(518, 18) == 1 && !layer.LowerLcdRequested, "518 routed drawing without a Studio manager.");
                var studio = new LovePlusOrdinaryScenePresentationState();
                LovePlusCameraPresentationCommands.Bind(runtime, new LovePlusCameraPresentationCommands.Inputs
                    { ProcessOwner = runtime, Studio = studio });
                Require(Call(518) == 0 && layer.LowerLcdRequested &&
                    ((RectTransform)companion).anchorMin.y == 1f && Enumerable.Range(0, 4).All(i =>
                    studio.GetMode(i) == 2 && studio.GetFlag(i) == 0), "518 did not notify the secondary owner and write all Studio slots.");

                Require(Call(517, 0, 800) == 2 && !layer.LowerLcdRequested &&
                    ((RectTransform)companion).anchorMin.y == 0f && layer.Selector == 11076,
                    "517 did not clear the E9 drawing request while preserving the selected background.");
                var restoredCamera = false;
                LovePlusOrdinarySceneCommands.BindBackup(commands, studio,
                    (camera, duration) => restoredCamera = true,
                    motion => { }, background: background);
                Call(518);
                Require(Call(517) == 0 && !layer.LowerLcdRequested && !restoredCamera,
                    "517 cleared the E9 request only when a Studio backup existed.");

                Call(1111, 11105);
                background.SetBackground(30000, 0);
                Require(layer.Selector == 11105, "Native static special 30000 replaced the secondary selection.");
                background.SetBackground(11078, 0); // Actual EA scene selection installs the lower pattern.
                Require(layer.Kind == LovePlusSecondaryBackgroundKind.ScrollingPattern,
                    "Selecting an EA scene did not restore the independent scrolling pattern.");
                Call(518);
                background.RetireSecondaryBackground();
                Require(layer.Selector == -1 && !layer.LowerLcdRequested && !companion.gameObject.activeSelf &&
                    picture.texture == null && ground.texture == null &&
                    background.SecondaryBackgroundVibrationOffset == Vector2.zero, "A retired secondary layer retained its request.");
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                    { ProcessPresent = false });
                Require(Call(1111, 11104) == 1 && layer.Selector == -1, "Absent Process still wrote the lower frame.");
                LovePlusSecondaryBackgroundAssets.Validate();
                Debug.Log("LOVEPLUS_SECONDARY_BACKGROUND_OK: rendered 972 secondary sequence, phase, vibration, routing and retirement");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static uint Execute(
            NativeCommandRegistry commands,
            ScenarioOperation operation,
            LovePlusLoverScriptProcessState process = null)
        {
            var sourceOffset = operation.source_offsets[0];
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
            var status = runtime.Start(new ScenarioObjectIr
            {
                index = 0,
                entry_points = new[]
                {
                    new ScenarioEntryPoint
                    {
                        index = 0,
                        selector = 0,
                        target = "L_0000"
                    }
                },
                blocks = new[]
                {
                    new ScenarioBasicBlock
                    {
                        label = "L_0000",
                        operations = new[] { operation },
                        state_out = new ScenarioBlockState
                        {
                            accumulator = Constant(0),
                            condition_flag = Constant(0)
                        },
                        terminator = new ScenarioTerminator
                        {
                            op = "return",
                            value = new ScenarioExpression
                            {
                                kind = "operation_result",
                                operation = "dispatch_id",
                                source_offset = sourceOffset
                            }
                        }
                    }
                }
            }, 0);
            Require(status == ScenarioRuntimeStatus.Completed, runtime.Error?.ToString());
            return runtime.ReturnValue;
        }

        private static ScenarioExpression Constant(uint value) => new ScenarioExpression
        {
            kind = "constant",
            value = new JValue(value)
        };

        private static ScenarioOperation NativeCall(
            long functionId,
            string function,
            params ScenarioExpression[] values) => new ScenarioOperation
        {
            op = "call_native",
            function_id = functionId,
            function = function,
            argument_count = values.Length,
            source_offsets = new[] { checked((int)functionId) },
            arguments = values.Select((value, index) => new ScenarioArgument
            {
                push_index = index,
                value = value
            }).ToArray()
        };

        private static void Require(bool condition, string message)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    message ?? "background motion command smoke failed");
            }
        }

        private sealed class RecordingBackgroundMotionSink :
            IScenarioBackgroundSink,
            IScenarioBackgroundMotionSink,
            IScenarioBackgroundSpeedSink,
            IScenarioMovingBackgroundOffsetSink,
            IScenarioProcessBackgroundFadeSink
        {
            public readonly List<bool> Movement = new List<bool>();
            public readonly List<uint> Vibration = new List<uint>();
            public readonly List<int> Speed = new List<int>();
            public readonly List<(bool, uint, uint, uint)> Fades = new();
            public int ResetCount;

            public void SetBackground(
                uint selector,
                uint optionMask0,
                uint optionMask1)
            {
            }

            public void SetBackgroundMovement(bool enabled) =>
                Movement.Add(enabled);

            public void SetBackgroundVibration(uint preset) =>
                Vibration.Add(preset);

            public void SetBackgroundSpeed(int speed) => Speed.Add(speed);

            public void ResetMovingBackgroundOffset() => ResetCount++;

            public void FadeBackground(bool fadeOut, uint mode, uint durationMilliseconds, uint targetState) =>
                Fades.Add((fadeOut, mode, durationMilliseconds, targetState));
        }
    }

    public sealed class LovePlusSecondaryBackgroundAssets /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 0;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        internal static void Validate()
        {
            Check(LovePlusBackgroundPresentationController.SecondaryPatternPath, 128, 128, TextureWrapMode.Repeat);
            Check(LovePlusBackgroundPresentationController.SecondaryGroundPath, 8, 256, TextureWrapMode.Clamp);
        }

        private static void Check(string path, int width, int height, TextureWrapMode wrap)
        {
            var texture = Resources.Load<Texture2D>(path);
            if (texture == null || texture.width != width || texture.height != height ||
                texture.wrapModeU != wrap || texture.wrapModeV != wrap)
                throw new BuildFailedException("Secondary background texture unavailable or incorrectly imported. Run " +
                    "python3 -m tools.LovePlusSecondaryBackgroundAssets and reimport " + path + ".");
        }
    }
}
