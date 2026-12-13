using System;

namespace LovePlus.Scenario
{
    /// <summary>56738c type5 descriptor,6e0ffc/6e09f4 construction and6e0d44
    /// updates. Sprite geometry/rendering belong to the presentation adapter.</summary>
    public sealed class LovePlusSkinshipStarEffect
    {
        public sealed class Particle
        {
            public uint Texture { get; internal set; }
            public float Width { get; internal set; }
            public float Height { get; internal set; }
            public float X { get; internal set; }
            public float Y { get; internal set; }
            public float Scale { get; internal set; }
            public float Alpha { get; internal set; }
            public float RotationRadians { get; internal set; }
            internal int Kind;
            internal float StartX, StartY, Velocity, Gravity;
        }

        // 753094 fills the resource column of8a8468; the other four float
        // columns are original initialized data. Dimensions are logical pixels.
        private static readonly uint[] Textures = { 0x550011, 0x550003, 0x55000c, 0x55000c, 0x55000f, 0x55000f };
        private static readonly float[] Widths = { 20, 12, 20, 32, 41, 41 };
        private static readonly float[] Heights = { 20, 10, 20, 32, 40, 40 };
        private static readonly float[] Scales = { 1, 1, .5f, 1, .5f, 1 };
        private static readonly int[][] Kinds =
        {
            new[] { 0, 6, 6 }, new[] { 1, 6, 6 }, new[] { 3, 6, 6 },
            new[] { 3, 2, 2 }, new[] { 4, 3, 3 }, new[] { 4, 4, 4 }, new[] { 5, 4, 4 }
        };

        private readonly Particle[] particles = new Particle[3];
        private float angle;
        public short Variant { get; }
        public byte OriginalScreen { get; }
        public uint? Sound { get; }
        public float Seconds { get; private set; }
        public bool IsComplete { get; private set; }
        public System.Collections.Generic.IReadOnlyList<Particle> Particles { get; }

        public LovePlusSkinshipStarEffect(ScenarioGameState state, short variant, bool sound,
            short x, short y, byte originalInputScreenByte = 0)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            Variant = variant;
            OriginalScreen = originalInputScreenByte == 1 ? (byte)3 : (byte)2;
            Sound = sound ? (uint?)(variant == 0 ? 0x0100034fu : 0x01000349u) : null;
            Particles = Array.AsReadOnly(particles);
            if (unchecked((ushort)variant) >= 7) { IsComplete = true; return; }
            var spread = variant * 5f + 40f;
            for (var index = 0; index < 3; index++)
            {
                var kind = Kinds[variant][index];
                if (kind == 6) continue;
                var particle = new Particle
                {
                    Kind = kind, Texture = Textures[kind], Width = Widths[kind], Height = Heights[kind],
                    Scale = Scales[kind], RotationRadians = state.NextRandomUnitFloat(), Alpha = 0,
                    StartX = x + (index == 1 ? -5 : index == 2 ? 5 : 0),
                    StartY = y + 12.000001f + (index == 0 ? 20 : 5)
                };
                var velocity = state.NextRandomUnitFloat() * (spread * .5f);
                particle.Velocity = index == 0 ? velocity - spread * .25f :
                    index == 1 ? -velocity - spread * .5f : velocity + spread * .5f;
                particle.StartX += state.NextRandomUnitFloat() * 10f - 5f;
                particle.StartY += state.NextRandomUnitFloat() * 10f - 5f;
                particle.Gravity = state.NextRandomUnitFloat() * 90f + 30f;
                particle.X = particle.StartX; particle.Y = particle.StartY;
                particles[index] = particle;
            }
        }

        public void Step(float milliseconds)
        {
            if (float.IsNaN(milliseconds) || float.IsInfinity(milliseconds) || milliseconds < 0)
                throw new ArgumentOutOfRangeException(nameof(milliseconds));
            if (IsComplete) return;
            Seconds += milliseconds * .001f;
            var time = Seconds;
            foreach (var particle in particles)
            {
                if (particle == null) continue;
                var offset = time - (Variant == 0 ? .4f : Variant == 2 || Variant == 3 ? .6f : .8f);
                particle.X = particle.StartX + particle.Velocity * time;
                particle.Y = particle.StartY - particle.Gravity * (offset * offset);
                particle.Scale = Scales[particle.Kind] * (time < .5f ? time * 2f : 1f);
                if (Variant == 1) angle = 0;
                else
                {
                    // The shared angle advances once PER PRESENT SPRITE,
                    // not once per frame and not by delta milliseconds.
                    angle += (1f - time) * 60f;
                    if (angle > 360f) angle -= 360f;
                }
                particle.RotationRadians = angle * .017453292f;
                particle.Alpha = time > .5f ? 1f - (time - .5f) * 2f : time >= .25f ? 1f : time * 4f;
            }
            //6e0f80 compares bits against3f7fffff: exactly1 also expires.
            IsComplete = time >= 1f;
        }
    }
}
