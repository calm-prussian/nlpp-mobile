using System;

namespace LovePlus.Scenario
{
    /// <summary>Original5a4678/5a273c visual particles. This owner never handles
    /// minigame input and never writes a completion/result flag.</summary>
    public sealed class LovePlusTravelBubbleState
    {
        public sealed class Particle
        {
            public bool Active, Dispersed;
            public float Elapsed, Duration, X, Y, Z, Scale = 1, Alpha;
            public float DirectionX, DirectionY, Speed, DisplayX, DisplayY, FirstRotation, SecondRotation;
        }
        private static readonly float[] CenterX = { 8, -15, -24 };
        private static readonly float[] CenterY = { 2, -24, 51 };
        private readonly Func<float> unit;
        private readonly int girl;
        public Particle[] Particles { get; } = new Particle[30];
        public int Cursor { get; private set; }
        public float Timer { get; private set; }
        public float Opacity { get; private set; }
        public float Delay { get; set; }
        public LovePlusTravelBubbleState(int sceneGirl, Func<float> nativeUnit, bool initializeSprites = true)
        {
            if (sceneGirl < 0 || sceneGirl > 2) throw new ArgumentOutOfRangeException(nameof(sceneGirl));
            girl = sceneGirl; unit = nativeUnit ?? throw new ArgumentNullException(nameof(nativeUnit));
            for (var i = 0; i < 30; i++)
            {
                Particles[i] = new Particle();
                if (initializeSprites) { Particles[i].FirstRotation = unit() * 6.2831855f; Particles[i].SecondRotation = unit() * 6.2831855f; } //5a4c6c: two actual sprite rotation draws.
            }
        }
        public void Spawn(bool centered)
        {
            var duration = unit() + 5f;
            var radius = centered ? 0 : unit() * 80f + 50f;
            var angle = unit() * 6.2831855f;
            var x = LovePlusLoverBiorhythm.SinRadians(angle) * radius;
            var y = LovePlusLoverBiorhythm.CosRadians(angle) * radius;
            var speed = unit() * 10f + (1f - Opacity) * 10f;
            var lengthSquared = x * x + y * y;
            var dx = 0f; var dy = 0f;
            if (lengthSquared < .00001f) speed = 0;
            else
            {
                var length = (float)Math.Sqrt(lengthSquared);
                dx = -x / length; dy = -y / length;
            }
            var p = Particles[Cursor];
            p.Active = true; p.Dispersed = false; p.Elapsed = 0; p.Duration = duration;
            p.X = CenterX[girl] + x; p.Y = CenterY[girl] + (y * (girl == 1 ? .5f : .8f) - 160f);
            p.Z = Cursor * .001f; p.Scale = 1; p.Alpha = 0;
            p.DisplayX = p.X; p.DisplayY = p.Y;
            p.DirectionX = dx; p.DirectionY = dy; p.Speed = speed;
            Cursor = Cursor < 29 ? Cursor + 1 : 0;
        }
        public void Advance(float deltaSeconds, bool warmed, bool dispersing, bool advanceOpacity = true)
        {
            if (!warmed) return;
            var spawnCentered = false;
            var canSpawn = true;
            if (advanceOpacity)
            {
                Opacity = Math.Min(1f, Opacity + deltaSeconds);
                if (Delay > 0)
                {
                    Delay -= deltaSeconds;
                    if (Delay <= 0) { Delay = 0; spawnCentered = true; }
                    else canSpawn = false;
                }
            }
            if (canSpawn)
            {
                Timer += deltaSeconds;
                if (Timer >= .3f || spawnCentered) { Timer = 0; Spawn(spawnCentered); }
            }
            foreach (var p in Particles)
            {
                if (!p.Active) continue;
                if (dispersing && !p.Dispersed)
                {
                    p.Dispersed = true;
                    // Original signed float-bit comparison intentionally includes negative directions.
                    if (p.DirectionX <= .00001f && p.DirectionY <= .00001f)
                    {
                        var angle = unit() * 6.2831855f;
                        p.DirectionX = LovePlusLoverBiorhythm.SinRadians(angle);
                        p.DirectionY = LovePlusLoverBiorhythm.CosRadians(angle);
                    }
                    else { p.DirectionX = -p.DirectionX; p.DirectionY = -p.DirectionY; }
                    p.Speed = 100f;
                }
                if (p.Dispersed) p.Speed = Math.Max(10f, p.Speed + deltaSeconds * -100f);
                var alpha = .7f;
                if (p.Dispersed)
                {
                    alpha = p.Alpha - deltaSeconds;
                    if (alpha <= 0) { p.Active = false; continue; }
                }
                else if (p.Elapsed < .7f) alpha = p.Elapsed;
                else if (p.Duration - p.Elapsed < 2f)
                    alpha = LovePlusLoverBiorhythm.SinRadians((p.Duration - p.Elapsed) * 1.5707964f * .5f) * .7f;
                p.Alpha = alpha * Opacity;
                p.DisplayX = p.X; p.DisplayY = p.Y;
                p.X += deltaSeconds * (p.Speed * p.DirectionX);
                p.Y += deltaSeconds * (p.Speed * p.DirectionY);
                p.Elapsed += deltaSeconds;
                if (p.Elapsed >= p.Duration) p.Active = false;
            }
        }
    }
}
