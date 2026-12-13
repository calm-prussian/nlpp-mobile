using System;

namespace LovePlus.Scenario
{
    /// <summary>Original59e798/59eb4c per-frame car motion, in native MLB coordinates.</summary>
    public sealed class LovePlusTownMapCarMotion
    {
        public readonly float[] Position = new float[3], Velocity = new float[3], Acceleration = new float[3];
        public int Segment;
        public float Alpha;
        public int Phase;
        private readonly float[][] points;
        private readonly int[] metadata;
        private static readonly float[] Speeds = { 2, 5, 10, 2 };

        public LovePlusTownMapCarMotion(float[][] points, int[] metadata, int segment, float[] position, float[] velocity, float[] acceleration)
        {
            this.points = points; this.metadata = metadata; Segment = segment;
            Array.Copy(position, Position, 3); Array.Copy(velocity, Velocity, 3); Array.Copy(acceleration, Acceleration, 3);
        }
        private float Speed(int index) => metadata != null && index < metadata.Length && metadata[index] < 4 ? Speeds[metadata[index]] : 2;
        private static float SquaredDistance(float[] a, float[] b)
        {
            var x = a[0] - b[0]; var y = a[1] - b[1]; var z = a[2] - b[2];
            return x * x + y * y + z * z;
        }
        private float SquaredSpeed() => Velocity[0] * Velocity[0] + Velocity[1] * Velocity[1] + Velocity[2] * Velocity[2];
        private void Turn()
        {
            var speed = (float)Math.Sqrt(SquaredSpeed());
            var length = (float)Math.Sqrt(SquaredDistance(points[Segment + 1], Position));
            var reciprocal = length == 0 ? 0 : 1f / length;
            for (var axis = 0; axis < 3; axis++)
            {
                var direction = length == 0 ? 0 : (points[Segment + 1][axis] - Position[axis]) * reciprocal;
                Velocity[axis] = direction * speed;
                Acceleration[axis] = direction * (Speed(Segment) < Speed(Segment + 1) ? .1f : -.1f);
            }
        }
        public bool Tick()
        {
            if (Phase == 3) return true;
            if (Phase == 0)
            {
                Alpha += .1f;
                if (Alpha >= 1) { Alpha = 1; Phase = 1; }
            }
            else if (Phase == 2)
            {
                for (var axis = 0; axis < 3; axis++) Position[axis] += Velocity[axis];
                Alpha -= .1f;
                if (Alpha <= 0) { Alpha = 0; Phase = 3; return true; }
                return false;
            }
            for (var axis = 0; axis < 3; axis++)
            {
                Position[axis] += Velocity[axis]; Velocity[axis] += Acceleration[axis];
            }
            if (Segment + 1 >= points.Length)
            {
                if (Phase == 1) { Phase = 2; Segment = points.Length - 1; }
                return false;
            }
            var current = Speed(Segment); var next = Speed(Segment + 1); var speedSquared = SquaredSpeed();
            if (next <= current ? speedSquared <= next * next : speedSquared >= next * next)
                Array.Clear(Acceleration, 0, 3);
            if (SquaredDistance(points[Segment], points[Segment + 1]) <= SquaredDistance(points[Segment], Position))
            {
                Segment++;
                if (Segment == points.Length - 1) Phase = 2;
                else Turn();
            }
            return false;
        }
        public void Restart()
        {
            Segment = 0; Phase = 0; Alpha = 0;
            Array.Copy(points[0], Position, 3);
            var length = (float)Math.Sqrt(SquaredDistance(points[0], points[1]));
            var reciprocal = length == 0 ? 0 : 1f / length;
            for (var axis = 0; axis < 3; axis++) Velocity[axis] = (points[1][axis] - points[0][axis]) * reciprocal * Speed(0);
            Array.Clear(Acceleration, 0, 3);
        }
    }
}
