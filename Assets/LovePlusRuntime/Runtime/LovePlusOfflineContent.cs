using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;

namespace LovePlus.Content
{
    public sealed class LovePlusOfflineFile
    {
        public string path;
        public long size;
        public string sha256;
    }

    public sealed class LovePlusOfflineManifest
    {
        public string schema;
        public int runtimeVersion;
        public string contentId;
        public string contentVersion;
        public string group;
        public string[] requiredGroups;
        public string patchKind;
        public string baseContentVersion;
        public string targetContentVersion;
        public long totalBytes;
        public LovePlusOfflineFile[] files;
    }

    public sealed class LovePlusResourceContractDocument
    {
        public string schema;
        public string resourceVersion;
        public string minimumResourceVersion;
        public string packExtension;
        public string fullPackNameTemplate;
        public string extraPackDefaultName;
        public string patchPackNameTemplate;
    }

    /// <summary>Transport archives are imported once. Game readers retain indexed random access.</summary>
    public static class LovePlusOfflineContent
    {
        public const string Schema = "loveplus-offline-pack-v1";
        public const string DefaultRequiredResourceVersion = "1.1.0";
        public const string DefaultMinimumResourceVersion = "1.0.0";
        public const string ContractResourcePath = "LovePlusDemo/Runtime/resource_contract";
        private const long ManifestLimit = 16 * 1024 * 1024;
        private static string cachedContractVersion;
        private static string cachedMinimumContractVersion;

        private static LovePlusResourceContractDocument TryLoadContractDocument()
        {
            try
            {
                var asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>(ContractResourcePath);
                var json = asset != null ? asset.text : null;
                if (string.IsNullOrEmpty(json))
                {
                    var fallbackFile = Path.Combine("unity-assets", "bootstrap", "LovePlusDemo", "Runtime", "resource_contract.json");
                    if (File.Exists(fallbackFile)) json = File.ReadAllText(fallbackFile);
                }
                if (!string.IsNullOrEmpty(json))
                    return JsonConvert.DeserializeObject<LovePlusResourceContractDocument>(json);
            }
            catch
            {
                // Fall back to defaults if Resources is unavailable.
            }
            return null;
        }

        public static string LoadRequiredResourceVersion()
        {
            if (!string.IsNullOrEmpty(cachedContractVersion)) return cachedContractVersion;
            var doc = TryLoadContractDocument();
            cachedContractVersion = !string.IsNullOrWhiteSpace(doc?.resourceVersion)
                ? doc.resourceVersion.Trim()
                : DefaultRequiredResourceVersion;
            return cachedContractVersion;
        }

        public static string LoadMinimumResourceVersion()
        {
            if (!string.IsNullOrEmpty(cachedMinimumContractVersion)) return cachedMinimumContractVersion;
            var doc = TryLoadContractDocument();
            cachedMinimumContractVersion = !string.IsNullOrWhiteSpace(doc?.minimumResourceVersion)
                ? doc.minimumResourceVersion.Trim()
                : DefaultMinimumResourceVersion;
            return cachedMinimumContractVersion;
        }

        public static string ExpectedPackFileName(string requiredVersion = null)
        {
            var ver = string.IsNullOrWhiteSpace(requiredVersion) ? LoadRequiredResourceVersion() : requiredVersion.Trim();
            return "LovePlus-resources-" + ver + ".lpk";
        }

