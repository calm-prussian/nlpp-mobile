using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.Models
{
    [Serializable]
    public sealed class LovePlusPerformanceCatalog
    {
        public const string SupportedSchema = "loveplus-performance-debug-catalog-v1";

        public string schema;
        public string[] generated_from = Array.Empty<string>();
        public string presentation_file_id;
        public string fashion_file_id;
        public string opening_motion_file_id;
        public LovePlusPerformanceCharacterEntry[] characters =
            Array.Empty<LovePlusPerformanceCharacterEntry>();
        public LovePlusPerformanceVisualVariantEntry[] visual_variants =
            Array.Empty<LovePlusPerformanceVisualVariantEntry>();
        public string[] trace_commands = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusPerformanceCharacterEntry
    {
        public string id;
        public string display_name;
        public int character_axis;
        public int story_girl_axis;
        public string scene;
        public string model_file_id;
        public string source_path;
        public int animation_count;
        public int[] opening_motion_selectors = Array.Empty<int>();
        public LovePlusModelDebugFaceLayers face_layers;
    }

    [Serializable]
    public sealed class LovePlusPerformanceVisualVariantEntry
    {
        public string id;
        public string character_id;
        public string display_name;
        public int selector;
        public int variant;
        public string model_file_id;
        public int animation_count;
        public int[] required_item_selectors = Array.Empty<int>();
        public int required_mp3_equip = -1;
        public string accessory_file_id;
        public int accessory_host_bone_slot;
        public string status;
    }

    public sealed class LovePlusPerformanceModelAsset
    {
        public LovePlusPerformanceCharacterEntry Character { get; internal set; }
        public LovePlusPerformanceVisualVariantEntry Variant { get; internal set; }
        public LovePlusContentFileResult ModelFile { get; internal set; }
        public LovePlusContentFileResult AccessoryFile { get; internal set; }
        public LovePlusContentFileResult EyeWetFile { get; internal set; }
        public LovePlusContentFileResult EyeLightFile { get; internal set; }
        public LovePlusContentFileResult FaceOverlayFile { get; internal set; }

        public bool IsAvailable =>
            IsAvailableFile(ModelFile) &&
            IsAvailableFile(EyeWetFile) &&
            IsAvailableFile(EyeLightFile) &&
            IsAvailableFile(FaceOverlayFile) &&
            (string.IsNullOrEmpty(Variant.accessory_file_id) || IsAvailableFile(AccessoryFile));

        private static bool IsAvailableFile(LovePlusContentFileResult file) =>
            file != null && file.Status == LovePlusContentFileStatus.Available;
    }

    public sealed class LovePlusPerformanceLibrary
    {
        public const string PackageId = "performance-debug";
        public const string CatalogFileId = "performance-catalog";
        public const string ModelPackageId = LovePlusModelDebugLibrary.PackageId;

        private const string BuiltInCatalogResource = "LovePlusDemo/Runtime/performance_catalog";
        private const string BuiltInPresentationResource = "LovePlusDemo/Runtime/unity_presentation_v3";
        private const string BuiltInFashionResource = "LovePlusDemo/Runtime/unity_fashion_v1";
        private const string BuiltInOpeningMotionResource = "LovePlusDemo/Runtime/opening_motion_pack_v1";

        private static string cachedBuiltInCatalogJson;
        private static byte[] cachedBuiltInPresentationBytes;
        private static byte[] cachedBuiltInFashionBytes;
        private static bool cachedBuiltInOpeningPresent;
        private static bool builtInCatalogsPreloaded;
        private static Task<LovePlusCatalogDocument<LovePlusPresentationDocument>> cachedBuiltInPresentationTask;
        private static Task<LovePlusCatalogDocument<LovePlusFashionDocument>> cachedBuiltInFashionTask;

        /// <summary>
        /// Pre-cache built-in pure-JSON engine tables on the Unity main thread
        /// so background startup tasks can construct LovePlusPerformanceLibrary
        /// without invoking Resources.Load off-thread.
        /// </summary>
        public static void PreloadBuiltInCatalogs()
        {
            if (builtInCatalogsPreloaded) return;
            var catAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInCatalogResource);
            if (catAsset != null) cachedBuiltInCatalogJson = catAsset.text;
            var presAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInPresentationResource);
            if (presAsset != null) cachedBuiltInPresentationBytes = presAsset.bytes;
            var fashAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInFashionResource);
            if (fashAsset != null) cachedBuiltInFashionBytes = fashAsset.bytes;
            var openAsset = LovePlusResources.Load<UnityEngine.TextAsset>(BuiltInOpeningMotionResource);
            cachedBuiltInOpeningPresent = openAsset != null;
            builtInCatalogsPreloaded = true;
        }

        /// <summary>
        /// Call on the Unity main thread at startup (Frame 0) to immediately fan out
        /// built-in presentation (8.3 MB) and fashion (2.9 MB) JSON deserialization
        /// across two background worker cores before external content scanning finishes.
        /// </summary>
        public static void BeginPreloadBuiltInDocuments()
        {
            PreloadBuiltInCatalogs();
            if (JsonConvert.DefaultSettings != null)
                return;
            if (cachedBuiltInPresentationTask == null && cachedBuiltInPresentationBytes != null)
            {
                var bytes = cachedBuiltInPresentationBytes;
                cachedBuiltInPresentationTask = Task.Run(() =>
                    LovePlusCatalogDocument<LovePlusPresentationDocument>.Read(
                        bytes, LovePlusPresentationDocument.FromReader));
            }
            if (cachedBuiltInFashionTask == null && cachedBuiltInFashionBytes != null)
            {
                var bytes = cachedBuiltInFashionBytes;
                cachedBuiltInFashionTask = Task.Run(() =>
                    LovePlusCatalogDocument<LovePlusFashionDocument>.Read(
                        bytes, LovePlusFashionDocument.FromReader));
            }
        }

        private readonly LovePlusContentScanResult scan;
        private readonly Dictionary<string, LovePlusPerformanceCharacterEntry> charactersById;
        private readonly Dictionary<string, LovePlusPerformanceVisualVariantEntry> variantsById;
        private readonly bool canReuseDocuments;
        private readonly bool usesBuiltInPresentation;
        private readonly LovePlusCatalogDocument<LovePlusPresentationDocument> presentationSource;
        private readonly LovePlusCatalogDocument<LovePlusFashionDocument> fashionSource;

        private LovePlusPerformanceLibrary(
            LovePlusContentScanResult scan,
            LovePlusPerformanceCatalog catalog,
            LovePlusCatalogDocument<LovePlusPresentationDocument> presentation,
            LovePlusCatalogDocument<LovePlusFashionDocument> fashion,
            bool canReuseDocuments,
            bool usesBuiltInPresentation = false)
        {
            this.canReuseDocuments = canReuseDocuments;
            this.usesBuiltInPresentation = usesBuiltInPresentation;
            this.scan = scan;
            Catalog = catalog;
            presentationSource = presentation;
            fashionSource = fashion;
            Presentation = presentation.Document;
            Fashion = fashion.Document;
            charactersById = catalog.characters.ToDictionary(value => value.id, StringComparer.Ordinal);
            variantsById = catalog.visual_variants.ToDictionary(value => value.id, StringComparer.Ordinal);
        }

        public LovePlusPerformanceCatalog Catalog { get; }
        public LovePlusPresentationDocument Presentation { get; }
        public LovePlusFashionDocument Fashion { get; }
        public IReadOnlyList<LovePlusPerformanceCharacterEntry> Characters => Catalog.characters;
        public IReadOnlyList<LovePlusPerformanceVisualVariantEntry> VisualVariants =>
            Catalog.visual_variants;

        public LovePlusPerformanceCharacterEntry FindCharacter(string id) =>
            id != null && charactersById.TryGetValue(id, out var value) ? value : null;

        public LovePlusPerformanceVisualVariantEntry FindVariant(string id) =>
            id != null && variantsById.TryGetValue(id, out var value) ? value : null;

        public IReadOnlyList<LovePlusPerformanceVisualVariantEntry> VariantsFor(string characterId) =>
            Catalog.visual_variants
                .Where(value => value.character_id == characterId)
                .ToArray();

        public LovePlusPerformanceModelAsset CreateAsset(string characterId, string variantId = null)
        {
            var character = FindCharacter(characterId) ??
                throw new ArgumentOutOfRangeException(nameof(characterId), characterId, "Unknown character.");
            var variant = variantId == null
                ? VariantsFor(characterId).First(value => value.selector < 0)
                : FindVariant(variantId);
            if (variant == null || variant.character_id != character.id)
            {
                throw new InvalidDataException("Performance visual variant does not match the character.");
            }
            return new LovePlusPerformanceModelAsset
            {
                Character = character,
                Variant = variant,
                ModelFile = scan.FindFile(PackageId, variant.model_file_id),
                AccessoryFile = string.IsNullOrEmpty(variant.accessory_file_id)
                    ? null
                    : scan.FindFile(PackageId, variant.accessory_file_id),
                EyeWetFile = scan.FindFile(ModelPackageId, character.face_layers.eye_wet_file_id),
                EyeLightFile = scan.FindFile(ModelPackageId, character.face_layers.eye_light_file_id),
                FaceOverlayFile = scan.FindFile(ModelPackageId, character.face_layers.face_overlay_file_id)
            };
        }

        // APK and external packages may carry different revisions. Reuse only
        // after checking the complete input bytes and the serializer policy.
        public LovePlusPresentationDocument ReadPresentation(byte[] bytes) =>
            LovePlusCatalogDocument<LovePlusPresentationDocument>.Read(bytes,
                LovePlusPresentationDocument.FromReader,
                canReuseDocuments && JsonConvert.DefaultSettings == null ? presentationSource : null).Document;

        public LovePlusPresentationDocument ReadBuiltInPresentationFast()
        {
            if (usesBuiltInPresentation && canReuseDocuments && JsonConvert.DefaultSettings == null)
                return Presentation;
            if (cachedBuiltInPresentationBytes == null)
                throw new InvalidDataException("Built-in unity_presentation_v3 bytes are unavailable.");
            return ReadPresentation(cachedBuiltInPresentationBytes);
        }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusPerformanceLibrary library,
            out string error,
            LovePlusPerformanceLibrary prepared = null)
        {
            library = null;
            error = null;
            if (scan == null)
            {
                error = "Content scan is required.";
                return false;
            }
            var package = scan.FindPackage(PackageId);
            if (package == null || package.Status != LovePlusContentPackageStatus.Available)
            {
                error = "The performance-debug package is unavailable.";
                return false;
            }
            var catalogFile = scan.FindFile(PackageId, CatalogFileId);
            string catalogJson = null;
            if (IsAvailable(catalogFile))
            {
                catalogJson = File.ReadAllText(catalogFile.FullPath);
            }
            else if (!string.IsNullOrEmpty(cachedBuiltInCatalogJson))
            {
                catalogJson = cachedBuiltInCatalogJson;
            }
            if (string.IsNullOrEmpty(catalogJson))
            {
                error = "The performance catalog is unavailable.";
                return false;
            }

            try
            {
                var catalog = LovePlusCatalogJson.Deserialize<LovePlusPerformanceCatalog>(catalogJson);
                Validate(catalog, scan);
                var presentationFile = scan.FindFile(PackageId, catalog.presentation_file_id);
                var fashionFile = scan.FindFile(PackageId, catalog.fashion_file_id);
                var openingFile = scan.FindFile(PackageId, catalog.opening_motion_file_id);
                var hasPresentation = IsAvailable(presentationFile) || cachedBuiltInPresentationBytes != null;
                var hasFashion = IsAvailable(fashionFile) || cachedBuiltInFashionBytes != null;
                var hasOpening = IsAvailable(openingFile) || cachedBuiltInOpeningPresent;
                if (!hasPresentation || !hasFashion || !hasOpening)
                {
                    throw new InvalidDataException("M7 presentation, fashion, or opening mapping is unavailable.");
                }
                // A custom serializer policy may change despite identical JSON.
                // Keep its original parse path instead of assuming equivalence.
                var canReuse = JsonConvert.DefaultSettings == null;
                if (!canReuse || prepared?.canReuseDocuments == false) prepared = null;
                var extPres = IsAvailable(presentationFile);
                var extFash = IsAvailable(fashionFile);

                var presTask = Task.Run(() =>
                {
                    var prepPres = prepared?.presentationSource ??
                                   (canReuse && cachedBuiltInPresentationTask != null
                                       ? cachedBuiltInPresentationTask.GetAwaiter().GetResult()
                                       : null);
                    if (extPres)
                        return LovePlusCatalogDocument<LovePlusPresentationDocument>.Read(
                            presentationFile.FullPath, LovePlusPresentationDocument.FromReader, prepPres);
                    return prepPres ?? LovePlusCatalogDocument<LovePlusPresentationDocument>.Read(
                        cachedBuiltInPresentationBytes, LovePlusPresentationDocument.FromReader);
                });

                var fashTask = Task.Run(() =>
                {
                    var prepFash = prepared?.fashionSource ??
                                   (canReuse && cachedBuiltInFashionTask != null
                                       ? cachedBuiltInFashionTask.GetAwaiter().GetResult()
                                       : null);
                    if (extFash)
                        return LovePlusCatalogDocument<LovePlusFashionDocument>.Read(
                            fashionFile.FullPath, LovePlusFashionDocument.FromReader, prepFash);
                    return prepFash ?? LovePlusCatalogDocument<LovePlusFashionDocument>.Read(
                        cachedBuiltInFashionBytes, LovePlusFashionDocument.FromReader);
                });

                Task.WhenAll(presTask, fashTask).GetAwaiter().GetResult();
                var presentation = presTask.GetAwaiter().GetResult();
                var fashion = fashTask.GetAwaiter().GetResult();
                library = new LovePlusPerformanceLibrary(
                    scan, catalog, presentation, fashion, canReuse, usesBuiltInPresentation: !extPres);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is FormatException ||
                exception is InvalidDataException)
            {
                error = exception.Message;
                return false;
            }
        }

        private static void Validate(
            LovePlusPerformanceCatalog catalog,
            LovePlusContentScanResult scan)
        {
            if (catalog == null || catalog.schema != LovePlusPerformanceCatalog.SupportedSchema)
            {
                throw new InvalidDataException("Unsupported performance debug catalog schema.");
            }
            if (catalog.characters == null || catalog.characters.Length != 3 ||
                catalog.visual_variants == null || catalog.visual_variants.Length != 3 ||
                catalog.trace_commands == null || catalog.trace_commands.Length < 8)
            {
                throw new InvalidDataException("Performance debug catalog has an invalid row count.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var axes = new HashSet<int>();
            foreach (var character in catalog.characters)
            {
                if (character == null || string.IsNullOrWhiteSpace(character.id) ||
                    !ids.Add(character.id) || !axes.Add(character.character_axis) ||
                    character.character_axis < 0 || character.character_axis > 2 ||
                    character.story_girl_axis < 0 || character.story_girl_axis > 2 ||
                    string.IsNullOrWhiteSpace(character.model_file_id) ||
                    character.animation_count < 50 ||
                    character.opening_motion_selectors == null ||
                    character.opening_motion_selectors.Length < 10 ||
                    character.face_layers == null)
                {
                    throw new InvalidDataException("Performance character contract is invalid.");
                }
            }
            if (!ids.SetEquals(new[] { "manaka", "rinko", "nene" }) ||
                !axes.SetEquals(new[] { 0, 1, 2 }))
            {
                throw new InvalidDataException("Performance character axes are invalid.");
            }
            var variantIds = new HashSet<string>(StringComparer.Ordinal);
            var baselineCharacters = new HashSet<string>(StringComparer.Ordinal);
            foreach (var variant in catalog.visual_variants)
            {
                if (variant == null || string.IsNullOrWhiteSpace(variant.id) ||
                    !variantIds.Add(variant.id) || !ids.Contains(variant.character_id) ||
                    string.IsNullOrWhiteSpace(variant.model_file_id) ||
                    variant.required_item_selectors == null ||
                    variant.selector != -1 ||
                    variant.required_item_selectors.Length != 0 ||
                    variant.required_mp3_equip != -1 ||
                    !string.IsNullOrEmpty(variant.accessory_file_id) ||
                    variant.accessory_host_bone_slot != -1 ||
                    variant.status != "baseline" ||
                    !IsAvailable(scan.FindFile(PackageId, variant.model_file_id)) ||
                    variant.model_file_id != catalog.characters.First(
                        value => value.id == variant.character_id).model_file_id)
                {
                    throw new InvalidDataException("Performance visual variant contract is invalid.");
                }
                baselineCharacters.Add(variant.character_id);
            }
            if (!baselineCharacters.SetEquals(ids))
            {
                throw new InvalidDataException(
                    "Each performance character requires one baseline visual.");
            }
        }

        private static bool IsAvailable(LovePlusContentFileResult file) =>
            file != null && file.Status == LovePlusContentFileStatus.Available;
    }
}
