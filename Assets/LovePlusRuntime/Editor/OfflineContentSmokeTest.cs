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
                VerifyPatchImportMergeOverrideAndRollback(root);
                VerifyRawZipOverlayPartialRomIndexAndFullReimport(root);
                Debug.Log("LOVEPLUS_OFFLINE_IMPORT_OK: upgrade version gate, byte-exact import, patch/zip merge/rollback, full reimport cleanup and platform checks");
            }
            finally { Directory.Delete(root, true); }
        }

        private static void VerifyRawZipOverlayPartialRomIndexAndFullReimport(string root)
        {
            var zipPersistent = Path.Combine(root, "zip-overlay-app");
            Directory.CreateDirectory(zipPersistent);

            // Build a v1.0.0 base full pack with audio-000.lpar (untouched) and two ui shards (ui-000.lpar + ui-001.lpar)
            var audioShard = Encoding.ASCII.GetBytes("LPAR0001{\"bgm\":1}");
            var oldUiShard0 = Encoding.ASCII.GetBytes("LPAR0001{\"ui\":\"jp0\"}");
            var oldUiShard1 = Encoding.ASCII.GetBytes("LPAR0001{\"ui\":\"jp1\"}");
            const string baseScene = "BASE_JP_SCENES";
            var baseRomIndex = JsonConvert.SerializeObject(new
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[]
                {
                    new { path = "rom/packs/audio-000.lpar", size = audioShard.Length, sha256 = HashBytes(audioShard) },
                    new { path = "rom/packs/ui-000.lpar", size = oldUiShard0.Length, sha256 = HashBytes(oldUiShard0) },
                    new { path = "rom/packs/ui-001.lpar", size = oldUiShard1.Length, sha256 = HashBytes(oldUiShard1) },
                },
                entries = new[]
                {
                    new { resource = "LovePlusDemo/Audio/Bgm", pack = "rom/packs/audio-000.lpar", offset = 8, length = audioShard.Length - 8, kind = "text", format = "json" },
                    new { resource = "LovePlusDemo/UI/Text0", pack = "rom/packs/ui-000.lpar", offset = 8, length = oldUiShard0.Length - 8, kind = "text", format = "json" },
                    new { resource = "LovePlusDemo/UI/Text1", pack = "rom/packs/ui-001.lpar", offset = 8, length = oldUiShard1.Length - 8, kind = "text", format = "json" },
                },
            });
            var baseCatalog = JsonConvert.SerializeObject(new
            {
                schema = "loveplus-external-content-v1",
                runtimeVersion = 1,
                contentVersion = "1.0.0",
                packages = new[]
                {
                    new
                    {
                        id = "core",
                        dependencies = Array.Empty<string>(),
                        files = new[]
                        {
                            new { id = "scene-data-pack", path = "scene-data/scenes.pack", size = baseScene.Length, sha256 = Hash(baseScene) }
                        },
                    }
                },
            });
            var baseFiles = new (string Path, byte[] Bytes)[]
            {
                ("rom/catalog.json", Encoding.UTF8.GetBytes(baseCatalog)),
                ("rom/rom-index.json", Encoding.UTF8.GetBytes(baseRomIndex)),
                ("rom/packs/audio-000.lpar", audioShard),
                ("rom/packs/ui-000.lpar", oldUiShard0),
                ("rom/packs/ui-001.lpar", oldUiShard1),
                ("rom/scene-data/scenes.pack", Encoding.UTF8.GetBytes(baseScene)),
            };
            var basePackPath = Path.Combine(root, "base-100-for-zip.lpk");
            var baseId = new string('a', 63) + "1";
            WriteFullManifestLpk(basePackPath, baseId, "1.0.0", baseFiles);

            var activeRoot100 = LovePlusOfflineContent.Import(
                basePackPath,
                zipPersistent,
                requireComplete: true,
                minimumContentVersion: "1.0.0",
                maximumContentVersion: "1.1.0");
            Require(File.Exists(Path.Combine(activeRoot100, "rom/packs/ui-001.lpar")), "initial ui-001.lpar exists");

            // 1) Friendly rejections for mistaken ZIP types and cross-mode inspection
            var saveZip = Path.Combine(root, "mistaken-save.zip");
            using (var z = ZipFile.Open(saveZip, ZipArchiveMode.Create))
            {
                WriteZipBytes(z, "backup-manifest.json", Encoding.UTF8.GetBytes("{}"));
                WriteZipBytes(z, "save01.json", Encoding.UTF8.GetBytes("{}"));
            }
            RequireThrows(() => LovePlusOfflineContent.InspectPatchArchive(saveZip, zipPersistent),
                "InspectPatchArchive rejects save backup ZIP");

            var raw3dsZip = Path.Combine(root, "mistaken-layeredfs.zip");
            using (var z = ZipFile.Open(raw3dsZip, ZipArchiveMode.Create))
            {
                WriteZipBytes(z, "luma/titles/00040000000F4E00/romfs/script/p000.dbin2", Encoding.UTF8.GetBytes("DBIN2"));
            }
            RequireThrows(() => LovePlusOfflineContent.InspectPatchArchive(raw3dsZip, zipPersistent),
                "InspectPatchArchive rejects raw 3DS LayeredFS patch ZIP");

            // 2) Standard manifest-less Chinese overlay .zip with wrapper folder, OS junk, and rom-index.patch.json
            var newUiShard0 = Encoding.ASCII.GetBytes("LPAR0001{\"ui\":\"cn_222_merged\"}");
            var patchIndexJson = JsonConvert.SerializeObject(new
            {
                schema = "loveplus-rom-index-patch-v1",
                replacedGroups = new[] { "ui" },
                replacedPacks = new[] { "rom/packs/ui-000.lpar" },
                packs = new[]
                {
                    new { path = "rom/packs/ui-000.lpar", size = newUiShard0.Length, sha256 = HashBytes(newUiShard0) }
                },
                entries = new[]
                {
                    new { resource = "LovePlusDemo/UI/Text0", pack = "rom/packs/ui-000.lpar", offset = 8, length = newUiShard0.Length - 8, kind = "text", format = "json" }
                },
            });
            var overlayZip = Path.Combine(root, "LovePlus-chinese-2.2.2.zip");
            using (var z = ZipFile.Open(overlayZip, ZipArchiveMode.Create))
            {
                using (var junk1 = new StreamWriter(z.CreateEntry("__MACOSX/._LovePlus").Open(), new UTF8Encoding(false))) junk1.Write("junk");
                using (var junk2 = new StreamWriter(z.CreateEntry("my_overlay/.DS_Store").Open(), new UTF8Encoding(false))) junk2.Write("junk");
                WriteZipBytes(z, "my_overlay/rom/scene-data/scenes.pack", Encoding.UTF8.GetBytes("CN_222_SCENES"));
                WriteZipBytes(z, "my_overlay/rom/images/patch-overlay/00001.png", Encoding.UTF8.GetBytes("PNG_CN_OVERLAY"));
                WriteZipBytes(z, "my_overlay/rom/packs/ui-000.lpar", newUiShard0);
                WriteZipBytes(z, "my_overlay/rom/rom-index.patch.json", Encoding.UTF8.GetBytes(patchIndexJson));
                WriteZipBytes(z, "my_overlay/extra/UI/cn_badge.png", Encoding.UTF8.GetBytes("PNG_CN_BADGE"));
            }

            RequireThrows(() => LovePlusOfflineContent.InspectFullPackArchive(overlayZip, "1.0.0", "1.1.0"),
                "InspectFullPackArchive rejects manifest-less overlay .zip");

            var zipInspected = LovePlusOfflineContent.InspectPatchArchive(overlayZip, zipPersistent);
            Require(zipInspected.Group == "zip" &&
                    zipInspected.PatchKind == "chinese-overlay-zip" &&
                    zipInspected.TotalFiles == 4 &&
                    zipInspected.RomFiles == 3 &&
                    zipInspected.ExtraFiles == 1 &&
                    zipInspected.OverwrittenFiles == 2 &&
                    zipInspected.AddedFiles == 2,
                "InspectPatchArchive parses standard manifest-less Chinese overlay .zip accurately");

            var sbinirDir = Path.Combine(Application.temporaryCachePath, "loveplus-sbinir-v1");
            Directory.CreateDirectory(sbinirDir);
            var dummySbinir = Path.Combine(sbinirDir, "stale-script.sbinir");
            File.WriteAllText(dummySbinir, "STALE_IR");

            var zipRes = LovePlusOfflineContent.ApplyPatch(overlayZip, zipPersistent);
            Require(zipRes.EffectiveVersion == "1.0.0" && zipRes.AddedFiles == 2 && zipRes.OverwrittenFiles == 2,
                "ApplyPatch keeps version 1.0.0 while applying manifest-less .zip");
            Require(!File.Exists(dummySbinir), "ApplyPatch purges derived .sbinir binary script cache");
            LovePlusOfflineContent.ValidateRoot(activeRoot100);
            Require(File.ReadAllText(Path.Combine(activeRoot100, "rom/scene-data/scenes.pack")) == "CN_222_SCENES",
                "ZIP overlay updated scenes.pack");
            Require(File.ReadAllBytes(Path.Combine(activeRoot100, "rom/packs/audio-000.lpar")).SequenceEqual(audioShard),
                "ZIP partial rom-index merge preserved untouched audio-000.lpar");
            Require(File.ReadAllBytes(Path.Combine(activeRoot100, "rom/packs/ui-000.lpar")).SequenceEqual(newUiShard0),
                "ZIP partial rom-index merge updated ui-000.lpar");
            Require(!File.Exists(Path.Combine(activeRoot100, "rom/packs/ui-001.lpar")),
                "ZIP partial rom-index merge evicted obsolete ui-001.lpar");
            Require(!File.Exists(Path.Combine(activeRoot100, "rom/rom-index.patch.json")),
                "rom-index.patch.json consumed into rom-index.json and not left loose");
            Require(File.ReadAllText(Path.Combine(activeRoot100, "extra/HighDefinition/UI/cn_badge.png")) == "PNG_CN_BADGE",
                "ZIP loose extra/UI/* normalized to extra/HighDefinition/UI/*");

            var statusZip = LovePlusOfflineContent.GetInstalledResourceStatus(zipPersistent);
            Require(statusZip.AppliedPatchCount == 1 && statusZip.LastAppliedPatchName == "LovePlus-chinese-2.2.2.zip",
                "GetInstalledResourceStatus records LastAppliedPatchName");

            // 3) Rollback of evicted obsolete .lpar shard when post-commit validation fails
            var savedRomIdx = File.ReadAllText(Path.Combine(activeRoot100, "rom/rom-index.json"));
            var badEvictPatchIdx = JsonConvert.SerializeObject(new
            {
                schema = "loveplus-rom-index-patch-v1",
                replacedGroups = new[] { "audio" },
                replacedPacks = Array.Empty<string>(),
                packs = Array.Empty<object>(),
                entries = Array.Empty<object>(),
            });
            var badOverlayZip = Path.Combine(root, "broken-evict.zip");
            using (var z = ZipFile.Open(badOverlayZip, ZipArchiveMode.Create))
            {
                WriteZipBytes(z, "rom/rom-index.patch.json", Encoding.UTF8.GetBytes(badEvictPatchIdx));
                WriteZipBytes(z, "rom/raw-archive/index.json", Encoding.UTF8.GetBytes("{\"schema\":\"corrupt\"}"));
            }
            RequireThrows(() => LovePlusOfflineContent.ApplyPatch(badOverlayZip, zipPersistent),
                "ApplyPatch rolls back on corrupt raw-archive index inside .zip");
            Require(File.Exists(Path.Combine(activeRoot100, "rom/packs/audio-000.lpar")) &&
                    File.ReadAllBytes(Path.Combine(activeRoot100, "rom/packs/audio-000.lpar")).SequenceEqual(audioShard) &&
                    File.ReadAllText(Path.Combine(activeRoot100, "rom/rom-index.json")) == savedRomIdx,
                "rollback restores evicted obsolete .lpar shard and original rom-index.json");

            // 4) Staged patch discovery detects standard .zip while ignoring save-backup .zip
            var zipStageDir = Path.Combine(root, "zip-stage-docs");
            Directory.CreateDirectory(zipStageDir);
            File.WriteAllText(Path.Combine(zipStageDir, "loveplus-save-backup-2026.zip"), "save");
            Require(LovePlusOfflineContent.FindStagedPatchPack(zipStageDir) == null,
                "FindStagedPatchPack ignores save backup .zip");
            var stagedCnZip = Path.Combine(zipStageDir, "LovePlus-chinese-overlay.zip");
            File.WriteAllText(stagedCnZip, "cn-zip");
            Require(LovePlusOfflineContent.FindStagedPatchPack(zipStageDir) == stagedCnZip,
                "FindStagedPatchPack discovers LovePlus-chinese-*.zip");

            // 5) In-app full .lpk re-import with automatic inactive version directory cleanup
            var fullPack101 = MakeRomBasePack(root, new string('b', 63) + "2", "1.0.1");
            var fullSummary = LovePlusOfflineContent.InspectFullPackArchive(fullPack101, "1.0.0", "1.1.0");
            Require(fullSummary.ContentVersion == "1.0.1" && fullSummary.FileCount == 5,
                "InspectFullPackArchive validates full v1.0.1 .lpk");

            var activeRoot101 = LovePlusOfflineContent.Import(
                fullPack101,
                zipPersistent,
                requireComplete: true,
                minimumContentVersion: "1.0.0",
                maximumContentVersion: "1.1.0",
                allowReinstallActive: true,
                cleanupPreviousVersions: true);
            Require(LovePlusOfflineContent.SelectedRoot(zipPersistent) == activeRoot101,
                "in-app full .lpk re-import activates new v1.0.1 root");
            LovePlusOfflineContent.ValidateRoot(activeRoot101);
            Require(!Directory.Exists(activeRoot100),
                "cleanupPreviousVersions removes old v1.0.0 version directory to save mobile storage");
            var remainingVersionDirs = Directory.GetDirectories(Path.Combine(zipPersistent, "LovePlusContent", "versions"));
            Require(remainingVersionDirs.Length == 1 && Path.GetFullPath(remainingVersionDirs[0]) == Path.GetFullPath(activeRoot101),
                "only the newly activated full version directory remains on disk");
        }

        private static void WriteZipBytes(ZipArchive zip, string entryPath, byte[] payload)
        {
            using var s = zip.CreateEntry(entryPath).Open();
            s.Write(payload, 0, payload.Length);
        }

        private static void WriteFullManifestLpk(string archivePath, string id, string version, (string Path, byte[] Bytes)[] files)
        {
            var manifest = new LovePlusOfflineManifest
            {
                schema = LovePlusOfflineContent.Schema,
                runtimeVersion = 3,
                contentId = id,
                contentVersion = version,
                group = "all",
                requiredGroups = new[] { "all" },
                files = files.Select(f => new LovePlusOfflineFile
                {
                    path = f.Path,
                    size = f.Bytes.Length,
                    sha256 = HashBytes(f.Bytes),
                }).ToArray(),
            };
            manifest.totalBytes = manifest.files.Sum(f => f.size);
            using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create);
            using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                writer.Write(JsonConvert.SerializeObject(manifest));
            foreach (var f in files)
                WriteZipBytes(archive, f.Path, f.Bytes);
        }

        private static void VerifyPatchImportMergeOverrideAndRollback(string root)
        {
            LovePlusOfflineContent.ValidatePackVersion("1.0.0", "1.0.0", "1.1.0");
            LovePlusOfflineContent.ValidatePackVersion("1.1.0", "1.0.0", "1.1.0");
            RequireThrows(() => LovePlusOfflineContent.ValidatePackVersion("1.2.0", "1.0.0", "1.1.0"),
                "reject resource pack newer than maximumVersion");
            RequireThrows(() => LovePlusOfflineContent.ValidatePackVersion("0.9.0", "1.0.0", "1.1.0"),
                "reject resource pack older than minimumVersion");

            var patchPersistent = Path.Combine(root, "patch-app");
            Directory.CreateDirectory(patchPersistent);

            var basePack = MakeRomBasePack(root, new string('7', 64), "1.0.0");
            var installedRoot = LovePlusOfflineContent.Import(
                basePack,
                patchPersistent,
                requireComplete: true,
                minimumContentVersion: "1.0.0",
                maximumContentVersion: "1.1.0");

            var statusBefore = LovePlusOfflineContent.GetInstalledResourceStatus(patchPersistent);
            Require(statusBefore.ContentVersion == "1.0.0" && !statusBefore.HasRawRomArchive && statusBefore.AppliedPatchCount == 0,
                "initial v1.0.0 status before patch");

            var dictOriginal = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("DICT_ALL2_U_PAYLOAD_", 16)));
            var bclytOriginal = Encoding.UTF8.GetBytes("CLYT_MAIN_LAYOUT");
            var rawShardBytes = BuildRawTailShard(dictOriginal, bclytOriginal, out var rawIndexJson);

            var upgradePatch = MakePatchArchive(
                root,
                "LovePlus-patch-1.0.0-to-1.1.0.lpk",
                new string('8', 64),
                baseVersion: "1.0.0",
                targetVersion: "1.1.0",
                patchKind: "rom-upgrade",
                entries: new[]
                {
                    ("rom/raw-archive/index.json", Encoding.UTF8.GetBytes(rawIndexJson)),
                    ("rom/raw-archive/raw-tail-000.lpar", rawShardBytes),
                    ("rom/ui/minigames/Package_00132/EnemyStage1.l2rg", Encoding.UTF8.GetBytes("L2RG_STAGE1")),
                    ("rom/ui/common/config.json", Encoding.UTF8.GetBytes("{\"ver\":2,\"patched\":true}")),
                    ("extra/HighDefinition/UI/custom_badge.png", Encoding.UTF8.GetBytes("PNG_BADGE")),
                });

            RequireThrows(() => LovePlusOfflineContent.Import(
                upgradePatch,
                patchPersistent,
                requireComplete: true,
                minimumContentVersion: "1.0.0",
                maximumContentVersion: "1.1.0"),
                "initial full-pack setup rejects delta patch archive");

            var inspection = LovePlusOfflineContent.InspectPatchArchive(upgradePatch, patchPersistent);
            Require(inspection.Group == "patch" &&
                    inspection.TargetVersion == "1.1.0" &&
                    inspection.CurrentInstalledVersion == "1.0.0" &&
                    inspection.TotalFiles == 5 &&
                    inspection.AddedFiles == 4 &&
                    inspection.OverwrittenFiles == 1 &&
                    inspection.RomFiles == 4 &&
                    inspection.ExtraFiles == 1,
                "InspectPatchArchive reports exact add/overwrite and rom/extra counts");

            var applyRes = LovePlusOfflineContent.ApplyPatch(upgradePatch, patchPersistent);
            Require(applyRes.PreviousVersion == "1.0.0" &&
                    applyRes.EffectiveVersion == "1.1.0" &&
                    applyRes.AddedFiles == 4 &&
                    applyRes.OverwrittenFiles == 1,
                "ApplyPatch upgrades effective version to 1.1.0");
            LovePlusOfflineContent.ValidateRoot(installedRoot);
            Require(File.ReadAllText(Path.Combine(installedRoot, "rom/ui/common/config.json")) == "{\"ver\":2,\"patched\":true}",
                "overwritten rom file updated");
            Require(File.ReadAllText(Path.Combine(installedRoot, "rom/scene-data/scenes.pack")) == "OLD_SCENE_DATA",
                "untouched rom file preserved");
            Require(File.ReadAllText(Path.Combine(installedRoot, "extra/HighDefinition/UI/custom_badge.png")) == "PNG_BADGE",
                "extra override file added");

            var statusAfter = LovePlusOfflineContent.GetInstalledResourceStatus(patchPersistent);
            Require(statusAfter.ContentVersion == "1.1.0" && statusAfter.HasRawRomArchive && statusAfter.AppliedPatchCount == 1,
                "status reflects v1.1.0 raw archive and patch history");

            var previousMount = LovePlusResources.MountedRoot;
            LovePlusResources.UnmountForReload();
            try
            {
                var mountEnum = LovePlusResources.Mount(installedRoot);
                while (mountEnum.MoveNext()) { }
                Require(LovePlusResources.HasRawRomArchive, "Mounted LovePlusResources detects raw-archive");
                Require(LovePlusResources.HasRawRomAsset("romfs/dictionary/all2_u.bin"), "HasRawRomAsset finds deflate entry");
                Require(LovePlusResources.TryReadRawRomBytes("romfs/dictionary/all2_u.bin", out var readDict) &&
                        readDict.SequenceEqual(dictOriginal),
                    "LovePlusResources decompresses deflate raw-archive entry byte-exact");
                Require(LovePlusResources.TryReadRawRomBytes("darc/Package_00000/Menu.arc/blyt/main.bclyt", out var readBclyt) &&
                        readBclyt.SequenceEqual(bclytOriginal),
                    "LovePlusResources reads uncompressed raw-archive entry byte-exact");
                Require(LovePlusResources.ListRawRomKeys("darc/").Count == 1, "ListRawRomKeys filters by prefix");
            }
            finally
            {
                LovePlusResources.UnmountForReload();
                if (!string.IsNullOrEmpty(previousMount) && Directory.Exists(previousMount))
                {
                    var remount = LovePlusResources.Mount(previousMount);
                    while (remount.MoveNext()) { }
                }
            }

            // Direct mobile extra.lpk application via ApplyPatch must add HD images without downgrading v1.1.0
            var extraPack = MakeExtraPack(root, new string('4', 64));
            var extraApply = LovePlusOfflineContent.ApplyPatch(extraPack, patchPersistent);
            Require(extraApply.EffectiveVersion == "1.1.0" &&
                    File.ReadAllText(Path.Combine(installedRoot, "extra/HighDefinition/UI/test.png")) == "fakepng",
                "ApplyPatch installs standalone extra.lpk without downgrading v1.1.0");

            // Snapshot state before testing rollback on checksum error and post-move index corruption
            var snapshotConfig = File.ReadAllText(Path.Combine(installedRoot, "rom/ui/common/config.json"));
            var snapshotRawIdx = File.ReadAllText(Path.Combine(installedRoot, "rom/raw-archive/index.json"));
            var snapshotCatalog = File.ReadAllText(Path.Combine(installedRoot, "rom/catalog.json"));
            var snapshotReceipt = File.ReadAllText(Path.Combine(installedRoot, "receipt-all.json"));

            var badHashPatch = MakePatchArchive(
                root,
                "bad-hash-patch.lpk",
                new string('5', 64),
                baseVersion: "1.1.0",
                targetVersion: "1.1.0",
                patchKind: "custom-override",
                entries: new[] { ("rom/ui/common/config.json", Encoding.UTF8.GetBytes("{\"corrupt\":true}")) },
                corruptHash: true);
            RequireThrows(() => LovePlusOfflineContent.ApplyPatch(badHashPatch, patchPersistent),
                "ApplyPatch rejects bad SHA-256 checksum");

            var badTailIndexPatch = MakePatchArchive(
                root,
                "bad-tail-index.lpk",
                new string('6', 64),
                baseVersion: "1.1.0",
                targetVersion: "1.1.0",
                patchKind: "custom-override",
                entries: new[]
                {
                    ("rom/ui/common/config.json", Encoding.UTF8.GetBytes("{\"should_rollback\":true}")),
                    ("rom/raw-archive/index.json", Encoding.UTF8.GetBytes("{\"schema\":\"invalid-schema\"}")),
                    ("rom/ui/minigames/Package_00132/ShouldNotRemain.l2rg", Encoding.UTF8.GetBytes("TEMP")),
                });
            RequireThrows(() => LovePlusOfflineContent.ApplyPatch(badTailIndexPatch, patchPersistent),
                "ApplyPatch rolls back when post-commit raw-archive verification fails");

            Require(File.ReadAllText(Path.Combine(installedRoot, "rom/ui/common/config.json")) == snapshotConfig &&
                    File.ReadAllText(Path.Combine(installedRoot, "rom/raw-archive/index.json")) == snapshotRawIdx &&
                    File.ReadAllText(Path.Combine(installedRoot, "rom/catalog.json")) == snapshotCatalog &&
                    File.ReadAllText(Path.Combine(installedRoot, "receipt-all.json")) == snapshotReceipt &&
                    !File.Exists(Path.Combine(installedRoot, "rom/ui/minigames/Package_00132/ShouldNotRemain.l2rg")),
                "failed patch rolls back overwritten files, metadata, and newly added files byte-for-byte");
            Require(!Directory.GetDirectories(installedRoot, ".patch-*").Any(),
                "patch staging and backup directories cleaned up after rollback");

            // Staged patch discovery prioritizes LovePlus-patch-*.lpk over extra.lpk and ignores full packs
            var stageDocs = Path.Combine(root, "patch-stage-docs");
            Directory.CreateDirectory(Path.Combine(stageDocs, "Inbox"));
            File.WriteAllText(Path.Combine(stageDocs, "LovePlus-resources-1.1.0.lpk"), "full-pack-ignored");
            Require(LovePlusOfflineContent.FindStagedPatchPack(stageDocs) == null, "FindStagedPatchPack ignores full pack");
            var stagedExtra = Path.Combine(stageDocs, "extra.lpk");
            File.WriteAllText(stagedExtra, "extra-pack");
            Require(LovePlusOfflineContent.FindStagedPatchPack(stageDocs) == stagedExtra, "FindStagedPatchPack finds extra.lpk");
            var stagedDelta = Path.Combine(stageDocs, "LovePlus-patch-1.0.0-to-1.1.0.lpk");
            File.WriteAllText(stagedDelta, "delta-pack");
            Require(LovePlusOfflineContent.FindStagedPatchPack(stageDocs) == stagedDelta,
                "FindStagedPatchPack prefers LovePlus-patch-*.lpk over extra.lpk");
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
            LovePlus.Scenario.Editor.LovePlusDemoEditorBridge.Invoke(
                "LovePlus.Demo.Editor.LovePlusIosPhotoLibraryPostprocessor", "EnsurePhotoLibraryKeys", plist);
            LovePlus.Scenario.Editor.LovePlusDemoEditorBridge.Invoke(
                "LovePlus.Demo.Editor.LovePlusIosPhotoLibraryPostprocessor", "EnsurePhotoLibraryKeys", plist);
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

        private static byte[] BuildRawTailShard(byte[] dictRaw, byte[] bclytRaw, out string indexJson)
        {
            byte[] deflatedDict;
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                    ds.Write(dictRaw, 0, dictRaw.Length);
                deflatedDict = ms.ToArray();
            }

            var magic = Encoding.ASCII.GetBytes("LPAR0001");
            using var shard = new MemoryStream();
            shard.Write(magic, 0, magic.Length);
            var off1 = shard.Position;
            shard.Write(deflatedDict, 0, deflatedDict.Length);
            var off2 = shard.Position;
            shard.Write(bclytRaw, 0, bclytRaw.Length);
            var shardBytes = shard.ToArray();

            var indexObj = new LovePlusRomRawTailIndex
            {
                schema = LovePlusRomRawTailIndex.Schema,
                entryCount = 2,
                rawBytes = dictRaw.Length + bclytRaw.Length,
                storedBytes = deflatedDict.Length + bclytRaw.Length,
                packs = new[]
                {
                    new LovePlusRomRawTailPack
                    {
                        path = "rom/raw-archive/raw-tail-000.lpar",
                        size = shardBytes.Length,
                        entryCount = 2,
                        sha256 = HashBytes(shardBytes),
                    }
                },
                entries = new[]
                {
                    new LovePlusRomRawTailEntry
                    {
                        key = "romfs/dictionary/all2_u.bin",
                        pack = "rom/raw-archive/raw-tail-000.lpar",
                        offset = off1,
                        length = deflatedDict.Length,
                        uncompressedLength = dictRaw.Length,
                        compression = "deflate",
                        sha256 = HashBytes(dictRaw),
                    },
                    new LovePlusRomRawTailEntry
                    {
                        key = "darc/Package_00000/Menu.arc/blyt/main.bclyt",
                        pack = "rom/raw-archive/raw-tail-000.lpar",
                        offset = off2,
                        length = bclytRaw.Length,
                        uncompressedLength = bclytRaw.Length,
                        compression = "none",
                        sha256 = HashBytes(bclytRaw),
                    },
                },
            };
            indexJson = JsonConvert.SerializeObject(indexObj);
            return shardBytes;
        }

        private static string MakeRomBasePack(string root, string id, string version)
        {
            const string sceneData = "OLD_SCENE_DATA";
            const string uiConfig = "{\"ver\":1}";
            var lparBytes = Encoding.ASCII.GetBytes("LPAR0001{\"ok\":true}");
            var romIndex = JsonConvert.SerializeObject(new
            {
                schema = LovePlusRomIndex.Schema,
                packs = new[]
                {
                    new { path = "rom/packs/runtime-000.lpar", size = lparBytes.Length, sha256 = HashBytes(lparBytes) }
                },
                entries = new[]
                {
                    new
                    {
                        resource = "LovePlusDemo/Runtime/Test",
                        pack = "rom/packs/runtime-000.lpar",
                        offset = 8,
                        length = lparBytes.Length - 8,
                        kind = "text",
                        format = "json",
                    }
                },
            });
            var catalog = JsonConvert.SerializeObject(new
            {
                schema = "loveplus-external-content-v1",
                runtimeVersion = 1,
                contentVersion = version,
                packages = new[]
                {
                    new
                    {
                        id = "core",
                        dependencies = Array.Empty<string>(),
                        files = new[]
                        {
                            new { id = "scene-data-pack", path = "scene-data/scenes.pack", size = sceneData.Length, sha256 = Hash(sceneData) },
                            new { id = "ui-config", path = "ui/common/config.json", size = uiConfig.Length, sha256 = Hash(uiConfig) },
                        },
                    }
                },
            });
            var files = new (string Path, byte[] Bytes)[]
            {
                ("rom/catalog.json", Encoding.UTF8.GetBytes(catalog)),
                ("rom/rom-index.json", Encoding.UTF8.GetBytes(romIndex)),
                ("rom/packs/runtime-000.lpar", lparBytes),
                ("rom/scene-data/scenes.pack", Encoding.UTF8.GetBytes(sceneData)),
                ("rom/ui/common/config.json", Encoding.UTF8.GetBytes(uiConfig)),
            };
            var manifest = new LovePlusOfflineManifest
            {
                schema = LovePlusOfflineContent.Schema,
                runtimeVersion = 3,
                contentId = id,
                contentVersion = version,
                group = "all",
                requiredGroups = new[] { "all" },
                files = files.Select(f => new LovePlusOfflineFile
                {
                    path = f.Path,
                    size = f.Bytes.Length,
                    sha256 = HashBytes(f.Bytes),
                }).ToArray(),
            };
            manifest.totalBytes = manifest.files.Sum(f => f.size);
            var archivePath = Path.Combine(root, "rom-base-" + id + ".lpk");
            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(manifest));
                foreach (var f in files)
                {
                    using var stream = archive.CreateEntry(f.Path).Open();
                    stream.Write(f.Bytes, 0, f.Bytes.Length);
                }
            }
            return archivePath;
        }

        private static string MakePatchArchive(
            string root,
            string fileName,
            string id,
            string baseVersion,
            string targetVersion,
            string patchKind,
            (string Path, byte[] Bytes)[] entries,
            bool corruptHash = false)
        {
            var manifest = new LovePlusOfflineManifest
            {
                schema = LovePlusOfflineContent.Schema,
                runtimeVersion = 3,
                contentId = id,
                contentVersion = targetVersion,
                baseContentVersion = baseVersion,
                targetContentVersion = targetVersion,
                patchKind = patchKind,
                group = "patch",
                requiredGroups = new[] { "patch" },
                files = entries.Select(e => new LovePlusOfflineFile
                {
                    path = e.Path,
                    size = e.Bytes.Length,
                    sha256 = corruptHash ? new string('0', 64) : HashBytes(e.Bytes),
                }).ToArray(),
            };
            manifest.totalBytes = manifest.files.Sum(f => f.size);
            var archivePath = Path.Combine(root, fileName);
            if (File.Exists(archivePath)) File.Delete(archivePath);
            using (var archive = ZipFile.Open(archivePath, ZipArchiveMode.Create))
            {
                using (var writer = new StreamWriter(archive.CreateEntry("manifest.json").Open(), new UTF8Encoding(false)))
                    writer.Write(JsonConvert.SerializeObject(manifest));
                foreach (var e in entries)
                {
                    using var stream = archive.CreateEntry(e.Path).Open();
                    stream.Write(e.Bytes, 0, e.Bytes.Length);
                }
            }
            return archivePath;
        }

        private static string Hash(string value) => HashBytes(Encoding.UTF8.GetBytes(value));
        private static string HashBytes(byte[] bytes)
        {
            using var hash = SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
        private static void Require(bool value, string name) { if (!value) throw new Exception(name); }
        private static void RequireThrows(Action action, string name)
        {
            try { action(); } catch (Exception) { return; }
            throw new Exception("Expected rejection: " + name);
        }
    }
}
