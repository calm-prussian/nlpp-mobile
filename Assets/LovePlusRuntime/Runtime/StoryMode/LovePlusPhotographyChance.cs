using System;
using System.Runtime.CompilerServices;
namespace LovePlus.Scenario
{
    public sealed class LovePlusPhotographyChance
    {
        private static readonly int[] Detection = { 0,5,10,15,5,10,20,30,10,20,40,60,20,40,80,100,40,80,100,100 };
        private static readonly int[] Shutter = { 100,75,50,25,0 };
        public float DetectionTimer;
        public bool Detected { get; private set; }
        public bool ShutterAccepted { get; private set; }
        public void Advance(float seconds, int detectionLevel, int reaction, int shutterReduction,
            bool previousShutter, bool currentShutter, ref uint counter)
        {
            Detected = ShutterAccepted = false;
            DetectionTimer = F(DetectionTimer - seconds);
            if (DetectionTimer <= 0)
            {
                DetectionTimer = .5f;
                Detected = counter % 100 < Detection[Math.Max(0,Math.Min(4,detectionLevel))*4+Math.Max(0,Math.Min(3,reaction))];
                counter = unchecked(counter + 1);
            }
            if (!previousShutter && currentShutter)
            {
                ShutterAccepted = counter % 100 < Shutter[Math.Max(0,Math.Min(4,shutterReduction))];
                counter = unchecked(counter + 1);
            }
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