        /// <summary>
        /// Scans the app's persistent data root (e.g. iOS Files "On My iPhone -> NLPP" / Documents)
        /// and incoming Inbox directory for a user-placed .lpk or .lpcontent full resource pack,
        /// allowing one-tap installation without going through UIDocumentPickerViewController.
        /// </summary>
        public static string FindStagedPack(string persistent, string requiredVersion = null)
        {
            if (string.IsNullOrWhiteSpace(persistent) || !Directory.Exists(persistent))
                return null;

            var ver = string.IsNullOrWhiteSpace(requiredVersion) ? LoadRequiredResourceVersion() : requiredVersion.Trim();
            var expectedStem = "LovePlus-resources-" + ver;
            var candidates = new List<(FileInfo File, int Priority)>();

            var searchDirs = new[] { persistent, Path.Combine(persistent, "Inbox") };
            for (var dirIndex = 0; dirIndex < searchDirs.Length; dirIndex++)
            {
                var dir = searchDirs[dirIndex];
                if (!Directory.Exists(dir)) continue;
                FileInfo[] files;
                try
                {
                    files = new DirectoryInfo(dir).GetFiles();
                }
                catch
                {
                    continue;
                }

                foreach (var info in files)
                {
                    if (info.Length <= 0 || info.Name.StartsWith(".", StringComparison.Ordinal))
                        continue;
                    var trimmedName = info.Name.Trim();
                    var ext = Path.GetExtension(trimmedName);
                    if (!string.Equals(ext, ".lpk", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(ext, ".lpcontent", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var stem = Path.GetFileNameWithoutExtension(trimmedName).Trim();
                    if (string.Equals(stem, "extra", StringComparison.OrdinalIgnoreCase) ||
                        stem.StartsWith("LovePlus-patch-", StringComparison.OrdinalIgnoreCase))
                        continue;

                    int priority;
                    if (string.Equals(stem, expectedStem, StringComparison.OrdinalIgnoreCase))
                        priority = dirIndex == 0 ? 0 : 1;
                    else if (stem.StartsWith("LovePlus-resources-", StringComparison.OrdinalIgnoreCase))
                        priority = dirIndex == 0 ? 2 : 3;
                    else
                        priority = dirIndex == 0 ? 4 : 5;

                    candidates.Add((info, priority));
                }
            }

            if (candidates.Count == 0)
                return null;

            return candidates
                .OrderBy(c => c.Priority)
                .ThenByDescending(c => c.File.LastWriteTimeUtc)
                .ThenByDescending(c => c.File.Length)
                .ThenBy(c => c.File.FullName, StringComparer.Ordinal)
                .First()
                .File.FullName;
        }

        public static string SafeCombine(string root, string relative)
        {
            if (string.IsNullOrEmpty(relative) || relative.IndexOfAny(new[] { '\\', ':', '\0' }) >= 0 ||
                relative.Split('/').Any(p => p.Length == 0 || p == "." || p == ".."))
                throw new InvalidDataException("Unsafe resource path: " + relative);
            return Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        }

        public static string SelectedRoot(string persistent)
        {
            var defaultRoot = Path.Combine(persistent, "LovePlusContent", "v1");
            var selection = Path.Combine(persistent, "loveplus-content-root.txt");
            if (!File.Exists(selection))
                return defaultRoot;

            var raw = File.ReadAllText(selection).Trim();
            if (string.IsNullOrEmpty(raw))
                return defaultRoot;

            if (!Path.IsPathRooted(raw))
            {
                try
                {
                    return SafeCombine(persistent, raw.Replace('\\', '/'));
                }
                catch
                {
                    return defaultRoot;
                }
            }

            if (Directory.Exists(raw))
                return raw;

            // iOS rotates /var/mobile/Containers/Data/Application/<UUID>/Documents across
            // overwrite installs and 7-day re-signs. Rebase legacy absolute paths onto the
            // current persistent container root so installed 5 GB packs self-heal seamlessly.
            var normalized = raw.Replace('\\', '/').TrimEnd('/');
            const string contentMarker = "/LovePlusContent/";
            var markerIndex = normalized.LastIndexOf(contentMarker, StringComparison.OrdinalIgnoreCase);
            if (markerIndex >= 0)
            {
                var relativeSuffix = normalized.Substring(markerIndex + 1);
                try
                {
                    var rebased = SafeCombine(persistent, relativeSuffix);
                    if (Directory.Exists(rebased))
                        return rebased;
                }
                catch
                {
                    // Fall through to raw path so callers surface normal validation errors.
                }
            }

            return raw;
        }

        public static void SelectRoot(string persistent, string root)
        {
            root = Path.GetFullPath(root);
            ValidateRoot(root);
            WriteSelectedRoot(persistent, root, skipIfUnchanged: false);
        }

        internal static void SelectValidatedRoot(string persistent, string root)
        {
            root = Path.GetFullPath(root);
            WriteSelectedRoot(persistent, root, skipIfUnchanged: true);
        }

        private static string FormatStoredSelectionPath(string persistent, string fullRoot)
        {
            var persistentDir = Path.GetFullPath(persistent)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var normalizedRoot = Path.GetFullPath(fullRoot)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (normalizedRoot.StartsWith(persistentDir, StringComparison.Ordinal))
            {
                var relative = normalizedRoot.Substring(persistentDir.Length)
                    .Replace(Path.DirectorySeparatorChar, '/')
                    .Replace(Path.AltDirectorySeparatorChar, '/');
                if (!string.IsNullOrEmpty(relative))
                    return relative;
            }
            return normalizedRoot;
        }

        private static void WriteSelectedRoot(string persistent, string root, bool skipIfUnchanged)
        {
            var storedValue = FormatStoredSelectionPath(persistent, root);
            var target = Path.Combine(persistent, "loveplus-content-root.txt");
            if (skipIfUnchanged && File.Exists(target) &&
                string.Equals(File.ReadAllText(target).Trim(), storedValue, StringComparison.Ordinal))
            {
                return;
            }
            Directory.CreateDirectory(persistent);
            var temporary = target + ".new";
            File.WriteAllText(temporary, storedValue);
            if (File.Exists(target)) File.Replace(temporary, target, target + ".previous");
            else File.Move(temporary, target);
        }

        public static void ValidateRoot(string root) => ValidateRootAndScan(root);

        public sealed class PreparedMount : IDisposable
        {
            public LovePlusContentScanResult Scan { get; internal set; }
            public LovePlusUnityIndex UnityIndex { get; internal set; }
            internal LovePlusRomDirectStore RomStore { get; set; }
            internal LovePlusLooseExtraStore LooseExtraStore { get; set; }

            public void Dispose()
            {
                LooseExtraStore?.Dispose();
                LooseExtraStore = null;
                RomStore?.Dispose();
                RomStore = null;
            }
        }

        // The caller may reuse this validated snapshot within the same startup.
        public static LovePlusContentScanResult ValidateRootAndScan(string root)
        {
            using var prepared = ValidateRootAndPrepareMount(root, includeLooseExtra: false);
            return prepared.Scan;
        }

        public static PreparedMount ValidateRootAndPrepareMount(string root, bool includeLooseExtra = true) =>
            ValidateRootAndPrepareMount(root, includeLooseExtra, allowStartupSnapshotCache: false);

        public static PreparedMount ValidateRootAndPrepareMount(
            string root,
            bool includeLooseExtra,
            bool allowStartupSnapshotCache)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
                throw new InvalidDataException("Select an absolute content folder.");
            var result = LovePlusExternalContentScanner.ScanFast(root, allowStartupSnapshotCache);
            if (result.Status != LovePlusContentScanStatus.Available)
            {
                var detail = string.IsNullOrWhiteSpace(result.CatalogError)
                    ? string.Empty
                    : " [" + result.CatalogError + "]";
                throw new InvalidDataException("Content catalog is missing or incomplete (including audio)." + detail);
            }
            var indexPath = LovePlusResources.ResolveUnityIndexPath(root);
            var romIndexPath = SafeCombine(root, LovePlusRomDirectStore.IndexRelativePath);
            var hasUnityIndex = indexPath != null;
            var hasRomIndex = File.Exists(romIndexPath);
            if (!hasUnityIndex && !hasRomIndex)
                throw new InvalidDataException("Missing resource index (extra/unity-index.json, unity-index.json, or rom/rom-index.json).");
            LovePlusUnityIndex index = null;
            if (hasUnityIndex)
            {
                index = JsonConvert.DeserializeObject<LovePlusUnityIndex>(File.ReadAllText(indexPath));
                LovePlusContentPlatform.ValidateIndex(index);
                foreach (var record in index.bundles)
                {
                    var file = SafeCombine(root, record.path);
                    if (!File.Exists(file) || new FileInfo(file).Length != record.size)
                        throw new InvalidDataException("Missing resource bundle: " + record.path);
                }
            }
            LovePlusRomDirectStore mountedRom = null;
            LovePlusLooseExtraStore mountedLoose = null;
            try
            {
                if (hasRomIndex)
                {
                    mountedRom = LovePlusRomDirectStore.TryMount(root, allowStartupSnapshotCache);
                    if (mountedRom == null)
                        throw new InvalidDataException("ROM direct resource index is missing: " + LovePlusRomDirectStore.IndexRelativePath);
                }
                if (includeLooseExtra)
                {
                    mountedLoose = LovePlusLooseExtraStore.TryMount(root, allowStartupSnapshotCache);
                }
                return new PreparedMount
                {
                    Scan = result,
                    UnityIndex = index,
                    RomStore = mountedRom,
                    LooseExtraStore = mountedLoose,
                };
            }
            catch
            {
                mountedLoose?.Dispose();
                mountedRom?.Dispose();
                throw;
            }
        }

        public static void ValidateInstalledPackVersion(string root, string minimumVersion, string maximumVersion = null)
        {
            // Explicitly synced development folders have no transport receipt.
            // Imported releases always retain their receipt and must satisfy the
            // current gameplay resource contract before any bundles are mounted.
            var receipt = Path.Combine(root, "receipt-all.json");
            if (!File.Exists(receipt)) receipt = Path.Combine(root, "receipt-core.json");
            if (!File.Exists(receipt)) return;
            var manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(receipt));
            ValidatePackVersion(manifest?.contentVersion, minimumVersion, maximumVersion);
        }

        public static void ValidatePackVersion(string contentVersion, string minimumVersion, string maximumVersion = null)
        {
            if (minimumVersion == null) return;
            if (!Version.TryParse(minimumVersion, out var required))
                throw new ArgumentException("Invalid required resource version.", nameof(minimumVersion));
            var maxVersionStr = string.IsNullOrWhiteSpace(maximumVersion) ? minimumVersion : maximumVersion.Trim();
            if (!Version.TryParse(maxVersionStr, out var maxAllowed))
                throw new ArgumentException("Invalid maximum resource version.", nameof(maximumVersion));
            var expectedFile = ExpectedPackFileName(maxVersionStr);
            if (!Version.TryParse(contentVersion, out var installed) || installed.CompareTo(required) < 0)
            {
                var currentLabel = string.IsNullOrWhiteSpace(contentVersion) ? "旧版" : "v" + contentVersion;
                throw new InvalidDataException("此游戏版本需要至少 v" + minimumVersion + " 完整资源包（当前为 " + currentLabel + "），请使用资源构建器生成并导入 " + expectedFile + "。存档会保留。");
            }
            if (installed.Major > maxAllowed.Major || (installed.Major == maxAllowed.Major && installed.Minor > maxAllowed.Minor))
            {
                throw new InvalidDataException("资源包版本 (v" + contentVersion + ") 高于当前游戏支持版本 (v" + maxVersionStr + ")，请先升级游戏客户端，或导入配套的 " + expectedFile + "。存档会保留。");
            }
        }

        public static string Import(string archivePath, string persistent, Action<long, long> progress = null,
            Func<bool> cancelled = null, long availableBytes = long.MaxValue, bool requireComplete = false,
            string minimumContentVersion = null, string maximumContentVersion = null,
            bool allowReinstallActive = false, bool cleanupPreviousVersions = false)
        {
            var versions = Path.Combine(persistent, "LovePlusContent", "versions");
            Directory.CreateDirectory(versions);
            var staging = Path.Combine(versions, ".import-" + Guid.NewGuid().ToString("N"));
            try
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var header = archive.GetEntry("manifest.json");
                if (header == null || header.Length > ManifestLimit)
                    throw new InvalidDataException("Missing or oversized pack manifest.");
                LovePlusOfflineManifest manifest;
                using (var reader = new StreamReader(header.Open()))
                    manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(reader.ReadToEnd());
                if (requireComplete && manifest?.schema == Schema && manifest.group == "extra")
                    throw new InvalidDataException("该文件是高清扩展包 (extra.lpk)，不能作为完整资源包在初始安装页导入。若已安装基础资源，请进入游戏「标题页 → 数据管理 → 资源补充 / 覆盖导入」直接导入；否则请在电脑构建器中合并生成 " + ExpectedPackFileName(maximumContentVersion ?? minimumContentVersion) + "。");
                if (requireComplete && manifest?.schema == Schema && manifest.group == "patch")
                    throw new InvalidDataException("该文件是增量/覆盖补丁包，需基于已安装的基础资源使用。请先导入完整资源包，进入游戏后再到「标题页 → 数据管理 → 资源补充 / 覆盖导入」中导入该补丁包。");
                ValidateManifest(manifest);
                ValidatePackVersion(manifest.contentVersion, minimumContentVersion, maximumContentVersion);
                if (requireComplete && manifest.group != "all")
                    throw new InvalidDataException("请选择完整资源包 " + ExpectedPackFileName(minimumContentVersion) + "。");
                // Reject the other platform before extracting a multi-gigabyte pack.
                // Full manifest/hash validation still runs before activation.
                if (manifest.group == "all" || manifest.group == "core")
                {
                    var indexEntry = archive.GetEntry("extra/unity-index.json") ?? archive.GetEntry("unity-index.json");
                    var romIndexEntry = archive.GetEntry(LovePlusRomDirectStore.IndexRelativePath);
                    if (indexEntry != null)
                    {
                        if (indexEntry.Length > ManifestLimit)
                            throw new InvalidDataException("Oversized Unity resource index.");
                        using var indexReader = new StreamReader(indexEntry.Open());
                        LovePlusContentPlatform.ValidateIndex(
                            JsonConvert.DeserializeObject<LovePlusUnityIndex>(indexReader.ReadToEnd()));
                    }
                    else if (romIndexEntry == null || romIndexEntry.Length > ManifestLimit)
                    {
                        throw new InvalidDataException("Missing or oversized Unity resource index.");
                    }
                }
                var destination = Path.Combine(versions, manifest.contentId);
                // Never overwrite a mounted/current version unless explicitly reinstalling.
                if (!allowReinstallActive &&
                    Path.GetFullPath(SelectedRoot(persistent)) == Path.GetFullPath(destination) &&
                    File.Exists(Path.Combine(destination, "receipt-" + manifest.group + ".json")))
                    throw new InvalidDataException("This content version is already active.");
                if (manifest.group == "audio")
                {
                    var coreReceipt = Path.Combine(destination, "receipt-core.json");
                    if (!File.Exists(coreReceipt)) throw new InvalidDataException("Import the matching core pack first.");
                    var core = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(coreReceipt));
                    if (core.contentId != manifest.contentId || core.contentVersion != manifest.contentVersion)
                        throw new InvalidDataException("Core/audio content versions do not match.");
                    // The in-directory receipt is committed by the same rename as
                    // the audio files. Recover a process death before activation.
                    var committedReceipt = Path.Combine(destination, "audio", ".loveplus-receipt.json");
                    if (File.Exists(committedReceipt))
                    {
                        var committed = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(committedReceipt));
                        if (committed.contentId != manifest.contentId || committed.group != "audio")
                            throw new InvalidDataException("Staged audio identity mismatch.");
                        ValidateRoot(destination);
                        File.Copy(committedReceipt, Path.Combine(destination, "receipt-audio.json"), true);
                        SelectRoot(persistent, destination);
                        return destination;
                    }
                }
                if (availableBytes < checked(manifest.totalBytes + 64L * 1024 * 1024))
                    throw new IOException("Not enough free space to install this pack.");
                var expected = manifest.files.ToDictionary(f => f.path, StringComparer.Ordinal);
                var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in archive.Entries)
                {
                    SafeCombine(staging, entry.FullName);
                    if (!names.Add(entry.FullName) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                        throw new InvalidDataException("Duplicate entry or symbolic link in archive.");
                    if (entry.FullName == "manifest.json") continue;
                    if (!expected.TryGetValue(entry.FullName, out var record) || record.size != entry.Length)
                        throw new InvalidDataException("Archive entry differs from manifest.");
                }
                if (names.Count != expected.Count + 1)
                    throw new InvalidDataException("Archive has missing entries.");
                Directory.CreateDirectory(staging);
                long completed = 0;
                var buffer = new byte[1024 * 1024];
                foreach (var record in manifest.files)
                {
                    var target = SafeCombine(staging, record.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using var source = archive.GetEntry(record.path).Open();
                    using var output = File.Create(target);
                    using var hash = SHA256.Create();
                    long written = 0;
                    int count;
                    while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                        written = checked(written + count);
                        if (written > record.size) throw new InvalidDataException("Inflated resource exceeds declared size.");
                        output.Write(buffer, 0, count);
                        hash.TransformBlock(buffer, 0, count, null, 0);
                        completed += count;
                        progress?.Invoke(completed, manifest.totalBytes);
                    }
                    hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    if (written != record.size || Hex(hash.Hash) != record.sha256)
                        throw new InvalidDataException("Resource checksum mismatch: " + record.path);
                }
                var receipt = "receipt-" + manifest.group + ".json";
                if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                if (manifest.group == "all")
                {
                    // Validate everything before making a complete version visible.
                    ValidateRoot(staging);
                    File.WriteAllText(Path.Combine(staging, receipt), JsonConvert.SerializeObject(manifest));
                    // A previous interrupted activation may already have committed
                    // this identity. Keep it intact; activate this freshly verified copy.
                    if (Directory.Exists(destination))
                        destination += "-" + Guid.NewGuid().ToString("N");
                    Directory.Move(staging, destination);
                    SelectRoot(persistent, destination);
                    PurgeDerivedScenarioBinaryCache();
                    if (cleanupPreviousVersions)
                        CleanupInactiveVersionDirectories(versions, destination);
                    return destination;
                }
                if (manifest.group == "core")
                {
                    if (Directory.Exists(destination))
                        throw new InvalidDataException("This core version is already staged. Import its audio pack.");
                    File.WriteAllText(Path.Combine(staging, receipt), JsonConvert.SerializeObject(manifest));
                    Directory.Move(staging, destination);
                }
                else
                {
                    if (Directory.Exists(Path.Combine(destination, "audio")))
                        throw new InvalidDataException("Audio for this version is already staged.");
                    var audio = Path.Combine(staging, "audio");
                    Directory.CreateDirectory(audio);
                    File.WriteAllText(Path.Combine(audio, ".loveplus-receipt.json"), JsonConvert.SerializeObject(manifest));
                    Directory.Move(audio, Path.Combine(destination, "audio"));
                    File.WriteAllText(Path.Combine(destination, receipt), JsonConvert.SerializeObject(manifest));
                }
                if (File.Exists(Path.Combine(destination, "receipt-core.json")) &&
                    File.Exists(Path.Combine(destination, "receipt-audio.json")))
                {
                    ValidateRoot(destination);
                    SelectRoot(persistent, destination);
                }
                return destination;
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private static void ValidateManifest(LovePlusOfflineManifest manifest)
        {
            if (manifest?.schema != Schema || (manifest.runtimeVersion != 1 && manifest.runtimeVersion != 2 && manifest.runtimeVersion != 3) ||
                (manifest.group != "core" && manifest.group != "audio" && manifest.group != "all") ||
                !IsHash(manifest.contentId) || string.IsNullOrEmpty(manifest.contentVersion) ||
                manifest.files == null || manifest.files.Length > 200000 ||
                manifest.requiredGroups == null ||
                (manifest.group == "all"
                    ? manifest.runtimeVersion != 3 || !manifest.requiredGroups.SequenceEqual(new[] { "all" })
                    : manifest.runtimeVersion == 3 || manifest.requiredGroups.Length != 2 ||
                      !manifest.requiredGroups.Contains("core") || !manifest.requiredGroups.Contains("audio")))
                throw new InvalidDataException("Unsupported content pack.");
            long total = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.files)
            {
                SafeCombine(".", file.path);
                if (file.size < 0 || !IsHash(file.sha256) || !names.Add(file.path) ||
                    (manifest.group != "all" && file.path.StartsWith("audio/", StringComparison.Ordinal) != (manifest.group == "audio")) ||
                    file.path == "manifest.json" || file.path == "audio/.loveplus-receipt.json" ||
                    file.path.StartsWith("receipt-", StringComparison.Ordinal))
                    throw new InvalidDataException("Invalid manifest file.");
                total = checked(total + file.size);
            }
            if (total != manifest.totalBytes) throw new InvalidDataException("Pack size mismatch.");
        }

