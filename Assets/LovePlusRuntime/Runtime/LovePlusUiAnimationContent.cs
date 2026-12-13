using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using LovePlus.Content;
using Newtonsoft.Json;

namespace LovePlus.UiAnimation
{
    [Serializable]
    public sealed class LovePlusUiAnimationCatalog
    {
        public const string SupportedSchema = "loveplus-ui-animation-debug-catalog-v2";

        public string schema;
        public string store_file_id;
        public string store_magic;
        public long store_size;
        public string[] source_roots = Array.Empty<string>();
        public int animation_count;
        public int layout_count;
        public int texture_count;
        public Dictionary<string, int> layout_match_counts = new Dictionary<string, int>();
        public string[] supported_tags = Array.Empty<string>();
        public string[] known_unsupported_tags = Array.Empty<string>();
        public string[] supported_curves = Array.Empty<string>();
        public LovePlusUiAnimationSampleEntry[] samples = Array.Empty<LovePlusUiAnimationSampleEntry>();
        public LovePlusUiPackedTextureEntry[] textures = Array.Empty<LovePlusUiPackedTextureEntry>();
    }

    [Serializable]
    public sealed class LovePlusUiAnimationSampleEntry
    {
        public string id;
        public string display_name;
        public string category;
        public string source;
        public string layout_source;
        public string layout_match;
        public float layout_match_score;
        public string texture_prefix;
        public long layout_offset;
        public int layout_length;
        public long animation_offset;
        public int animation_length;
        public int frame_count;
        public bool loop;
        public int pane_count;
        public int entry_count;
        public int channel_count;
        public string[] tags = Array.Empty<string>();
        public string[] curves = Array.Empty<string>();
        public string[] unsupported_tags = Array.Empty<string>();
        public string[] unsupported_curves = Array.Empty<string>();
    }

    [Serializable]
    public sealed class LovePlusUiPackedTextureEntry
    {
        public string key;
        public long offset;
        public int length;
    }

    [Serializable]
    public sealed class LovePlusUiLayoutDocument
    {
        public const string SupportedSchema = "loveplus-ui-layout-v1";

        public string schema;
        public string source;
        public float canvas_width;
        public float canvas_height;
        public string[] textures = Array.Empty<string>();
        public LovePlusUiPaneData[] panes = Array.Empty<LovePlusUiPaneData>();
    }

    [Serializable]
    public sealed class LovePlusUiPaneData
    {
        public string name;
        public string type;
        public string parent;
        public bool visible;
        public int alpha;
        // Legacy layout catalogs omitted this flag. Title's regenerated
        // layouts preserve the original pane's child-alpha propagation bit.
        public bool inherit_alpha = true;
        public int color_r = 255;
        public int color_g = 255;
        public int color_b = 255;
        public int color_a = 255;
        public int color_tr_r = 255;
        public int color_tr_g = 255;
        public int color_tr_b = 255;
        public int color_tr_a = 255;
        public int color_bl_r = 255;
        public int color_bl_g = 255;
        public int color_bl_b = 255;
        public int color_bl_a = 255;
        public int color_br_r = 255;
        public int color_br_g = 255;
        public int color_br_b = 255;
        public int color_br_a = 255;
        public string origin_x = "Center";
        public string origin_y = "Center";
        public string parent_origin_x = "Center";
        public string parent_origin_y = "Center";
        public float x;
        public float y;
        public float z;
        public float rotation_z;
        public float scale_x = 1f;
        public float scale_y = 1f;
        public float width;
        public float height;
        public string material;
        public string default_texture;
    }

    [Serializable]
    public sealed class LovePlusBclanDocument
    {
        public string format;
        public LovePlusBclanSections sections;
    }

    [Serializable]
    public sealed class LovePlusBclanSections
    {
        public LovePlusBclanPatSection pat1;
        public LovePlusBclanPaiSection pai1;
    }

    [Serializable]
    public sealed class LovePlusBclanPatSection
    {
        public string name;
        public int start_frame;
        public int end_frame;
    }

