using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusJsonSaveStore
    {
        // savedata0+28 -> save manager+70 -> Title manager+5c (one based).
        // Keep this common identity separate from FileSelect's browsing cursor.
        private sealed class TitleSelectionDocument
        {
            public string schema = "loveplus-title-selection-v1";
            public string slot;
        }

        private string TitleSelectionPath => Path.Combine(rootDirectory, "common-title-selection.json");

        private static bool IsStorySlot(string slot)
        {
            for (var index = 1; index <= StorySlotCount; index++)
                if (slot == $"save{index:00}") return true;
            return false;
        }

        /// <summary>
        /// Recover the last committed story slot. Older Unity builds never
        /// recorded it: migrate their valid remembered cursor once, otherwise
        /// the first valid slot. This fallback is not an original-game rule.
        /// A deleted/corrupt recorded slot produces no Title actor.
        /// </summary>
        public string ResolveTitlePreviewSlot(string legacyCursorSlot = null) =>
            TryResolveAndRestoreTitlePreview(legacyCursorSlot, out var slot, out _, out _) ? slot : null;

        /// <summary>
        /// Thread-safe single-pass Title preview resolution and restoration so startup
        /// can resolve and deserialize multi-megabyte saves off the Unity main thread
        /// in one pass instead of loading twice.
        /// </summary>
        public bool TryResolveAndRestoreTitlePreview(
            string legacyCursorSlot,
            out string resolvedSlot,
            out LovePlusSaveDocument document,
            out LovePlusLoadedSave loaded)
        {
            resolvedSlot = null;
            document = null;
            loaded = null;
            foreach (var path in new[] { TitleSelectionPath, TitleSelectionPath + ".bak" })
            {
                if (TryReadTitleSelection(path, out var selected))
                {
                    if (!TryLoadAndRestore(selected, out document, out loaded)) return false;
                    resolvedSlot = selected;
                    return true;
                }
            }
            if (File.Exists(TitleSelectionPath) || File.Exists(TitleSelectionPath + ".bak"))
                return false;
            if (IsStorySlot(legacyCursorSlot) && TryLoadAndRestore(legacyCursorSlot, out document, out loaded))
            {
                resolvedSlot = legacyCursorSlot;
            }
            else
            {
                for (var index = 1; index <= StorySlotCount; index++)
                {
                    var candidate = $"save{index:00}";
                    if (TryLoadAndRestore(candidate, out document, out loaded))
                    {
                        resolvedSlot = candidate;
                        break;
                    }
                }
            }
            if (resolvedSlot == null) return false;
            WriteTitleSelection(resolvedSlot);
            return true;
        }

        private bool TryReadTitleSelection(string path, out string slot)
        {
            slot = null;
            if (!File.Exists(path)) return false;
            try
            {
                var value = JsonConvert.DeserializeObject<TitleSelectionDocument>(File.ReadAllText(path, Encoding.UTF8));
                if (value?.schema != "loveplus-title-selection-v1" || !IsStorySlot(value.slot)) return false;
                slot = value.slot;
                return true;
            }
            catch (Exception error) when (error is JsonException || error is IOException || error is UnauthorizedAccessException)
            { return false; }
        }

        private void CheckTitleSelectionPaths()
        {
            foreach (var path in new[] { TitleSelectionPath, TitleSelectionPath + ".bak", TitleSelectionPath + ".tmp" })
                if (Directory.Exists(path)) throw new IOException("A Title selection file path is occupied by a directory.");
        }

        private void WriteTitleSelection(string slot)
        {
            CheckTitleSelectionPaths();
            Directory.CreateDirectory(rootDirectory);
            var temporary = TitleSelectionPath + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(JsonConvert.SerializeObject(new TitleSelectionDocument { slot = slot }));
                    writer.Flush(); stream.Flush(true);
                }
                if (TryReadTitleSelection(TitleSelectionPath, out _))
                    File.Copy(TitleSelectionPath, TitleSelectionPath + ".bak", true);
                File.Copy(temporary, TitleSelectionPath, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
    }
}
