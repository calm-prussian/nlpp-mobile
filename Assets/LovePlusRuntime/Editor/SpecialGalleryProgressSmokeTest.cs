using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class SpecialGalleryProgressSmokeTest
    {
        [MenuItem("LovePlus/Verify Special Gallery Progress")]
        public static void RunFromMenu()
        {
            RunAll();
            EditorUtility.DisplayDialog("LovePlus", "Special gallery progress passed.", "OK");
        }

        public static void RunFromCommandLine()
        {
            RunAll();
            Debug.Log("LOVEPLUS_SPECIAL_GALLERY_PROGRESS_OK");
        }

        public static void RunAll() => RunWithCatalog(LovePlusSpecialGalleryCatalog.LoadResource());

        public static void RunWithCatalog(LovePlusSpecialGalleryCatalog catalog)
        {
            for (var girl = 0; girl < 3; girl++)
            {
                var entries = catalog.Entries(girl);
                Require(entries.Count > 0 && entries.All(entry => entry.Girl == girl && !entry.Hidden),
                    "each heroine exposes only her available static entries");
                Require(entries.Select(entry => entry.Index).SequenceEqual(entries.Select(entry => entry.Index).OrderBy(index => index)),
                    "gallery order preserves original unlock indices");
                Require(entries.Select(entry => entry.Page).Distinct().Count() > 1,
                    "the original special gallery spans several pages");
            }
            Require(catalog.BgmTracks.Count > 1 && catalog.SlideSpeeds.Count > 1,
                "slideshow settings load from the original catalog");
            var first = catalog.Entries(0)[0];
            var otherGirl = catalog.Entries(1)[0];
            var last = catalog.Entries(2).Last();
            var progress = new LovePlusSpecialGalleryProgress(catalog);
            Require(!progress.IsUnlocked(first) && !progress.IsNew(first) && !progress.MarkRead(first),
                "fresh saves grant no CG and locked pictures cannot be marked read");
            Require(progress.ObserveEntryIndex(first.Girl, first.Index) && progress.IsNew(first),
                "first native index observation unlocks and sets NEW");
            Require(!progress.IsUnlocked(otherGirl), "heroine namespaces remain separate");
            Require(progress.MarkRead(first) && !progress.IsNew(first), "opening a CG clears NEW");
            Require(!progress.ObserveEntryIndex(first.Girl, first.Index) && !progress.IsNew(first),
                "repeat unlock does not restore NEW");
            Require(!progress.ObserveEntryIndex(-1, 0) && !progress.ObserveEntryIndex(3, 0) &&
                    !progress.ObserveEntryIndex(0, 192), "out of range native addresses grant nothing");
            Require(!progress.ObserveEntryIndex(otherGirl.Girl, otherGirl.Index, isReplay: true) &&
                    !progress.IsUnlocked(otherGirl), "gallery replay cannot change normal unlock progress");
            TestNativeCgObservations(catalog);
            TestPersistence(catalog, progress, first, last);
            TestMalformedCatalog(catalog);
        }

        private static void TestNativeCgObservations(LovePlusSpecialGalleryCatalog catalog)
        {
            // Golden unlock bit indices from execution of original ARM 0x410778.
            ExpectCg(catalog, 0, 0, 0, 2, new[] { 0 });
            ExpectCg(catalog, 5, 0, 0, 2, new[] { 6 });
            ExpectCg(catalog, 5, 1, 0, 255, new[] { 5 });
            ExpectCg(catalog, 0x800, 1, 0, 2, Enumerable.Range(35, 6).ToArray());
            ExpectCg(catalog, 0x807, 3, 1, 255, Enumerable.Range(33, 6).ToArray());
            ExpectCg(catalog, 0x802, 0, 0, 255, new[] { 47, 48, 49 });
            ExpectCg(catalog, 0x1003, 0, 0, 2, new[] { 68, 69, 70 });
            ExpectCg(catalog, 0x100f, 0, 2, 1, Enumerable.Range(62, 6).ToArray());
            ExpectCg(catalog, 0x1007, 0, 1, 0, new[] { 65, 66 });
            ExpectCg(catalog, 0x815, 0, 0, 2, Array.Empty<int>());
            ExpectCg(catalog, 0x818, 0, 0, 2, Array.Empty<int>());
            ExpectCg(catalog, 0x800, 0, 0, 2, Array.Empty<int>());
            var isolated = new LovePlusSpecialGalleryProgress(catalog);
            Require(!isolated.ObserveCg(0, 0, 0, 2, isReplay: true) &&
                    isolated.CaptureSnapshot().unlocked.Length == 0,
                "CG replay observes no unlocks even for valid native selectors");
            var scriptFlags = new ScenarioGameState();
            scriptFlags.WriteBitFlag(0, 1);
            Require(!isolated.MergeFrom(scriptFlags), "script history does not invent independent CG progress");
        }

        private static void ExpectCg(LovePlusSpecialGalleryCatalog catalog,
            uint selector, uint season, uint girl, int personality, int[] expected)
        {
            var progress = new LovePlusSpecialGalleryProgress(catalog);
            Require(progress.ObserveCg(selector, season, girl, personality) == (expected.Length > 0),
                "CG observation reports real unlock changes");
            var actual = catalog.AllEntries.Where(progress.IsUnlocked).ToArray();
            Require(actual.All(entry => entry.Girl == girl) &&
                    actual.Select(entry => entry.Index).SequenceEqual(expected),
                "native CG unlock parity for selector=" + selector + ", season=" + season + ", girl=" + girl);
        }

        private static void TestPersistence(
            LovePlusSpecialGalleryCatalog catalog, LovePlusSpecialGalleryProgress progress,
            LovePlusSpecialGalleryEntry first, LovePlusSpecialGalleryEntry last)
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-special-gallery-" + Guid.NewGuid().ToString("N"));
            var path = Path.Combine(root, "special-gallery.json");
            try
            {
                progress.Save(path);
                var restored = LovePlusSpecialGalleryProgress.Load(catalog, path);
                Require(restored.IsUnlocked(first) && !restored.IsNew(first), "unlock and NEW dismissal survive restart");
                Require(restored.ObserveEntryIndex(last.Girl, last.Index) && restored.IsNew(last),
                    "other heroine unlocks are recorded independently");
                restored.Save();
                restored.Save();
                File.WriteAllText(path, "{truncated");
                var recovered = LovePlusSpecialGalleryProgress.Load(catalog, path);
                Require(recovered.IsUnlocked(first) && !recovered.IsNew(first) && recovered.IsNew(last),
                    "validated backup recovers corrupt primary without losing NEW state");
                recovered.Save();
                Require(LovePlusSpecialGalleryProgress.Load(catalog, path).IsNew(last), "recovery survives the next write");
                ExpectFormatException(() => recovered.RestoreSnapshot(new LovePlusSpecialGalleryProgressDocument
                {
                    unlocked = new[] { first.Id }, read = new[] { "special:1:0" }
                }));
                ExpectFormatException(() => recovered.RestoreSnapshot(new LovePlusSpecialGalleryProgressDocument
                {
                    unlocked = new[] { "special:0:192" }
                }));
                Require(recovered.IsUnlocked(first) && recovered.IsNew(last), "invalid restore leaves progress intact");
                File.WriteAllText(path, "broken");
                File.WriteAllText(path + ".bak", "broken");
                ExpectFormatException(() => LovePlusSpecialGalleryProgress.Load(catalog, path));
            }
            finally
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static void TestMalformedCatalog(LovePlusSpecialGalleryCatalog catalog)
        {
            var entry = catalog.AllEntries[0];
            ExpectFormatException(() => new LovePlusSpecialGalleryCatalog(new[] { entry, entry }));
            ExpectFormatException(() => new LovePlusSpecialGalleryCatalog(new LovePlusSpecialGalleryEntry[] { null }));
            ExpectFormatException(() => LovePlusSpecialGalleryCatalog.FromJson("{\"schema\":\"unknown\",\"entries\":[]}"));
            ExpectFormatException(() => LovePlusSpecialGalleryCatalog.FromJson("{invalid json"));
            ExpectFormatException(() => new LovePlusSpecialGalleryCatalog(new[]
            {
                new LovePlusSpecialGalleryEntry
                {
                    id = "special:0:0", heroine = 0, index = 0,
                    resourcePath = "../outside", imageResourcePath = "../outside", blindResourcePath = "../outside"
                }
            }));
        }

        private static void ExpectFormatException(Action action)
        {
            try { action(); }
            catch (FormatException) { return; }
            throw new InvalidOperationException("Expected a malformed special gallery contract to be rejected.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Special gallery smoke failed: " + message);
        }
    }
}
