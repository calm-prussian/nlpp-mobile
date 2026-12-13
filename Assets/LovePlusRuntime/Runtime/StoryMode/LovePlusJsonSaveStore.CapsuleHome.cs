using System;
using System.IO;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        //Save70 uses the same manager for the current player and common id2.
        //The JSON split retains one synchronous success/failure boundary.
        internal void SaveWithCapsuleHomeGallery(string slot, LovePlusSaveDocument document,
            LovePlusSharedBandSettings settings, LovePlusCapsuleHomeGallery.SaveSnapshot common, bool updateTitleSelection = true)
        {
            if (common == null) throw new ArgumentNullException(nameof(common));
            common.Owner.RequireAlive();
            WriteFrozenCapsuleHome(slot, document, settings, common, updateTitleSelection);
            common.Owner.MarkSaved(common);
        }

        internal void WriteFrozenCapsuleHome(string slot, LovePlusSaveDocument document,
            LovePlusSharedBandSettings settings, LovePlusCapsuleHomeGallery.SaveSnapshot common, bool updateTitleSelection)
        {
            ValidateSlot(slot);
            LovePlusSaveCodec.Serialize(document);
            LoadSharedBandSettings();
            LoadCapsuleProgress(common.Owner.Catalog);
            if (common.History != null) LoadCapsuleHistory();
            //Do not repair a corrupt public library merely because a player
            //save was requested, or publish one file before path validation.
            var bases = new[] { PathFor(slot, ".json"), SharedBandPath, CapsuleProgressPath }
                .Concat(common.History == null ? Array.Empty<string>() : new[] { CapsuleHistoryPath }).ToArray();
            foreach (var path in bases)
            {
                var backup = path == PathFor(slot, ".json") ? PathFor(slot, ".bak") : path + ".bak";
                var temporary = path == PathFor(slot, ".json") ? PathFor(slot, ".tmp") : path + ".tmp";
                if (Directory.Exists(path) || Directory.Exists(backup) || Directory.Exists(temporary))
                    throw new IOException("A complete Home save path is occupied by a directory.");
            }
            var paths = bases.SelectMany(path => new[] { path,
                path == PathFor(slot, ".json") ? PathFor(slot, ".bak") : path + ".bak" }).ToArray();
            var before = paths.Select(path => File.Exists(path) ? File.ReadAllBytes(path) : null).ToArray();
            try
            {
                //The pending Band mark is cleared only by the final successful
                //player/Band operation, after all other common subfiles finish.
                if (common.History != null) SaveCapsuleHistory(common.History);
                SaveCapsuleProgress(common.Owner.Catalog, common.Progress);
                SaveWithSharedBandSettings(slot, document, settings, updateTitleSelection);
            }
            catch
            {
                for (var i = 0; i < paths.Length; i++)
                    if (before[i] == null) { if (File.Exists(paths[i])) File.Delete(paths[i]); }
                    else File.WriteAllBytes(paths[i], before[i]);
                throw;
            }
        }
    }
}
