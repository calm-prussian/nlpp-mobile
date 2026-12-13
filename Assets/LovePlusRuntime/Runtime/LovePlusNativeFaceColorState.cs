using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    // 0x5b8c10 -> 0x5ba12c, owner +564..578. This is cheek colour,
    // not the eyelid clock or the head/eye direction blend.
    public sealed class LovePlusNativeFaceColorState
    {
        private sealed class Data
        {
            public string schema;
            public int[] face_modes;
            public float[][] colors;
            public float initial, initial_duration, minimum_duration, default_blend, default_strength;
        }
        private static Data data;
        private static Data Database
        {
            get
            {
                if (data != null) return data;
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeFaceColor");
                if (source == null) throw new InvalidDataException("Native face colour contract is missing.");
                data = JsonConvert.DeserializeObject<Data>(source.text);
                if (data?.schema != "loveplus-native-face-color-v1" || data.face_modes?.Length != 64)
                    throw new InvalidDataException("Invalid native face colour contract.");
                return data;
            }
        }
        public float Elapsed { get; private set; }
        public float Duration { get; private set; } = Database.initial_duration;
        public float Target { get; private set; } = Database.initial;
        public float Start { get; private set; } = Database.initial;
        public float Current { get; private set; } = Database.initial;
        public bool Locked { get; set; }
        private int colorMode;
        public int ColorMode
        {
            get => colorMode;
            // 0x1fe7ac ignores invalid writes; it does not reset the palette.
            set { if (value >= 0 && value < Database.colors.Length) colorMode = value; }
        }

        public void LockStrength(float strength, float blendMilliseconds)
        {
            // 0x1fccb4 -> 0x5b8d70 always starts an explicit locked request,
            // including when its target equals the preceding target.
            Elapsed = 0;
            Duration = Math.Max(blendMilliseconds, Database.minimum_duration);
            Start = Current;
            Target = Mathf.Clamp01(strength);
            Locked = true;
        }

        public void UnlockStrength() => Locked = false;

        public void SetFace(uint selector, float? strength = null, float? blendMilliseconds = null)
        {
            if (selector >= Database.face_modes.Length || Locked) return;
            var mode = Database.face_modes[selector];
            if (mode != 0 && mode != 1) return;
            var target = mode == 0 ? Database.initial : strength ?? Database.default_strength;
            // Original 0x69cf74: compare BEFORE clamping, and preserve an
            // in-progress transition when the requested target is unchanged.
            if (Math.Abs(target - Target) <= (Math.Abs(target) + Math.Abs(Target) + 1f) * 1.1920929e-7f) return;
            Elapsed = 0;
            Duration = Math.Max(blendMilliseconds ?? Database.default_blend, Database.minimum_duration);
            Start = Current;
            Target = Mathf.Clamp01(target);
        }

        public void Tick(float milliseconds)
        {
            if (Elapsed >= Duration) return;
            Elapsed += Math.Max(0, milliseconds);
            var fraction = Elapsed > Duration ? 1f : Elapsed / Duration;
            Current = (1f - fraction) * Start + fraction * Target;
        }

        public Vector4 Constant
        {
            get
            {
                var color = Database.colors[ColorMode >= 0 && ColorMode < Database.colors.Length ? ColorMode : 0];
                // 0x5ba490 discards the palette alpha and uses owner +578.
                return new Vector4(Byte(color[0]), Byte(color[1]), Byte(color[2]), Byte(Current));
            }
        }
        private static float Byte(float value) => (int)(value * 255f) / 255f;
    }
}