        private static bool IsHash(string value) => value != null && value.Length == 64 &&
            value.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
        private static string Hex(byte[] bytes) => BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant();

        // ---------------------------------------------------------------------------
        // Incremental / Override (.zip / patch .lpk / extra.lpk) & Full Re-Import Support
        // ---------------------------------------------------------------------------

        private static readonly HashSet<string> KnownRomSubfolders = new HashSet<string>(StringComparer.Ordinal)
        {
            "audio",
            "backgrounds",
            "event_sprites",
            "images",
            "models",
            "packs",
            "performance",
            "raw-archive",
            "readable",
            "scenarios",
            "scene-data",
            "streaming",
            "ui",
        };

        private static readonly HashSet<string> KnownExtraTopFolders = new HashSet<string>(StringComparer.Ordinal)
        {
            "HighDefinition",
            "Backgrounds",
            "EventSprites",
            "UI",
            "Fonts",
            "Typography",
            "LovePlusDemo",
        };

        [Serializable]
        private sealed class LovePlusRomIndexPatch
        {
            public const string Schema = "loveplus-rom-index-patch-v1";
            public string schema;
            public string[] replacedGroups = Array.Empty<string>();
            public string[] replacedPacks = Array.Empty<string>();
            public LovePlusRomPack[] packs = Array.Empty<LovePlusRomPack>();
            public LovePlusRomEntry[] entries = Array.Empty<LovePlusRomEntry>();
        }

        public sealed class FullPackInspectionSummary
        {
            public string ArchiveName;
            public string ContentId;
            public string ContentVersion;
            public int FileCount;
            public long TotalBytes;
        }

        public sealed class InstalledResourceStatus
        {
            public string ActiveRoot;
            public string ContentVersion;
            public int AppliedPatchCount;
            public string LastAppliedPatchName;
            public bool HasRawRomArchive;
        }

        public sealed class PatchInspectionSummary
        {
            public string ArchiveName;
            public string ContentId;
            public string Group;
            public string PatchKind;
            public string BaseVersion;
            public string TargetVersion;
            public string CurrentInstalledVersion;
            public int TotalFiles;
            public int AddedFiles;
            public int OverwrittenFiles;
            public int RomFiles;
            public int ExtraFiles;
            public long TotalBytes;
        }

        public sealed class PatchApplyResult
        {
            public string ActiveRoot;
            public string PreviousVersion;
            public string EffectiveVersion;
            public int AddedFiles;
            public int OverwrittenFiles;
            public long TotalBytes;
        }

        [Serializable]
        private sealed class AppliedPatchHistoryRecord
        {
            public string archiveName;
            public string contentId;
            public string group;
            public string patchKind;
            public string targetVersion;
            public int fileCount;
            public long totalBytes;
            public string appliedAtUtc;
        }

        private static string cachedDefaultSbinirRoot;

        private static void PurgeDerivedScenarioBinaryCache()
        {
            if (string.IsNullOrEmpty(cachedDefaultSbinirRoot))
            {
                try
                {
                    var tmp = UnityEngine.Application.temporaryCachePath;
                    if (!string.IsNullOrWhiteSpace(tmp))
                        cachedDefaultSbinirRoot = Path.Combine(tmp, "loveplus-sbinir-v1");
                }
                catch { }
            }
            LovePlus.Scenario.LovePlusScenarioContentCache.ClearBinaryDiskCache(cachedDefaultSbinirRoot);
        }

