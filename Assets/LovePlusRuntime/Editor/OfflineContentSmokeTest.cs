using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using LovePlus.Content;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Content.Editor
{
    public static class OfflineContentSmokeTest
    {
        public static void RunReleaseArchivesFromCommandLine()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-offline-full-import-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                foreach (var group in new[] { "resources" })
                {
                    var last = -1;
                    var releaseDir = Environment.GetEnvironmentVariable("LOVEPLUS_RELEASE_OUTPUT") ?? Path.GetFullPath("Builds/Release/single-pack-v1");
                    var candidate = Path.Combine(releaseDir, "LovePlus-" + group + ".lpk");
                    if (!File.Exists(candidate)) candidate = Path.Combine(releaseDir, "LovePlus-" + group + ".lpcontent");
                    LovePlusOfflineContent.Import(candidate, root,
                        (done, size) =>
                        {
                            var percent = size == 0 ? 100 : (int)(done * 100 / size);
                            if (percent / 10 != last)
                            {
                                last = percent / 10;
                                Debug.Log("LOVEPLUS_FULL_IMPORT_PROGRESS: " + group + " " + percent + "%");
                            }
                        }, requireComplete: true);
                }
                var installed = LovePlusOfflineContent.SelectedRoot(root);
                LovePlusOfflineContent.ValidateRoot(installed);
                Require(File.Exists(Path.Combine(installed, "receipt-all.json")), "complete import receipt");
                Debug.Log("LOVEPLUS_FULL_OFFLINE_IMPORT_OK: single ZIP64, all hashes verified");
            }
            finally { Directory.Delete(root, true); }
        }

        public static void RunFromCommandLine()
        {
            var root = Path.Combine(Path.GetTempPath(), "loveplus-offline-smoke-" + Guid.NewGuid());
            Directory.CreateDirectory(root);
            try
            {
                var persistent = Path.Combine(root, "app");
                Directory.CreateDirectory(persistent);
                var id = new string('a', 64);
                var core = MakePack(root, "core", id);
                var audio = MakePack(root, "audio", id);
                RequireThrows(() => LovePlusOfflineContent.Import(audio, persistent), "audio before core");
                RequireThrows(() => LovePlusOfflineContent.Import(core, persistent, availableBytes: 0), "space check");
                RequireThrows(() => LovePlusOfflineContent.Import(core, persistent, cancelled: () => true), "cancel");
                var initial = LovePlusOfflineContent.SelectedRoot(persistent);
                var installed = LovePlusOfflineContent.Import(core, persistent);
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == initial, "incomplete version not active");
                RequireThrows(() => LovePlusOfflineContent.Import(MakePack(root, "audio", new string('b', 64)), persistent), "mismatched audio");
                LovePlusOfflineContent.Import(audio, persistent);
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == installed, "activate complete version");
                Require(File.ReadAllText(Path.Combine(installed, "audio/test.wav")) == "audio", "audio byte exact");
                RequireThrows(() => LovePlusOfflineContent.Import(core, persistent), "do not overwrite active version");
                File.Delete(Path.Combine(persistent, "loveplus-content-root.txt"));
                File.Delete(Path.Combine(installed, "receipt-audio.json"));
                LovePlusOfflineContent.Import(audio, persistent);
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == installed, "recover committed audio before activation");
                RequireThrows(() => LovePlusOfflineContent.Import(MakePack(root, "core", new string('c', 64), true), persistent), "bad checksum");
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == installed, "failed update preserves selection");
                RequireThrows(() => LovePlusOfflineContent.Import(core, persistent, requireComplete: true), "UI rejects old split packs");
                var complete = MakePack(root, "all", new string('d', 64));
                RequireThrows(() => LovePlusOfflineContent.Import(complete, persistent, availableBytes: 0), "complete pack space check");
                RequireThrows(() => LovePlusOfflineContent.Import(complete, persistent, cancelled: () => true), "complete pack cancellation");
                RequireThrows(() => LovePlusOfflineContent.Import(MakePack(root, "all", new string('e', 64), true), persistent), "complete pack checksum");
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == installed, "failed complete update preserves selection");
                var completeRoot = LovePlusOfflineContent.Import(complete, persistent, requireComplete: true);
                Require(File.Exists(Path.Combine(completeRoot, "receipt-all.json")), "complete receipt");
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == completeRoot, "complete activates automatically");
                Require(File.ReadAllText(Path.Combine(completeRoot, "audio/test.wav")) == "audio", "complete includes audio");
                var otherPlatform = LovePlusContentPlatform.CurrentTarget == "iOS" ? "Android" : "iOS";
                var wrongPlatform = MakePack(root, "all", new string('f', 64), target: otherPlatform);
                long copied = 0;
                RequireThrows(() => LovePlusOfflineContent.Import(wrongPlatform, persistent,
                    (done, size) => copied = done, requireComplete: true), "reject other platform");
                Require(copied == 0, "wrong platform rejected before extraction");
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == completeRoot,
                    "wrong platform preserves active resources");
                Require(!Directory.Exists(Path.Combine(persistent, "LovePlusContent/versions", new string('f', 64))),
                    "wrong platform never committed");
                foreach (var target in new[] { "Android", "iOS" })
                {
                    var index = new LovePlusUnityIndex { schema = "loveplus-unity-index-v1", target = target,
                        bundles = Array.Empty<LovePlusUnityBundle>(), assets = Array.Empty<LovePlusUnityAsset>() };
                    LovePlusContentPlatform.ValidateIndex(index, target);
                    RequireThrows(() => LovePlusContentPlatform.ValidateIndex(index,
                        target == "iOS" ? "Android" : "iOS"), "index target isolation");
                    index.bundles = null;
                    RequireThrows(() => LovePlusContentPlatform.ValidateIndex(index, target), "missing bundle records");
                }
                // Simulate commit without selection, then retry the single file.
                LovePlusOfflineContent.SelectRoot(persistent, installed);
                var recovered = LovePlusOfflineContent.Import(complete, persistent, requireComplete: true);
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == recovered, "complete retry activates");
                Require(Directory.Exists(completeRoot), "retry preserves committed resources");
                foreach (var path in new[] { "../escape", "/escape", "a//b", "a/./b", "C:/escape", "a\\b" })
                    RequireThrows(() => LovePlusOfflineContent.SafeCombine(root, path), "path rejection " + path);
                Require(!Directory.GetDirectories(Path.Combine(persistent, "LovePlusContent/versions"), ".import-*").Any(), "staging cleaned");
                long upgradeCopied = 0;
                var oldPack = MakePack(root, "all", new string('1', 64), version: "1.0.2");
                RequireThrows(() => LovePlusOfflineContent.Import(oldPack, persistent,
                    (done, size) => upgradeCopied = done, requireComplete: true, minimumContentVersion: "1.0.7"),
                    "reject obsolete pack before extraction");
                Require(upgradeCopied == 0 && LovePlusOfflineContent.SelectedRoot(persistent) == recovered,
                    "obsolete update preserves installed content and copies no bytes");
                RequireThrows(() => LovePlusOfflineContent.ValidateInstalledPackVersion(recovered, "1.0.7"),
                    "legacy or unversioned installed receipt opens setup");
                var update = MakePack(root, "all", new string('2', 64), version: "1.0.7");
                var updated = LovePlusOfflineContent.Import(update, persistent, requireComplete: true,
                    minimumContentVersion: "1.0.7");
                LovePlusOfflineContent.ValidateInstalledPackVersion(updated, "1.0.7");
                Require(LovePlusOfflineContent.SelectedRoot(persistent) == updated && Directory.Exists(recovered),
                    "matching version activates while preserving previous content");
                RequireThrows(() => LovePlusOfflineContent.ValidateInstalledPackVersion(updated, "1.0.8"),
                    "future minimum rejects older installed version");
                RequireThrows(() => LovePlusOfflineContent.ValidatePackVersion("1.1.0", "1.0.0"),
                    "newer minor resource contract requires app upgrade");
                RequireThrows(() => LovePlusOfflineContent.ValidatePackVersion("2.0.0", "1.0.0"),
                    "newer major resource contract requires app upgrade");
                LovePlusOfflineContent.ValidatePackVersion("1.0.1", "1.0.0");
                var extraOnly = MakeExtraPack(root, new string('3', 64));
                RequireThrows(() => LovePlusOfflineContent.Import(extraOnly, persistent, requireComplete: true,
                    minimumContentVersion: "1.0.0"), "reject standalone extra.lpk on mobile");
                VerifyStagedPackDiscovery(root);
                VerifyIosInfoPlistPostprocessor(root);
                VerifyIosContainerUuidRotationSelfHeal(root);
                Debug.Log("LOVEPLUS_OFFLINE_IMPORT_OK: upgrade version gate, byte-exact import, rollback and platform checks");
            }
            finally { Directory.Delete(root, true); }
        }

        private static void VerifyIosContainerUuidRotationSelfHeal(string root)
        {
            var oldContainerDocs = Path.Combine(root, "Containers", "OLD-UUID-1111", "Documents");
            var newContainerDocs = Path.Combine(root, "Containers", "NEW-UUID-2222", "Documents");
            Directory.CreateDirectory(oldContainerDocs);

            var packId = new string('9', 64);
            var pack = MakePack(root, "all", packId, version: "1.0.0");
            var importedInOld = LovePlusOfflineContent.Import(pack, oldContainerDocs, requireComplete: true, minimumContentVersion: "1.0.0");
            var selectionFileInOld = Path.Combine(oldContainerDocs, "loveplus-content-root.txt");
            var storedRelative = File.ReadAllText(selectionFileInOld).Trim();
            Require(!Path.IsPathRooted(storedRelative) && storedRelative == "LovePlusContent/versions/" + packId,
                "new imports persist portable relative path instead of volatile container UUID");

            // Simulate iOS migrating Documents/ from OLD-UUID-1111 to NEW-UUID-2222 across IPA overwrite install:
            Directory.CreateDirectory(Path.GetDirectoryName(newContainerDocs));
            Directory.Move(oldContainerDocs, newContainerDocs);
            var expectedInNew = Path.Combine(newContainerDocs, "LovePlusContent", "versions", packId);
            Require(LovePlusOfflineContent.SelectedRoot(newContainerDocs) == expectedInNew,
                "portable relative selection survives iOS container UUID rotation");

            // Also simulate a v1.0.5 player upgrading with a stale absolute OLD-UUID path in loveplus-content-root.txt:
            var selectionFileInNew = Path.Combine(newContainerDocs, "loveplus-content-root.txt");
            File.WriteAllText(selectionFileInNew, importedInOld);
            Require(!Directory.Exists(importedInOld), "old container UUID path no longer exists");
            var healed = LovePlusOfflineContent.SelectedRoot(newContainerDocs);
            Require(healed == expectedInNew, "legacy v1.0.5 absolute iOS container path self-heals to new container UUID");
            LovePlusOfflineContent.SelectRoot(newContainerDocs, healed);
            Require(File.ReadAllText(selectionFileInNew).Trim() == "LovePlusContent/versions/" + packId,
                "self-healed root upgrades loveplus-content-root.txt to relative path");
        }

        private static void VerifyStagedPackDiscovery(string root)
        {
            var docs = Path.Combine(root, "ios-documents");
            var inbox = Path.Combine(docs, "Inbox");
            Directory.CreateDirectory(inbox);
            Require(LovePlusOfflineContent.FindStagedPack(docs, "1.0.0") == null, "empty documents returns null");

            File.WriteAllText(Path.Combine(docs, "extra.lpk"), "not-a-full-pack");
            File.WriteAllText(Path.Combine(docs, ".hidden.lpk"), "hidden");
            File.WriteAllText(Path.Combine(docs, "empty.lpk"), string.Empty);
            Require(LovePlusOfflineContent.FindStagedPack(docs, "1.0.0") == null, "ignores standalone extra/hidden/empty");

            var inboxLegacy = Path.Combine(inbox, "custom-pack.lpcontent");
            File.WriteAllText(inboxLegacy, "legacy-inbox");
            Require(LovePlusOfflineContent.FindStagedPack(docs, "1.0.0") == inboxLegacy, "discovers Inbox .lpcontent");

            var docsExact = Path.Combine(docs, "LovePlus-resources-1.0.0.lpk");
            File.WriteAllText(docsExact, "exact-pack");
            Require(LovePlusOfflineContent.FindStagedPack(docs, "1.0.0") == docsExact,
                "prefers exact versioned pack in Documents over Inbox");
        }

        private static void VerifyIosInfoPlistPostprocessor(string root)
        {
            var plist = Path.Combine(root, "Info.plist");
            File.WriteAllText(plist,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
                "<plist version=\"1.0\"><dict><key>CFBundleDisplayName</key><string>NLPP</string></dict></plist>");
            LovePlus.Demo.Editor.LovePlusIosPhotoLibraryPostprocessor.EnsurePhotoLibraryKeys(plist);
            LovePlus.Demo.Editor.LovePlusIosPhotoLibraryPostprocessor.EnsurePhotoLibraryKeys(plist);
            var xml = File.ReadAllText(plist);
            Require(xml.Contains("<key>UIFileSharingEnabled</key>") && xml.Contains("<true />"), "UIFileSharingEnabled enabled");
            Require(xml.Contains("<key>LSSupportsOpeningDocumentsInPlace</key>"), "LSSupportsOpeningDocumentsInPlace set");
            Require(xml.Contains("dev.yseternal.loveplus.lpk") && xml.Contains("<string>lpcontent</string>"),
                "UTI declares lpk and lpcontent");
        }

        private static string MakePack(string root, string group, string id, bool corrupt = false, string target = LovePlusContentPlatform.CurrentTarget, string version = "fixture")
        {
            var catalog = JsonConvert.SerializeObject(new {
                schema = "loveplus-external-content-v1", runtimeVersion = 1, contentVersion = "fixture",
                packages = new[] { new { id = "test", dependencies = Array.Empty<string>(),
                    files = new[] { new { id = "core", path = "test.txt", size = 4, sha256 = Hash("core") },
                                    new { id = "audio", path = "audio/test.wav", size = 5, sha256 = Hash("audio") } } } }
            });
            var coreFiles = new[] { ("catalog.json", catalog), ("test.txt", "core"),
                ("unity-index.json", JsonConvert.SerializeObject(new LovePlusUnityIndex {
                    schema = "loveplus-unity-index-v1", target = target,
                    bundles = Array.Empty<LovePlusUnityBundle>(), assets = Array.Empty<LovePlusUnityAsset>() })) };
            var audioFiles = new[] { ("audio/test.wav", "audio") };
            var files = group == "all" ? coreFiles.Concat(audioFiles).ToArray() : group == "core" ? coreFiles : audioFiles;
            var manifest = new LovePlusOfflineManifest {
                schema = LovePlusOfflineContent.Schema, runtimeVersion = group == "all" ? 3 : 1, contentId = id, contentVersion = version,
                group = group, requiredGroups = group == "all" ? new[] { "all" } : new[] { "core", "audio" },
                files = files.Select(f => new LovePlusOfflineFile { path = f.Item1, size = Encoding.UTF8.GetByteCount(f.Item2),
                    sha256 = corrupt ? new string('0', 64) : Hash(f.Item2) }).ToArray()
            };
            manifest.totalBytes = manifest.files.Sum(f => f.size);
            var path = Path.Combine(root, group + "-" + id + ".lpk");
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(manifest));
                foreach (var file in files)
                    using (var writer = new StreamWriter(archive.CreateEntry(file.Item1).Open(), new UTF8Encoding(false))) writer.Write(file.Item2);
            }
            return path;
        }

        private static string MakeExtraPack(string root, string id)
        {
            const string payload = "fakepng";
            var manifest = new LovePlusOfflineManifest {
                schema = LovePlusOfflineContent.Schema, runtimeVersion = 3, contentId = id, contentVersion = "1.0.0",
                group = "extra", requiredGroups = new[] { "extra" },
                files = new[] { new LovePlusOfflineFile { path = "HighDefinition/UI/test.png", size = payload.Length, sha256 = Hash(payload) } },
                totalBytes = payload.Length,
            };
            var path = Path.Combine(root, "extra-" + id + ".lpk");
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(manifest));
                using (var writer = new StreamWriter(archive.CreateEntry("HighDefinition/UI/test.png").Open(), new UTF8Encoding(false)))
                    writer.Write(payload);
            }
            return path;
        }

        private static string Hash(string value)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool value, string name) { if (!value) throw new Exception(name); }
        private static void RequireThrows(Action action, string name)
        {
            try { action(); } catch (Exception) { return; }
            throw new Exception("Expected rejection: " + name);
        }
    }
}
