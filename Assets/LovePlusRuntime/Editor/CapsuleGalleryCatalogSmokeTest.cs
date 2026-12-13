using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class CapsuleGalleryCatalogSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine()
        {
            checks = 0;
            var catalogPath = Environment.GetEnvironmentVariable("LOVEPLUS_CAPSULE_CATALOG");
            if (string.IsNullOrWhiteSpace(catalogPath)) throw new InvalidOperationException("Provide the original Capsule catalog candidate to this component test.");
            var json = File.ReadAllText(catalogPath);
            var catalog = LovePlusCapsuleGalleryCatalog.FromJson(json);
            var native = JObject.Parse(File.ReadAllText(Path.Combine(Application.dataPath, "../tools/data/capsule_gallery_native.json")));
            Need(catalog.AllEntries.Count == 123 && catalog.AllEntries.Count(row => row.Hidden) == 51, "complete123 rows and72 maximum visible metadata");
            for (var girl = 0; girl < 3; girl++)
                Need(catalog.VisibleMetadata(girl).Count == 24 && catalog.AllEntries.Count(row => row.Girl == girl) == (girl == 0 ? 39 : 42), "original girl counts");
            foreach (var expected in native["rows"])
            {
                var row = catalog.RequireEntry((string)expected["id"]);
                Need(row.Index == (int)expected["index"] && row.Girl == (int)expected["girl"] && row.Hidden == (bool)expected["hidden"], "exact original sparse index");
                Need(catalog.FindIndex(row.Girl, row.Token) == row.Index && catalog.FindIndex((row.Girl + 1) % 3, row.Token) == -1, "43d250 token maps to original index");
                var progress = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
                Need(Banks(progress.Capture()) == (string)native["constructor_banks"], "actual six16-byte constructor banks");
                Need(progress.ObserveHistoryWrite(row.UnlockHistoryId), "first actual history writer");
                Need(Banks(progress.Capture()) == (string)expected["first_banks"], "native25260c full bank bytes");
                if (!row.Hidden)
                {
                    var selector = new LovePlusCapsuleGallerySelection(catalog, progress);
                    Need(selector.Select(row.Girl, 0) && selector.Pending == row && progress.TryReadNew(row, out var fresh) && fresh, "selection keeps NEW");
                    Need(selector.Cancel() && selector.Pending == null && progress.TryReadNew(row, out fresh) && fresh, "Back keeps NEW");
                    selector.Select(row.Girl, 0);
                    var before = Banks(progress.Capture());
                    Expect<IOException>(() => selector.Confirm(snapshot => { throw new IOException("explicit common storage failure"); }));
                    Need(Banks(progress.Capture()) == before && selector.Pending == row, "failed confirmation keeps exact selection for retry");
                    var saved = false;
                    Need(selector.Confirm(snapshot =>
                    {
                        Need(Banks(snapshot) == (string)expected["confirmed_banks"], "clear staged before save");
                        Need(progress.TryReadNew(row, out var stillNew) && stillNew, "live NEW not published before save");
                        Need(!selector.Cancel() && !selector.Select(row.Girl, 0), "reentrant UI input ignored during synchronous commit");
                        saved = true;
                        snapshot.unlocked[0] = null; //callback owns a separate copy.
                    }) == row && saved, "playback route returns only after confirmation save");
                    Need(Banks(progress.Capture()) == (string)expected["confirmed_banks"] && selector.Pending == null, "native clear is published once");
                    Need(!progress.ObserveHistoryWrite(row.UnlockHistoryId) && Banks(progress.Capture()) == (string)expected["repeated_banks"], "repeat history does not rearm NEW");
                    Expect<InvalidOperationException>(() => selector.Confirm(snapshot => { }));
                }
                else Need(progress.VisibleEntries(row.Girl).Count == 0, "unlocked hidden row remains hidden");
            }
            UnknownsAndMalformed(catalog, json);
            SaveJourney(catalog);
            Debug.Log("LOVEPLUS_CAPSULE_CATALOG_PROGRESS_OK: " + checks + " native directory / confirm / independent save checks");
        }

        private static void UnknownsAndMalformed(LovePlusCapsuleGalleryCatalog catalog, string json)
        {
            var entry = catalog.RequireEntry("capsule:0:0");
            var unknown = new LovePlusCapsuleGalleryProgress(catalog);
            Need(!unknown.TryReadUnlocked(entry, out _) && !unknown.TryReadNew(entry, out _), "missing public fields remain unknown");
            Expect<InvalidOperationException>(() => unknown.ObserveHistoryWrite(entry.UnlockHistoryId));
            Need(!unknown.ObserveHistoryWrite(entry.UnlockHistoryId, isReplay: true), "actual replay suppresses writer before old unknown reads");
            Expect<InvalidOperationException>(() => unknown.VisibleEntries(0));
            var snapshot = unknown.Capture(); snapshot.unlocked[0] = true;
            unknown = LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot);
            Need(!unknown.ObserveHistoryWrite(entry.UnlockHistoryId) && !unknown.TryReadNew(entry, out _), "known unlocked short circuits unknown NEW without inventing first unlock");
            var partialJson = "{\"schema\":\"loveplus-capsule-gallery-progress-v1\"}";
            var partial = LovePlusCapsuleGalleryProgress.Restore(catalog, JsonConvert.DeserializeObject<LovePlusCapsuleGalleryProgress.Snapshot>(partialJson));
            Need(partial.Capture().unlocked.All(value => value == null) && partial.Capture().new_markers.All(value => value == null), "partial JSON does not zero bit banks");
            var constructed = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
            snapshot = constructed.Capture(); snapshot.unlocked[383] = true; snapshot.new_markers[383] = null;
            var restored = LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot);
            snapshot.unlocked[383] = false;
            Need(restored.Capture().unlocked[383] == true && restored.Capture().new_markers[383] == null, "padding bits and deep ownership preserved");
            var secondCatalog = LovePlusCapsuleGalleryCatalog.FromJson(json);
            Expect<ArgumentException>(() => restored.TryReadNew(secondCatalog.RequireEntry(entry.Id), out _));
            var root = JObject.Parse(json);
            foreach (var field in new[] { "nativeMode", "schema", "sourceCodeSha256", "entries" })
            {
                var malformed = (JObject)root.DeepClone(); malformed.Remove(field);
                Expect<FormatException>(() => LovePlusCapsuleGalleryCatalog.FromJson(malformed.ToString()));
            }
            foreach (var field in new[] { "id", "heroine", "index", "title", "token", "hidden", "entrySelector", "objectIndex", "scriptOwner", "unlockHistoryId" })
            {
                var malformed = (JObject)root.DeepClone(); ((JObject)malformed["entries"][0]).Remove(field);
                Expect<JsonException>(() => LovePlusCapsuleGalleryCatalog.FromJson(malformed.ToString()));
            }
            var duplicate = (JObject)root.DeepClone(); duplicate["entries"][1] = duplicate["entries"][0].DeepClone();
            Expect<FormatException>(() => LovePlusCapsuleGalleryCatalog.FromJson(duplicate.ToString()));
            snapshot = constructed.Capture(); snapshot.unlocked = new bool?[383];
            Expect<FormatException>(() => LovePlusCapsuleGalleryProgress.Restore(catalog, snapshot));
        }

        private static void SaveJourney(LovePlusCapsuleGalleryCatalog catalog)
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-capsule-confirm-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var store = new LovePlusJsonSaveStore(root);
                Need(store.LoadCapsuleProgress(catalog) == null && Directory.GetFiles(root).Length == 0, "missing old progress not initialized");
                var progress = LovePlusCapsuleGalleryProgress.CreateNativeConstructed(catalog);
                foreach (var entry in catalog.AllEntries) progress.ObserveHistoryWrite(entry.UnlockHistoryId);
                for (var girl = 0; girl < 3; girl++)
                {
                    var visible = progress.VisibleEntries(girl);
                    Need(visible.Count == 24 && visible[1].Index != 1, "72 unlocked sparse positions are still original indices");
                    for (var position = 0; position < visible.Count; position++)
                    {
                        var selection = new LovePlusCapsuleGallerySelection(catalog, progress);
                        selection.Select(girl, position);
                        var actual = selection.Confirm(snapshot => store.SaveCapsuleProgress(catalog, snapshot));
                        Need(actual == visible[position] && actual.Index == visible[position].Index, "saved exact selected route");
                        var reread = store.LoadCapsuleProgress(catalog);
                        Need(reread.TryReadUnlocked(actual, out var unlocked) && unlocked && reread.TryReadNew(actual, out var fresh) && !fresh, "each of72 selections saves and reloads before play");
                    }
                }
                var path = Path.Combine(root, "common-capsule-progress.json");
                var before = File.ReadAllBytes(path + ".bak"); File.WriteAllText(path, "corrupt");
                Need(store.LoadCapsuleProgress(catalog) != null, "valid backup loaded");
                store.SaveCapsuleProgress(catalog, progress.Capture());
                Need(File.ReadAllBytes(path + ".bak").SequenceEqual(before), "corrupt primary does not overwrite valid backup");
                File.WriteAllText(path, "primary broken"); File.WriteAllText(path + ".bak", "backup broken");
                Expect<FormatException>(() => store.LoadCapsuleProgress(catalog));
                Need(File.ReadAllText(path) == "primary broken" && File.ReadAllText(path + ".bak") == "backup broken", "bad originals retained");
                File.Delete(path); Directory.CreateDirectory(path);
                Expect<IOException>(() => store.SaveCapsuleProgress(catalog, progress.Capture()));
                Need(!File.Exists(path + ".tmp"), "path fault does not leave temporary publication");
            }
            finally { Directory.Delete(root, true); }
        }

        private static string Banks(LovePlusCapsuleGalleryProgress.Snapshot snapshot)
        {
            var bytes = new byte[96];
            for (var girl = 0; girl < 3; girl++)
                for (var bit = 0; bit < 128; bit++)
                {
                    var position = girl * 128 + bit;
                    if (!snapshot.unlocked[position].HasValue || !snapshot.new_markers[position].HasValue) throw new InvalidOperationException("Expected known original bank fixture.");
                    if (snapshot.unlocked[position] == true) bytes[girl * 32 + bit / 8] |= (byte)(1 << (bit & 7));
                    if (snapshot.new_markers[position] == true) bytes[girl * 32 + 16 + bit / 8] |= (byte)(1 << (bit & 7));
                }
            return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();
        }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException("Capsule directory: " + message); }
        private static void Expect<T>(Action action) where T : Exception { checks++; try { action(); } catch (T) { return; } throw new InvalidOperationException("Expected " + typeof(T).Name); }
    }
}
