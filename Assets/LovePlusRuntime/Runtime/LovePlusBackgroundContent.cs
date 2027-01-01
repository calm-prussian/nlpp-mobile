using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusBackgroundAssetDocument
    {
        public const string Schema = "loveplus-background-assets-v1";

        public string schema;
        public int asset_count;
        public long total_bytes;
        public string orientation;
        public string source_contract_schema;
        public LovePlusBackgroundAssetData[] assets = Array.Empty<LovePlusBackgroundAssetData>();

        public static LovePlusBackgroundAssetDocument FromJson(string json)
        {
            LovePlusBackgroundAssetDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusBackgroundAssetDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException("LovePlus background asset JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema ||
                document.assets == null || document.assets.Length != document.asset_count ||
                document.asset_count != 1310 ||
                (document.orientation != "rotate_90_degrees_clockwise_at_runtime" &&
                 document.orientation != "upright"))
            {
                throw new FormatException("LovePlus background assets do not match the verified layout.");
            }
            var ids = new HashSet<uint>();
            var paths = new HashSet<string>(StringComparer.Ordinal);
            long bytes = 0;
            foreach (var asset in document.assets)
            {
                if (asset == null || asset.bytes <= 0 ||
                    string.IsNullOrWhiteSpace(asset.path) ||
                    !IsSha256(asset.sha256) ||
                    !ids.Add(asset.resource_id) || !paths.Add(asset.path))
                {
                    throw new FormatException("LovePlus background assets contain an invalid row.");
                }
                bytes = checked(bytes + asset.bytes);
            }
            if (bytes != document.total_bytes)
            {
                throw new FormatException("LovePlus background asset byte count does not match its rows.");
            }
            return document;
        }

        private static bool IsSha256(string value) =>
            value != null && value.Length == 64 && value.All(character =>
                character >= '0' && character <= '9' ||
                character >= 'a' && character <= 'f');
    }

    [Serializable]
    public sealed class LovePlusBackgroundAssetData
    {
        public uint resource_id;
        public string resource_id_hex;
        public string path;
        public long bytes;
        public string sha256;
    }

    [Serializable]
    public sealed class LovePlusBackgroundAllAssetDocument
    {
        public const string Schema = "loveplus-background-all-assets-v1";
        public const int VerifiedRuntimeMappedCount = 1310;
        public const int VerifiedV10ExtraCandidateCount = 129;
        public const int VerifiedV11ExtraCandidateCount = 136;

        public string schema;
        public int asset_count;
        public int runtime_mapped_count;
        public int extra_candidate_count;
        public long total_bytes;
        public string orientation;
        public string selection_rule;
        public LovePlusBackgroundAllAssetData[] assets =
            Array.Empty<LovePlusBackgroundAllAssetData>();

        public static LovePlusBackgroundAllAssetDocument FromJson(string json)
        {
            LovePlusBackgroundAllAssetDocument document;
            try
            {
                document = JsonConvert.DeserializeObject<LovePlusBackgroundAllAssetDocument>(json);
            }
            catch (JsonException exception)
            {
                throw new FormatException(
                    "LovePlus complete background asset JSON is malformed.", exception);
            }
            if (document == null || document.schema != Schema ||
                document.runtime_mapped_count != VerifiedRuntimeMappedCount ||
                (document.extra_candidate_count != VerifiedV10ExtraCandidateCount &&
                 document.extra_candidate_count != VerifiedV11ExtraCandidateCount) ||
                document.asset_count != document.runtime_mapped_count + document.extra_candidate_count ||
                document.assets == null || document.assets.Length != document.asset_count ||
                (document.orientation != "rotate_90_degrees_clockwise_at_runtime" &&
                 document.orientation != "upright"))
            {
                throw new FormatException(
                    "LovePlus complete background assets do not match the verified layout.");
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var contentPaths = new HashSet<string>(StringComparer.Ordinal);
            var runtimeResourceIds = new HashSet<uint>();
            long bytes = 0;
            var runtimeMapped = 0;
            foreach (var asset in document.assets)
            {
                var packageMatches = asset != null &&
                    (asset.runtime_mapped &&
                        asset.content_package_id == LovePlusBackgroundContentLibrary.ImagesPackageId &&
                        asset.content_path.StartsWith(
                            LovePlusBackgroundContentLibrary.ContentPathPrefix,
                            StringComparison.Ordinal) &&
                        asset.resource_id != 0 &&
                        runtimeResourceIds.Add(asset.resource_id) ||
                     !asset.runtime_mapped &&
                        asset.content_package_id ==
                            LovePlusBackgroundContentLibrary.ExtraImagesPackageId &&
                        asset.content_path.StartsWith(
                            LovePlusBackgroundContentLibrary.ExtraContentPathPrefix,
                            StringComparison.Ordinal) && asset.resource_id == 0);
                if (asset == null || asset.bytes <= 0 ||
                    string.IsNullOrWhiteSpace(asset.id) ||
                    string.IsNullOrWhiteSpace(asset.filename) ||
                    string.IsNullOrWhiteSpace(asset.source) ||
                    !IsSha256(asset.sha256) || !packageMatches ||
                    !ids.Add(asset.id) || !contentPaths.Add(asset.content_path))
                {
                    throw new FormatException(
                        "LovePlus complete background assets contain an invalid row.");
                }
                runtimeMapped += asset.runtime_mapped ? 1 : 0;
                bytes = checked(bytes + asset.bytes);
            }
            var extraCandidates = document.assets.Length - runtimeMapped;
            if (bytes != document.total_bytes ||
                runtimeMapped != document.runtime_mapped_count ||
                extraCandidates != document.extra_candidate_count)
            {
                throw new FormatException(
                    "LovePlus complete background asset totals do not match the rows.");
            }
            return document;
        }

        private static bool IsSha256(string value) =>
            value != null && value.Length == 64 && value.All(character =>
                character >= '0' && character <= '9' ||
                character >= 'a' && character <= 'f');
    }

    [Serializable]
    public sealed class LovePlusBackgroundAllAssetData
    {
        public string id;
        public string filename;
        public string source;
        public string content_package_id;
        public string content_path;
        public long bytes;
        public string sha256;
        public bool runtime_mapped;
        public uint resource_id;
        public string resource_id_hex;
    }

    public enum LovePlusBackgroundAssetStatus
    {
        Available,
        NoStaticImage,
        DynamicSpecial,
        Missing,
        Corrupt,
        Unresolved
    }

    public sealed class LovePlusBackgroundInspection
    {
        internal LovePlusBackgroundInspection(
            LovePlusBackgroundResolution resolution,
            LovePlusBackgroundAssetStatus status,
            LovePlusBackgroundAssetData asset,
            LovePlusContentFileResult contentFile,
            string detail)
        {
            Resolution = resolution;
            Status = status;
            Asset = asset;
            ContentFile = contentFile;
            Detail = detail;
        }

        public LovePlusBackgroundResolution Resolution { get; }
        public LovePlusBackgroundAssetStatus Status { get; }
        public LovePlusBackgroundAssetData Asset { get; }
        public LovePlusContentFileResult ContentFile { get; }
        public string Detail { get; }
        public string FullPath => ContentFile?.FullPath;
    }

    public sealed class LovePlusBackgroundAllInspection
    {
        internal LovePlusBackgroundAllInspection(
            LovePlusBackgroundAllAssetData asset,
            LovePlusBackgroundAssetStatus status,
            LovePlusContentFileResult contentFile,
            string detail)
        {
            Asset = asset;
            Status = status;
            ContentFile = contentFile;
            Detail = detail;
        }

        public LovePlusBackgroundAllAssetData Asset { get; }
        public LovePlusBackgroundAssetStatus Status { get; }
        public LovePlusContentFileResult ContentFile { get; }
        public string Detail { get; }
        public string FullPath => ContentFile?.FullPath;
    }

    /// <summary>Joins native background selection data to individually verified external JPEGs.</summary>
    public sealed class LovePlusBackgroundContentLibrary
    {
        public const string DataPackageId = "background-data";
        public const string ImagesPackageId = "background-images";
        public const string ExtraImagesPackageId = "background-extra-images";

        private const string BuiltInBackgroundContractResource = "LovePlusDemo/Runtime/unity_backgrounds_v1";
        private static string cachedBuiltInBackgroundContractJson;
        private static bool builtInCatalogsPreloaded;

        public static void PreloadBuiltInCatalogs()
        {
            if (builtInCatalogsPreloaded) return;
            var asset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInBackgroundContractResource);
            if (asset != null) cachedBuiltInBackgroundContractJson = asset.text;
            builtInCatalogsPreloaded = true;
        }

        public const string ContractFileId = "background-contract";
        public const string AssetsFileId = "background-assets";
        public const string AllAssetsFileId = "background-all-assets";
        public const string SourcePathPrefix = "resource/backgrounds/source_jpeg/";
        public const string ContentPathPrefix = "backgrounds/source_jpeg/";
        public const string ExtraContentPathPrefix = "backgrounds/extra_source_jpeg/";

        private readonly Dictionary<uint, LovePlusBackgroundAssetData> assetsByResourceId;
        private readonly Dictionary<string, LovePlusContentFileResult> filesByRelativePath;

        private LovePlusBackgroundContentLibrary(
            LovePlusBackgroundDocument document,
            LovePlusBackgroundAssetDocument assetDocument,
            LovePlusBackgroundAllAssetDocument allAssetDocument,
            LovePlusContentScanResult scan)
        {
            Document = document;
            AssetDocument = assetDocument;
            AllAssetDocument = allAssetDocument;
            assetsByResourceId = assetDocument.assets.ToDictionary(asset => asset.resource_id);
            filesByRelativePath = scan.Files.ToDictionary(file => file.RelativePath, StringComparer.Ordinal);
            ValidateBindings();
        }

        public LovePlusBackgroundDocument Document { get; }
        public LovePlusBackgroundAssetDocument AssetDocument { get; }
        public LovePlusBackgroundAllAssetDocument AllAssetDocument { get; private set; }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusBackgroundContentLibrary library,
            out string error)
        {
            library = null;
            error = null;
            if (scan == null)
            {
                error = "Content scan is missing.";
                return false;
            }
            var resolver = new LovePlusExternalContentResolver(scan);
            string contractJson = null;
            if (resolver.TryResolve(DataPackageId, ContractFileId, out var contractPath, out _))
            {
                contractJson = File.ReadAllText(contractPath);
            }
            else if (!string.IsNullOrEmpty(cachedBuiltInBackgroundContractJson))
            {
                contractJson = cachedBuiltInBackgroundContractJson;
            }
            else
            {
                var asset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInBackgroundContractResource);
                if (asset != null) contractJson = cachedBuiltInBackgroundContractJson = asset.text;
            }
            if (string.IsNullOrEmpty(contractJson))
            {
                error = "Background contract is unavailable.";
                return false;
            }
            if (!resolver.TryResolve(DataPackageId, AssetsFileId, out var assetsPath, out error))
            {
                return false;
            }
            try
            {
                LovePlusBackgroundAllAssetDocument allAssets = null;
                if (resolver.TryResolve(
                        DataPackageId, AllAssetsFileId, out var allAssetsPath, out _))
                {
                    try
                    {
                        allAssets = LovePlusBackgroundAllAssetDocument.FromJson(
                            File.ReadAllText(allAssetsPath));
                    }
                    catch (Exception allAssetsException) when (
                        allAssetsException is IOException ||
                        allAssetsException is UnauthorizedAccessException ||
                        allAssetsException is FormatException ||
                        allAssetsException is InvalidOperationException)
                    {
                        UnityEngine.Debug.LogWarning(
                            "LOVEPLUS_BACKGROUND_ALL_ASSETS_SKIPPED: " + allAssetsException.Message);
                        allAssets = null;
                    }
                }
                library = new LovePlusBackgroundContentLibrary(
                    LovePlusBackgroundDocument.FromJson(contractJson),
                    LovePlusBackgroundAssetDocument.FromJson(File.ReadAllText(assetsPath)),
                    allAssets,
                    scan);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is FormatException ||
                exception is InvalidOperationException)
            {
                error = exception.Message;
                return false;
            }
        }

        public LovePlusBackgroundInspection Inspect(
            uint requestedSelector,
            uint optionMask,
            uint runtimeContextMask,
            LovePlusBackgroundRuntimeState runtimeState)
        {
            if (!Document.TryResolve(
                    requestedSelector, optionMask, runtimeContextMask,
                    runtimeState, out var resolution))
            {
                return new LovePlusBackgroundInspection(
                    null, LovePlusBackgroundAssetStatus.Unresolved, null, null,
                    "Selector needs runtime state or has no matching background row.");
            }

            var resource = resolution.Resource;
            if (resource.status == "no_static_image")
            {
                return new LovePlusBackgroundInspection(
                    resolution, LovePlusBackgroundAssetStatus.NoStaticImage,
                    null, null, "The native resource row intentionally has no static image.");
            }
            if (resource.status == "dynamic_special" ||
                resource.status == "dynamic_resource_reference")
            {
                return new LovePlusBackgroundInspection(
                    resolution, LovePlusBackgroundAssetStatus.DynamicSpecial,
                    null, null,
                    resource.status == "dynamic_special"
                        ? "The native dynamic renderer is not implemented."
                        : "The resource is a dynamic reference, not a static JPEG.");
            }
            if (resource.status != "static_jpeg" ||
                !assetsByResourceId.TryGetValue(resource.image_resource_id, out var asset))
            {
                return new LovePlusBackgroundInspection(
                    resolution, LovePlusBackgroundAssetStatus.Unresolved,
                    null, null, "Static resource binding is missing from the recovered asset manifest.");
            }

            var relativePath = ContentPathFor(asset);
            if (!filesByRelativePath.TryGetValue(relativePath, out var contentFile))
            {
                return new LovePlusBackgroundInspection(
                    resolution, LovePlusBackgroundAssetStatus.Missing,
                    asset, contentFile, "The expected external JPEG is missing.");
            }
            var fileStatus = AssetStatusForFileStatus(contentFile.Status);
            if (fileStatus == LovePlusBackgroundAssetStatus.Missing)
            {
                return new LovePlusBackgroundInspection(
                    resolution, fileStatus, asset, contentFile,
                    "The expected external JPEG is missing.");
            }
            if (fileStatus != LovePlusBackgroundAssetStatus.Available)
            {
                return new LovePlusBackgroundInspection(
                    resolution, fileStatus,
                    asset, contentFile,
                    "The external JPEG size or SHA-256 does not match the manifest.");
            }
            return new LovePlusBackgroundInspection(
                resolution, LovePlusBackgroundAssetStatus.Available,
                asset, contentFile, "The external JPEG is verified and ready to decode.");
        }

        public LovePlusBackgroundAllInspection InspectAll(
            LovePlusBackgroundAllAssetData asset)
        {
            if (asset == null || AllAssetDocument == null ||
                !AllAssetDocument.assets.Contains(asset))
            {
                throw new ArgumentException(
                    "Complete background asset is not part of this library.", nameof(asset));
            }
            if (!filesByRelativePath.TryGetValue(asset.content_path, out var contentFile))
            {
                return new LovePlusBackgroundAllInspection(
                    asset, LovePlusBackgroundAssetStatus.Missing, null,
                    "The expected gallery JPEG is absent from the external catalog.");
            }
            var status = AssetStatusForFileStatus(contentFile.Status);
            return new LovePlusBackgroundAllInspection(
                asset,
                status,
                contentFile,
                status == LovePlusBackgroundAssetStatus.Available
                    ? "The gallery JPEG is verified and ready to decode."
                    : status == LovePlusBackgroundAssetStatus.Missing
                        ? "The expected gallery JPEG is missing."
                        : "The gallery JPEG size or SHA-256 does not match the manifest.");
        }

        public bool TryGetVerifiedImagePath(
            uint imageResourceId,
            out string fullPath)
        {
            fullPath = null;
            if (!assetsByResourceId.TryGetValue(imageResourceId, out var asset) ||
                !filesByRelativePath.TryGetValue(
                    ContentPathFor(asset), out var contentFile) ||
                AssetStatusForFileStatus(contentFile.Status) !=
                    LovePlusBackgroundAssetStatus.Available)
            {
                return false;
            }
            fullPath = contentFile.FullPath;
            return !string.IsNullOrWhiteSpace(fullPath);
        }

        public static LovePlusBackgroundAssetStatus AssetStatusForFileStatus(
            LovePlusContentFileStatus status)
        {
            switch (status)
            {
                case LovePlusContentFileStatus.Available:
                    return LovePlusBackgroundAssetStatus.Available;
                case LovePlusContentFileStatus.Missing:
                    return LovePlusBackgroundAssetStatus.Missing;
                case LovePlusContentFileStatus.SizeMismatch:
                case LovePlusContentFileStatus.HashMismatch:
                    return LovePlusBackgroundAssetStatus.Corrupt;
                default:
                    throw new ArgumentOutOfRangeException(nameof(status));
            }
        }

        public static string ContentPathFor(LovePlusBackgroundAssetData asset)
        {
            if (asset == null || string.IsNullOrEmpty(asset.path) ||
                !asset.path.StartsWith(SourcePathPrefix, StringComparison.Ordinal))
            {
                throw new FormatException("Background asset path is outside the recovered JPEG root.");
            }
            return ContentPathPrefix + asset.path.Substring(SourcePathPrefix.Length);
        }

        private void ValidateBindings()
        {
            foreach (var asset in AssetDocument.assets)
            {
                var contentPath = ContentPathFor(asset);
                if (!filesByRelativePath.TryGetValue(contentPath, out var file) ||
                    file.PackageId != ImagesPackageId ||
                    file.ExpectedSize != asset.bytes ||
                    file.ExpectedSha256 != asset.sha256)
                {
                    throw new FormatException(
                        "External background catalog diverges from asset manifest: " + contentPath);
                }
            }
            foreach (var resource in Document.resource_rows.Where(
                         value => value.status == "static_jpeg"))
            {
                if (!assetsByResourceId.TryGetValue(resource.image_resource_id, out var asset) ||
                    !asset.path.EndsWith("/" + resource.asset, StringComparison.Ordinal))
                {
                    throw new FormatException(
                        "Background resource row diverges from asset manifest: " +
                        resource.background_id);
                }
            }
            if (AllAssetDocument == null)
            {
                return;
            }
            try
            {
                ValidateAllAssetBindings();
            }
            catch (Exception allAssetsException) when (
                allAssetsException is FormatException ||
                allAssetsException is ArgumentException ||
                allAssetsException is InvalidOperationException)
            {
                UnityEngine.Debug.LogWarning(
                    "LOVEPLUS_BACKGROUND_ALL_ASSETS_SKIPPED: " + allAssetsException.Message);
                AllAssetDocument = null;
            }
        }

        private void ValidateAllAssetBindings()
        {
            foreach (var asset in AllAssetDocument.assets)
            {
                if (!filesByRelativePath.TryGetValue(asset.content_path, out var file) ||
                    file.PackageId != asset.content_package_id ||
                    file.ExpectedSize != asset.bytes ||
                    file.ExpectedSha256 != asset.sha256)
                {
                    throw new FormatException(
                        "External complete background catalog diverges from manifest: " +
                        asset.content_path);
                }
            }
            var allRuntimeAssets = AllAssetDocument.assets
                .Where(asset => asset.runtime_mapped)
                .ToDictionary(asset => asset.resource_id);
            foreach (var asset in AssetDocument.assets)
            {
                if (!allRuntimeAssets.TryGetValue(asset.resource_id, out var allAsset) ||
                    allAsset.content_path != ContentPathFor(asset) ||
                    allAsset.bytes != asset.bytes || allAsset.sha256 != asset.sha256)
                {
                    throw new FormatException(
                        "Complete background gallery diverges from runtime asset: " +
                        asset.resource_id);
                }
            }
        }
    }
}
