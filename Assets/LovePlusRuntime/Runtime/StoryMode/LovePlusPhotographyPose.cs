using System;

namespace LovePlus.Scenario
{
    //Original181c2c/181d40 and181bc4. No approximate integer percentage roll:
    //the original consumes two65535-bounded draws and uses single precision.
    public static class LovePlusPhotographyPose
    {
        private static readonly byte[] Poses = {4,4,0,0,2,2,0,2,0,0,5,5,2,2,2,5,4,4,3,3,0,0,0,3};
        private static readonly int[] Weights = {80,20,0,0,60,40,0,0,50,30,20,0,45,30,20,5,40,30,20,10};
        public static uint ClampLevel(uint feelingLevel, uint experience)
        {
            var level = experience < 5 ? experience : 0;
            return Math.Min(level, feelingLevel < 2 ? 1u : feelingLevel < 4 ? 3u : 4u);
        }
        public static byte Select(uint girl, uint feelingLevel, uint experience, Func<uint, uint> random)
        {
            if (random == null) throw new ArgumentNullException(nameof(random));
            var level = ClampLevel(feelingLevel, experience);
            var first = Draw(random);
            var remainder = (float)first * 1.5259022e-05f;
            var choice = 3;
            for (var index = 0; index < 3; index++)
            {
                var threshold = (float)Weights[level * 4 + index] * .01f;
                if (remainder <= threshold) { choice = index; break; }
                remainder = (float)(remainder - threshold);
            }
            var second = Draw(random);
            return girl > 2 ? (byte)0 : Poses[girl * 8 + choice * 2 + (second % 2 == 1 ? 0 : 1)];
        }
        private static uint Draw(Func<uint, uint> random)
        {
            var value = random(65535);
            if (value >= 65535) throw new InvalidOperationException("Photography RNG exceeded its native bound.");
            return value;
        }
    }
}
