using System;

namespace LovePlus.Scenario
{
    /// <summary>Original L+ context+46 keyword mask channel, independent of
    /// Context+44 mode, +45 activity and +58 keyword state. Native32 writes a
    /// different CameraManager owner and is not a producer for this byte.</summary>
    public sealed class LovePlusLplusKeywordContext
    {
        //1f5afc initializes this byte to zero. It is scoped to the task, not save data.
        public byte Channel { get; private set; }

        public bool Allows(short mask) => Allows(mask, unchecked((sbyte)Channel));

        //1f4f1c uses ARM register LSL, which produces zero for shifts >=32.
        public static bool Allows(short mask, sbyte channel) => channel >= 0 && channel < 32 &&
            (unchecked((uint)(int)mask) & (1u << channel)) != 0;
    }
}
