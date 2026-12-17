using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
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
        public long totalBytes;
        public LovePlusOfflineFile[] files;
    }

    public sealed class LovePlusResourceContractDocument
    {
        public string schema;
        public string resourceVersion;
        public string packExtension;
        public string fullPackNameTemplate;
        public string extraPackDefaultName;
    }

    /// <summary>Transport archives are imported once. Game readers retain indexed random access.</summary>
    public static class LovePlusOfflineContent
    {
        public const string Schema = "loveplus-offline-pack-v1";
        public const string DefaultRequiredResourceVersion = "1.0.0";
        public const string ContractResourcePath = "LovePlusDemo/Runtime/resource_contract";
        private const long ManifestLimit = 16 * 1024 * 1024;
        private static string cachedContractVersion;

        public static string LoadRequiredResourceVersion()
        {
            if (!string.IsNullOrEmpty(cachedContractVersion)) return cachedContractVersion;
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
                {
                    var doc = JsonConvert.DeserializeObject<LovePlusResourceContractDocument>(json);
                    if (!string.IsNullOrWhiteSpace(doc?.resourceVersion))
                    {
                        cachedContractVersion = doc.resourceVersion.Trim();
                        return cachedContractVersion;
                    }
                }
            }
            catch
            {
                // Fall back to DefaultRequiredResourceVersion if Resources is unavailable.
            }
            cachedContractVersion = DefaultRequiredResourceVersion;
            return cachedContractVersion;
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
                    if (string.Equals(stem, "extra", StringComparison.OrdinalIgnoreCase))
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

        public static PreparedMount ValidateRootAndPrepareMount(string root, bool includeLooseExtra = true)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathRooted(root))
                throw new InvalidDataException("Select an absolute content folder.");
            var result = LovePlusExternalContentScanner.ScanFast(root);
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
                    mountedRom = LovePlusRomDirectStore.TryMount(root);
                    if (mountedRom == null)
                        throw new InvalidDataException("ROM direct resource index is missing: " + LovePlusRomDirectStore.IndexRelativePath);
                }
                if (includeLooseExtra)
                {
                    mountedLoose = LovePlusLooseExtraStore.TryMount(root);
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

        public static void ValidateInstalledPackVersion(string root, string minimumVersion)
        {
            // Explicitly synced development folders have no transport receipt.
            // Imported releases always retain their receipt and must satisfy the
            // current gameplay resource contract before any bundles are mounted.
            var receipt = Path.Combine(root, "receipt-all.json");
            if (!File.Exists(receipt)) receipt = Path.Combine(root, "receipt-core.json");
            if (!File.Exists(receipt)) return;
            var manifest = JsonConvert.DeserializeObject<LovePlusOfflineManifest>(File.ReadAllText(receipt));
            ValidatePackVersion(manifest?.contentVersion, minimumVersion);
        }

        public static void ValidatePackVersion(string contentVersion, string minimumVersion)
        {
            if (minimumVersion == null) return;
            if (!Version.TryParse(minimumVersion, out var required))
                throw new ArgumentException("Invalid required resource version.", nameof(minimumVersion));
            var expectedFile = ExpectedPackFileName(minimumVersion);
            if (!Version.TryParse(contentVersion, out var installed) || installed.CompareTo(required) < 0)
            {
                var currentLabel = string.IsNullOrWhiteSpace(contentVersion) ? "旧版" : "v" + contentVersion;
                throw new InvalidDataException("此游戏版本需要 v" + minimumVersion + " 完整资源包（当前为 " + currentLabel + "），请使用 v" + minimumVersion + " 资源构建器生成并导入 " + expectedFile + "。存档会保留。");
            }
            if (installed.Major > required.Major || (installed.Major == required.Major && installed.Minor > required.Minor))
            {
                throw new InvalidDataException("资源包版本 (v" + contentVersion + ") 高于当前游戏所需版本 (v" + minimumVersion + ")，请先升级游戏客户端，或导入配套的 " + expectedFile + "。存档会保留。");
            }
        }

        public static string Import(string archivePath, string persistent, Action<long, long> progress = null,
            Func<bool> cancelled = null, long availableBytes = long.MaxValue, bool requireComplete = false,
            string minimumContentVersion = null)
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
                    throw new InvalidDataException("该文件是高清扩展包 (extra.lpk)，不能直接在手机端单独导入。请在电脑端资源构建器中选择它并合并生成 " + ExpectedPackFileName(minimumContentVersion) + " 后再导入。");
                ValidateManifest(manifest);
                ValidatePackVersion(manifest.contentVersion, minimumContentVersion);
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
                // Never overwrite a mounted/current version. Pack identities cover both groups.
                if (Path.GetFullPath(SelectedRoot(persistent)) == Path.GetFullPath(destination) &&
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
    }
}
