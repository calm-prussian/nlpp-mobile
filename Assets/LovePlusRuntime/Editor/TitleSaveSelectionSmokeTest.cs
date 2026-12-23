using System;
using System.IO;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class TitleSaveSelectionSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-title-save-" + Guid.NewGuid().ToString("N"));
            var checks = 0;
            void Need(bool condition, string message)
            { if (!condition) throw new InvalidOperationException(message); checks++; }
            LovePlusPersistentSession Session(LovePlusJsonSaveStore store, string slot, int girl)
            {
                var result = new LovePlusPersistentSession(store, slot);
                result.Progression.OpeningProfile.SetCharacter(girl);
                return result;
            }
            try
            {
                var path = Path.Combine(root, "commits");
                var store = new LovePlusJsonSaveStore(path);
                Need(store.ResolveTitlePreviewSlot() == null, "Empty installs fabricated a Title slot.");
                var manaka = Session(store, "save01", 0);
                var nene = Session(store, "save03", 2);
                manaka.Save(); nene.Save();
                Need(store.ResolveTitlePreviewSlot("save01") == "save03", "The browsing cursor replaced the last committed slot.");
                manaka.SaveTitleState();
                Need(store.ResolveTitlePreviewSlot() == "save03", "Title greeting metadata stole the active story slot.");
                var before = File.ReadAllText(Path.Combine(path, "save01.json"));
                Directory.CreateDirectory(Path.Combine(path, "common-title-selection.json.tmp"));
                var failed = false;
                try { manaka.Save(); } catch (IOException) { failed = true; }
                Need(failed && File.ReadAllText(Path.Combine(path, "save01.json")) == before &&
                    store.ResolveTitlePreviewSlot() == "save03", "A failed save published a different Title slot or player document.");
                Directory.Delete(Path.Combine(path, "common-title-selection.json.tmp"));
                manaka.Save();
                Need(store.ResolveTitlePreviewSlot("save03") == "save01", "A successful later save did not change the Title slot.");
                File.WriteAllText(Path.Combine(path, "common-title-selection.json"), "broken");
                Need(store.ResolveTitlePreviewSlot() == "save03", "Title common backup recovery failed.");
                store.Delete("save03");
                Need(store.ResolveTitlePreviewSlot("save01") == null, "A deleted recorded slot silently selected another heroine.");

                var importStore = new LovePlusJsonSaveStore(Path.Combine(root, "import"));
                Session(importStore, "save01", 0).Save();
                Need(importStore.TryImportEmptySlot("save06", nene.SaveTitleState()), "Import fixture failed to publish to an empty slot.");
                Need(importStore.ResolveTitlePreviewSlot("save06") == "save01", "Read-only original import changed the last played slot.");
                for (var index = 1; index <= LovePlusJsonSaveStore.StorySlotCount; index++)
                {
                    var slot = $"save{index:00}";
                    Session(importStore, slot, index % 3).Save();
                    Need(importStore.ResolveTitlePreviewSlot() == slot, "Unity's six-slot extension lost a committed slot.");
                }

                var migrationPath = Path.Combine(root, "legacy");
                var migration = new LovePlusJsonSaveStore(migrationPath);
                var first = Session(migration, "save01", 0).SaveTitleState();
                var third = Session(migration, "save03", 2).SaveTitleState();
                Need(migration.ResolveTitlePreviewSlot("save03") == "save03", "Old Unity cursor migration ignored the selected valid slot.");
                Need(migration.ResolveTitlePreviewSlot("save01") == "save03", "Legacy migration ran again after browsing.");
                Need(migration.Load("save01").revision == first.revision && migration.Load("save03").revision == third.revision,
                    "Legacy Title migration rewrote a player's save.");
                var fallback = new LovePlusJsonSaveStore(Path.Combine(root, "fallback"));
                Session(fallback, "save06", 2).SaveTitleState();
                Need(fallback.ResolveTitlePreviewSlot("save02") == "save06", "Invalid legacy cursor fallback did not find an existing slot.");
                Need(fallback.TryResolveAndRestoreTitlePreview("save02", out var preloadedSlot, out var preloadedDoc, out var preloadedSave) &&
                    preloadedSlot == "save06" && preloadedDoc != null && preloadedSave != null,
                    "Single-pass off-thread Title preview restore failed.");
                var preloadedSession = LovePlusPersistentSession.CreateFromPreloaded(
                    fallback, preloadedSlot, preloadedDoc, preloadedSave);
                Need(preloadedSession.HasLoadedSave && preloadedSession.SlotName == "save06" &&
                    preloadedSession.Progression.OpeningProfile.Character == 2,
                    "CreateFromPreloaded did not publish loaded Title preview session state.");
                Debug.Log($"LOVEPLUS_TITLE_SAVE_SELECTION_OK: {checks} checks");
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }
    }
}