    [Serializable]
    public sealed class LovePlusBclanPaiSection
    {
        public int frame_size;
        public bool loop;
        public string[] textures = Array.Empty<string>();
        public LovePlusBclanEntry[] entries = Array.Empty<LovePlusBclanEntry>();
    }

    [Serializable]
    public sealed class LovePlusBclanEntry
    {
        public string name;
        public int target;
        public string target_name;
        public LovePlusBclanTag[] tags = Array.Empty<LovePlusBclanTag>();
    }

    [Serializable]
    public sealed class LovePlusBclanTag
    {
        public string tag;
        public string type;
        public LovePlusBclanChannel[] entries = Array.Empty<LovePlusBclanChannel>();
    }

    [Serializable]
    public sealed class LovePlusBclanChannel
    {
        public int index;
        public int target;
        public string target_name;
        public int curve_type;
        public string curve_name;
        public LovePlusBclanKeyframe[] keyframes = Array.Empty<LovePlusBclanKeyframe>();
    }

    [Serializable]
    public sealed class LovePlusBclanKeyframe
    {
        public float frame;
        public float value;
        public float slope;
    }

    public sealed class LovePlusUiAnimationAsset
    {
        private readonly LovePlusUiAnimationLibrary library;

        internal LovePlusUiAnimationAsset(
            LovePlusUiAnimationLibrary owner,
            LovePlusUiAnimationSampleEntry sample,
            LovePlusUiLayoutDocument layout,
            LovePlusBclanDocument animation)
        {
            library = owner;
            Sample = sample;
            Layout = layout;
            Animation = animation;
        }

        public LovePlusUiAnimationSampleEntry Sample { get; }
        public LovePlusUiLayoutDocument Layout { get; }
        public LovePlusBclanDocument Animation { get; }

        public bool TryReadTexture(string fileName, out byte[] bytes) =>
            library.TryReadTexture(Sample, fileName, out bytes);
    }

    public sealed class LovePlusUiAnimationLibrary
    {
        public const string PackageId = "ui-animation-debug";
        public const string CatalogFileId = "ui-animation-catalog";

        private readonly Dictionary<string, LovePlusUiAnimationSampleEntry> samplesById;
        private readonly Dictionary<string, LovePlusUiPackedTextureEntry> texturesByKey;
        private readonly Dictionary<string, LovePlusUiPackedTextureEntry> uniqueTexturesByName;
        private readonly string storePath;

        private LovePlusUiAnimationLibrary(
            LovePlusUiAnimationCatalog catalog,
            string packedStorePath)
        {
            Catalog = catalog;
            storePath = packedStorePath;
            samplesById = catalog.samples.ToDictionary(value => value.id, StringComparer.Ordinal);
            texturesByKey = catalog.textures.ToDictionary(
                value => NormalizeKey(value.key), StringComparer.OrdinalIgnoreCase);
            uniqueTexturesByName = BuildUniqueTextureNames(catalog.textures);
        }

        public LovePlusUiAnimationCatalog Catalog { get; }
        public IReadOnlyList<LovePlusUiAnimationSampleEntry> Samples => Catalog.samples;

        public LovePlusUiAnimationSampleEntry FindSample(string id) =>
            id != null && samplesById.TryGetValue(id, out var value) ? value : null;

        public bool TryLoad(
            string id,
            out LovePlusUiAnimationAsset asset,
            out string error)
        {
            asset = null;
            error = null;
            var sample = FindSample(id);
            if (sample == null)
            {
                error = "UI animation is not in the catalog: " + id;
                return false;
            }
            try
            {
                var layout = JsonConvert.DeserializeObject<LovePlusUiLayoutDocument>(
                    ReadText(sample.layout_offset, sample.layout_length));
                var animation = JsonConvert.DeserializeObject<LovePlusBclanDocument>(
                    ReadText(sample.animation_offset, sample.animation_length));
                ValidateAsset(sample, layout, animation);
                asset = new LovePlusUiAnimationAsset(this, sample, layout, animation);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is ArgumentException ||
                exception is OverflowException)
            {
                error = exception.Message;
                return false;
            }
        }

