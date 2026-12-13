using System;

namespace LovePlus.Scenario
{
    /// <summary>32e7d8/32ec98 region carousel. The indices are TRB d300,
    /// not the town map's region IDs. This helper owns no service or player state.</summary>
    public static class LovePlusTownVoiceSelection
    {
        // Signed bytes at original code.bin7be01c. Empty slots5/7 are skipped.
        private static readonly int[] NameIndices = { 5, 1, 2, 3, 4, -1, 0, -1 };
        //5ddbf4 passes0x10 to the original text-input owner.
        public const int MessageCharacterLimit = 16;
        public static int NameIndex(int slot)
        {
            if (slot < 0 || slot >= NameIndices.Length || NameIndices[slot] < 0)
                throw new ArgumentOutOfRangeException(nameof(slot));
            return NameIndices[slot];
        }
        public static int Move(int slot, int direction)
        {
            NameIndex(slot);
            if (direction != -1 && direction != 1) throw new ArgumentOutOfRangeException(nameof(direction));
            do { slot = (slot + direction + NameIndices.Length) % NameIndices.Length; }
            while (NameIndices[slot] < 0);
            return slot;
        }
    }
}
