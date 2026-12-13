using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private Task<LovePlusFileSelectSlotSummary[]> titleSavePreparation;
        private LovePlusFileSelectSlotSummary[] fileSelectSummaries;
        private readonly LovePlusSaveDocument[] fileSelectSummaryDocuments =
            new LovePlusSaveDocument[LovePlusJsonSaveStore.StorySlotCount];
        private readonly LovePlusFileSelectSlotSummary[] fileSelectDocumentSummaries =
            new LovePlusFileSelectSlotSummary[LovePlusJsonSaveStore.StorySlotCount];

        private static LovePlusFileSelectSlotSummary[] ReadFileSelectSummaries(LovePlusJsonSaveStore store)
        {
            // Pure derived summary cache / save codec work. Never touches Unity
            // objects or consumes RNG; UI binding remains on the main thread.
            return store.LoadFileSelectSummaries();
        }

        private void PrepareTitleSaveSelection()
        {
            var store = saveStore;
            if (store == null) return;
            if (titleSavePreparation != null && !titleSavePreparation.IsCompleted) return;
            titleSavePreparation = Task.Run(() => ReadFileSelectSummaries(store));
        }

        private void CancelTitleSavePreparation()
        {
            // Keep already-validated in-memory summaries intact so re-entering the
            // Title menu does not discard them; only observe any retired task.
            var retired = titleSavePreparation;
            titleSavePreparation = null;
            if (retired != null)
                _ = retired.ContinueWith(task => { var ignored = task.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        }

        private void InvalidateTitleSaveSummaries(int slot = -1)
        {
            CancelTitleSavePreparation();
            if (slot >= 0 && slot < saveSlotDocuments.Length)
            {
                saveSlotDocuments[slot] = null;
                if (fileSelectSummaries != null && slot < fileSelectSummaries.Length)
                    fileSelectSummaries[slot] = null;
            }
            else
            {
                fileSelectSummaries = null;
            }
        }

        private void BindFileSelectSnapshots(bool continuingContent)
        {
            if (titleSavePreparation != null)
            {
                fileSelectSummaries = titleSavePreparation.GetAwaiter().GetResult();
                titleSavePreparation = null;
            }
            else if (!continuingContent || fileSelectSummaries == null || HasMissingFileSelectSummary())
            {
                fileSelectSummaries = ReadFileSelectSummaries(saveStore);
            }
            for (var slot = 0; slot < saveSlotDocuments.Length; slot++)
                saveSlotDocuments[slot] = null;
        }

        private bool HasMissingFileSelectSummary()
        {
            if (fileSelectSummaries == null || fileSelectSummaries.Length < LovePlusJsonSaveStore.StorySlotCount)
                return true;
            for (var slot = 0; slot < fileSelectSummaries.Length; slot++)
                if (fileSelectSummaries[slot] == null) return true;
            return false;
        }

        private LovePlusFileSelectSlotSummary FileSelectSummary(int slot)
        {
            if (slot < 0 || slot >= LovePlusJsonSaveStore.StorySlotCount)
                return LovePlusFileSelectSlotSummary.Empty(string.Empty);
            // Support tests or callers that inject saveSlotDocuments directly.
            var injected = saveSlotDocuments[slot];
            if (injected != null)
            {
                if (!ReferenceEquals(fileSelectSummaryDocuments[slot], injected) || fileSelectDocumentSummaries[slot] == null)
                {
                    LovePlusSaveCodec.RestoreSinglePass(injected, out var raw, out var info);
                    fileSelectSummaryDocuments[slot] = injected;
                    fileSelectDocumentSummaries[slot] = LovePlusFileSelectSlotSummary.FromLoaded(
                        SaveSlotName(slot), ".json", 0, 0, injected, raw, info);
                }
                return fileSelectDocumentSummaries[slot];
            }
            if (fileSelectSummaryDocuments[slot] != null)
            {
                fileSelectSummaryDocuments[slot] = null;
                fileSelectDocumentSummaries[slot] = null;
            }
            if (fileSelectSummaries == null || slot >= fileSelectSummaries.Length)
                return LovePlusFileSelectSlotSummary.Empty(SaveSlotName(slot));
            return fileSelectSummaries[slot] ??= saveStore.LoadFileSelectSummary(SaveSlotName(slot));
        }

        private bool HasSaveSlotData(int slot) => FileSelectSummary(slot).has_data;
    }
}
