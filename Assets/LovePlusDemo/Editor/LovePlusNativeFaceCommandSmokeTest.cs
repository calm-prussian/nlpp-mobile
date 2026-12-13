using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeFaceCommandSmokeTest
    {
        public static void RunRelationshipFromCommandLine()
        {
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var game = new ScenarioGameState();
            var runtime = new ScenarioRuntime(game, registry);
            var command = LovePlusNativeCommandTextParser.ParseMany("getLoverGirlId();")[0];
            if (command.FunctionId != 90 || command.Arguments.Count != 0)
                throw new InvalidOperationException("Lover query debug name differs from original function registry");
            if (LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, command.FunctionId).ReturnValue != uint.MaxValue)
                throw new InvalidOperationException("Absent lover state was interpreted as Manaka instead of native -1");
            // Existing portable relationship slot: explicit state must still
            // distinguish girl zero from an absent record.
            foreach (var girl in new uint[] { 0, 1, 2, uint.MaxValue })
            {
                game.WriteNativeValue(0x4749524Cu, girl);
                if (LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, command.FunctionId).ReturnValue != girl)
                    throw new InvalidOperationException("Explicit portable lover state was lost");
            }
            Debug.Log("LOVEPLUS_NATIVE_LOVER_LOOKUP_OK");
        }

        public static void RunFromCommandLine()
        {
            RunRelationshipFromCommandLine();
            RunNativeFaceCommandsFromCommandLine();
        }

        public static void RunNativeFaceCommandsFromCommandLine()
        {
            RunScriptFaceBindingFromCommandLine();
            RunCameraGazeCommandsFromCommandLine();
            var host = new GameObject("Native face command ABI test");
            try
            {
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                var registry = LovePlusNativeCommands.CreateDefault(sink);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), registry);
                var color = new LovePlus.Models.LovePlusNativeFaceColorState();
                sink.FaceColorUnlockRequested += color.UnlockStrength;
                foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 2, uint.MaxValue, 7 } })
                {
                    color.LockStrength(.75f, 100);
                    color.Tick(50);
                    var result = LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, 1162, arguments);
                    if (color.Locked || color.Elapsed != 50 || color.Target != .75f || result.ReturnValue != 1)
                        throw new InvalidOperationException("disableForceCheek did not reach the actual face-color sink");
                }
                var count = 0;
                foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/face-command-fixtures.json")))
                {
                    var state = new LovePlusNativeFaceCommandState();
                    var ready = (bool)sequence["ready"];
                    var bodyPending = (bool)sequence["body_pending"];
                    LovePlusFaceApplication? applied = null;
                    Action<LovePlusFaceCommand> apply = command => applied = state.Request(command, ready, bodyPending);
                    sink.FaceCommandRequested += apply;
                    try
                    {
                        foreach (var step in sequence["steps"])
                        {
                            applied = null;
                            if (step["function"] != null)
                                LovePlusNativeWeatherSmokeTest.Execute(registry, runtime,
                                    (uint)step["function"], step["arguments"].ToObject<uint[]>());
                            else if (step["prepare_motion"] != null)
                                state.PrepareMotion(false);
                            else if (step["native_face"] != null)
                                applied = state.StartMotion((uint)step["native_face"], (bool)step["consume_queued"]);
                            else
                            {
                                ready = true; bodyPending = false;
                                applied = state.Tick((int)step["milliseconds"], ready, bodyPending);
                            }
                            var native = step["expected"];
                            Check((long?)state.PendingSelector ?? -1, (long)native["pending"], count, "pending selector");
                            Check((long?)state.QueuedSelector ?? -1, (long)native["queued"], count, "queued selector");
                            Check(state.PendingStrength, (float)native["strength"], count, "pending strength");
                            Check(state.QueuedStrength, (float)native["queued_strength"], count, "queued strength");
                            Check(state.DelayRemainingMilliseconds, (int)native["delay"], count, "delay");
                            var calls = (JArray)native["applied"];
                            Check(applied.HasValue ? 1 : 0, calls.Count, count, "application count");
                            if (applied.HasValue)
                            {
                                Check(applied.Value.Selector, (uint)calls[0]["selector"], count, "applied selector");
                                Check(applied.Value.Strength, (float)calls[0]["strength"], count, "applied strength");
                                Check(applied.Value.BlendMilliseconds, (float)calls[0]["blend"], count, "blend");
                            }
                            count++;
                        }
                    }
                    finally { sink.FaceCommandRequested -= apply; }
                }
                Debug.Log($"LOVEPLUS_NATIVE_FACE_COMMAND_OK: VM -> Unity sink -> native owner, samples={count}");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        public static void RunCameraGazeCommandsFromCommandLine()
        {
            var host = new GameObject("Script camera gaze binding");
            try
            {
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                var actor = host.AddComponent<LovePlusCharacterPresentationController>();
                sink.FaceTowardCameraRequested += actor.SetFaceTowardCamera;
                sink.EyesTowardCameraRequested += actor.SetEyesTowardCamera;
                var registry = LovePlusNativeCommands.CreateDefault(sink);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, registry);
                var gaze = actor.GazeState;
                ScenarioCommandResult Call(uint id, params uint[] args) =>
                    LovePlusNativeWeatherSmokeTest.Execute(registry, runtime, id, args);
                const uint head = 584, eyes = 585;
                uint SavedKey(uint id) => unchecked(0xa5000000u + id * 65537u);
                game.WriteNativeValue(SavedKey(head), 11);
                game.WriteNativeValue(SavedKey(eyes), 12);

                Check(Call(head, 1).ReturnValue, 1, 0, "head arity");
                Check(Call(eyes, 17, 40, 1).ReturnValue, 3, 0, "eyes arity");
                Check(Call(head).ReturnValue, 0, 0, "head without arguments");
                Check(Call(eyes).ReturnValue, 0, 0, "eyes without arguments");
                gaze.AdvanceDelays(39);
                if (!gaze.HeadEnabled || gaze.EyesTargetAvailable)
                    throw new InvalidOperationException("Head and eyes changed together or ignored the delay.");
                gaze.AdvanceDelays(1);
                if (!gaze.EyesTargetAvailable || gaze.OverrideEyeMode != 18)
                    throw new InvalidOperationException("Delayed eye target did not reach the current character.");

                Call(eyes, uint.MaxValue, 257);
                if (!gaze.HeadEnabled || !gaze.EyesTargetAvailable || gaze.OverrideEyeMode != -1)
                    throw new InvalidOperationException("Eyes-off must retain its target and leave the head alone.");
                Call(head, 0x80000000u, 2);
                if (gaze.HeadEnabled) throw new InvalidOperationException("Head command did not clamp negative delay to zero.");
                Call(head, 2, 1);
                gaze.AdvanceDelays(1.75f);
                gaze.AdvanceDelays(.75f);
                if (gaze.HeadEnabled) throw new InvalidOperationException("Fractional native ticks advanced gaze early.");
                gaze.AdvanceDelays(1f);
                if (!gaze.HeadEnabled) throw new InvalidOperationException("Head did not advance at its whole-millisecond deadline.");
                Call(head, 0);

                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                    { ProcessPresent = false });
                Check(Call(head, 1).ReturnValue, 1, 0, "absent process head arity");
                Check(Call(eyes, 1).ReturnValue, 1, 0, "absent process eyes arity");
                if (gaze.HeadEnabled || gaze.OverrideEyeMode != -1)
                    throw new InvalidOperationException("Absent Process still wrote to the actor.");
                Check(game.ReadNativeValue(SavedKey(head)), 11, 0, "head has no saved side effect");
                Check(game.ReadNativeValue(SavedKey(eyes)), 12, 0, "eyes has no saved side effect");
                Debug.Log("LOVEPLUS_SCRIPT_CAMERA_GAZE_OK: original arity, delays, independent targets and process gate");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }

        public static void RunScriptFaceBindingFromCommandLine()
        {
            var host = new GameObject("Script face, gaze and mouth binding");
            AnimationClip[] clips = Array.Empty<AnimationClip>();
            try
            {
                var sink = host.AddComponent<UnityScenarioPresentationSink>();
                var controller = host.AddComponent<LovePlusCharacterPresentationController>();
                var commands = LovePlusNativeCommands.CreateDefault(sink);
                var game = new ScenarioGameState();
                var runtime = new ScenarioRuntime(game, commands);
                var face = new LovePlusNativeFaceCommandState();
                sink.FaceCommandRequested += c => face.Request(c, true, false);
                sink.EyeDirectionRequested += controller.SetScriptEyeDirection;
                sink.MouthConfigurationRequested += a => controller.SetScriptMouthOpenType(
                    unchecked((int)a[2]), unchecked((int)a[1]), unchecked((int)a[0]));
                ScenarioCommandResult Call(uint id, params uint[] args) =>
                    LovePlusNativeWeatherSmokeTest.Execute(commands, runtime, id, args);

                Check(Call(54, 17, unchecked((uint)-1), 9).ReturnValue, 3, 0, "replace argc");
                Check(Call(596, 1, 2, 25, 4).ReturnValue, 4, 0, "append argc");
                Check(Call(596, 2000, 1000, 0, 199).ReturnValue, 4, 0, "invalid formal append argc");
                Check((long?)face.QueuedSelectorAt(0) ?? -1, 9, 0, "original slot unchanged");
                Check(face.QueuedStrengthAt(0), .5, 0, "negative queue strength default");
                Check((long?)face.QueuedSelectorAt(1) ?? -1, 4, 0, "append uses tail selector");
                Check(face.QueuedStrengthAt(1), .25, 0, "append uses tail strength");
                Check(Call(53, 100, 0, 9).ReturnValue, 3, 0, "immediate argc");
                Check(face.QueuedSelector.HasValue ? 1 : 0, 0, 0, "immediate clears next face");

                Check(Call(619, 7).ReturnValue, 1, 0, "unallocated gaze argc");
                Check(controller.EyeDirection, -1, 0, "unallocated gaze ignored");
                var database = LovePlusPresentationDocument.FromJson(File.ReadAllText(
                    "unity-assets/content/LovePlusDemo/Runtime/unity_presentation_v3.json"));
                var girl = LovePlusCharacterAxes.CharacterNameFromPresentationAxis(0);
                var initial = database.face_presets[0].assets_by_character[girl];
                var preset = database.face_presets.First(row =>
                    row.assets_by_character[girl].mouth_open_type_0_to_5[0] != initial.mouth_open_type_0_to_5[0] &&
                    row.assets_by_character[girl].mouth_open_type_0_to_5.Distinct().Count() > 1);
                var assets = preset.assets_by_character[girl];
                clips = new[] { initial, assets }.SelectMany(row =>
                    row.mouth_open_type_0_to_5.Concat(row.eye_pose_pair).Prepend(row.brow)).Distinct()
                    .Select(name => new AnimationClip { name = name, legacy = true }).ToArray();
                controller.Initialize(host.AddComponent<Animation>(), clips);
                controller.SetDatabase(database);
                controller.ApplyNativeFace(new LovePlusFaceApplication(preset.selector, .5f, 100));
                var mouth = controller.GazeState.Mouth;
                var closed = assets.mouth_open_type_0_to_5[0];
                var open = assets.mouth_open_type_0_to_5[1];

                Check(Call(619).ReturnValue, 0, 0, "empty gaze argc");
                controller.GazeState.Solver.EyeSnapAfterBlend = true;
                Check(Call(619, 15, 0x80000000u).ReturnValue, 2, 0, "gaze argc");
                Check(controller.EyeDirection, int.MinValue, 0, "signed gaze");
                Check(controller.GazeState.Solver.EyeSnapAfterBlend ? 1 : 0, 0, 0, "gaze cancels snapping");
                Call(619, uint.MaxValue);
                if (controller.GazeState.EyeMode != (controller.GazeState.BaseEyeMode, controller.GazeState.BaseEyeVariant))
                    throw new InvalidOperationException("Eye override did not release to the current face direction.");

                Check(Call(626, 200, 1).ReturnValue, 2, 0, "short mouth argc");
                Check(Call(626, 7, 200, 60, 1).ReturnValue, 4, 0, "long mouth argc");
                if (mouth.Selected != closed) throw new InvalidOperationException("Wrong mouth arity changed the descriptor.");
                Check(Call(626, 1000, 120, 1).ReturnValue, 3, 0, "valid mouth argc");
                if (mouth.Selected != open) throw new InvalidOperationException("Explicit mouth used the wrong face's resource.");
                Check(mouth.Duration, 120, 0, "mouth transition");
                Check(mouth.HoldRemaining, 1000, 0, "mouth hold");
                mouth.Tick(80);
                Call(626, 10000000, 0, 1);
                Check(mouth.Duration, 120, 0, "same resource transition");
                Check(mouth.HoldRemaining, 920, 0, "same resource does not restart");
                Call(626, int.MaxValue, uint.MaxValue, 9);
                if (mouth.Selected != initial.mouth_open_type_0_to_5[0])
                    throw new InvalidOperationException("Invalid type did not select original raw mouth index 0.");
                Check(mouth.HoldRemaining, int.MaxValue, 0, "signed ARM hold conversion");
                Check(mouth.Duration, -1, 0, "signed transition");

                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                    { ProcessPresent = false });
                Check(Call(626, 9, 8, 3).ReturnValue, 3, 0, "absent process mouth argc");
                Check(Call(619, 8).ReturnValue, 1, 0, "absent process gaze argc");
                Check(mouth.HoldRemaining, int.MaxValue, 0, "absent process keeps descriptor");
                Check(controller.EyeDirection, -1, 0, "absent process keeps gaze");
                Check(game.ReadNativeValue(unchecked(0xa5000000u + 619u * 65537u)), 0, 0, "no saved gaze key");
                Check(game.ReadNativeValue(unchecked(0xa5000000u + 626u * 65537u)), 0, 0, "no saved mouth key");
                Debug.Log("LOVEPLUS_SCRIPT_FACE_BINDING_OK: arity, queue, allocated gaze and real mouth table");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
                foreach (var clip in clips) UnityEngine.Object.DestroyImmediate(clip);
            }
        }

        private static void Check(double actual, double expected, int step, string field)
        {
            if (Math.Abs(actual - expected) > .000001)
                throw new InvalidOperationException($"Native face command mismatch: step={step}, field={field}, actual={actual}, expected={expected}");
        }
    }
}
