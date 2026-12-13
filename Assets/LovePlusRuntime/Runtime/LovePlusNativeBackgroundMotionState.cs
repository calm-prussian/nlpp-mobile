using System;
using UnityEngine;

namespace LovePlus.Models
{
    // 0x1d0094 / 0x1d00d8 / 0x1cf4e4. All positions remain in original
    // coordinate units until the presentation owner publishes them to Unity.
    public sealed class LovePlusNativeBackgroundMotionState
    {
        private LovePlusNativeNonHeadData.Background scene;
        private readonly LovePlusNativeNonHeadData.Clock clock;
        public float[] Positions { get; } = new float[3];
        public float Speed { get; private set; }
        public float TargetSpeed { get; private set; }
        public bool Enabled { get; private set; } = true;
        public float MaterialFrameStep { get; private set; }

        public LovePlusNativeBackgroundMotionState(LovePlusNativeNonHeadData.Background definition,
            LovePlusNativeNonHeadData.Clock timing)
        {
            clock = timing ?? throw new ArgumentNullException(nameof(timing));
            TargetSpeed = clock.default_speed;
            SelectScene(definition);
        }

        // 0x1cfaf4 releases/reloads model slots only when the package changes.
        // The persistent owner keeps +9c/+a0 even when selecting a static BG.
        public void SelectScene(LovePlusNativeNonHeadData.Background definition)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            if (!(definition.cycle > 0) &&
                definition.scene_type != 200 &&
                (definition.scene_type < 0 || definition.scene_type > 8))
                throw new ArgumentOutOfRangeException(nameof(definition));
            scene = definition;
            MaterialFrameStep = 0;
            for (var slot = 0; slot < Positions.Length; slot++) Positions[slot] = scene.translation_z;
        }

        // 0x3eab44 calls 0x5b1804 before 0x5b1040: enabling copies the old
        // target into current speed, then only the target returns to default.
        public void RestartScene()
        {
            SetEnabled(true);
            TargetSpeed = clock.default_speed;
        }

        public void SetSpeed(int request)
        {
            if (request < 0)
            {
                TargetSpeed = clock.default_speed;
                return;
            }
            // 0x1d00bc and 0x1d00c0 are two separate VMUL.F32 instructions.
            // Force their rounding boundaries even on a host retaining wider
            // intermediate floats. Double exactly represents a float product.
            var scaled = (float)((double)(float)request * clock.speed_scale);
            TargetSpeed = (float)((double)scaled * clock.milliseconds_scale);
        }

        public void SetEnabled(bool enabled)
        {
            Enabled = enabled;
            Speed = enabled ? TargetSpeed : 0f;
        }

        public void Advance(int milliseconds)
        {
            if (milliseconds < 0) throw new ArgumentOutOfRangeException(nameof(milliseconds));
            MaterialFrameStep = milliseconds * clock.frames_per_ms;
            if (!Enabled || scene.scene_type < 300) return;
            var elapsed = Mathf.Min(milliseconds, clock.maximum_movement_ms);
            var increment = elapsed * clock.acceleration;
            if (Mathf.Abs(Speed - TargetSpeed) < increment) Speed = TargetSpeed;
            else if (Speed - TargetSpeed > increment) Speed -= increment;
            else if (TargetSpeed - Speed > increment) Speed += increment;
            var movement = Speed * elapsed;
            var segment = scene.cycle * clock.segment_factor;
            for (var slot = 0; slot < Positions.Length; slot++)
            {
                // The original type-314 half-section is an explicit ARM
                // branch at 0x1cf5c4, not a model-name positioning correction.
                var lower = (3 - slot - (scene.scene_type == 314 ? .5f : 0f)) * segment;
                var z = Positions[slot] - movement;
                while (z < lower) z += scene.cycle;
                while (z >= scene.cycle + lower) z -= scene.cycle;
                Positions[slot] = z;
            }
        }
    }
}
