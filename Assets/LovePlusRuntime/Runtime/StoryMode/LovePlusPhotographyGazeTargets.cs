using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // Target writes paired with the original head/eye clocks. Targets are in
    // the shared native scene space; null is an explicit release, not camera0.
    public sealed class LovePlusPhotographyGazeTargets
    {
        public readonly struct Command
        {
            public readonly bool Eyes;
            public readonly bool FollowCamera;
            public readonly float[] Target;
            public Command(bool eyes, float[] target, bool followCamera = false) { Eyes = eyes; FollowCamera = followCamera; Target = target == null ? null : (float[])target.Clone(); }
        }
        private float[] first = new float[3], second = new float[3];
        public void RestorePair(float[] firstTarget, float[] secondTarget)
        { first = (float[])firstTarget.Clone(); second = (float[])secondTarget.Clone(); }
        public List<Command> Advance(ref int head, ref float headTimer, ref int eyes, ref float eyeTimer,
            ref uint counter, float seconds, LovePlusPhotographyObservation observation, float[] camera)
        {
            if (observation?.ForwardTarget == null || camera?.Length != 3)
                throw new ArgumentException("Native photography gaze vectors have not been observed.");
            var result = new List<Command>();
            var currentCounter = counter;
            ObserveTarget(head, headTimer, seconds, false, ref currentCounter, observation, camera, result);
            ObserveTarget(eyes, eyeTimer, seconds, true, ref currentCounter, observation, camera, result);
            LovePlusPhotographyGazeClock.Advance(ref head, ref headTimer, ref eyes, ref eyeTimer, ref counter, seconds);
            return result;
        }
        private void ObserveTarget(int state, float timer, float delta, bool eyes, ref uint counter,
            LovePlusPhotographyObservation o, float[] camera, List<Command> commands)
        {
            var expired = F(timer - delta) < 0;
            var away = Dot(o.CameraDirection, o.RightTarget) >= Dot(o.CameraDirection, o.LeftTarget) ? o.LeftTarget : o.RightTarget;
            switch (state)
            {
                case 10: commands.Add(new Command(eyes, null)); break;
                case 20: commands.Add(new Command(eyes, o.ForwardTarget)); break;
                case 30: commands.Add(new Command(eyes, new[] { FromBits(0x43470831), FromBits(0x430dc625), FromBits(unchecked((int)0xc30574fe)) })); break;
                case 40:
                    first = (float[])away.Clone(); second = (float[])(ReferenceEquals(away, o.LeftTarget) ? o.RightTarget : o.LeftTarget).Clone();
                    if (!eyes)
                    {
                        if (counter % 3 == 2) { var old = first; first = second; second = old; }
                        counter = unchecked(counter + 1);
                    }
                    commands.Add(new Command(eyes, first)); break;
                case 41: if (expired) commands.Add(new Command(eyes, second)); break;
                case 42: if (expired) commands.Add(new Command(eyes, null)); break;
                case 50: commands.Add(new Command(eyes, away)); break;
                case 60: commands.Add(new Command(eyes, Midpoint(o, away))); break;
                case 70: commands.Add(new Command(eyes, Midpoint(o, camera))); break;
                case 71:
                    if (!eyes && expired) { commands.Add(new Command(false, o.ForwardTarget)); counter = unchecked(counter + 1); }
                    break;
                case 80: case 90: commands.Add(new Command(eyes, camera, true)); break;
                case 91:
                    if (expired) { commands.Add(new Command(eyes, null)); counter = unchecked(counter + 1); }
                    break;
                case 100: if (!eyes) commands.Add(new Command(false, ShiftY(o.ForwardTarget, -10))); break;
                case 101: if (!eyes && expired) commands.Add(new Command(false, null)); break;
                case 110: if (!eyes) commands.Add(new Command(false, ShiftY(o.ForwardTarget, 10))); break;
                case 120: if (!eyes) commands.Add(new Command(false, Midpoint(o, away))); break;
                case 121:
                    if (!eyes && expired) { commands.Add(new Command(false, o.ForwardTarget)); counter = unchecked(counter + 1); }
                    break;
                case 130: if (!eyes) commands.Add(new Command(false, camera, true)); break;
                case 131:
                    if (!eyes && expired) { commands.Add(new Command(false, ShiftY(o.ForwardTarget, -10))); counter = unchecked(counter + 1); }
                    break;
            }
        }
        private static float[] Midpoint(LovePlusPhotographyObservation o, float[] other)
        {
            var a = Normalize(Subtract(o.ForwardTarget, o.HeadTarget));
            var b = Normalize(Subtract(other, o.HeadTarget));
            var length = (float)Math.Sqrt(Dot(o.ForwardTarget, o.ForwardTarget));
            var result = new float[3];
            for (var i = 0; i < 3; i++) result[i] = F(F(F(a[i] + F(.5f * F(b[i] - a[i]))) * length) + o.HeadTarget[i]);
            return result;
        }
        private static float[] ShiftY(float[] source, float y) => new[] { source[0], F(source[1] + y), source[2] };
        private static float[] Subtract(float[] a, float[] b) => new[] { F(a[0]-b[0]), F(a[1]-b[1]), F(a[2]-b[2]) };
        private static float Dot(float[] a, float[] b) => F(F(F(a[0]*b[0])+F(a[1]*b[1]))+F(a[2]*b[2]));
        private static float[] Normalize(float[] a) { var inverse = F(1 / (float)Math.Sqrt(Dot(a,a))); return new[]{F(a[0]*inverse),F(a[1]*inverse),F(a[2]*inverse)}; }
        private static float FromBits(int bits) => BitConverter.Int32BitsToSingle(bits);
        [MethodImpl(MethodImplOptions.NoInlining)] private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
