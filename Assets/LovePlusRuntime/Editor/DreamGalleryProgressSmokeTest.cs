using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class DreamGalleryProgressSmokeTest
    {
        [MenuItem("LovePlus/Verify Dream Gallery Progress")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Dream gallery progress passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_DREAM_GALLERY_PROGRESS_OK");
        }

        public static void RunAll() => RunWithCatalog(LovePlusDreamGalleryCatalog.LoadResource());

        public static void RunWithCatalog(LovePlusDreamGalleryCatalog catalog)
        {
            Require(catalog.AllEntries.Count == 60, "the original table has sixty dreams");
            for (var girl = 0; girl < 3; girl++)
            {
                var entries = catalog.Entries(girl);
                Require(entries.Count == 20 && entries.Select(entry => entry.Index).SequenceEqual(Enumerable.Range(0, 20)),
                    "each heroine has twenty dreams in native order");
                Require(entries.Skip(18).Count() == 2, "the third nine-cell page contains two real entries");
            }
            var first = catalog.RequireEntry("dream:0:0");
            var otherGirl = catalog.RequireEntry("dream:1:0");
            var last = catalog.RequireEntry("dream:2:19");
            Require(first.UnlockHistoryId == 0x940008adu && otherGirl.UnlockHistoryId == 0x8b00089fu &&
                    catalog.RequireEntry("dream:2:0").UnlockHistoryId == 0x8100089fu,
                "heroine history tables preserve the recovered native identities");
            var progress = new LovePlusDreamGalleryProgress(catalog);
            var state = new ScenarioGameState();
            Require(!progress.MergeFrom(state) && !progress.IsUnlocked(first), "fresh saves grant no dreams");
            state.ReadBitFlag(first.UnlockHistoryId);
            Require(!progress.MergeFrom(state), "reading an absent history ID is not an unlock");
            state.WriteBitFlag(first.UnlockHistoryId, 0);
            Require(progress.MergeFrom(state) && progress.IsUnlocked(first) && progress.IsNew(first),
                "native history matching unlocks an explicit zero write and sets NEW");
            Require(!progress.IsUnlocked(otherGirl) && !progress.MarkRead(otherGirl),
                "unseen dreams remain locked and cannot be marked read");
            Require(progress.MarkRead(first) && !progress.IsNew(first), "viewing a dream clears NEW");
            state.WriteBitFlag(first.UnlockHistoryId, 1);
            Require(!progress.MergeFrom(state) && !progress.IsNew(first), "repeated writes do not restore NEW");
            Require(!progress.ObserveHistoryId(uint.MaxValue), "unrelated history IDs do not grant dreams");

            var replay = new ScenarioGameState();
            replay.WriteBitFlag(otherGirl.UnlockHistoryId, 1);
            Require(!progress.MergeFrom(replay, isReplay: true) &&
                    !progress.ObserveHistoryId(otherGirl.UnlockHistoryId, isReplay: true) &&
                    !progress.IsUnlocked(otherGirl), "gallery replay cannot modify normal unlocks");
            var oldSave = LovePlusSaveCodec.Capture(new LovePlusProgressionState(), state, 1);
            var restoredSave = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(oldSave)));
            var migration = new LovePlusDreamGalleryProgress(catalog);
            Require(migration.MergeFrom(restoredSave.ScenarioState) && migration.IsUnlocked(first) &&
                    !migration.IsUnlocked(otherGirl), "old portable saves import only recorded history IDs");
            TestPersistence(catalog, progress, first, last);
            TestMalformedCatalog(catalog);
        }

        private static void TestPersistence(
            LovePlusDreamGalleryCatalog catalog, LovePlusDreamGalleryProgress progress,
            LovePlusDreamGalleryEntry first, LovePlusDreamGalleryEntry last)
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-dream-gallery-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(root, "dream-gallery.json");
            try
            {
                progress.Save(path);
                var restored = LovePlusDreamGalleryProgress.Load(catalog, path);
                Require(restored.IsUnlocked(first) && !restored.IsNew(first), "unlock and NEW dismissal survive restart");
                var otherSlot = new ScenarioGameState();
                otherSlot.WriteBitFlag(last.UnlockHistoryId, 0);
                Require(restored.MergeFrom(otherSlot) && restored.IsNew(last), "another slot contributes its unlocked dream");
                Require(!restored.MergeFrom(new ScenarioGameState()) && restored.IsUnlocked(first),
                    "new playthroughs cannot erase global unlocks");
                restored.Save();
                restored.Save();
                File.WriteAllText(path, "{truncated");
                var recovered = LovePlusDreamGalleryProgress.Load(catalog, path);
                Require(recovered.IsUnlocked(first) && !recovered.IsNew(first) && recovered.IsNew(last),
                    "validated backup recovers corrupt primary without losing NEW state");
                recovered.Save();
                Require(LovePlusDreamGalleryProgress.Load(catalog, path).IsNew(last), "recovery survives the next write");
                ExpectFormatException(() => recovered.RestoreSnapshot(new LovePlusDreamGalleryProgressDocument
                {
                    unlocked = new[] { first.Id }, read = new[] { last.Id }
                }));
                ExpectFormatException(() => recovered.RestoreSnapshot(new LovePlusDreamGalleryProgressDocument
                {
                    unlocked = new[] { "dream:0:99" }
                }));
                Require(recovered.IsUnlocked(first) && recovered.IsNew(last), "invalid restore leaves current progress intact");
                File.WriteAllText(path, "broken");
                File.WriteAllText(path + ".bak", "broken");
                ExpectFormatException(() => LovePlusDreamGalleryProgress.Load(catalog, path));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void TestMalformedCatalog(LovePlusDreamGalleryCatalog catalog)
        {
            var entry = catalog.AllEntries[0];
            ExpectFormatException(() => new LovePlusDreamGalleryCatalog(new[] { entry, entry }));
            ExpectFormatException(() => new LovePlusDreamGalleryCatalog(new LovePlusDreamGalleryEntry[] { null }));
            ExpectFormatException(() => LovePlusDreamGalleryCatalog.FromJson("{\"schema\":\"unknown\",\"entries\":[]}"));
            ExpectFormatException(() => new LovePlusDreamGalleryCatalog(new[]
            {
                new LovePlusDreamGalleryEntry
                {
                    id = "dream:0:0", heroine = 0, index = 0,
                    resourcePath = "../outside", unlockHistoryId = "0x1"
                }
            }));
        }

        private static void ExpectFormatException(Action action)
        {
            try { action(); }
            catch (FormatException) { return; }
            throw new InvalidOperationException("Expected a malformed dream gallery contract to be rejected.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Dream gallery smoke failed: " + message);
        }
    }
}