        internal bool TryReadTexture(
            LovePlusUiAnimationSampleEntry sample,
            string fileName,
            out byte[] bytes)
        {
            bytes = null;
            if (sample == null || string.IsNullOrWhiteSpace(fileName))
            {
                return false;
            }
            var pngName = Path.ChangeExtension(fileName, ".png").Replace('\\', '/');
            var localName = Path.GetFileName(pngName);
            var exactKey = NormalizeKey((sample.texture_prefix ?? string.Empty) + localName);
            if (!texturesByKey.TryGetValue(exactKey, out var entry) &&
                !uniqueTexturesByName.TryGetValue(localName, out entry))
            {
                return false;
            }
            try
            {
                bytes = ReadBytes(entry.offset, entry.length);
                return true;
            }
            catch (IOException)
            {
                bytes = null;
                return false;
            }
        }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusUiAnimationLibrary library,
            out string error)
        {
            library = null;
            error = null;
            if (scan?.FindPackage(PackageId)?.Status != LovePlusContentPackageStatus.Available)
            {
                error = "The ui-animation-debug package is unavailable.";
                return false;
            }
            try
            {
                var catalogFile = RequireFile(scan, CatalogFileId);
                var catalog = JsonConvert.DeserializeObject<LovePlusUiAnimationCatalog>(
                    File.ReadAllText(catalogFile.FullPath));
                ValidateCatalog(catalog);
                var storeFile = RequireFile(scan, catalog.store_file_id);
                ValidateStore(catalog, storeFile.FullPath);
                library = new LovePlusUiAnimationLibrary(catalog, storeFile.FullPath);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is ArgumentException ||
                exception is OverflowException)
            {
                error = exception.Message;
                return false;
            }
        }

        private string ReadText(long offset, int length) =>
            Encoding.UTF8.GetString(ReadBytes(offset, length));

        private byte[] ReadBytes(long offset, int length)
        {
            if (offset < 0L || length <= 0 || offset > Catalog.store_size - length)
            {
                throw new InvalidDataException("UI packed range is outside the asset store.");
            }
            var bytes = new byte[length];
            using (var stream = new FileStream(
                storePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.RandomAccess))
            {
                stream.Seek(offset, SeekOrigin.Begin);
                var read = 0;
                while (read < bytes.Length)
                {
                    var count = stream.Read(bytes, read, bytes.Length - read);
                    if (count <= 0)
                    {
                        throw new EndOfStreamException("UI packed asset ended unexpectedly.");
                    }
                    read += count;
                }
            }
            return bytes;
        }

