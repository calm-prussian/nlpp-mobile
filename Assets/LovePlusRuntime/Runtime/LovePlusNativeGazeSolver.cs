using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // Native coordinates (centimetres, before Unity's X reflection).
    // 0x5b939c head solver; 0x5bc9fc eye solver. No Unity LookAt heuristics.
    public sealed class LovePlusNativeGazeSolver
    {
        private sealed class Document
        {
            public string schema;
            public int[][] face_pairs;
            public float[][] eye_directions;
            public float[] trig;
            public float[] eye_sway;
            public float[] idle_eye;
            public int idle_target_mode;
            public Dictionary<string, Dictionary<string, int>> embedded_bones;
            public float radians_to_index, head_rate, eye_rate, epsilon;
        }

        private static Document data;
        public Vector3 HeadDirection = Vector3.forward;
        // Native +528 belongs to BONE 0x9a; +534 belongs to BONE 0x99.
        public readonly Vector3[] EyeDirections = { Vector3.forward, Vector3.forward };
        public float HeadSpeed = 1, EyeSpeed = 1, HeadRange = 1;
        public bool HeadReached { get; private set; }
        public bool EyeSnapAfterBlend;
        public float EyeSwayRemaining { get; private set; }
        public float EyeSwayAngle { get; private set; }

        public void ApplyEyeSway(float milliseconds, Matrix4x4[] eyes, Func<float> randomUnit = null)
        {
            // 0x5bedd0 / 0x69c7d0: common small rotation around each eye's
            // own world-space Y axis, after the primary eye solver.
            EyeSwayRemaining -= milliseconds;
            if (EyeSwayRemaining < 0)
            {
                var random = randomUnit ?? (() => LovePlus.Scenario.LovePlusNativePresentationRandom.NextFloat());
                EyeSwayAngle = Trig(random() * Mathf.PI, true) * data.eye_sway[0];
                EyeSwayRemaining = random() * data.eye_sway[2] + data.eye_sway[1];
            }
            for (var eye = 0; eye < eyes.Length; eye++)
            {
                var axis = (Vector3)eyes[eye].GetColumn(1);
                for (var column = 0; column < 3; column++)
                    eyes[eye].SetColumn(column, Rotate(eyes[eye].GetColumn(column), axis, EyeSwayAngle));
            }
        }

        public LovePlusNativeGazeSolver()
        {
            if (data != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeGaze");
            data = Parse(asset == null ? null : asset.text);
        }

        public static async System.Threading.Tasks.Task PrepareAsync()
        {
            if (data != null) return;
            var parsed = await LovePlus.Content.LovePlusCatalogPreparation.ReadResourceAsync(
                "LovePlusDemo/NativeGaze", Parse);
            if (data == null) data = parsed;
        }

        private static Document Parse(string json)
        {
            var parsed = json == null ? null : JsonConvert.DeserializeObject<Document>(json);
            if (parsed?.schema != "loveplus-native-gaze-v1" || parsed.trig?.Length != 1024)
                throw new InvalidDataException("Original gaze contract is missing.");
            return parsed;
        }

        public static (int, int) FacePair(uint selector)
        {
            if (data == null) new LovePlusNativeGazeSolver();
            return selector < data.face_pairs.Length ?
                (data.face_pairs[selector][0], data.face_pairs[selector][1]) : (19, 0);
        }

        public static float[] IdleEyeTiming
        {
            get { if (data == null) new LovePlusNativeGazeSolver(); return data.idle_eye; }
        }
        public static int IdleTargetMode
        {
            get { if (data == null) new LovePlusNativeGazeSolver(); return data.idle_target_mode; }
        }

        public static IReadOnlyDictionary<string, int> EmbeddedBones(string resource)
        {
            if (data == null) new LovePlusNativeGazeSolver();
            return data.embedded_bones.TryGetValue(resource, out var bones) ? bones : null;
        }

        private static bool Near(float a, float b) =>
            Math.Abs(a - b) <= (Math.Abs(a) + Math.Abs(b) + 1f) * data.epsilon;

        private static float Trig(float radians, bool cosine)
        {
            var index = Math.Abs(radians * data.radians_to_index);
            while (index >= 256f) index -= 256f;
            var whole = (int)index;
            var slot = (whole & 255) * 4 + (cosine ? 1 : 0);
            var value = data.trig[slot] + (index - whole) * data.trig[slot + 2];
            return !cosine && radians < 0 ? -value : value;
        }

        private static Vector3 Rotate(Vector3 value, Vector3 axis, float radians)
        {
            axis.Normalize();
            var c = Trig(radians, true);
            var s = Trig(radians, false);
            return value * c + Vector3.Cross(axis, value) * s + axis * (Vector3.Dot(axis, value) * (1f - c));
        }

        // 0x7405cc removes translation and each column's length.
        private static Matrix4x4 RotationOnly(Matrix4x4 matrix)
        {
            var result = Matrix4x4.identity;
            for (var column = 0; column < 3; column++)
                result.SetColumn(column, ((Vector3)matrix.GetColumn(column)).normalized);
            return result;
        }

        public bool SolveHead(float milliseconds, Vector3? target, Matrix4x4 modelWorld,
            Matrix4x4 neckWorld, Matrix4x4 headLocal, Vector3 facePosition, out Matrix4x4 result)
        {
            result = headLocal;
            var animated = RotationOnly(headLocal).MultiplyVector(Vector3.forward);
            var desired = animated;
            if (target.HasValue)
            {
                desired = modelWorld.inverse.MultiplyPoint3x4(target.Value) - facePosition;
                // 0x7406d8 returns squared length, not length (10 cm radius).
                if (desired.sqrMagnitude < 100f) return false;
                desired = RotationOnly(neckWorld.inverse).MultiplyVector(desired.normalized).normalized;
                if (desired.z <= .3f)
                {
                    desired.z = .3f;
                    desired.Normalize();
                }
                var pitch = (float)Math.Asin(Math.Min(1f, desired.y));
                var cosine = Trig(pitch, true);
                var yaw = (float)Math.Asin(Math.Abs(cosine) < .0001f ? 0f : Mathf.Clamp(desired.x / cosine, -1f, 1f));
                var limit = HeadRange * .7853982f;
                pitch = Mathf.Clamp(pitch, -limit, limit);
                yaw = Mathf.Clamp(yaw, -limit, limit);
                desired = new Vector3(Trig(pitch, true) * Trig(yaw, false),
                    Trig(pitch, false), Trig(pitch, true) * Trig(yaw, true));
            }
            HeadDirection.Normalize();
            var dot = Mathf.Clamp(Vector3.Dot(HeadDirection, desired), -1f, 1f);
            if (!Near(dot, 1f))
            {
                var angle = (float)Math.Acos(dot);
                var step = HeadSpeed * (Trig(Math.Max(angle, .15f), false) *
                    (milliseconds * (data.head_rate * Mathf.PI)));
                var axis = Vector3.Cross(HeadDirection, desired);
                if (Math.Max(step, .02f) > angle || axis.sqrMagnitude == 0)
                {
                    HeadDirection = desired;
                    HeadReached = target.HasValue;
                }
                else
                {
                    HeadDirection = Rotate(HeadDirection, axis, step);
                    HeadReached = false;
                }
            }
            // 0x69d224 pre-multiplies the animated local matrix.
            result = Matrix4x4.Rotate(Quaternion.FromToRotation(animated, HeadDirection)) * headLocal;
            result.SetColumn(3, headLocal.GetColumn(3));
            return true;
        }

        public Matrix4x4[] SolveEyes(float milliseconds, int mode, int variant, Vector3? target,
            Matrix4x4 modelWorld, Matrix4x4 headWorld, Matrix4x4[] eyeLocal,
            Matrix4x4[] eyeWorld, Matrix4x4[] parentWorld, Matrix4x4[] bindLocal, float faceBlendProgress = 0)
        {
            var result = new Matrix4x4[2];
            SolveEyesInto(milliseconds, mode, variant, target, modelWorld, headWorld,
                eyeLocal, eyeWorld, parentWorld, bindLocal, result, faceBlendProgress);
            return result;
        }

        // The live owner supplies private scratch storage. Keep the allocating
        // entry point for callers that need an independently owned snapshot.
        public void SolveEyesInto(float milliseconds, int mode, int variant, Vector3? target,
            Matrix4x4 modelWorld, Matrix4x4 headWorld, Matrix4x4[] eyeLocal,
            Matrix4x4[] eyeWorld, Matrix4x4[] parentWorld, Matrix4x4[] bindLocal,
            Matrix4x4[] result, float faceBlendProgress = 0)
        {
            if (result == null || result.Length != EyeDirections.Length)
                throw new ArgumentException("An output matrix is required for each original eye.", nameof(result));
            var step = EyeSpeed * data.eye_rate * milliseconds;
            for (var eye = 0; eye < 2; eye++)
            {
                Vector3 desired;
                if (mode == 18 && variant == 0 && target.HasValue)
                {
                    var direction = modelWorld.inverse.MultiplyPoint3x4(target.Value) - (Vector3)eyeWorld[eye].GetColumn(3);
                    direction = RotationOnly(headWorld.inverse).MultiplyVector(direction).normalized;
                    desired = new Vector3(Mathf.Clamp(direction.x, -.1f, .1f), Mathf.Clamp(direction.y, -.05f, .05f), 1).normalized;
                }
                else if (mode == 19 && variant == 0)
                    desired = RotationOnly(bindLocal[eye].inverse).MultiplyVector(RotationOnly(eyeLocal[eye]).MultiplyVector(Vector3.forward));
                else
                {
                    var direction = data.eye_directions[variant == 0 && mode >= 0 && mode < 20 ? mode : 9];
                    desired = new Vector3(direction[0], direction[1], direction[2]);
                }
                if (EyeSnapAfterBlend)
                {
                    if (faceBlendProgress > .99f) EyeDirections[eye] = desired;
                }
                else
                {
                    EyeDirections[eye].Normalize();
                    var angle = (float)Math.Acos(Mathf.Clamp(Vector3.Dot(EyeDirections[eye], desired), -1, 1));
                    if (!Near(angle, 0))
                    {
                        if (angle <= step + .0001f) EyeDirections[eye] = desired;
                        else
                        {
                            var axis = Vector3.Cross(EyeDirections[eye], desired);
                            if (axis.sqrMagnitude != 0) EyeDirections[eye] = Rotate(EyeDirections[eye], axis, step);
                        }
                    }
                }
                result[eye] = parentWorld[eye] * Matrix4x4.Rotate(Quaternion.FromToRotation(Vector3.forward, EyeDirections[eye])) * bindLocal[eye];
                result[eye].SetColumn(3, eyeWorld[eye].GetColumn(3));
            }
            // 0x5bc9fc clears +793 after the matrix writes, including a held frame.
            EyeSnapAfterBlend = false;
        }
    }
}
