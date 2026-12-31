using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Content
{
    [Serializable]
    public sealed class LovePlusContentCatalog
    {
        public const string SupportedSchema = "loveplus-external-content-v1";
        public const int SupportedRuntimeVersion = 1;

        public string schema;
        public int runtimeVersion;
        public string contentVersion;
        public string generatedAtUtc;
        public List<LovePlusContentPackage> packages = new List<LovePlusContentPackage>();
    }

    [Serializable]
    public sealed class LovePlusContentPackage
    {
        public string id;
        public List<string> dependencies = new List<string>();
        public List<LovePlusContentFile> files = new List<LovePlusContentFile>();
    }

    [Serializable]
    public sealed class LovePlusContentFile
    {
        public string id;
        public string path;
        public long size;
        public string sha256;
    }

    public enum LovePlusContentScanStatus
    {
        Available,
        Unavailable,
        VersionMismatch,
        InvalidCatalog
    }

    public enum LovePlusContentPackageStatus
    {
        Available,
        Unavailable,
        MissingDependency
    }

    public enum LovePlusContentFileStatus
    {
        Available,
        Missing,
        SizeMismatch,
        HashMismatch
    }

    public enum LovePlusContentScanStage
    {
        ReadingCatalog,
        VerifyingFiles,
        WritingCache,
        Complete
    }

    public sealed class LovePlusContentScanProgress
    {
        public LovePlusContentScanStage Stage { get; internal set; }
        public int TotalFileCount { get; internal set; }
        public int CompletedFileCount { get; internal set; }
        public long TotalBytes { get; internal set; }
        public long CompletedBytes { get; internal set; }
        public int CachedFileCount { get; internal set; }
        public string CurrentPackageId { get; internal set; }
        public string CurrentRelativePath { get; internal set; }

        public double Percentage =>
            TotalBytes > 0
                ? Math.Max(0d, Math.Min(100d, CompletedBytes * 100d / TotalBytes))
                : TotalFileCount > 0
                    ? Math.Max(0d, Math.Min(100d, CompletedFileCount * 100d / TotalFileCount))
                    : Stage == LovePlusContentScanStage.Complete ? 100d : 0d;
    }

    public sealed class LovePlusContentFileResult
    {
        public string PackageId { get; internal set; }
        public string FileId { get; internal set; }
        public string RelativePath { get; internal set; }
        public string FullPath { get; internal set; }
        public LovePlusContentFileStatus Status { get; internal set; }
        public long ExpectedSize { get; internal set; }
        public long? ActualSize { get; internal set; }
        public string ExpectedSha256 { get; internal set; }
        public string ActualSha256 { get; internal set; }
        public bool HashCameFromCache { get; internal set; }
    }

    public sealed class LovePlusContentPackageResult
    {
        public string Id { get; internal set; }
        public IReadOnlyList<string> Dependencies { get; internal set; }
        public LovePlusContentPackageStatus Status { get; internal set; }
        public IReadOnlyList<LovePlusContentFileResult> Files { get; internal set; }
    }

    public sealed class LovePlusContentScanResult
    {
        public string RootPath { get; internal set; }
        public string ContentVersion { get; internal set; }
        public string CatalogError { get; internal set; }
        public LovePlusContentScanStatus Status { get; internal set; }
        public IReadOnlyList<LovePlusContentPackageResult> Packages { get; internal set; }
        public IReadOnlyList<LovePlusContentFileResult> Files { get; internal set; }
        public DateTimeOffset ScannedAtUtc { get; internal set; }

        public int AvailableFileCount => Files.Count(value =>
            value.Status == LovePlusContentFileStatus.Available);

        public int IssueCount => Files.Count - AvailableFileCount +
            (string.IsNullOrEmpty(CatalogError) ? 0 : 1);

        public LovePlusContentPackageResult FindPackage(string packageId) =>
            Packages.FirstOrDefault(value => value.Id == packageId);

        public LovePlusContentFileResult FindFile(string packageId, string fileId) =>
            Files.FirstOrDefault(value =>
                value.PackageId == packageId && value.FileId == fileId);
    }

    public static class LovePlusExternalContentRoot
    {
        public const string FolderName = "LovePlusContent";
        public const string LayoutVersion = "v1";

        public static string DefaultPath
        {
            get
            {
                var overridePath = Environment.GetEnvironmentVariable(
                    "LOVEPLUS_EXTERNAL_CONTENT_ROOT");
                return string.IsNullOrWhiteSpace(overridePath)
                    ? Path.Combine(
                        Application.persistentDataPath,
                        FolderName,
                        LayoutVersion)
                    : Path.GetFullPath(overridePath);
            }
        }
    }

    [Serializable]
    internal sealed class LovePlusContentValidationCache
    {
        public const string SupportedSchema = "loveplus-content-validation-cache-v1";

        public string schema = SupportedSchema;
        public string catalogSha256;
        public List<LovePlusContentValidationCacheFile> files =
            new List<LovePlusContentValidationCacheFile>();
    }

    [Serializable]
    internal sealed class LovePlusContentValidationCacheFile
    {
        public string path;
        public long size;
        public long modifiedUtcTicks;
        public string expectedSha256;
        public string actualSha256;
    }

    public static class LovePlusExternalContentScanner
    {
        private const string CatalogFileName = "catalog.json";
        private const string CacheFileName = ".validation-cache.json";

        public static LovePlusContentScanResult ScanDefault(bool useCache = true) =>
            Scan(LovePlusExternalContentRoot.DefaultPath, useCache);

        public static LovePlusContentScanResult ScanDefault(
            bool useCache,
            Action<LovePlusContentScanProgress> progress) =>
            Scan(LovePlusExternalContentRoot.DefaultPath, useCache, progress);

        public static LovePlusContentScanResult ScanDefaultFast() =>
            ScanFast(LovePlusExternalContentRoot.DefaultPath);

        public static LovePlusContentScanResult Scan(string rootPath, bool useCache = true) =>
            ScanInternal(rootPath, useCache, verifyHashes: true, progress: null);

        public static LovePlusContentScanResult Scan(
            string rootPath,
            bool useCache,
            Action<LovePlusContentScanProgress> progress) =>
            ScanInternal(rootPath, useCache, verifyHashes: true, progress: progress);

        public static LovePlusContentScanResult ScanFast(string rootPath) =>
            ScanFast(rootPath, allowStartupSnapshotCache: false);

        public static LovePlusContentScanResult ScanFast(string rootPath, bool allowStartupSnapshotCache)
        {
            if (allowStartupSnapshotCache && !string.IsNullOrWhiteSpace(rootPath))
            {
                var resolvedRoot = Path.GetFullPath(rootPath);
                if (!File.Exists(Path.Combine(resolvedRoot, CatalogFileName)))
                {
                    var romRoot = LovePlusResources.ResolveRomRoot(resolvedRoot);
                    if (File.Exists(Path.Combine(romRoot, CatalogFileName)))
                        resolvedRoot = romRoot;
                }
                var catalogInfo = new FileInfo(Path.Combine(resolvedRoot, CatalogFileName));
                if (catalogInfo.Exists)
                {
                    LovePlusRomDirectStore.CaptureTemporaryCachePathSafe();
                    var snapshotPath = LovePlusRomDirectStore.ResolveFastMountCacheFilePath("rom-scan", resolvedRoot);
                    if (snapshotPath != null &&
                        TryReadStartupScanSnapshot(snapshotPath, resolvedRoot, catalogInfo.Length, catalogInfo.LastWriteTimeUtc.Ticks, out var cachedScan))
                    {
                        return cachedScan;
                    }
                    var fresh = ScanInternal(resolvedRoot, useCache: false, verifyHashes: false, progress: null);
                    if (snapshotPath != null && fresh.Status == LovePlusContentScanStatus.Available)
                    {
                        TryWriteStartupScanSnapshot(snapshotPath, catalogInfo.Length, catalogInfo.LastWriteTimeUtc.Ticks, fresh);
                    }
                    return fresh;
                }
            }
            return ScanInternal(rootPath, useCache: false, verifyHashes: false, progress: null);
        }

        // A consumer can check its own complete dependency closure without
        // stat-ing unrelated audio/background files. Full validation is unchanged.
        public static LovePlusContentScanResult ScanPackagesFast(string rootPath, IEnumerable<string> packageIds)
        {
            if (packageIds == null) throw new ArgumentNullException(nameof(packageIds));
            var requested = new HashSet<string>(packageIds, StringComparer.Ordinal);
            if (requested.Count == 0 || requested.Any(string.IsNullOrWhiteSpace))
                throw new ArgumentException("At least one package identity is required.", nameof(packageIds));
            return ScanInternal(rootPath, false, false, null, requested);
        }

        private static LovePlusContentScanResult ScanInternal(
            string rootPath,
            bool useCache,
            bool verifyHashes,
            Action<LovePlusContentScanProgress> progress,
            ISet<string> requestedPackages = null)
        {
            if (string.IsNullOrWhiteSpace(rootPath))
            {
                throw new ArgumentException("Content root is required.", nameof(rootPath));
            }

            var root = Path.GetFullPath(rootPath);
            if (!File.Exists(Path.Combine(root, CatalogFileName)))
            {
                var romRoot = LovePlusResources.ResolveRomRoot(root);
                if (File.Exists(Path.Combine(romRoot, CatalogFileName)))
                {
                    root = romRoot;
                }
            }
            var scannedAt = DateTimeOffset.UtcNow;
            try
            {
                ReportProgress(
                    progress,
                    LovePlusContentScanStage.ReadingCatalog,
                    0,
                    0,
                    0,
                    0,
                    0,
                    null,
                    null);
                var catalogPath = Path.Combine(root, CatalogFileName);
                if (!File.Exists(catalogPath))
                {
                    throw new InvalidDataException("Catalog is missing: " + catalogPath);
                }
                var catalogJson = File.ReadAllText(catalogPath);
                var catalog = LovePlusCatalogJson.Deserialize<LovePlusContentCatalog>(catalogJson);
                if (catalog != null &&
                    catalog.runtimeVersion != LovePlusContentCatalog.SupportedRuntimeVersion)
                {
                    return new LovePlusContentScanResult
                    {
                        RootPath = root,
                        ContentVersion = catalog.contentVersion,
                        Status = LovePlusContentScanStatus.VersionMismatch,
                        CatalogError =
                            "Unsupported content runtime version: " + catalog.runtimeVersion +
                            "; expected " + LovePlusContentCatalog.SupportedRuntimeVersion,
                        Packages = Array.Empty<LovePlusContentPackageResult>(),
                        Files = Array.Empty<LovePlusContentFileResult>(),
                        ScannedAtUtc = scannedAt
                    };
                }
                ValidateCatalog(catalog, root);
                if (requestedPackages != null)
                {
                    var byId = catalog.packages.ToDictionary(package => package.id, StringComparer.Ordinal);
                    var closure = new HashSet<string>(StringComparer.Ordinal);
                    var pending = new Stack<string>(requestedPackages);
                    while (pending.Count > 0)
                    {
                        var id = pending.Pop();
                        if (!closure.Add(id)) continue;
                        if (!byId.TryGetValue(id, out var package))
                            throw new InvalidDataException("Required content package is missing: " + id);
                        foreach (var dependency in package.dependencies) pending.Push(dependency);
                    }
                    catalog.packages = catalog.packages.Where(package => closure.Contains(package.id)).ToList();
                }

                var catalogSha256 = verifyHashes ? ComputeSha256(catalogPath) : null;
                var cache = verifyHashes && useCache
                    ? ReadCache(Path.Combine(root, CacheFileName))
                    : null;
                var cacheByPath = cache?.files?
                    .Where(value => value != null && !string.IsNullOrEmpty(value.path))
                    .GroupBy(value => value.path, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal)
                    ?? new Dictionary<string, LovePlusContentValidationCacheFile>();
                var nextCache = verifyHashes
                    ? new LovePlusContentValidationCache
                    {
                        catalogSha256 = catalogSha256
                    }
                    : null;
                var totalFileCount = catalog.packages.Sum(package => package.files.Count);
                var totalBytes = catalog.packages
                    .SelectMany(package => package.files)
                    .Sum(file => Math.Max(0L, file.size));
                var fileResults = ScanFiles(
                    root,
                    catalog,
                    cacheByPath,
                    nextCache,
                    verifyHashes,
                    progress,
                    totalFileCount,
                    totalBytes);
                var packageResults = BuildPackageResults(catalog, fileResults);
                var status = packageResults.All(value =>
                    value.Status == LovePlusContentPackageStatus.Available)
                    ? LovePlusContentScanStatus.Available
                    : LovePlusContentScanStatus.Unavailable;
                if (verifyHashes)
                {
                    ReportProgress(
                        progress,
                        LovePlusContentScanStage.WritingCache,
                        totalFileCount,
                        totalFileCount,
                        totalBytes,
                        totalBytes,
                        fileResults.Count(value => value.HashCameFromCache),
                        null,
                        null);
                    TryWriteCache(Path.Combine(root, CacheFileName), nextCache);
                }
                ReportProgress(
                    progress,
                    LovePlusContentScanStage.Complete,
                    totalFileCount,
                    totalFileCount,
                    totalBytes,
                    totalBytes,
                    fileResults.Count(value => value.HashCameFromCache),
                    null,
                    null);
                return new LovePlusContentScanResult
                {
                    RootPath = root,
                    ContentVersion = catalog.contentVersion,
                    Status = status,
                    CatalogError = null,
                    Packages = packageResults,
                    Files = fileResults,
                    ScannedAtUtc = scannedAt
                };
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is ArgumentException)
            {
                return new LovePlusContentScanResult
                {
                    RootPath = root,
                    ContentVersion = null,
                    Status = LovePlusContentScanStatus.InvalidCatalog,
                    CatalogError = exception.Message,
                    Packages = Array.Empty<LovePlusContentPackageResult>(),
                    Files = Array.Empty<LovePlusContentFileResult>(),
                    ScannedAtUtc = scannedAt
                };
            }
        }

        private static List<LovePlusContentFileResult> ScanFiles(
            string root,
            LovePlusContentCatalog catalog,
            IReadOnlyDictionary<string, LovePlusContentValidationCacheFile> cache,
            LovePlusContentValidationCache nextCache,
            bool verifyHashes,
            Action<LovePlusContentScanProgress> progress,
            int totalFileCount,
            long totalBytes)
        {
            if (!verifyHashes && progress == null && totalFileCount >= 64)
            {
                var workItems = new (string PackageId, LovePlusContentFile File, string FullPath)[totalFileCount];
                var writeIdx = 0;
                foreach (var package in catalog.packages)
                {
                    foreach (var file in package.files)
                    {
                        workItems[writeIdx++] = (package.id, file, ResolveSafePath(root, file.path));
                    }
                }
                var parallelResults = new LovePlusContentFileResult[writeIdx];
                var degree = Math.Min(6, Math.Max(2, Environment.ProcessorCount));
                System.Threading.Tasks.Parallel.For(
                    0,
                    writeIdx,
                    new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = degree },
                    idx =>
                    {
                        var item = workItems[idx];
                        var res = new LovePlusContentFileResult
                        {
                            PackageId = item.PackageId,
                            FileId = item.File.id,
                            RelativePath = item.File.path,
                            FullPath = item.FullPath,
                            ExpectedSize = item.File.size,
                            ExpectedSha256 = item.File.sha256,
                            Status = LovePlusContentFileStatus.Missing
                        };
                        var info = new FileInfo(item.FullPath);
                        if (info.Exists)
                        {
                            var length = info.Length;
                            res.ActualSize = length;
                            res.Status = length == item.File.size
                                ? LovePlusContentFileStatus.Available
                                : LovePlusContentFileStatus.SizeMismatch;
                        }
                        parallelResults[idx] = res;
                    });
                return new List<LovePlusContentFileResult>(parallelResults);
            }

            var results = new List<LovePlusContentFileResult>(Math.Max(0, totalFileCount));
            var completedFileCount = 0;
            var completedBytes = 0L;
            var cachedFileCount = 0;
            var hashBuffer = verifyHashes ? new byte[1024 * 1024] : null;
            foreach (var package in catalog.packages)
            {
                foreach (var file in package.files)
                {
                    ReportProgress(
                        progress,
                        LovePlusContentScanStage.VerifyingFiles,
                        totalFileCount,
                        completedFileCount,
                        totalBytes,
                        completedBytes,
                        cachedFileCount,
                        package.id,
                        file.path);
                    var fullPath = ResolveSafePath(root, file.path);
                    var result = new LovePlusContentFileResult
                    {
                        PackageId = package.id,
                        FileId = file.id,
                        RelativePath = file.path,
                        FullPath = fullPath,
                        ExpectedSize = file.size,
                        ExpectedSha256 = file.sha256,
                        Status = LovePlusContentFileStatus.Missing
                    };
                    var information = new FileInfo(fullPath);
                    if (information.Exists)
                    {
                        var actualLength = information.Length;
                        result.ActualSize = actualLength;
                        if (actualLength != file.size)
                        {
                            result.Status = LovePlusContentFileStatus.SizeMismatch;
                        }
                        else
                        {
                            if (!verifyHashes)
                            {
                                result.Status = LovePlusContentFileStatus.Available;
                            }
                            else
                            {
                                LovePlusContentValidationCacheFile cached;
                                if (cache.TryGetValue(file.path, out cached) &&
                                    cached.size == actualLength &&
                                    cached.modifiedUtcTicks == information.LastWriteTimeUtc.Ticks &&
                                    cached.expectedSha256 == file.sha256)
                                {
                                    result.ActualSha256 = cached.actualSha256;
                                    result.HashCameFromCache = true;
                                    cachedFileCount++;
                                }
                                else
                                {
                                    var hashedBytes = 0L;
                                    result.ActualSha256 = ComputeSha256(
                                        fullPath,
                                        hashBuffer,
                                        bytesRead =>
                                        {
                                            hashedBytes += bytesRead;
                                            ReportProgress(
                                                progress,
                                                LovePlusContentScanStage.VerifyingFiles,
                                                totalFileCount,
                                                completedFileCount,
                                                totalBytes,
                                                completedBytes + Math.Min(hashedBytes, file.size),
                                                cachedFileCount,
                                                package.id,
                                                file.path);
                                        });
                                }
                                result.Status = result.ActualSha256 == file.sha256
                                    ? LovePlusContentFileStatus.Available
                                    : LovePlusContentFileStatus.HashMismatch;
                                nextCache.files.Add(new LovePlusContentValidationCacheFile
                                {
                                    path = file.path,
                                    size = actualLength,
                                    modifiedUtcTicks = information.LastWriteTimeUtc.Ticks,
                                    expectedSha256 = file.sha256,
                                    actualSha256 = result.ActualSha256
                                });
                            }
                        }
                    }
                    results.Add(result);
                    completedFileCount++;
                    completedBytes += Math.Max(0L, file.size);
                    ReportProgress(
                        progress,
                        LovePlusContentScanStage.VerifyingFiles,
                        totalFileCount,
                        completedFileCount,
                        totalBytes,
                        completedBytes,
                        cachedFileCount,
                        package.id,
                        file.path);
                }
            }
            return results;
        }

        private static List<LovePlusContentPackageResult> BuildPackageResults(
            LovePlusContentCatalog catalog,
            IReadOnlyList<LovePlusContentFileResult> files)
        {
            var ownFilesAvailable = new Dictionary<string, bool>(catalog.packages.Count, StringComparer.Ordinal);
            foreach (var package in catalog.packages)
                ownFilesAvailable[package.id] = true;
            for (var i = 0; i < files.Count; i++)
            {
                var file = files[i];
                if (file.Status != LovePlusContentFileStatus.Available)
                    ownFilesAvailable[file.PackageId] = false;
            }
            var packageById = catalog.packages.ToDictionary(package => package.id);
            var available = new Dictionary<string, bool>();

            bool IsAvailable(string packageId)
            {
                bool value;
                if (available.TryGetValue(packageId, out value))
                {
                    return value;
                }
                value = ownFilesAvailable[packageId] &&
                    packageById[packageId].dependencies.All(IsAvailable);
                available[packageId] = value;
                return value;
            }

            foreach (var package in catalog.packages)
            {
                IsAvailable(package.id);
            }
            var filesByPackage = new Dictionary<string, List<LovePlusContentFileResult>>(catalog.packages.Count, StringComparer.Ordinal);
            foreach (var package in catalog.packages)
                filesByPackage[package.id] = new List<LovePlusContentFileResult>();
            for (var i = 0; i < files.Count; i++)
            {
                var f = files[i];
                if (filesByPackage.TryGetValue(f.PackageId, out var bucket))
                    bucket.Add(f);
            }
            return catalog.packages.Select(package =>
            {
                var dependenciesAvailable = package.dependencies.All(id => available[id]);
                return new LovePlusContentPackageResult
                {
                    Id = package.id,
                    Dependencies = package.dependencies.AsReadOnly(),
                    Files = filesByPackage[package.id].AsReadOnly(),
                    Status = ownFilesAvailable[package.id] && dependenciesAvailable
                        ? LovePlusContentPackageStatus.Available
                        : ownFilesAvailable[package.id]
                            ? LovePlusContentPackageStatus.MissingDependency
                            : LovePlusContentPackageStatus.Unavailable
                };
            }).ToList();
        }

        private const uint StartupScanSnapshotMagic = 0x31534350u; // "PCS1"

        private static bool TryReadStartupScanSnapshot(
            string snapshotPath,
            string resolvedRoot,
            long expectedCatalogLength,
            long expectedCatalogMtimeTicks,
            out LovePlusContentScanResult scan)
        {
            scan = null;
            try
            {
                if (!File.Exists(snapshotPath)) return false;
                using var fs = new FileStream(snapshotPath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
                using var br = new BinaryReader(fs, System.Text.Encoding.UTF8);
                if (br.ReadUInt32() != StartupScanSnapshotMagic) return false;
                if (br.ReadInt64() != expectedCatalogLength || br.ReadInt64() != expectedCatalogMtimeTicks)
                    return false;
                var contentVersion = br.ReadString();

                var dirCount = br.ReadInt32();
                if (dirCount < 0 || dirCount > 65536) return false;
                for (var i = 0; i < dirCount; i++)
                {
                    var dirPath = br.ReadString();
                    var expectedDirMtime = br.ReadInt64();
                    if (!Directory.Exists(dirPath) || Directory.GetLastWriteTimeUtc(dirPath).Ticks != expectedDirMtime)
                        return false;
                }

                var pkgCount = br.ReadInt32();
                if (pkgCount <= 0 || pkgCount > 65536) return false;
                var pkgIds = new string[pkgCount];
                var pkgDeps = new List<string>[pkgCount];
                var pkgFiles = new List<LovePlusContentFileResult>[pkgCount];
                var pkgIndexById = new Dictionary<string, int>(pkgCount, StringComparer.Ordinal);
                for (var i = 0; i < pkgCount; i++)
                {
                    pkgIds[i] = br.ReadString();
                    var depCount = br.ReadInt32();
                    var deps = new List<string>(Math.Max(0, depCount));
                    for (var d = 0; d < depCount; d++)
                        deps.Add(br.ReadString());
                    pkgDeps[i] = deps;
                    pkgFiles[i] = new List<LovePlusContentFileResult>();
                    pkgIndexById[pkgIds[i]] = i;
                }

                var fileCount = br.ReadInt32();
                if (fileCount < 0 || fileCount > 1_000_000) return false;
                var allFiles = new List<LovePlusContentFileResult>(fileCount);
                for (var i = 0; i < fileCount; i++)
                {
                    var pkgIdx = br.ReadInt32();
                    if (pkgIdx < 0 || pkgIdx >= pkgCount) return false;
                    var fileId = br.ReadString();
                    var relPath = br.ReadString();
                    var size = br.ReadInt64();
                    var sha256 = br.ReadString();
                    var fullPath = Path.Combine(resolvedRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
                    var fileRes = new LovePlusContentFileResult
                    {
                        PackageId = pkgIds[pkgIdx],
                        FileId = fileId,
                        RelativePath = relPath,
                        FullPath = fullPath,
                        ExpectedSize = size,
                        ActualSize = size,
                        ExpectedSha256 = sha256,
                        Status = LovePlusContentFileStatus.Available,
                    };
                    allFiles.Add(fileRes);
                    pkgFiles[pkgIdx].Add(fileRes);
                }

                var packages = new List<LovePlusContentPackageResult>(pkgCount);
                for (var i = 0; i < pkgCount; i++)
                {
                    packages.Add(new LovePlusContentPackageResult
                    {
                        Id = pkgIds[i],
                        Dependencies = pkgDeps[i].AsReadOnly(),
                        Files = pkgFiles[i].AsReadOnly(),
                        Status = LovePlusContentPackageStatus.Available,
                    });
                }

                scan = new LovePlusContentScanResult
                {
                    RootPath = resolvedRoot,
                    ContentVersion = contentVersion,
                    Status = LovePlusContentScanStatus.Available,
                    CatalogError = null,
                    Packages = packages,
                    Files = allFiles,
                    ScannedAtUtc = DateTimeOffset.UtcNow,
                };
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void TryWriteStartupScanSnapshot(
            string snapshotPath,
            long catalogLength,
            long catalogMtimeTicks,
            LovePlusContentScanResult scan)
        {
            try
            {
                var cacheDir = Path.GetDirectoryName(snapshotPath);
                if (string.IsNullOrEmpty(cacheDir)) return;
                Directory.CreateDirectory(cacheDir);
                var dirs = new HashSet<string>(StringComparer.Ordinal) { scan.RootPath };
                for (var i = 0; i < scan.Files.Count; i++)
                {
                    var d = Path.GetDirectoryName(scan.Files[i].FullPath);
                    if (!string.IsNullOrEmpty(d))
                        dirs.Add(d);
                }
                var sortedDirs = new List<string>(dirs);
                sortedDirs.Sort(StringComparer.Ordinal);

                var pkgIndexById = new Dictionary<string, int>(scan.Packages.Count, StringComparer.Ordinal);
                for (var i = 0; i < scan.Packages.Count; i++)
                    pkgIndexById[scan.Packages[i].Id] = i;

                var tmpPath = snapshotPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
                using (var bw = new BinaryWriter(fs, System.Text.Encoding.UTF8))
                {
                    bw.Write(StartupScanSnapshotMagic);
                    bw.Write(catalogLength);
                    bw.Write(catalogMtimeTicks);
                    bw.Write(scan.ContentVersion ?? string.Empty);
                    bw.Write(sortedDirs.Count);
                    for (var i = 0; i < sortedDirs.Count; i++)
                    {
                        var d = sortedDirs[i];
                        bw.Write(d);
                        bw.Write(Directory.Exists(d) ? Directory.GetLastWriteTimeUtc(d).Ticks : 0L);
                    }
                    bw.Write(scan.Packages.Count);
                    for (var i = 0; i < scan.Packages.Count; i++)
                    {
                        var p = scan.Packages[i];
                        bw.Write(p.Id ?? string.Empty);
                        bw.Write(p.Dependencies.Count);
                        for (var d = 0; d < p.Dependencies.Count; d++)
                            bw.Write(p.Dependencies[d] ?? string.Empty);
                    }
                    bw.Write(scan.Files.Count);
                    for (var i = 0; i < scan.Files.Count; i++)
                    {
                        var f = scan.Files[i];
                        bw.Write(pkgIndexById[f.PackageId]);
                        bw.Write(f.FileId ?? string.Empty);
                        bw.Write(f.RelativePath ?? string.Empty);
                        bw.Write(f.ExpectedSize);
                        bw.Write(f.ExpectedSha256 ?? string.Empty);
                    }
                }
                if (File.Exists(snapshotPath)) File.Delete(snapshotPath);
                File.Move(tmpPath, snapshotPath);
            }
            catch
            {
            }
        }

        private static void ValidateCatalog(LovePlusContentCatalog catalog, string root)
        {
            if (catalog == null)
            {
                throw new InvalidDataException("Catalog root must be an object.");
            }
            if (catalog.schema != LovePlusContentCatalog.SupportedSchema)
            {
                throw new InvalidDataException("Unsupported catalog schema: " + catalog.schema);
            }
            RequireText(catalog.contentVersion, "contentVersion");
            if (catalog.packages == null || catalog.packages.Count == 0)
            {
                throw new InvalidDataException("Catalog packages must not be empty.");
            }

            var packageIds = new HashSet<string>(StringComparer.Ordinal);
            var paths = new HashSet<string>(StringComparer.Ordinal);
            foreach (var package in catalog.packages)
            {
                if (package == null)
                {
                    throw new InvalidDataException("Catalog package entries must be objects.");
                }
                RequireId(package.id, "package id");
                if (!packageIds.Add(package.id))
                {
                    throw new InvalidDataException("Duplicate package id: " + package.id);
                }
                package.dependencies = package.dependencies ?? new List<string>();
                package.files = package.files ?? new List<LovePlusContentFile>();
                if (package.dependencies.Count != package.dependencies.Distinct().Count())
                {
                    throw new InvalidDataException("Duplicate dependency in package " + package.id);
                }
                var fileIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var file in package.files)
                {
                    if (file == null)
                    {
                        throw new InvalidDataException("Catalog file entries must be objects.");
                    }
                    RequireId(file.id, "file id in " + package.id);
                    if (!fileIds.Add(file.id))
                    {
                        throw new InvalidDataException("Duplicate file id: " + package.id + "/" + file.id);
                    }
                    ResolveSafePath(root, file.path);
                    if (!paths.Add(file.path))
                    {
                        throw new InvalidDataException("Duplicate content path: " + file.path);
                    }
                    if (file.size < 0)
                    {
                        throw new InvalidDataException("Invalid size: " + package.id + "/" + file.id);
                    }
                    if (!IsSha256(file.sha256))
                    {
                        throw new InvalidDataException("Invalid sha256: " + package.id + "/" + file.id);
                    }
                }
            }

            foreach (var package in catalog.packages)
            {
                foreach (var dependency in package.dependencies)
                {
                    RequireId(dependency, "dependency of " + package.id);
                    if (!packageIds.Contains(dependency))
                    {
                        throw new InvalidDataException(
                            "Unknown dependency " + dependency + " in package " + package.id);
                    }
                }
            }
            ValidateDependencyCycles(catalog.packages);
        }

        private static void ValidateDependencyCycles(
            IReadOnlyList<LovePlusContentPackage> packages)
        {
            var byId = packages.ToDictionary(package => package.id);
            var visiting = new HashSet<string>();
            var visited = new HashSet<string>();

            void Visit(string packageId)
            {
                if (visiting.Contains(packageId))
                {
                    throw new InvalidDataException(
                        "Dependency cycle contains package " + packageId);
                }
                if (visited.Contains(packageId))
                {
                    return;
                }
                visiting.Add(packageId);
                foreach (var dependency in byId[packageId].dependencies)
                {
                    Visit(dependency);
                }
                visiting.Remove(packageId);
                visited.Add(packageId);
            }

            foreach (var package in packages)
            {
                Visit(package.id);
            }
        }

        public static string ResolveSafePath(string rootPath, string relativePath)
        {
            RequireText(relativePath, "content path");
            if (Path.IsPathRooted(relativePath) ||
                relativePath.IndexOf('\\') >= 0 ||
                relativePath.Split('/').Any(part =>
                    part.Length == 0 || part == "." || part == "..") ||
                relativePath.Split('/')[0].IndexOf(':') >= 0)
            {
                throw new InvalidDataException("Unsafe content path: " + relativePath);
            }
            var root = Path.GetFullPath(rootPath);
            var path = Path.GetFullPath(Path.Combine(root, relativePath));
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Unsafe content path: " + relativePath);
            }
            return path;
        }

        private static void RequireText(string value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidDataException(field + " must be a non-empty string.");
            }
        }

        private static void RequireId(string value, string field)
        {
            RequireText(value, field);
            if (value.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
            {
                throw new InvalidDataException(field + " contains a reserved character: " + value);
            }
        }

        private static bool IsSha256(string value) =>
            value != null &&
            value.Length == 64 &&
            value.All(character =>
                character >= '0' && character <= '9' ||
                character >= 'a' && character <= 'f');

        private static LovePlusContentValidationCache ReadCache(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }
                var cache = JsonConvert.DeserializeObject<LovePlusContentValidationCache>(
                    File.ReadAllText(path));
                return cache != null &&
                    cache.schema == LovePlusContentValidationCache.SupportedSchema
                    ? cache
                    : null;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException)
            {
                return null;
            }
        }

        private static void TryWriteCache(
            string path,
            LovePlusContentValidationCache cache)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var temporary = path + ".tmp";
                File.WriteAllText(
                    temporary,
                    JsonConvert.SerializeObject(cache, Formatting.Indented) + "\n");
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                File.Move(temporary, path);
            }
            catch (Exception exception) when (
                exception is IOException || exception is UnauthorizedAccessException)
            {
                // Validation remains useful when the cache cannot be persisted.
            }
        }

        private static string ComputeSha256(string path)
        {
            return ComputeSha256(path, null, null);
        }

        private static string ComputeSha256(
            string path,
            byte[] buffer,
            Action<int> onBytesRead)
        {
            using (var stream = File.OpenRead(path))
            using (var algorithm = SHA256.Create())
            {
                if (onBytesRead != null)
                {
                    buffer = buffer ?? new byte[1024 * 1024];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        algorithm.TransformBlock(buffer, 0, read, buffer, 0);
                        onBytesRead(read);
                    }
                    algorithm.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
                    return string.Concat(
                        algorithm.Hash.Select(value => value.ToString("x2")));
                }
                return string.Concat(
                    algorithm.ComputeHash(stream).Select(value => value.ToString("x2")));
            }
        }

        private static void ReportProgress(
            Action<LovePlusContentScanProgress> progress,
            LovePlusContentScanStage stage,
            int totalFileCount,
            int completedFileCount,
            long totalBytes,
            long completedBytes,
            int cachedFileCount,
            string currentPackageId,
            string currentRelativePath)
        {
            progress?.Invoke(new LovePlusContentScanProgress
            {
                Stage = stage,
                TotalFileCount = totalFileCount,
                CompletedFileCount = Math.Min(completedFileCount, totalFileCount),
                TotalBytes = totalBytes,
                CompletedBytes = Math.Min(completedBytes, totalBytes),
                CachedFileCount = cachedFileCount,
                CurrentPackageId = currentPackageId,
                CurrentRelativePath = currentRelativePath
            });
        }
    }

    public sealed class LovePlusExternalContentResolver
    {
        private readonly LovePlusContentScanResult scan;

        public LovePlusExternalContentResolver(LovePlusContentScanResult scanResult)
        {
            scan = scanResult ?? throw new ArgumentNullException(nameof(scanResult));
        }

        public bool TryResolve(
            string packageId,
            string fileId,
            out string fullPath,
            out string error)
        {
            fullPath = null;
            error = null;
            var package = scan.FindPackage(packageId);
            if (package == null)
            {
                error = "Unknown content package: " + packageId;
                return false;
            }
            if (package.Status != LovePlusContentPackageStatus.Available)
            {
                error = "Content package is not available: " + packageId;
                return false;
            }
            var file = scan.FindFile(packageId, fileId);
            if (file == null)
            {
                error = "Unknown content file: " + packageId + "/" + fileId;
                return false;
            }
            if (file.Status != LovePlusContentFileStatus.Available)
            {
                error = "Content file is not available: " + packageId + "/" + fileId;
                return false;
            }
            fullPath = file.FullPath;
            return true;
        }

        public bool TryResolveWithSmokeFallback(
            string packageId,
            string fileId,
            string fallbackPath,
            bool allowFallback,
            out string fullPath,
            out bool usedFallback,
            out string error)
        {
            if (TryResolve(packageId, fileId, out fullPath, out error))
            {
                usedFallback = false;
                return true;
            }
            if (allowFallback && !string.IsNullOrWhiteSpace(fallbackPath) && File.Exists(fallbackPath))
            {
                fullPath = fallbackPath;
                usedFallback = true;
                error = null;
                return true;
            }
            usedFallback = false;
            return false;
        }
    }
}