        private static Dictionary<string, LovePlusUiPackedTextureEntry> BuildUniqueTextureNames(
            IEnumerable<LovePlusUiPackedTextureEntry> entries)
        {
            var result = new Dictionary<string, LovePlusUiPackedTextureEntry>(
                StringComparer.OrdinalIgnoreCase);
            var repeated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                var name = Path.GetFileName(entry.key);
                if (result.ContainsKey(name))
                {
                    repeated.Add(name);
                }
                else
                {
                    result[name] = entry;
                }
            }
            foreach (var name in repeated)
            {
                result.Remove(name);
            }
            return result;
        }

        private static string NormalizeKey(string value) =>
            (value ?? string.Empty).Replace('\\', '/').TrimStart('/');

        private static LovePlusContentFileResult RequireFile(
            LovePlusContentScanResult scan,
            string fileId)
        {
            var file = scan.FindFile(PackageId, fileId);
            if (file == null || file.Status != LovePlusContentFileStatus.Available)
            {
                throw new InvalidDataException("UI animation content file is unavailable: " + fileId);
            }
            return file;
        }

        private static void ValidateCatalog(LovePlusUiAnimationCatalog catalog)
        {
            if (catalog == null || catalog.schema != LovePlusUiAnimationCatalog.SupportedSchema ||
                string.IsNullOrWhiteSpace(catalog.store_file_id) ||
                string.IsNullOrWhiteSpace(catalog.store_magic) || catalog.store_size <= 0L ||
                catalog.samples == null || catalog.samples.Length == 0 ||
                catalog.animation_count != catalog.samples.Length ||
                catalog.textures == null || catalog.texture_count != catalog.textures.Length ||
                catalog.layout_count <= 0 || catalog.source_roots == null ||
                catalog.supported_tags == null ||
                !new HashSet<string>(catalog.supported_tags).SetEquals(
                    new[] { "CLPA", "CLVC", "CLVI", "CLTP" }) ||
                catalog.known_unsupported_tags == null ||
                !new HashSet<string>(catalog.known_unsupported_tags).SetEquals(
                    new[] { "CLTS", "CLMC" }))
            {
                throw new InvalidDataException("Unsupported complete UI animation catalog.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var sample in catalog.samples)
            {
                if (sample == null || string.IsNullOrWhiteSpace(sample.id) || !ids.Add(sample.id) ||
                    string.IsNullOrWhiteSpace(sample.display_name) ||
                    string.IsNullOrWhiteSpace(sample.category) ||
                    string.IsNullOrWhiteSpace(sample.source) ||
                    string.IsNullOrWhiteSpace(sample.layout_source) ||
                    string.IsNullOrWhiteSpace(sample.texture_prefix) ||
                    sample.layout_offset < 0L || sample.layout_length <= 0 ||
                    sample.animation_offset < 0L || sample.animation_length <= 0 ||
                    sample.frame_count <= 0 || sample.pane_count <= 0 || sample.entry_count <= 0 ||
                    sample.tags == null || sample.curves == null ||
                    sample.unsupported_tags == null || sample.unsupported_curves == null)
                {
                    throw new InvalidDataException("Complete UI animation metadata is invalid.");
                }
                ValidateRange(catalog, sample.layout_offset, sample.layout_length);
                ValidateRange(catalog, sample.animation_offset, sample.animation_length);
            }
            var textureKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var texture in catalog.textures)
            {
                if (texture == null || string.IsNullOrWhiteSpace(texture.key) ||
                    !textureKeys.Add(NormalizeKey(texture.key)) || texture.length <= 0)
                {
                    throw new InvalidDataException("Complete UI texture metadata is invalid.");
                }
                ValidateRange(catalog, texture.offset, texture.length);
            }
        }

        private static void ValidateRange(
            LovePlusUiAnimationCatalog catalog,
            long offset,
            int length)
        {
            if (offset < 0L || length <= 0 || offset > catalog.store_size - length)
            {
                throw new InvalidDataException("UI catalog contains an invalid packed range.");
            }
        }

        private static void ValidateStore(LovePlusUiAnimationCatalog catalog, string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != catalog.store_size)
            {
                throw new InvalidDataException("UI animation asset store size does not match its catalog.");
            }
            var expected = Encoding.ASCII.GetBytes(catalog.store_magic + "\n");
            var actual = new byte[expected.Length];
            using (var stream = File.OpenRead(path))
            {
                if (stream.Read(actual, 0, actual.Length) != actual.Length ||
                    !actual.SequenceEqual(expected))
                {
                    throw new InvalidDataException("UI animation asset store header is invalid.");
                }
            }
        }

        private static void ValidateAsset(
            LovePlusUiAnimationSampleEntry sample,
            LovePlusUiLayoutDocument layout,
            LovePlusBclanDocument animation)
        {
            var pai = animation?.sections?.pai1;
            if (layout == null || layout.schema != LovePlusUiLayoutDocument.SupportedSchema ||
                layout.canvas_width <= 0f || layout.canvas_height <= 0f || layout.panes == null ||
                layout.panes.Length != sample.pane_count ||
                layout.panes.Any(value => value == null || string.IsNullOrWhiteSpace(value.name)) ||
                animation?.format != "BCLAN" || pai == null || pai.frame_size != sample.frame_count ||
                pai.loop != sample.loop || pai.entries == null || pai.entries.Length != sample.entry_count)
            {
                throw new InvalidDataException(
                    "Layout or BCLAN data does not match its catalog row: " + sample.id);
            }
        }
    }
}
