using System;
using System.IO;
using System.Linq;
using LovePlus.Models;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusNativeGazeSmokeTest
    {
        private static Vector3 Vector(JToken token) => new Vector3((float)token[0], (float)token[1], (float)token[2]);
        private static Matrix4x4 Matrix(JToken token)
        {
            var matrix = Matrix4x4.identity;
            for (var row = 0; row < 3; row++)
                for (var column = 0; column < 4; column++) matrix[row, column] = (float)token[row * 4 + column];
            return matrix;
        }
        public static void RunFromCommandLine()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/gaze-fixtures.json")))
            {
                var solver = new LovePlusNativeGazeSolver
                { HeadSpeed = (float)sequence["speed"], EyeSpeed = (float)sequence["speed"] };
                var target = sequence["target"].Type == JTokenType.Null ? (Vector3?)null : Vector(sequence["target"]);
                foreach (var step in sequence["steps"])
                {
                    var head = Matrix(step["animated_head"]);
                    var milliseconds = (float)step["milliseconds"];
                    solver.SolveHead(milliseconds, target, Matrix4x4.identity, Matrix4x4.identity,
                        head, head.MultiplyPoint3x4(Vector3.zero), out head);
                    var eyes = solver.SolveEyes(milliseconds, (int)sequence["mode"], 0, target,
                        Matrix4x4.identity, head,
                        new[] { Matrix4x4.identity, Matrix4x4.identity }, new[] { head, head },
                        new[] { head, head }, new[] { Matrix4x4.identity, Matrix4x4.identity });
                    var expected = step["expected"];
                    void Check(Vector3 actual, Vector3 native, string label)
                    {
                        if (Vector3.Distance(actual, native) > .0001f)
                            throw new InvalidOperationException($"Native gaze {label}, case={count}, mode={sequence["mode"]}, " +
                                $"speed={sequence["speed"]}, target={target}, actual={actual:F7}, native={native:F7}");
                    }
                    Check(solver.HeadDirection, Vector(expected["head"]), "head direction");
                    for (var eye = 0; eye < 2; eye++)
                    {
                        Check(solver.EyeDirections[eye], Vector(expected["eyes"][eye]), "eye direction " + eye);
                        var native = Matrix(expected["world"][eye == 0 ? "154" : "153"]);
                        for (var column = 0; column < 4; column++) Check(eyes[eye].GetColumn(column), native.GetColumn(column), "eye matrix " + eye);
                    }
                    var nativeHead = Matrix(expected["local"]["33"]);
                    for (var column = 0; column < 4; column++) Check(head.GetColumn(column), nativeHead.GetColumn(column), "head matrix");
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_GAZE_OK: " + count);
            CheckTransformed();
            CheckSway();
            CheckIdle();
            CheckBlink();
        }

        private static void CheckBlink()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/blink-fixtures.json")))
            {
                var blink = new LovePlusNativeBlinkState();
                foreach (var step in sequence)
                {
                    if (step["face"].Type != JTokenType.Null) blink.SetFace((uint)step["face"]);
                    if ((bool)step["release"]) blink.Requested = true;
                    var random = new System.Collections.Generic.Queue<int>(step["random"].Select(value => (int)value));
                    blink.Tick((float)step["milliseconds"], maximum => random.Dequeue());
                    if (blink.Period != (float)step["period"] ||
                        blink.Phase != (int)step["phase"] || blink.Cycle != (int)step["cycle"] ||
                        blink.Remaining != (int)step["remaining"] || blink.HoldRemaining != (int)step["hold"] ||
                        blink.Pending != (bool)step["pending"] || blink.Requested != (bool)step["requested"] ||
                        Math.Abs(blink.Weight - (float)step["weight"]) > .00001f ||
                        Math.Abs(blink.Elapsed - (float)step["elapsed"]) > .0001f || random.Count != 0)
                        throw new InvalidOperationException($"Native blink {count}: phase={blink.Phase}, weight={blink.Weight}, elapsed={blink.Elapsed}, " +
                            $"remaining={blink.Remaining}, hold={blink.HoldRemaining}, cycle={blink.Cycle}, pending={blink.Pending}, requested={blink.Requested}, native={step}");
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_BLINK_OK: " + count);
        }

        private static void CheckIdle()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/gaze-idle-fixtures.json")))
            {
                var state = new LovePlusNativeGazeState();
                state.SetFace((uint)sequence["face"]);
                state.BaseEyeMode = 9;
                state.BaseEyeVariant = 0;
                state.SetEyes((bool)sequence["camera"], 0);
                state.ConfigureIdle(true, () => 0);
                foreach (var step in sequence["steps"])
                {
                    var inputs = new System.Collections.Generic.Queue<JToken>(step["random"]);
                    float Draw(string kind)
                    {
                        var input = inputs.Dequeue();
                        if ((string)input["kind"] != kind) throw new InvalidOperationException("Idle RNG draw order");
                        return (float)input["value"];
                    }
                    state.AdvanceIdle((float)step["milliseconds"], () => Draw("float"), maximum => (int)Draw("integer"));
                    if (inputs.Count != 0 || state.IdleRemaining != (int)step["remaining"] ||
                        state.IdlePair != ((int)step["pair"][0], (int)step["pair"][1]) ||
                        (state.BaseEyeMode, state.BaseEyeVariant) != ((int)step["base"][0], (int)step["base"][1]) ||
                        state.Solver.EyeSnapAfterBlend != (bool)step["snap"])
                        throw new InvalidOperationException($"Native idle gaze {count}: timer={state.IdleRemaining}, pair={state.IdlePair}, expected={step}");
                    state.Solver.EyeSnapAfterBlend = false;
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_GAZE_IDLE_OK: " + count);
        }

        private static void CheckSway()
        {
            var solver = new LovePlusNativeGazeSolver();
            var count = 0;
            foreach (var step in JArray.Parse(File.ReadAllText("build/native-motion/gaze-sway-fixtures.json")))
            {
                var inputs = new System.Collections.Generic.Queue<float>(step["random"].Select(value => (float)value));
                var matrices = new[] { Matrix(step["world"]), Matrix(step["world"]) };
                solver.ApplyEyeSway((float)step["milliseconds"], matrices, () => inputs.Dequeue());
                var expected = Matrix(step["expected"]);
                if (inputs.Count != 0 || Math.Abs(solver.EyeSwayAngle - (float)step["angle"]) > .000001f ||
                    Math.Abs(solver.EyeSwayRemaining - (float)step["remaining"]) > .0001f)
                    throw new InvalidOperationException("Native eye sway timer " + count);
                for (var column = 0; column < 4; column++)
                    if (Vector4.Distance(matrices[0].GetColumn(column), expected.GetColumn(column)) > .00001f)
                        throw new InvalidOperationException($"Native eye sway matrix {count}, column={column}, actual={matrices[0]}, expected={expected}");
                count++;
            }
            Debug.Log("LOVEPLUS_NATIVE_GAZE_SWAY_OK: " + count);
        }

        private static void CheckTransformed()
        {
            var count = 0;
            foreach (var sequence in JArray.Parse(File.ReadAllText("build/native-motion/gaze-transformed-fixtures.json")))
            {
                var solver = new LovePlusNativeGazeSolver { HeadRange = (float)sequence["head_range"] };
                var model = Matrix(sequence["model"]);
                var bind = sequence["bind"].Select(Matrix).ToArray();
                foreach (var step in sequence["steps"])
                {
                    var before = step["before"];
                    var target = step["target"].Type == JTokenType.Null ? (Vector3?)null : Vector(step["target"]);
                    var milliseconds = (float)step["milliseconds"];
                    var head = Matrix(before["local"]["33"]);
                    var neck = Matrix(before["world"]["32"]);
                    solver.SolveHead(milliseconds, target, model, neck, head,
                        Matrix(before["world"]["152"]).GetColumn(3), out head);
                    var headWorld = neck * head;
                    var local = new[] { Matrix(before["local"]["154"]), Matrix(before["local"]["153"]) };
                    solver.EyeSnapAfterBlend = sequence["snap_progress"].Type != JTokenType.Null;
                    var eyes = solver.SolveEyes(milliseconds, (int)sequence["mode"], 0, target, model, headWorld,
                        local, local.Select(eye => headWorld * eye).ToArray(), new[] { headWorld, headWorld }, bind,
                        (float?)sequence["snap_progress"] ?? 0);
                    var expected = step["expected"];
                    void Check(Vector3 actual, Vector3 native, string label)
                    {
                        if (Vector3.Distance(actual, native) > .0002f)
                            throw new InvalidOperationException($"Transformed gaze {count} {label}: actual={actual:F8}, native={native:F8}");
                    }
                    Check(solver.HeadDirection, Vector(expected["head"]), "head direction");
                    var nativeHead = Matrix(expected["local"]["33"]);
                    for (var column = 0; column < 4; column++) Check(head.GetColumn(column), nativeHead.GetColumn(column), "head matrix");
                    for (var eye = 0; eye < 2; eye++)
                    {
                        Check(solver.EyeDirections[eye], Vector(expected["eyes"][eye]), "eye direction");
                        var native = Matrix(expected["world"][eye == 0 ? "154" : "153"]);
                        for (var column = 0; column < 4; column++) Check(eyes[eye].GetColumn(column), native.GetColumn(column), "eye matrix");
                    }
                    count++;
                }
            }
            Debug.Log("LOVEPLUS_NATIVE_GAZE_TRANSFORMED_OK: " + count);
        }
    }
}
