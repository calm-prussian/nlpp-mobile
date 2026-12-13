using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    //1866d8 observations use original bone-world matrices and native centimetres.
    //No screen-space click is interpreted as a successful region observation.
    public sealed class LovePlusPhotographyObservation
    {
        public float[] HeadForward { get; private set; }
        public float[] HeadTarget { get; private set; }
        public float[] CameraDirection { get; private set; }
        public float[] ForwardTarget { get; private set; }
        public float[] RightTarget { get; private set; }
        public float[] LeftTarget { get; private set; }
        public void Observe(byte[] flags, LovePlusPhotographyFrameClock clock, float[] head,
            float[] hip, float[] camera, float[] target, float actorYawRadians, int cone, byte cameraMode, bool shutter)
        {
            if (flags == null || flags.Length != 0x22 || clock == null || head?.Length != 16 ||
                hip?.Length != 3 || camera?.Length != 3 || target?.Length != 3)
                throw new ArgumentException("Original photography camera/bone observations are incomplete.");
            Prepare(head, camera, actorYawRadians);
            var cosine = LovePlusLoverBiorhythm.CosRadians(actorYawRadians);
            var sine = LovePlusLoverBiorhythm.SinRadians(actorYawRadians);
            var yaw = new[] { cosine, 0f, sine, 0f, 0f, 1f, 0f, 0f, -sine, 0f, cosine, 0f, 0f, 0f, 0f, 1f };
            var degrees = cone == 1 ? 64 : cone == 2 ? 56 : cone == 3 ? 48 : cone == 4 ? 40 : 80;
            var dot = Dot(HeadForward, CameraDirection);
            SetObserved(flags, clock, 0x4a, 0x4b, dot >= LovePlusLoverBiorhythm.CosRadians(F(F(degrees * .5f) * .017453292f)));
            SetObserved(flags, clock, 0x4c, 0x4d, dot >= LovePlusLoverBiorhythm.CosRadians(.08726646f));
            flags[0x4f - 0x48] = flags[0x4e - 0x48];
            flags[0x4e - 0x48] = B(Dot(Normalize(Multiply(yaw, new[] { 0f, 0f, 1f })), CameraDirection) < 0);
            flags[0x50 - 0x48] = B(Dot(Normalize(Multiply(yaw, new[] { 1f, 0f, 0f })), CameraDirection) >= LovePlusLoverBiorhythm.CosRadians(.7853982f));
            flags[0x51 - 0x48] = B(Dot(Normalize(Multiply(yaw, new[] { -1f, 0f, 0f })), CameraDirection) >= LovePlusLoverBiorhythm.CosRadians(.7853982f));
            SetObserved(flags, clock, 0x52, 0x53, cameraMode == 3 || cameraMode == 4);
            SetObserved(flags, clock, 0x54, 0x55, shutter);
            Region(flags, clock, 0x56, 0x58, ref clock.HeadAim);
            Region(flags, clock, 0x5a, 0x5c, ref clock.ChestAim);
            Region(flags, clock, 0x5e, 0x60, ref clock.HipAim);
            flags[0x62 - 0x48] = B(clock.NotFacing >= 8);
            flags[0x63 - 0x48] = B(clock.NotFacing >= 15);
            flags[0x65 - 0x48] = flags[0x64 - 0x48];
            flags[0x64 - 0x48] = B(clock.StableObservation >= 5);
            flags[0x67 - 0x48] = B(clock.UnraisedChest >= 1);
            flags[0x68 - 0x48] = B(clock.CameraModeTime >= 2);
            flags[0x69 - 0x48] = B(Length(Subtract(camera, target)) <= 201);
            var fromHip = Subtract(camera, hip);
            var horizontal = Length(new[] { fromHip[0], 0f, fromHip[2] });
            var elevation = (float)Math.Atan2(fromHip[1], horizontal);
            var limit = Math.Max(0, F(F(F(Length(fromHip) - 150) * 2000) * .000001f));
            flags[0x66 - 0x48] = B(limit <= -elevation);
        }
        public void Prepare(float[] head, float[] camera, float actorYawRadians)
        {
            if (head?.Length != 16 || camera?.Length != 3) throw new ArgumentException("Original photography geometry is incomplete.");
            var rotation = (float[])head.Clone();
            for (var col = 0; col < 3; col++)
            {
                var length = Length(new[] { head[col], head[4 + col], head[8 + col] });
                var inverse = F(1 / length);
                for (var row = 0; row < 3; row++) rotation[row * 4 + col] = F(head[row * 4 + col] * inverse);
            }
            var position = new[] { head[3], head[7], head[11] };
            HeadForward = Normalize(Multiply(rotation, new[] { 0f, 8f, 30f }));
            HeadTarget = Add(Multiply(rotation, new[] { 0f, 8f, 0f }), position);
            CameraDirection = Normalize(Subtract(camera, HeadTarget));
            var cosine = LovePlusLoverBiorhythm.CosRadians(actorYawRadians);
            var sine = LovePlusLoverBiorhythm.SinRadians(actorYawRadians);
            var yaw = new[] { cosine, 0f, sine, 0f, 0f, 1f, 0f, 0f, -sine, 0f, cosine, 0f, 0f, 0f, 0f, 1f };
            ForwardTarget = Add(Multiply(yaw, new[] { 0f, 8f, 30f }), position);
            var side = F(F((float)Math.Sqrt(3) * 30) * .5f);
            RightTarget = Add(Multiply(yaw, new[] { side, 8f, 15f }), position);
            LeftTarget = Add(Multiply(yaw, new[] { -side, 8f, 15f }), position);
        }
        private static void SetObserved(byte[] flags, LovePlusPhotographyFrameClock clock, int offset, int oldOffset, bool value)
        {
            var prior = flags[offset - 0x48]; flags[oldOffset - 0x48] = prior; flags[offset - 0x48] = B(value);
            if (prior != B(value)) clock.StableObservation = 0;
        }
        private static void Region(byte[] flags, LovePlusPhotographyFrameClock clock, int shortOffset, int longOffset, ref float timer)
        {
            var oldShort = flags[shortOffset - 0x48]; var oldLong = flags[longOffset - 0x48];
            flags[shortOffset + 1 - 0x48] = oldShort; flags[longOffset + 1 - 0x48] = oldLong;
            flags[shortOffset - 0x48] = B(timer >= 1); flags[longOffset - 0x48] = B(timer >= 5);
            if (oldLong == 1 && timer < 5) { timer = 0; flags[shortOffset - 0x48] = 0; }
            if (oldShort != flags[shortOffset - 0x48] || oldLong != flags[longOffset - 0x48]) clock.StableObservation = 0;
        }
        private static byte B(bool value) => value ? (byte)1 : (byte)0;
        private static float[] Multiply(float[] m, float[] v) => new[] {
            F(F(F(m[0]*v[0])+F(m[1]*v[1]))+F(m[2]*v[2])),
            F(F(F(m[4]*v[0])+F(m[5]*v[1]))+F(m[6]*v[2])),
            F(F(F(m[8]*v[0])+F(m[9]*v[1]))+F(m[10]*v[2])) };
        private static float[] Add(float[] a, float[] b) => new[] { F(a[0]+b[0]), F(a[1]+b[1]), F(a[2]+b[2]) };
        private static float[] Subtract(float[] a, float[] b) => new[] { F(a[0]-b[0]), F(a[1]-b[1]), F(a[2]-b[2]) };
        private static float Dot(float[] a, float[] b) => F(F(F(a[0]*b[0])+F(a[1]*b[1]))+F(a[2]*b[2]));
        private static float Length(float[] a) => (float)Math.Sqrt(Dot(a,a));
        private static float[] Normalize(float[] a) { var inverse=F(1/Length(a)); return new[]{F(a[0]*inverse),F(a[1]*inverse),F(a[2]*inverse)}; }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
