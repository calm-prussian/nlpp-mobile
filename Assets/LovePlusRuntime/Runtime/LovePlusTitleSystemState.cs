using System;

namespace LovePlus.Scenario
{
    /// <summary>SystemRoot16d074+b1..b3, session-scoped and initialized to zero.
    /// These are not inventory or per-save unlock flags. Both Title419320 and
    /// fashion chooser41e268 read this owner.</summary>
    public sealed class LovePlusTitleSystemState
    {
        private readonly byte[] specialClothes = new byte[3];
        public bool SpecialClothesAvailable(int girl)
        {
            if (girl < 0 || girl >= 3) throw new ArgumentOutOfRangeException(nameof(girl));
            return specialClothes[girl] != 0;
        }
        // The producer/import boundary preserves all original byte values.
        public void RestoreOriginalAvailability(byte[] systemRootB1B3)
        {
            if (systemRootB1B3?.Length != 3) throw new ArgumentException("SystemRoot+b1..b3 requires three bytes.");
            Array.Copy(systemRootB1B3, specialClothes, 3);
        }
    }
}
