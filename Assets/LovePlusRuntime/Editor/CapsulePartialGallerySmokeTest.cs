using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsulePartialGallerySmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var catalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG")));
            var otherCatalog = LovePlusCapsuleGalleryCatalog.FromJson(File.ReadAllText(Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG")));
            var root = Path.Combine(Path.GetTempPath(), "loveplus-partial-capsule-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var store = new LovePlusJsonSaveStore(root);
                File.WriteAllText(Path.Combine(root, "save01.json"), "unrelated player sentinel");
                File.WriteAllText(Path.Combine(root, "save01.bak"), "unrelated backup sentinel");
                foreach (var entry in catalog.AllEntries.Where(row => !row.Hidden))
                foreach (var newBit in new bool?[] { null, false, true })
                {
                    var snapshot = new LovePlusCapsuleGalleryProgress(catalog).Capture();
                    var target = entry.Girl * 128 + entry.Index;
                    var locked = catalog.VisibleMetadata(entry.Girl).First(row => row != entry);
                    var unknown = catalog.VisibleMetadata(entry.Girl).First(row => row != entry && row != locked);
                    var hidden = catalog.AllEntries.First(row => row.Girl == entry.Girl && row.Hidden);
                    snapshot.unlocked[target] = true; snapshot.new_markers[target] = newBit;
                    snapshot.unlocked[entry.Girl * 128 + locked.Index] = false;
                    snapshot.unlocked[entry.Girl * 128 + hidden.Index] = true;
                    snapshot.new_markers[entry.Girl * 128 + hidden.Index] = true;
                    snapshot.unlocked[383] = true; snapshot.new_markers[383] = null;
                    var progress = LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot);
                    var before = Signature(progress.Capture());
                    var known = progress.KnownVisibleEntries(entry.Girl, out var complete);
                    Need(!complete && known.Count == 1 && known[0] == entry, "partial view preserves exact original entry without hidden/locked/unknown rows");
                    Need(Signature(progress.Capture()) == before, "compatibility reads preserve every nullable and padding bit");
                    Expect<InvalidOperationException>(() => progress.VisibleEntries(entry.Girl));
                    var selection = new LovePlusCapsuleGallerySelection(catalog, progress);
                    Expect<InvalidOperationException>(() => selection.Select(entry.Girl, 0));
                    Need(selection.SelectKnownEntry(entry) && selection.Pending == entry, "known ID selection does not require unrelated directory bits");
                    Need(selection.Cancel() && Signature(progress.Capture()) == before, "cancellation preserves known and unknown NEW");
                    selection.SelectKnownEntry(entry);
                    Expect<InvalidOperationException>(() => selection.SelectKnownEntry(locked));
                    Expect<InvalidOperationException>(() => selection.SelectKnownEntry(unknown));
                    Expect<InvalidOperationException>(() => selection.SelectKnownEntry(hidden));
                    Expect<ArgumentException>(() => selection.SelectKnownEntry(otherCatalog.RequireEntry(entry.Id)));
                    Need(selection.Pending == entry && Signature(progress.Capture()) == before, "rejected selections cannot replace the pending known entry");
                    store.SaveCapsuleProgress(catalog, progress.Capture());
                    Need(Signature(store.LoadCapsuleProgress(catalog).Capture()) == before, "partial native bank shape survives actual JSON load");
                    if (entry == catalog.VisibleMetadata(entry.Girl)[0])
                    {
                        var temp = Path.Combine(root, "common-capsule-progress.json.tmp");
                        Directory.CreateDirectory(temp); var files = Files(root);
                        Expect<IOException>(() => selection.Confirm(value => store.SaveCapsuleProgress(catalog, value)));
                        Need(selection.Pending == entry && Signature(progress.Capture()) == before && Files(root) == files,
                            "real IO failure preserves pending, unknown bank fields and both disk files");
                        Directory.Delete(temp);
                    }
                    var calls = 0;
                    var confirmed = selection.Confirm(value =>
                    {
                        calls++;
                        Need(!selection.Cancel() && !selection.SelectKnownEntry(unknown), "commit rejects reentrant selection without touching unknown input");
                        Need(Signature(progress.Capture()) == before, "live partial bank stays unpublished until save success");
                        store.SaveCapsuleProgress(catalog, value);
                        value.unlocked[383] = false; //The callback owns its own snapshot.
                    });
                    var expected = snapshot; expected.new_markers[target] = false;
                    Need(confirmed == entry && calls == 1 && selection.Pending == null, "actual confirmed result is the original token/index exactly once");
                    Need(Signature(progress.Capture()) == Signature(expected) &&
                        Signature(store.LoadCapsuleProgress(catalog).Capture()) == Signature(expected),
                        "only the selected NEW bit becomes known false, all other known/unknown/padding values survive");
                    Expect<InvalidOperationException>(() => progress.VisibleEntries(entry.Girl));
                }
                var empty = new LovePlusCapsuleGalleryProgress(catalog);
                for (var girl = 0; girl < 3; girl++)
                {
                    Need(empty.KnownVisibleEntries(girl, out var complete).Count == 0 && !complete,
                        "all-unknown stays incomplete rather than native-empty");
                    var onlyGirl = empty.Capture();
                    foreach (var entry in catalog.VisibleMetadata(girl)) onlyGirl.unlocked[girl * 128 + entry.Index] = false;
                    var knownEmpty = LovePlusCapsuleGalleryProgress.Restore(catalog, onlyGirl);
                    Need(knownEmpty.KnownVisibleEntries(girl, out complete).Count == 0 && complete && knownEmpty.VisibleEntries(girl).Count == 0,
                        "known own-girl empty directory does not require other-girl or hidden padding bits");
                }
                var full = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
                foreach (var row in catalog.AllEntries) full.ObserveHistoryWrite(row.UnlockHistoryId);
                for (var girl = 0; girl < 3; girl++)
                    Need(full.KnownVisibleEntries(girl, out var complete).SequenceEqual(full.VisibleEntries(girl)) && complete,
                        "complete legacy-compatible view is identical to the original strict view");
                Need(File.ReadAllText(Path.Combine(root, "save01.json")) == "unrelated player sentinel" &&
                    File.ReadAllText(Path.Combine(root, "save01.bak")) == "unrelated backup sentinel", "compatibility never writes player slots");
            }
            finally { Directory.Delete(root, true); }
            Debug.Log("LOVEPLUS_CAPSULE_PARTIAL_PROGRESS_OK: " + checks + " known-entry/unknown-bank/real-save checks");
        }

        private static string Signature(LovePlusCapsuleGalleryProgress.Snapshot value) => JsonConvert.SerializeObject(value);
        private static string Files(string root) => string.Join("\n", Directory.GetFiles(root).OrderBy(p => p)
            .Select(p => Path.GetFileName(p) + ":" + Convert.ToBase64String(File.ReadAllBytes(p))));
        private static void Need(bool value, string reason) { checks++; if (!value) throw new InvalidOperationException(reason); }
        private static void Expect<T>(Action action) where T : Exception
        { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