        private static void CleanupInactiveVersionDirectories(string versionsRoot, string activeDestination)
        {
            if (string.IsNullOrWhiteSpace(versionsRoot) || !Directory.Exists(versionsRoot)) return;
            var keepFull = Path.GetFullPath(activeDestination);
            string[] dirs;
            try { dirs = Directory.GetDirectories(versionsRoot); }
            catch { return; }
            foreach (var dir in dirs)
            {
                var name = Path.GetFileName(dir);
                if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal))
                    continue;
                if (string.Equals(Path.GetFullPath(dir), keepFull, StringComparison.Ordinal))
                    continue;
                try { Directory.Delete(dir, true); }
                catch { }
            }
        }

        public static FullPackInspectionSummary InspectFullPackArchive(
            string archivePath,
            string minimumContentVersion = null,
            string maximumContentVersion = null)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
                throw new FileNotFoundException("未找到所选完整资源包文件。", archivePath);

            var minVer = minimumContentVersion ?? LoadMinimumResourceVersion();
            var maxVer = maximumContentVersion ?? LoadRequiredResourceVersion();
            using var archive = ZipFile.OpenRead(archivePath);
            var header = archive.GetEntry("manifest.json");
            if (header == null || header.Length > ManifestLimit)
            {
                throw new InvalidDataException(
                    "所选文件不是完整资源包 (.lpk)：缺少 manifest.json。若您要导入的是 rom/extra 结构的覆盖 .zip，请使用上方「导入覆盖包 (.zip / 补丁)」。");
            }
            LovePlusOfflineManifest manifest;
            using (var reader = new StreamReader(header.Open()))
                manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(reader.ReadToEnd());

            if (manifest?.schema == Schema && (manifest.group == "patch" || manifest.group == "extra"))
            {
                throw new InvalidDataException(
                    "所选文件是轻量覆盖包 / 高清扩展包，无需重导整套完整包；请使用上方「导入覆盖包 (.zip / 补丁)」直接叠加。");
            }
            ValidateManifest(manifest);
            if (manifest.group != "all")
                throw new InvalidDataException("请选择完整资源包 " + ExpectedPackFileName(maxVer) + "。");
            ValidatePackVersion(manifest.contentVersion, minVer, maxVer);

            var indexEntry = archive.GetEntry("extra/unity-index.json") ?? archive.GetEntry("unity-index.json");
            var romIndexEntry = archive.GetEntry(LovePlusRomDirectStore.IndexRelativePath);
            if (indexEntry != null)
            {
                if (indexEntry.Length > ManifestLimit)
                    throw new InvalidDataException("Oversized Unity resource index.");
                using var indexReader = new StreamReader(indexEntry.Open());
                LovePlusContentPlatform.ValidateIndex(
                    JsonConvert.DeserializeObject<LovePlusUnityIndex>(indexReader.ReadToEnd()));
            }
            else if (romIndexEntry == null || romIndexEntry.Length > ManifestLimit)
            {
                throw new InvalidDataException("所选完整资源包缺少有效的 rom/rom-index.json 索引。");
            }

            return new FullPackInspectionSummary
            {
                ArchiveName = Path.GetFileName(archivePath),
                ContentId = manifest.contentId,
                ContentVersion = manifest.contentVersion,
                FileCount = manifest.files.Length,
                TotalBytes = manifest.totalBytes,
            };
        }

        public static InstalledResourceStatus GetInstalledResourceStatus(string persistent)
        {
            var root = ResolveActivePatchableRoot(persistent, throwIfUnavailable: false);
            if (string.IsNullOrEmpty(root))
                return new InstalledResourceStatus { ActiveRoot = null, ContentVersion = "", AppliedPatchCount = 0, LastAppliedPatchName = "" };

            var ver = ReadInstalledContentVersion(root);
            var patchCount = 0;
            var lastName = "";
            var historyPath = Path.Combine(root, "receipt-patches.json");
            if (File.Exists(historyPath))
            {
                try
                {
                    var history = JsonConvert.DeserializeObject<List<AppliedPatchHistoryRecord>>(File.ReadAllText(historyPath));
                    if (history != null && history.Count > 0)
                    {
                        patchCount = history.Count;
                        lastName = history[history.Count - 1]?.archiveName ?? "";
                    }
                }
                catch
                {
                    patchCount = 0;
                }
            }
            var hasRaw = File.Exists(SafeCombine(root, LovePlusRomRawTailStore.IndexRelativePath)) ||
                         File.Exists(Path.Combine(root, "raw-archive", "index.json"));
            return new InstalledResourceStatus
            {
                ActiveRoot = root,
                ContentVersion = ver,
                AppliedPatchCount = patchCount,
                LastAppliedPatchName = lastName,
                HasRawRomArchive = hasRaw,
            };
        }

        /// <summary>
        /// Scans persistent data root and Inbox (e.g. iOS Files "On My iPhone -> NLPP")
        /// for a staged overlay `.zip`, patch `.lpk`, or `extra.lpk` so users can install with one tap.
        /// </summary>
        public static string FindStagedPatchPack(string persistent)
        {
            if (string.IsNullOrWhiteSpace(persistent) || !Directory.Exists(persistent))
                return null;

            var candidates = new List<(FileInfo File, int Priority)>();
            var searchDirs = new[] { persistent, Path.Combine(persistent, "Inbox") };
            for (var dirIndex = 0; dirIndex < searchDirs.Length; dirIndex++)
            {
                var dir = searchDirs[dirIndex];
                if (!Directory.Exists(dir)) continue;
                FileInfo[] files;
                try { files = new DirectoryInfo(dir).GetFiles(); }
                catch { continue; }

                foreach (var info in files)
                {
                    if (info.Length <= 0 || info.Name.StartsWith(".", StringComparison.Ordinal))
                        continue;
                    var ext = Path.GetExtension(info.Name);
                    var isLpk = string.Equals(ext, ".lpk", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(ext, ".lpcontent", StringComparison.OrdinalIgnoreCase);
                    var isZip = string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase);
                    if (!isLpk && !isZip)
                        continue;
                    var stem = Path.GetFileNameWithoutExtension(info.Name).Trim();
                    if (stem.StartsWith("LovePlus-resources-", StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (isZip && (stem.IndexOf("save-backup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                  stem.StartsWith("loveplus-backup", StringComparison.OrdinalIgnoreCase)))
                        continue;

                    int priority;
                    if (stem.StartsWith("LovePlus-patch-", StringComparison.OrdinalIgnoreCase) ||
                        stem.StartsWith("LovePlus-chinese-", StringComparison.OrdinalIgnoreCase))
                        priority = dirIndex == 0 ? 0 : 1;
                    else if (string.Equals(stem, "extra", StringComparison.OrdinalIgnoreCase))
                        priority = dirIndex == 0 ? 2 : 3;
                    else if (isLpk)
                        priority = dirIndex == 0 ? 4 : 5;
                    else
                        priority = dirIndex == 0 ? 6 : 7;
                    candidates.Add((info, priority));
                }
            }

            if (candidates.Count == 0) return null;
            return candidates
                .OrderBy(c => c.Priority)
                .ThenByDescending(c => c.File.LastWriteTimeUtc)
                .ThenBy(c => c.File.FullName, StringComparer.Ordinal)
                .First()
                .File.FullName;
        }

        private static string ResolveActivePatchableRoot(string persistent, bool throwIfUnavailable = true)
        {
            string candidate = null;
            if (!string.IsNullOrWhiteSpace(persistent))
            {
                var sel = SelectedRoot(persistent);
                if (!string.IsNullOrWhiteSpace(sel) && Directory.Exists(sel) && LovePlusResources.HasContentIndex(sel))
                    candidate = Path.GetFullPath(sel);
            }
            if (string.IsNullOrEmpty(candidate) &&
                !string.IsNullOrWhiteSpace(LovePlusResources.MountedRoot) &&
                Directory.Exists(LovePlusResources.MountedRoot) &&
                LovePlusResources.HasContentIndex(LovePlusResources.MountedRoot))
            {
                candidate = Path.GetFullPath(LovePlusResources.MountedRoot);
            }
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(candidate) || !LovePlusResources.HasContentIndex(candidate))
            {
                var editorRes = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "../resource"));
                if (Directory.Exists(editorRes) && LovePlusResources.HasContentIndex(editorRes))
                    candidate = editorRes;
            }
#endif
            if (string.IsNullOrEmpty(candidate) || !LovePlusResources.HasContentIndex(candidate))
            {
                if (throwIfUnavailable)
                    throw new InvalidDataException("未找到已安装的基础游戏资源目录，请先导入完整资源包。");
                return null;
            }
            return candidate;
        }

        private static string ReadInstalledContentVersion(string root)
        {
            var receiptAll = Path.Combine(root, "receipt-all.json");
            if (File.Exists(receiptAll))
            {
                try
                {
                    var m = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(receiptAll));
                    if (!string.IsNullOrWhiteSpace(m?.contentVersion)) return m.contentVersion.Trim();
                }
                catch { }
            }
            var catPath = Path.Combine(root, "rom", "catalog.json");
            if (!File.Exists(catPath)) catPath = Path.Combine(root, "catalog.json");
            if (File.Exists(catPath))
            {
                try
                {
                    var cat = JsonConvert.DeserializeObject<LovePlusContentCatalog>(File.ReadAllText(catPath));
                    if (!string.IsNullOrWhiteSpace(cat?.contentVersion)) return cat.contentVersion.Trim();
                }
                catch { }
            }
            return "";
        }

        private static string NormalizePatchEntryRelativePath(string group, string rawPath)
        {
            SafeCombine(".", rawPath);
            if (group == "extra")
            {
                var clean = rawPath;
                if (clean.StartsWith("extra/", StringComparison.Ordinal))
                    clean = clean.Substring(6);
                if (clean.StartsWith("Backgrounds/", StringComparison.Ordinal) ||
                    clean.StartsWith("EventSprites/", StringComparison.Ordinal) ||
                    clean.StartsWith("UI/", StringComparison.Ordinal))
                {
                    clean = "HighDefinition/" + clean;
                }
                var ext = Path.GetExtension(clean);
                if (!string.Equals(ext, ".png", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".jpg", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(ext, ".jpeg", StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidDataException("extra.lpk 仅允许包含图片文件 (.png / .jpg)：" + rawPath);
                }
                return "extra/" + clean;
            }

            if (!rawPath.StartsWith("rom/", StringComparison.Ordinal) &&
                !rawPath.StartsWith("extra/", StringComparison.Ordinal))
            {
                throw new InvalidDataException("补丁包条目路径必须位于 rom/ 或 extra/ 下：" + rawPath);
            }
            if (string.Equals(rawPath, "rom/catalog.json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("补丁包不应直接包含 rom/catalog.json（将由客户端自动合并校验）。");
            return rawPath;
        }

        private static void ValidatePatchOrExtraManifest(LovePlusOfflineManifest manifest)
        {
            if (manifest == null || manifest.schema != Schema)
                throw new InvalidDataException("所选文件不是有效的 LovePlus 资源补丁包（缺少或不支持的清单格式）。");
            if (manifest.group == "all" || manifest.group == "core" || manifest.group == "audio")
                throw new InvalidDataException("所选文件是数 GB 的完整游戏资源包，而非增量/覆盖补丁包。请选择补丁包 (LovePlus-patch-*.lpk) 或高清扩展包 (extra.lpk)。");
            if (manifest.runtimeVersion != 3 ||
                (manifest.group != "patch" && manifest.group != "extra") ||
                manifest.requiredGroups == null ||
                !manifest.requiredGroups.SequenceEqual(new[] { manifest.group }) ||
                !IsHash(manifest.contentId) ||
                string.IsNullOrWhiteSpace(manifest.contentVersion) ||
                manifest.files == null || manifest.files.Length == 0 || manifest.files.Length > 200000)
            {
                throw new InvalidDataException("不支持或已损坏的补丁包清单结构。");
            }

            long total = 0;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenDest = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in manifest.files)
            {
                if (file == null || string.IsNullOrEmpty(file.path))
                    throw new InvalidDataException("补丁包清单包含空文件路径。");
                SafeCombine(".", file.path);
                if (file.size < 0 || !IsHash(file.sha256) || !seen.Add(file.path) ||
                    file.path == "manifest.json" || file.path == "audio/.loveplus-receipt.json" ||
                    file.path.StartsWith("receipt-", StringComparison.Ordinal))
                {
                    throw new InvalidDataException("补丁包清单包含无效文件记录：" + file.path);
                }
                var normDest = NormalizePatchEntryRelativePath(manifest.group, file.path);
                if (!seenDest.Add(normDest))
                    throw new InvalidDataException("补丁包存在重名目标路径：" + normDest);
                total = checked(total + file.size);
            }
            if (total != manifest.totalBytes)
                throw new InvalidDataException("补丁包声明大小与文件总和不符。");
        }

        private static bool IsZipOsJunkEntry(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return true;
            var norm = fullName.Replace('\\', '/').Trim('/');
            if (norm.Length == 0 || fullName.EndsWith("/", StringComparison.Ordinal) || fullName.EndsWith("\\", StringComparison.Ordinal))
                return true;
            var parts = norm.Split('/');
            if (parts[0] == "__MACOSX") return true;
            var last = parts[parts.Length - 1];
            return last == ".DS_Store" || last == "Thumbs.db" || last.StartsWith("._", StringComparison.Ordinal);
        }

        private static string NormalizeLooseExtraSubpath(string subPath)
        {
            var clean = subPath.Trim('/');
            if (clean.StartsWith("Backgrounds/", StringComparison.Ordinal) ||
                clean.StartsWith("EventSprites/", StringComparison.Ordinal) ||
                clean.StartsWith("UI/", StringComparison.Ordinal))
            {
                clean = "HighDefinition/" + clean;
            }
            SafeCombine(".", "extra/" + clean);
            return "extra/" + clean;
        }

        /// <summary>
        /// Normalizes a standard manifest-less `.zip` archive into `(CanonicalRel, ZipArchiveEntry)` pairs
        /// under `rom/...` and `extra/...`, stripping OS junk and an optional single outer wrapper folder.
        /// </summary>
        private static List<(string CanonicalRel, ZipArchiveEntry Entry)> NormalizeRawOverlayZipEntries(ZipArchive archive)
        {
            var contentEntries = new List<(string NormPath, ZipArchiveEntry Entry)>();
            var lowerBasenames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in archive.Entries)
            {
                if (IsZipOsJunkEntry(entry.FullName)) continue;
                var norm = entry.FullName.Replace('\\', '/').Trim('/');
                if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("ZIP 压缩包内不允许包含符号链接：" + norm);
                contentEntries.Add((norm, entry));
                lowerBasenames.Add(Path.GetFileName(norm));
            }

            if (contentEntries.Count == 0)
                throw new InvalidDataException("所选 ZIP 压缩包为空，未找到任何资源文件。");

            if (lowerBasenames.Contains("backup-manifest.json") ||
                (lowerBasenames.Contains("savedata0") && lowerBasenames.Contains("savedata80")))
            {
                throw new InvalidDataException(
                    "所选 ZIP 是游戏存档备份包，请返回「数据管理」使用「存档导入 / 导出」或「3DS 存档导入」。");
            }

            var hasRomOrExtraMarker = contentEntries.Any(e =>
                e.NormPath.StartsWith("rom/", StringComparison.Ordinal) ||
                e.NormPath.StartsWith("extra/", StringComparison.Ordinal) ||
                e.NormPath.IndexOf("/rom/", StringComparison.Ordinal) >= 0 ||
                e.NormPath.IndexOf("/extra/", StringComparison.Ordinal) >= 0);

            var hasRaw3dsMarker = contentEntries.Any(e =>
                e.NormPath.IndexOf("luma/titles/", StringComparison.OrdinalIgnoreCase) >= 0 ||
                e.NormPath.EndsWith(".dbin2", StringComparison.OrdinalIgnoreCase) ||
                e.NormPath.EndsWith(".trb", StringComparison.OrdinalIgnoreCase) ||
                e.NormPath.EndsWith(".cci", StringComparison.OrdinalIgnoreCase) ||
                e.NormPath.EndsWith(".3ds", StringComparison.OrdinalIgnoreCase) ||
                e.NormPath.EndsWith(".cia", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(e.NormPath), "img.bin", StringComparison.OrdinalIgnoreCase));

            if (hasRaw3dsMarker && !hasRomOrExtraMarker)
            {
                throw new InvalidDataException(
                    "所选 ZIP 是 3DS 原始汉化补丁，手机端无法直接读取原始 3DS 格式；请先用电脑资源构建器「汉化转 ZIP」工具将其转换为手机端覆盖 ZIP。");
            }

            // Strip a single outer wrapper folder if all entries share it (e.g. `my_patch/rom/...`)
            string outerWrapper = null;
            var firstSegs = new HashSet<string>(StringComparer.Ordinal);
            var allHaveSlash = true;
            foreach (var (norm, _) in contentEntries)
            {
                var slash = norm.IndexOf('/');
                if (slash <= 0) { allHaveSlash = false; break; }
                firstSegs.Add(norm.Substring(0, slash));
            }
            if (allHaveSlash && firstSegs.Count == 1)
            {
                var onlyTop = firstSegs.First();
                if (onlyTop != "rom" && onlyTop != "extra" &&
                    !KnownRomSubfolders.Contains(onlyTop) && !KnownExtraTopFolders.Contains(onlyTop))
                {
                    outerWrapper = onlyTop;
                }
            }

            var result = new List<(string CanonicalRel, ZipArchiveEntry Entry)>(contentEntries.Count);
            var seenCasefold = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (norm, entry) in contentEntries)
            {
                var inner = outerWrapper != null ? norm.Substring(outerWrapper.Length + 1) : norm;
                if (inner == "manifest.json" || inner.StartsWith("receipt-", StringComparison.Ordinal))
                    continue;
                SafeCombine(".", inner);

                var slash = inner.IndexOf('/');
                var top = slash > 0 ? inner.Substring(0, slash) : "";
                string canonical;
                if (inner.StartsWith("rom/", StringComparison.Ordinal))
                {
                    canonical = inner;
                }
                else if (inner.StartsWith("extra/", StringComparison.Ordinal))
                {
                    canonical = NormalizeLooseExtraSubpath(inner.Substring(6));
                }
                else if (KnownExtraTopFolders.Contains(top))
                {
                    canonical = NormalizeLooseExtraSubpath(inner);
                }
                else if (KnownRomSubfolders.Contains(top) || inner == "rom-index.json" || inner == "rom-index.patch.json")
                {
                    canonical = "rom/" + inner;
                }
                else
                {
                    throw new InvalidDataException(
                        "无法识别 ZIP 内的路径结构：" + norm + "（请将覆盖文件放在 rom/ 或 extra/ 目录层级下）。");
                }

                if (string.Equals(canonical, "rom/catalog.json", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "rom/rom-rebuild-summary.json", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(canonical, "rom/.validation-cache.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (entry.Length <= 0)
                    throw new InvalidDataException("覆盖 ZIP 内不允许包含 0 字节空文件：" + canonical);
                if (!seenCasefold.Add(canonical))
                    throw new InvalidDataException("覆盖 ZIP 内存在大小写重名冲突路径：" + canonical);

                result.Add((canonical, entry));
            }

            if (result.Count == 0)
                throw new InvalidDataException("所选 ZIP 内未找到任何可导入的 rom/ 或 extra/ 资源文件。");
            return result;
        }

        private static (LovePlusRomIndex MergedIndex, List<string> ObsoletePackPaths) MergeRomIndexPatchDocument(
            LovePlusRomIndex baseIndex,
            LovePlusRomIndexPatch patchIndex)
        {
            if (baseIndex == null || baseIndex.schema != LovePlusRomIndex.Schema)
                throw new InvalidDataException("现有 rom/rom-index.json 缺失或版本不兼容，无法局部合并分片索引。");
            if (patchIndex == null)
                throw new InvalidDataException("补丁包内的分片索引无法解析。");

            var incomingPacks = (patchIndex.packs ?? Array.Empty<LovePlusRomPack>())
                .Where(p => p != null && !string.IsNullOrWhiteSpace(p.path))
                .ToArray();
            var incomingPackPaths = new HashSet<string>(incomingPacks.Select(p => p.path), StringComparer.Ordinal);
            var replacedPacks = new HashSet<string>(patchIndex.replacedPacks ?? Array.Empty<string>(), StringComparer.Ordinal);
            foreach (var p in incomingPackPaths) replacedPacks.Add(p);
            var replacedGroups = new HashSet<string>(patchIndex.replacedGroups ?? Array.Empty<string>(), StringComparer.Ordinal);

            bool IsEvictedPack(string packPath)
            {
                if (replacedPacks.Contains(packPath)) return true;
                if (replacedGroups.Count > 0)
                {
                    var fname = Path.GetFileName(packPath);
                    foreach (var grp in replacedGroups)
                    {
                        var prefix = grp + "-";
                        if (fname.StartsWith(prefix, StringComparison.Ordinal) &&
                            fname.EndsWith(".lpar", StringComparison.Ordinal))
                        {
                            var mid = fname.Substring(prefix.Length, fname.Length - prefix.Length - 5);
                            if (mid.Length > 0 && mid.All(char.IsDigit))
                                return true;
                        }
                    }
                }
                return false;
            }

            var evictedPackPaths = new HashSet<string>(StringComparer.Ordinal);
            var keptPacks = new List<LovePlusRomPack>();
            foreach (var prec in baseIndex.packs ?? Array.Empty<LovePlusRomPack>())
            {
                if (prec == null || string.IsNullOrWhiteSpace(prec.path)) continue;
                if (IsEvictedPack(prec.path))
                    evictedPackPaths.Add(prec.path);
                else
                    keptPacks.Add(prec);
            }

            var incomingEntries = (patchIndex.entries ?? Array.Empty<LovePlusRomEntry>())
                .Where(e => e != null && !string.IsNullOrWhiteSpace(e.resource))
                .ToArray();
            var incomingResourceIds = new HashSet<string>(incomingEntries.Select(e => e.resource), StringComparer.Ordinal);

            var keptEntries = new List<LovePlusRomEntry>();
            foreach (var erec in baseIndex.entries ?? Array.Empty<LovePlusRomEntry>())
            {
                if (erec == null || string.IsNullOrWhiteSpace(erec.resource)) continue;
                if (incomingResourceIds.Contains(erec.resource)) continue;
                if (!string.IsNullOrEmpty(erec.pack) && evictedPackPaths.Contains(erec.pack)) continue;
                keptEntries.Add(erec);
            }

            var merged = new LovePlusRomIndex
            {
                schema = LovePlusRomIndex.Schema,
                packs = keptPacks.Concat(incomingPacks).OrderBy(p => p.path, StringComparer.Ordinal).ToArray(),
                entries = keptEntries.Concat(incomingEntries).OrderBy(e => e.resource, StringComparer.Ordinal).ToArray(),
            };
            var obsolete = evictedPackPaths.Where(p => !incomingPackPaths.Contains(p)).OrderBy(p => p, StringComparer.Ordinal).ToList();
            return (merged, obsolete);
        }

        public static PatchInspectionSummary InspectPatchArchive(string archivePath, string persistent)
        {
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
                throw new FileNotFoundException("未找到所选覆盖包文件。", archivePath);

            var activeRoot = ResolveActivePatchableRoot(persistent, throwIfUnavailable: true);
            var installedVer = ReadInstalledContentVersion(activeRoot);
            var outerHasRomSubdir = Directory.Exists(Path.Combine(activeRoot, "rom"));

            using var archive = ZipFile.OpenRead(archivePath);
            var header = archive.GetEntry("manifest.json");
            if (header == null)
            {
                // Standard manifest-less rom/ + extra/ .zip archive!
                var rawItems = NormalizeRawOverlayZipEntries(archive);
                int zAdded = 0, zOverwritten = 0, zRom = 0, zExtra = 0;
                long zTotalBytes = 0;
                var hasL10nIndexPatch = false;
                foreach (var (canonicalRel, entry) in rawItems)
                {
                    zTotalBytes = checked(zTotalBytes + entry.Length);
                    if (canonicalRel == "rom/rom-index.patch.json")
                    {
                        hasL10nIndexPatch = true;
                        continue;
                    }
                    if (canonicalRel.StartsWith("rom/", StringComparison.Ordinal)) zRom++;
                    else zExtra++;

                    var resolvedRel = (!outerHasRomSubdir && canonicalRel.StartsWith("rom/", StringComparison.Ordinal))
                        ? canonicalRel.Substring(4)
                        : canonicalRel;
                    if (File.Exists(SafeCombine(activeRoot, resolvedRel))) zOverwritten++;
                    else zAdded++;
                }

                return new PatchInspectionSummary
                {
                    ArchiveName = Path.GetFileName(archivePath),
                    ContentId = "",
                    Group = "zip",
                    PatchKind = hasL10nIndexPatch ? "chinese-overlay-zip" : "raw-overlay-zip",
                    BaseVersion = "",
                    TargetVersion = "",
                    CurrentInstalledVersion = installedVer,
                    TotalFiles = zRom + zExtra,
                    AddedFiles = zAdded,
                    OverwrittenFiles = zOverwritten,
                    RomFiles = zRom,
                    ExtraFiles = zExtra,
                    TotalBytes = zTotalBytes,
                };
            }

            if (header.Length > ManifestLimit)
                throw new InvalidDataException("补丁包清单文件过大或已损坏。");

            LovePlusOfflineManifest manifest;
            using (var reader = new StreamReader(header.Open()))
                manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(reader.ReadToEnd());

            ValidatePatchOrExtraManifest(manifest);
            var maxSupported = LoadRequiredResourceVersion();
            var targetVer = !string.IsNullOrWhiteSpace(manifest.targetContentVersion)
                ? manifest.targetContentVersion.Trim()
                : manifest.contentVersion.Trim();
            if (Version.TryParse(targetVer, out var parsedTarget) &&
                Version.TryParse(maxSupported, out var parsedMax) &&
                (parsedTarget.Major > parsedMax.Major ||
                 (parsedTarget.Major == parsedMax.Major && parsedTarget.Minor > parsedMax.Minor)))
            {
                throw new InvalidDataException("该补丁包目标版本 (v" + targetVer + ") 高于当前客户端支持版本 (v" + maxSupported + ")，请先升级游戏客户端。");
            }

            var expected = manifest.files.ToDictionary(f => f.path, StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                SafeCombine(".", entry.FullName);
                if (!names.Add(entry.FullName) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                    throw new InvalidDataException("补丁包内包含重复条目或非法符号链接。");
                if (entry.FullName == "manifest.json") continue;
                if (!expected.TryGetValue(entry.FullName, out var rec) || rec.size != entry.Length)
                    throw new InvalidDataException("补丁包内文件与清单不一致：" + entry.FullName);
            }
            if (names.Count != expected.Count + 1)
                throw new InvalidDataException("补丁包内存在缺失条目，文件可能已损坏。");

            int added = 0, overwritten = 0, romCnt = 0, extraCnt = 0;
            foreach (var file in manifest.files)
            {
                var destRel = NormalizePatchEntryRelativePath(manifest.group, file.path);
                if (destRel == "rom/rom-index.patch.json") continue;
                if (destRel.StartsWith("rom/", StringComparison.Ordinal)) romCnt++;
                else extraCnt++;

                var resolvedRel = (!outerHasRomSubdir && destRel.StartsWith("rom/", StringComparison.Ordinal))
                    ? destRel.Substring(4)
                    : destRel;
                var fullDest = SafeCombine(activeRoot, resolvedRel);
                if (File.Exists(fullDest)) overwritten++;
                else added++;
            }

            return new PatchInspectionSummary
            {
                ArchiveName = Path.GetFileName(archivePath),
                ContentId = manifest.contentId,
                Group = manifest.group,
                PatchKind = string.IsNullOrWhiteSpace(manifest.patchKind)
                    ? (manifest.group == "extra" ? "hd-extra" : "custom-override")
                    : manifest.patchKind,
                BaseVersion = manifest.baseContentVersion ?? "",
                TargetVersion = manifest.group == "extra" ? "" : targetVer,
                CurrentInstalledVersion = installedVer,
                TotalFiles = romCnt + extraCnt,
                AddedFiles = added,
                OverwrittenFiles = overwritten,
                RomFiles = romCnt,
                ExtraFiles = extraCnt,
                TotalBytes = manifest.totalBytes,
            };
        }

        /// <summary>
        /// Atomically applies a standard `rom/`+`extra/` `.zip`, a verified patch `.lpk` (`group="patch"`),
        /// or `extra.lpk` (`group="extra"`) onto the currently active content directory, merging
        /// `rom/rom-index.json`, `rom/catalog.json` &amp; `receipt-all.json`, and rolling back on any failure.
        /// </summary>
        public static PatchApplyResult ApplyPatch(
            string archivePath,
            string persistent,
            Action<long, long> progress = null,
            Func<bool> cancelled = null,
            long availableBytes = long.MaxValue)
        {
            var activeRoot = ResolveActivePatchableRoot(persistent, throwIfUnavailable: true);
            var previousVersion = ReadInstalledContentVersion(activeRoot);
            var outerHasRomSubdir = Directory.Exists(Path.Combine(activeRoot, "rom")) ||
                                    !File.Exists(Path.Combine(activeRoot, "catalog.json"));

            var opId = Guid.NewGuid().ToString("N");
            var stagingDir = Path.Combine(activeRoot, ".patch-stage-" + opId);
            var backupDir = Path.Combine(activeRoot, ".patch-backup-" + opId);

            try
            {
                using var archive = ZipFile.OpenRead(archivePath);
                var header = archive.GetEntry("manifest.json");
                var stagedFiles = new List<(string CanonicalRel, string ResolvedRel, string StagedPath, long Size, string Sha256)>();
                string declaredTarget = "";
                string recordGroup;
                string recordPatchKind;
                string recordContentId;
                long totalDeclaredBytes;

                Directory.CreateDirectory(stagingDir);
                var buffer = new byte[1024 * 1024];

                if (header == null)
                {
                    // Phase 1A: Standard manifest-less .zip (stream-extract & compute SHA-256 on the fly)
                    var rawItems = NormalizeRawOverlayZipEntries(archive);
                    totalDeclaredBytes = rawItems.Sum(i => i.Entry.Length);
                    if (totalDeclaredBytes > 8L * 1024 * 1024 * 1024)
                        throw new InvalidDataException("覆盖 ZIP 解压总体积超过 8 GB 安全上限。");
                    if (availableBytes < checked(totalDeclaredBytes * 2L + 32L * 1024 * 1024))
                        throw new IOException("设备剩余存储空间不足，无法安全应用该覆盖 ZIP。");

                    recordGroup = "zip";
                    recordPatchKind = rawItems.Any(i => i.CanonicalRel == "rom/rom-index.patch.json")
                        ? "chinese-overlay-zip"
                        : "raw-overlay-zip";
                    long completed = 0;
                    using var overallIdHasher = SHA256.Create();

                    foreach (var (canonicalRel, entry) in rawItems)
                    {
                        var resolvedRel = (!outerHasRomSubdir && canonicalRel.StartsWith("rom/", StringComparison.Ordinal))
                            ? canonicalRel.Substring(4)
                            : canonicalRel;
                        var stagedPath = SafeCombine(stagingDir, "payload/" + resolvedRel);
                        Directory.CreateDirectory(Path.GetDirectoryName(stagedPath));

                        long written = 0;
                        string shaHex;
                        using (var source = entry.Open())
                        using (var output = File.Create(stagedPath))
                        using (var hash = SHA256.Create())
                        {
                            int count;
                            while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                                written = checked(written + count);
                                if (written > entry.Length)
                                    throw new InvalidDataException("ZIP 条目实际解压长度超出文件头声明：" + canonicalRel);
                                output.Write(buffer, 0, count);
                                hash.TransformBlock(buffer, 0, count, null, 0);
                                completed += count;
                                progress?.Invoke(completed, totalDeclaredBytes);
                            }
                            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                            if (written != entry.Length)
                                throw new InvalidDataException("ZIP 条目长度不完整：" + canonicalRel);
                            shaHex = Hex(hash.Hash);
                        }
                        var idLine = Encoding.UTF8.GetBytes(canonicalRel + ":" + written + ":" + shaHex + "\n");
                        overallIdHasher.TransformBlock(idLine, 0, idLine.Length, null, 0);
                        stagedFiles.Add((canonicalRel, resolvedRel, stagedPath, written, shaHex));
                    }
                    overallIdHasher.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    recordContentId = Hex(overallIdHasher.Hash);
                }
                else
                {
                    // Phase 1B: Manifested .lpk (group="patch" or group="extra")
                    if (header.Length > ManifestLimit)
                        throw new InvalidDataException("所选文件 manifest.json 超出大小限制。");

                    LovePlusOfflineManifest manifest;
                    using (var reader = new StreamReader(header.Open()))
                        manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(reader.ReadToEnd());

                    ValidatePatchOrExtraManifest(manifest);
                    var maxSupported = LoadRequiredResourceVersion();
                    declaredTarget = !string.IsNullOrWhiteSpace(manifest.targetContentVersion)
                        ? manifest.targetContentVersion.Trim()
                        : (manifest.group == "patch" ? manifest.contentVersion.Trim() : "");
                    if (!string.IsNullOrEmpty(declaredTarget) &&
                        Version.TryParse(declaredTarget, out var parsedTarget) &&
                        Version.TryParse(maxSupported, out var parsedMax) &&
                        (parsedTarget.Major > parsedMax.Major ||
                         (parsedTarget.Major == parsedMax.Major && parsedTarget.Minor > parsedMax.Minor)))
                    {
                        throw new InvalidDataException("该补丁包目标版本 (v" + declaredTarget + ") 高于当前客户端支持版本 (v" + maxSupported + ")，请先升级游戏客户端。");
                    }

                    totalDeclaredBytes = manifest.totalBytes;
                    if (availableBytes < checked(totalDeclaredBytes * 2L + 32L * 1024 * 1024))
                        throw new IOException("设备剩余存储空间不足，无法安全应用该补丁包。");

                    var expected = manifest.files.ToDictionary(f => f.path, StringComparer.Ordinal);
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in archive.Entries)
                    {
                        SafeCombine(stagingDir, entry.FullName);
                        if (!names.Add(entry.FullName) || ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                            throw new InvalidDataException("补丁包内包含重复条目或符号链接。");
                        if (entry.FullName == "manifest.json") continue;
                        if (!expected.TryGetValue(entry.FullName, out var rec) || rec.size != entry.Length)
                            throw new InvalidDataException("补丁包条目与清单不一致：" + entry.FullName);
                    }
                    if (names.Count != expected.Count + 1)
                        throw new InvalidDataException("补丁包条目不完整。");

                    long completed = 0;
                    foreach (var record in manifest.files)
                    {
                        var canonicalRel = NormalizePatchEntryRelativePath(manifest.group, record.path);
                        var resolvedRel = (!outerHasRomSubdir && canonicalRel.StartsWith("rom/", StringComparison.Ordinal))
                            ? canonicalRel.Substring(4)
                            : canonicalRel;
                        var stagedPath = SafeCombine(stagingDir, "payload/" + resolvedRel);
                        Directory.CreateDirectory(Path.GetDirectoryName(stagedPath));

                        using (var source = archive.GetEntry(record.path).Open())
                        using (var output = File.Create(stagedPath))
                        using (var hash = SHA256.Create())
                        {
                            long written = 0;
                            int count;
                            while ((count = source.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                                written = checked(written + count);
                                if (written > record.size) throw new InvalidDataException("补丁文件解压大小超出清单声明：" + record.path);
                                output.Write(buffer, 0, count);
                                hash.TransformBlock(buffer, 0, count, null, 0);
                                completed += count;
                                progress?.Invoke(completed, manifest.totalBytes);
                            }
                            hash.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                            if (written != record.size || Hex(hash.Hash) != record.sha256)
                                throw new InvalidDataException("补丁文件 SHA-256 校验失败：" + record.path);
                        }
                        stagedFiles.Add((canonicalRel, resolvedRel, stagedPath, record.size, record.sha256));
                    }
                    recordGroup = manifest.group;
                    recordPatchKind = manifest.patchKind ?? manifest.group;
                    recordContentId = manifest.contentId;
                }

                if (cancelled?.Invoke() == true) throw new OperationCanceledException();

                // Determine effective version post-patch (never downgrades an already newer installed version)
                var effectiveVersion = previousVersion;
                if (!string.IsNullOrEmpty(declaredTarget))
                {
                    if (string.IsNullOrEmpty(previousVersion))
                    {
                        effectiveVersion = declaredTarget;
                    }
                    else if (Version.TryParse(declaredTarget, out var tv) &&
                             Version.TryParse(previousVersion, out var pv) &&
                             tv.CompareTo(pv) > 0)
                    {
                        effectiveVersion = declaredTarget;
                    }
                }

                // Phase 2: Stage partial rom-index merge (if present), rom/catalog.json, receipt-all.json, & receipt-patches.json
                var metaCommits = new List<(string ResolvedRel, string StagedMetaPath, string CanonicalRel)>();
                var obsoleteResolvedRels = new List<(string CanonicalRel, string ResolvedRel)>();

                var romIdxPatchIdx = stagedFiles.FindIndex(f => f.CanonicalRel == "rom/rom-index.patch.json");
                var romIdxFullIdx = stagedFiles.FindIndex(f => f.CanonicalRel == "rom/rom-index.json");
                if (romIdxPatchIdx >= 0 || romIdxFullIdx >= 0)
                {
                    var romIndexRel = outerHasRomSubdir ? "rom/rom-index.json" : "rom-index.json";
                    var activeRomIndexPath = SafeCombine(activeRoot, romIndexRel);
                    if (File.Exists(activeRomIndexPath))
                    {
                        var baseRomIndex = JsonConvert.DeserializeObject<LovePlusRomIndex>(File.ReadAllText(activeRomIndexPath, Encoding.UTF8));
                        LovePlusRomIndexPatch patchObj;
                        if (romIdxPatchIdx >= 0)
                        {
                            var patchItem = stagedFiles[romIdxPatchIdx];
                            stagedFiles.RemoveAt(romIdxPatchIdx);
                            patchObj = JsonConvert.DeserializeObject<LovePlusRomIndexPatch>(File.ReadAllText(patchItem.StagedPath, Encoding.UTF8));
                            if (patchObj == null || patchObj.schema != LovePlusRomIndexPatch.Schema)
                                throw new InvalidDataException("rom-index.patch.json 格式无效或版本不兼容。");
                        }
                        else
                        {
                            var fullItem = stagedFiles[romIdxFullIdx];
                            stagedFiles.RemoveAt(romIdxFullIdx);
                            var incIdx = JsonConvert.DeserializeObject<LovePlusRomIndex>(File.ReadAllText(fullItem.StagedPath, Encoding.UTF8));
                            if (incIdx == null || incIdx.schema != LovePlusRomIndex.Schema)
                                throw new InvalidDataException("覆盖包内的 rom-index.json 格式无效。");
                            patchObj = new LovePlusRomIndexPatch
                            {
                                schema = LovePlusRomIndexPatch.Schema,
                                packs = incIdx.packs ?? Array.Empty<LovePlusRomPack>(),
                                entries = incIdx.entries ?? Array.Empty<LovePlusRomEntry>(),
                            };
                        }

                        var (mergedRomIdx, obsoletePacks) = MergeRomIndexPatchDocument(baseRomIndex, patchObj);
                        var stagedRomIndex = SafeCombine(stagingDir, "meta/rom-index.json");
                        Directory.CreateDirectory(Path.GetDirectoryName(stagedRomIndex));
                        File.WriteAllText(stagedRomIndex, JsonConvert.SerializeObject(mergedRomIdx) + "\n", new UTF8Encoding(false));
                        metaCommits.Add((romIndexRel, stagedRomIndex, "rom/rom-index.json"));

                        foreach (var obsPack in obsoletePacks)
                        {
                            var obsCanon = obsPack.StartsWith("rom/", StringComparison.Ordinal) ? obsPack : "rom/" + obsPack;
                            var obsRes = (!outerHasRomSubdir && obsCanon.StartsWith("rom/", StringComparison.Ordinal))
                                ? obsCanon.Substring(4)
                                : obsCanon;
                            obsoleteResolvedRels.Add((obsCanon, obsRes));
                        }
                    }
                    else if (romIdxPatchIdx >= 0)
                    {
                        throw new InvalidDataException("当前已装资源缺少 rom/rom-index.json，无法应用局部汉化分片索引。");
                    }
                }

                var catalogRel = outerHasRomSubdir ? "rom/catalog.json" : "catalog.json";
                var activeCatalogPath = SafeCombine(activeRoot, catalogRel);
                if (File.Exists(activeCatalogPath))
                {
                    var catalogDoc = JsonConvert.DeserializeObject<LovePlusContentCatalog>(File.ReadAllText(activeCatalogPath))
                        ?? throw new InvalidDataException("现有 catalog.json 无法解析。");
                    MergeRomFilesIntoCatalog(catalogDoc, stagedFiles, effectiveVersion);
                    var stagedCatalog = SafeCombine(stagingDir, "meta/catalog.json");
                    Directory.CreateDirectory(Path.GetDirectoryName(stagedCatalog));
                    File.WriteAllText(stagedCatalog, JsonConvert.SerializeObject(catalogDoc, Formatting.Indented) + "\n", new UTF8Encoding(false));
                    metaCommits.Add((catalogRel, stagedCatalog, "rom/catalog.json"));
                }

                var receiptAllPath = Path.Combine(activeRoot, "receipt-all.json");
                if (File.Exists(receiptAllPath))
                {
                    var receiptDoc = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(receiptAllPath));
                    if (receiptDoc?.files != null)
                    {
                        var byPath = receiptDoc.files.ToDictionary(f => f.path, StringComparer.Ordinal);
                        foreach (var obs in obsoleteResolvedRels)
                            byPath.Remove(obs.CanonicalRel);
                        foreach (var item in stagedFiles)
                        {
                            byPath[item.CanonicalRel] = new LovePlusOfflineFile
                            {
                                path = item.CanonicalRel,
                                size = item.Size,
                                sha256 = item.Sha256,
                            };
                        }
                        foreach (var mc in metaCommits)
                        {
                            if (string.IsNullOrEmpty(mc.CanonicalRel)) continue;
                            var mBytes = File.ReadAllBytes(mc.StagedMetaPath);
                            using var mSha = SHA256.Create();
                            byPath[mc.CanonicalRel] = new LovePlusOfflineFile
                            {
                                path = mc.CanonicalRel,
                                size = mBytes.Length,
                                sha256 = Hex(mSha.ComputeHash(mBytes)),
                            };
                        }
                        if (!string.IsNullOrEmpty(effectiveVersion))
                            receiptDoc.contentVersion = effectiveVersion;
                        receiptDoc.files = byPath.Values.OrderBy(f => f.path, StringComparer.Ordinal).ToArray();
                        receiptDoc.totalBytes = receiptDoc.files.Sum(f => f.size);
                        var stagedReceipt = SafeCombine(stagingDir, "meta/receipt-all.json");
                        Directory.CreateDirectory(Path.GetDirectoryName(stagedReceipt));
                        File.WriteAllText(stagedReceipt, JsonConvert.SerializeObject(receiptDoc), new UTF8Encoding(false));
                        metaCommits.Add(("receipt-all.json", stagedReceipt, null));
                    }
                }

                var historyPath = Path.Combine(activeRoot, "receipt-patches.json");
                var historyList = File.Exists(historyPath)
                    ? (JsonConvert.DeserializeObject<List<AppliedPatchHistoryRecord>>(File.ReadAllText(historyPath)) ?? new List<AppliedPatchHistoryRecord>())
                    : new List<AppliedPatchHistoryRecord>();
                historyList.Add(new AppliedPatchHistoryRecord
                {
                    archiveName = Path.GetFileName(archivePath),
                    contentId = recordContentId,
                    group = recordGroup,
                    patchKind = recordPatchKind,
                    targetVersion = effectiveVersion,
                    fileCount = stagedFiles.Count,
                    totalBytes = totalDeclaredBytes,
                    appliedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                });
                var stagedHistory = SafeCombine(stagingDir, "meta/receipt-patches.json");
                Directory.CreateDirectory(Path.GetDirectoryName(stagedHistory));
                File.WriteAllText(stagedHistory, JsonConvert.SerializeObject(historyList, Formatting.Indented), new UTF8Encoding(false));
                metaCommits.Add(("receipt-patches.json", stagedHistory, null));

                // Phase 3: Transactional move into activeRoot with full rollback journal + ValidateRoot verification
                Directory.CreateDirectory(backupDir);
                var backedUp = new List<(string TargetPath, string BackupPath)>();
                var createdNew = new List<string>();
                int addedCount = 0;
                int overwrittenCount = 0;

                try
                {
                    foreach (var obs in obsoleteResolvedRels)
                    {
                        var obsTarget = SafeCombine(activeRoot, obs.ResolvedRel);
                        if (File.Exists(obsTarget))
                        {
                            var bkpObs = SafeCombine(backupDir, "obsolete/" + obs.ResolvedRel);
                            Directory.CreateDirectory(Path.GetDirectoryName(bkpObs));
                            File.Move(obsTarget, bkpObs);
                            backedUp.Add((obsTarget, bkpObs));
                        }
                    }

                    foreach (var item in stagedFiles)
                    {
                        var targetPath = SafeCombine(activeRoot, item.ResolvedRel);
                        Directory.CreateDirectory(Path.GetDirectoryName(targetPath));
                        if (File.Exists(targetPath))
                        {
                            var bkp = SafeCombine(backupDir, "files/" + item.ResolvedRel);
                            Directory.CreateDirectory(Path.GetDirectoryName(bkp));
                            File.Move(targetPath, bkp);
                            backedUp.Add((targetPath, bkp));
                            overwrittenCount++;
                        }
                        else
                        {
                            createdNew.Add(targetPath);
                            addedCount++;
                        }
                        File.Move(item.StagedPath, targetPath);
                    }

                    foreach (var meta in metaCommits)
                    {
                        var targetMeta = SafeCombine(activeRoot, meta.ResolvedRel);
                        Directory.CreateDirectory(Path.GetDirectoryName(targetMeta));
                        if (File.Exists(targetMeta))
                        {
                            var bkpMeta = SafeCombine(backupDir, "meta/" + meta.ResolvedRel);
                            Directory.CreateDirectory(Path.GetDirectoryName(bkpMeta));
                            File.Move(targetMeta, bkpMeta);
                            backedUp.Add((targetMeta, bkpMeta));
                        }
                        else
                        {
                            createdNew.Add(targetMeta);
                        }
                        File.Move(meta.StagedMetaPath, targetMeta);
                    }

                    var valCacheRel = outerHasRomSubdir ? "rom/.validation-cache.json" : ".validation-cache.json";
                    var valCachePath = Path.Combine(activeRoot, valCacheRel.Replace('/', Path.DirectorySeparatorChar));
                    if (File.Exists(valCachePath)) File.Delete(valCachePath);
                    LovePlusRomDirectStore.InvalidateFastMountSnapshots(activeRoot);

                    ValidateRoot(activeRoot);
                    if (File.Exists(SafeCombine(activeRoot, LovePlusRomRawTailStore.IndexRelativePath)) ||
                        File.Exists(Path.Combine(activeRoot, "raw-archive", "index.json")))
                    {
                        using var verifiedTail = LovePlusRomRawTailStore.TryMount(activeRoot);
                        if (verifiedTail == null)
                            throw new InvalidDataException("兜底原始资源索引校验失败。");
                    }
                }
                catch
                {
                    for (var i = createdNew.Count - 1; i >= 0; i--)
                    {
                        try { if (File.Exists(createdNew[i])) File.Delete(createdNew[i]); }
                        catch { }
                    }
                    for (var i = backedUp.Count - 1; i >= 0; i--)
                    {
                        var (targetP, backupP) = backedUp[i];
                        try
                        {
                            if (File.Exists(targetP)) File.Delete(targetP);
                            if (File.Exists(backupP)) File.Move(backupP, targetP);
                        }
                        catch { }
                    }
                    throw;
                }

                PurgeDerivedScenarioBinaryCache();
                return new PatchApplyResult
                {
                    ActiveRoot = activeRoot,
                    PreviousVersion = previousVersion,
                    EffectiveVersion = effectiveVersion,
                    AddedFiles = addedCount,
                    OverwrittenFiles = overwrittenCount,
                    TotalBytes = totalDeclaredBytes,
                };
            }
            finally
            {
                try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true); } catch { }
                try { if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true); } catch { }
            }
        }

        private static readonly Dictionary<string, string[]> CanonicalPackageDependencies =
            new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                ["scenario-player"] = new[] { "core", "scenario-readable-script-bank-all", "scenario-script-bank-all" },
                ["scenario-script-opening"] = new[] { "core" },
                ["scenario-script-t028"] = new[] { "core" },
                ["scenario-script-bank-all"] = new[] { "core" },
                ["background-images"] = new[] { "background-data" },
                ["background-extra-images"] = new[] { "background-data" },
                ["dynamic-backgrounds"] = new[] { "background-data" },
                ["event-sprite-images"] = new[] { "event-sprite-data" },
                ["performance-debug"] = new[] { "model-baselines" },
                ["story-action-results"] = new[] { "audio-sequences" },
            };

        private static void MergeRomFilesIntoCatalog(
            LovePlusContentCatalog catalog,
            List<(string CanonicalRel, string ResolvedRel, string StagedPath, long Size, string Sha256)> stagedFiles,
            string effectiveVersion)
        {
            if (catalog.packages == null) catalog.packages = new List<LovePlusContentPackage>();
            if (!string.IsNullOrEmpty(effectiveVersion))
                catalog.contentVersion = effectiveVersion;
            catalog.generatedAtUtc = DateTimeOffset.UtcNow.ToString("O");

            var existingByRel = new Dictionary<string, LovePlusContentFile>(StringComparer.Ordinal);
            var packageById = new Dictionary<string, LovePlusContentPackage>(StringComparer.Ordinal);
            var usedFileIds = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

            foreach (var pkg in catalog.packages)
            {
                if (pkg == null || string.IsNullOrEmpty(pkg.id)) continue;
                pkg.files ??= new List<LovePlusContentFile>();
                pkg.dependencies ??= new List<string>();
                packageById[pkg.id] = pkg;
                var ids = new HashSet<string>(StringComparer.Ordinal);
                usedFileIds[pkg.id] = ids;
                foreach (var f in pkg.files)
                {
                    if (f == null) continue;
                    if (!string.IsNullOrEmpty(f.id)) ids.Add(f.id);
                    if (!string.IsNullOrEmpty(f.path)) existingByRel[f.path] = f;
                }
            }

            var newPkgAdded = false;
            foreach (var item in stagedFiles)
            {
                if (!item.CanonicalRel.StartsWith("rom/", StringComparison.Ordinal))
                    continue;
                var romRel = item.CanonicalRel.Substring(4);
                if (romRel == "catalog.json" || romRel == "rom-index.json" || romRel == "rom-rebuild-summary.json" ||
                    romRel.StartsWith("packs/", StringComparison.Ordinal) ||
                    romRel.StartsWith("streaming/", StringComparison.Ordinal) ||
                    romRel.StartsWith("audio/streaming/", StringComparison.Ordinal) ||
                    romRel.StartsWith("native/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (existingByRel.TryGetValue(romRel, out var existing))
                {
                    existing.size = item.Size;
                    existing.sha256 = item.Sha256;
                    continue;
                }

                var (pkgId, rawFid) = CanonicalCatalogPlacement(romRel);
                if (!packageById.TryGetValue(pkgId, out var targetPkg))
                {
                    targetPkg = new LovePlusContentPackage
                    {
                        id = pkgId,
                        dependencies = new List<string>(),
                        files = new List<LovePlusContentFile>(),
                    };
                    catalog.packages.Add(targetPkg);
                    packageById[pkgId] = targetPkg;
                    usedFileIds[pkgId] = new HashSet<string>(StringComparer.Ordinal);
                    newPkgAdded = true;
                }

                var seenIds = usedFileIds[pkgId];
                var cleanFid = SanitizeCatalogId(rawFid);
                if (seenIds.Contains(cleanFid))
                {
                    var baseFid = SanitizeCatalogId(romRel);
                    cleanFid = baseFid;
                    var suffix = 2;
                    while (seenIds.Contains(cleanFid))
                    {
                        cleanFid = baseFid + "-" + suffix;
                        suffix++;
                    }
                }
                seenIds.Add(cleanFid);

                var created = new LovePlusContentFile
                {
                    id = cleanFid,
                    path = romRel,
                    size = item.Size,
                    sha256 = item.Sha256,
                };
                targetPkg.files.Add(created);
                existingByRel[romRel] = created;
            }

            if (newPkgAdded)
            {
                foreach (var pkg in catalog.packages)
                {
                    if (pkg != null && CanonicalPackageDependencies.TryGetValue(pkg.id, out var deps))
                    {
                        foreach (var dep in deps)
                        {
                            if (packageById.ContainsKey(dep) && !pkg.dependencies.Contains(dep))
                                pkg.dependencies.Add(dep);
                        }
                    }
                }
                catalog.packages = catalog.packages.OrderBy(p => p.id, StringComparer.Ordinal).ToList();
            }
        }

        private static string SanitizeCatalogId(string raw) =>
            raw.Replace('/', '-').Replace('\\', '-').Replace(':', '-');

        private static (string PackageId, string FileId) CanonicalCatalogPlacement(string rel)
        {
            var parts = rel.Split('/');
            var last = parts[parts.Length - 1];

            if (rel == "full-resource-manifest.json") return ("full-resource-manifest", "full-resource-manifest");
            if (rel == "scene-data/scene_data_index_v1.json") return ("core", "scene-data-index");
            if (rel == "scene-data/loveplus_scene_data_v1.pack") return ("core", "scene-data-pack");
            if (rel.StartsWith("scene-data/", StringComparison.Ordinal)) return ("core", rel.Substring("scene-data/".Length).Replace('/', '-'));

            if (rel == "scenarios/catalog.json") return ("scenario-player", "scenario-catalog");
            if (rel.StartsWith("scenarios/script/", StringComparison.Ordinal) && rel.EndsWith(".scenario.json.gz", StringComparison.Ordinal))
                return ("scenario-script-bank-all", "script-" + last.Substring(0, last.Length - ".scenario.json.gz".Length));
            if (rel.StartsWith("scenarios/script_", StringComparison.Ordinal) && rel.EndsWith(".scenario.json", StringComparison.Ordinal))
            {
                var inner = last.Substring("script_".Length, last.Length - "script_".Length - ".scenario.json".Length);
                if (inner.Contains("_object"))
                {
                    if (inner == "t028_object11" || inner == "t800_object1")
                        return ("scenario-script-t028", "script-" + inner.Replace('_', '-'));
                    return ("story-result-reaction-scenarios", "story-result-reaction-" + last);
                }
                return ("scenario-script-opening", "script-" + inner);
            }

            if (rel.StartsWith("readable/script/", StringComparison.Ordinal) && rel.EndsWith(".galgame.txt.gz", StringComparison.Ordinal))
                return ("scenario-readable-script-bank-all", "script-readable-" + last.Substring(0, last.Length - ".galgame.txt.gz".Length));
            if (rel.StartsWith("readable/script/", StringComparison.Ordinal) && rel.EndsWith(".galgame.txt", StringComparison.Ordinal))
                return ("scenario-readable", "script-" + last.Substring(0, last.Length - ".galgame.txt".Length));

            if (rel == "backgrounds/background_assets_v1.json") return ("background-data", "background-assets");
            if (rel == "backgrounds/background_all_assets_v1.json") return ("background-data", "background-all-assets");
            if (rel.StartsWith("backgrounds/source_jpeg/", StringComparison.Ordinal) && parts.Length >= 4)
                return ("background-images", "background-" + parts[2] + "-" + parts[3]);
            if (rel.StartsWith("backgrounds/extra_source_jpeg/", StringComparison.Ordinal) && parts.Length >= 4)
                return ("background-extra-images", "background-extra-" + parts[2] + "-" + parts[3]);
            if (rel.StartsWith("backgrounds/dynamic/", StringComparison.Ordinal) && parts.Length >= 4)
                return ("dynamic-backgrounds", "dynamic-" + parts[2] + "-" + parts[3]);

            if (rel == "event_sprites/event_sprite_assets_v1.json") return ("event-sprite-data", "event-sprite-assets");
            if (rel.StartsWith("event_sprites/source_png/", StringComparison.Ordinal) && parts.Length >= 4)
                return ("event-sprite-images", "event-sprite-" + parts[3]);
            if (rel.StartsWith("event_sprites/", StringComparison.Ordinal))
                return ("event-sprite-images", "event-sprite-" + string.Join("-", parts.Skip(1)));

            if (rel == "audio/voice/all/index.json") return ("voice-library-all", "voice-index");
            if (rel.StartsWith("audio/voice/all/", StringComparison.Ordinal) && rel.EndsWith(".lpar", StringComparison.Ordinal))
                return ("voice-library-all", Path.GetFileNameWithoutExtension(last));
            if (rel.StartsWith("audio/portable/sequences/", StringComparison.Ordinal) && parts.Length >= 5)
                return ("audio-sequences", "sequence-" + parts[3] + "-" + parts[4]);
            if (rel.StartsWith("audio/portable/streams/", StringComparison.Ordinal) && parts.Length >= 4)
                return ("audio-streams", "stream-" + parts[3]);
            if (rel.StartsWith("audio/", StringComparison.Ordinal))
                return ("audio-data", rel.Replace('/', '-'));

            if (rel == "models/runtime/all/catalog.json") return ("model-baselines", "model-debug-catalog");
            if (rel == "models/runtime/all/model-assets.pack") return ("model-baselines", "model-debug-store");
            if (rel.StartsWith("models/", StringComparison.Ordinal))
                return ("model-baselines", rel.Replace('/', '-'));

            if (rel == "performance/all/catalog.json") return ("performance-debug", "animation-debug-catalog-all");
            if (rel == "performance/all/loveplus_animations.lpap") return ("performance-debug", "animation-pack-all");
            if (rel.StartsWith("performance/all/skeletons/", StringComparison.Ordinal) && rel.EndsWith(".bone", StringComparison.Ordinal))
                return ("performance-debug", "animation-skeleton-" + Path.GetFileNameWithoutExtension(last));
            if (rel.StartsWith("performance/", StringComparison.Ordinal))
                return ("performance-debug", rel.Replace('/', '-'));

            if (rel == "images/all/index.json") return ("image-library-all", "image-index");
            if (rel.StartsWith("images/all/image-", StringComparison.Ordinal) && rel.EndsWith(".lpar", StringComparison.Ordinal))
                return ("image-library-all", "image-pack-" + Path.GetFileNameWithoutExtension(last).Substring("image-".Length));
            if (rel.StartsWith("images/all/", StringComparison.Ordinal))
                return ("image-library-all", Path.GetFileNameWithoutExtension(last));

            if (rel == "images/patch-overlay/index.json") return ("image-patch-overlay", "image-patch-index");
            if (rel.StartsWith("images/patch-overlay/", StringComparison.Ordinal))
                return ("image-patch-overlay", Path.GetFileNameWithoutExtension(last));

            if (rel == "raw-archive/index.json") return ("rom-raw-archive", "raw-archive-index");
            if (rel.StartsWith("raw-archive/", StringComparison.Ordinal))
                return ("rom-raw-archive", Path.GetFileNameWithoutExtension(last));

            if (rel.StartsWith("ui/minigames/", StringComparison.Ordinal))
                return ("minigame-layouts", "minigame-" + string.Join("-", parts.Skip(2)));
            if (rel.StartsWith("ui/story-schedule/", StringComparison.Ordinal))
                return ("story-schedule-icons", "story-schedule-" + string.Join("-", parts.Skip(2)));
            if (rel.StartsWith("ui/story-result/", StringComparison.Ordinal))
                return ("story-action-results", "story-result-" + string.Join("-", parts.Skip(2)));
            if (rel.StartsWith("ui/myroom/", StringComparison.Ordinal))
                return ("myroom-ui", "myroom-" + string.Join("-", parts.Skip(2)));
            if (rel.StartsWith("ui/schedule/", StringComparison.Ordinal))
                return ("schedule-ui", "schedule-" + string.Join("-", parts.Skip(2)));

            return ("ui-assets", rel.Replace('/', '-'));
        }
    }
}
