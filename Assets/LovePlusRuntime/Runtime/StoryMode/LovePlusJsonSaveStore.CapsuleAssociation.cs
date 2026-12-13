using System;
using System.IO;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        //A genuinely absent selected slot is the native known-empty descriptor
        //case. Corrupt files, backups, temporary records and occupied paths are
        //not empty. No save/current bank is selected or written by this read.
        public LovePlusCapsuleAssociatedSave LoadCapsuleAssociatedSlot(int index)
        {
            if (index < 0 || index >= 3) throw new ArgumentOutOfRangeException(nameof(index));
            var slot = $"save{index + 1:00}";
            if (File.Exists(PathFor(slot, ".json")) || File.Exists(PathFor(slot, ".bak")))
                return new LovePlusCapsuleAssociatedSave(index, Load(slot));
            foreach (var suffix in new[] { ".json", ".bak", ".tmp" })
            {
                var path = PathFor(slot, suffix);
                if (File.Exists(path) || Directory.Exists(path))
                    throw new FormatException("Associated Capsule slot is incomplete or not a regular save: " + slot);
            }
            return new LovePlusCapsuleAssociatedSave(index);
        }
    }
}
