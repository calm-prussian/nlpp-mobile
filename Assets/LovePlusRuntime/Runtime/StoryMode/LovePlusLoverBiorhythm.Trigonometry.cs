using System;
namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverBiorhythm
    {
        // The effects workers use the same original632620/6325b8 table as
        // biorhythm. Keep one recovered table and its float32 interpolation.
        internal static float SinRadians(float radians) => OriginalSine(radians);
        internal static float CosRadians(float radians)
        {
            var absolute=Math.Abs((float)(radians*SineScale));
            while(absolute>=65536f)absolute=(float)(absolute-65536f);
            var whole=(uint)absolute;
            var offset=(int)((whole+64)&255)*2;
            var fraction=(float)(absolute-(float)(whole&65535));
            return (float)(SineTable[offset]+(float)(fraction*SineTable[offset+1]));
        }
    }
}
