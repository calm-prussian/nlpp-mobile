using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Models
{
    [Serializable]
    public sealed class LovePlusModelDebugCatalog
    {
        public const string SupportedSchema = "loveplus-model-debug-catalog-v2";
        public const string LegacySchema = "loveplus-model-debug-catalog-v1";

        public string schema;
        public object generated_from;
        public string store_file_id;
        public string store_magic;
        public long store_size;
        public int entry_count;
        public int previewable_count;
        public int unavailable_count;
        public LovePlusModelDebugEntry[] entries = Array.Empty<LovePlusModelDebugEntry>();
    }

    [Serializable]
    public sealed class LovePlusModelDebugEntry
    {
        public string id;
        public string display_name;
        public string kind;
        public string domain;
        public string component_role;
        public string character;
        public string package;
        public string status;
        public string preview_error;
        public string geometry_type;
        public long store_offset;
        public int store_length;
        public string store_compression;
        public int store_uncompressed_length;
        public string file_id;
        public string path;
        public string source_path;
        public string character_prefix;
        public string eye_pose;
        public string body_pose;
        public float body_pose_time;
        public LovePlusModelDebugExpected expected;
        public string[] component_roles = Array.Empty<string>();
        public int[] logical_mesh_ids = Array.Empty<int>();
        public LovePlusModelDebugFaceLayers face_layers;
    }

    [Serializable]
    public sealed class LovePlusModelDebugExpected
    {
        public int components;
        public int bones;
        public int meshes;
        public int vertices;
        public int triangles;
        public int materials;
        public int textures;
        public int animations;
    }

    [Serializable]
    public sealed class LovePlusModelDebugFaceLayers
    {
        public string eye_wet_file_id;
        public string eye_light_file_id;
        public string face_overlay_file_id;
    }

    public sealed class LovePlusModelDebugAsset
    {
        public LovePlusModelDebugEntry Entry { get; internal set; }
        public LovePlusContentFileResult StoreFile { get; internal set; }
        public LovePlusContentFileResult EyeWetFile { get; internal set; }
        public LovePlusContentFileResult EyeLightFile { get; internal set; }
        public LovePlusContentFileResult FaceOverlayFile { get; internal set; }

        public LovePlusContentFileResult ModelFile => StoreFile;
        public bool IsPreviewable =>
            Entry != null &&
            (Entry.status == "previewable" ||
             (string.IsNullOrWhiteSpace(Entry.status) &&
              !string.IsNullOrWhiteSpace(Entry.file_id)));
        public bool HasReferencePose =>
            !string.IsNullOrWhiteSpace(Entry?.body_pose) ||
            !string.IsNullOrWhiteSpace(Entry?.eye_pose);

        public bool IsAvailable =>
            IsPreviewable &&
            IsAvailableFile(StoreFile) &&
            IsAvailableOptional(EyeWetFile, Entry.face_layers?.eye_wet_file_id) &&
            IsAvailableOptional(EyeLightFile, Entry.face_layers?.eye_light_file_id) &&
            IsAvailableOptional(FaceOverlayFile, Entry.face_layers?.face_overlay_file_id);

        public JObject ReadIdentity()
        {
            if (!IsAvailable)
                throw new InvalidDataException("Verified model content is required.");
            var isCompressed = !string.IsNullOrEmpty(Entry.store_compression) && Entry.store_compression != "none";
            using (var fileStream = new FileStream(StoreFile.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // A legacy file is the entire GLB; a packed entry is exactly its
                // original region. Subtraction avoids overflow on corrupt offsets.
                var offset = Entry.store_offset;
                var storedLength = Entry.store_length == 0 ? fileStream.Length : Entry.store_length;
                if (offset < 0 || Entry.store_length < 0 ||
                    (Entry.store_length == 0 && offset != 0) || offset > fileStream.Length ||
                    storedLength <= 0 || storedLength > fileStream.Length - offset)
                    throw new InvalidDataException("Invalid model identity region: " + Entry.id);
                var expectedGlbLength = isCompressed
                    ? (long)Entry.store_uncompressed_length
                    : storedLength;
                if (expectedGlbLength < 20)
                    throw new InvalidDataException("Invalid model identity length: " + Entry.id);
                fileStream.Position = offset;
                Stream stream = fileStream;
                MemoryStream compressedBuffer = null;
                Stream decompressor = null;
                try
                {
                    if (isCompressed)
                    {
                        var compressed = new byte[checked((int)storedLength)];
                        var readCursor = 0;
                        while (readCursor < compressed.Length)
                        {
                            var n = fileStream.Read(compressed, readCursor, compressed.Length - readCursor);
                            if (n <= 0) throw new EndOfStreamException("Compressed model entry ended early: " + Entry.id);
                            readCursor += n;
                        }
                        compressedBuffer = new MemoryStream(compressed, false);
                        decompressor = Entry.store_compression == "gzip"
                            ? (Stream)new System.IO.Compression.GZipStream(compressedBuffer, System.IO.Compression.CompressionMode.Decompress, false)
                            : new System.IO.Compression.DeflateStream(compressedBuffer, System.IO.Compression.CompressionMode.Decompress, false);
                        stream = decompressor;
                    }
                    var header = new byte[20];
                    var headerCursor = 0;
                    while (headerCursor < 20)
                    {
                        var read = stream.Read(header, headerCursor, 20 - headerCursor);
                        if (read <= 0) throw new EndOfStreamException("Model identity header ended early.");
                        headerCursor += read;
                    }
                    uint jsonLength;
                    using (var reader = new BinaryReader(new MemoryStream(header, false)))
                    {
                        if (reader.ReadUInt32() != 0x46546c67 || reader.ReadUInt32() != 2)
                            throw new InvalidDataException("Invalid glTF identity header.");
                        var declaredLength = reader.ReadUInt32();
                        jsonLength = reader.ReadUInt32();
                        if (declaredLength != expectedGlbLength || jsonLength < 2 || jsonLength > 64 * 1024 * 1024 ||
                            jsonLength > expectedGlbLength - 20 || reader.ReadUInt32() != 0x4e4f534a)
                            throw new InvalidDataException("Invalid glTF identity JSON region.");
                    }
                    // Freeze only the validated header and bounded JSON chunk. BIN,
                    // textures and adjacent packed entries are never read or decoded.
                    var metadata = new byte[20 + (int)jsonLength];
                    Buffer.BlockCopy(header, 0, metadata, 0, 20);
                    var cursor = 20;
                    while (cursor < metadata.Length)
                    {
                        var read = stream.Read(metadata, cursor, metadata.Length - cursor);
                        if (read <= 0) throw new EndOfStreamException("Model identity JSON ended early.");
                        cursor += read;
                    }
                    using (var json = new MemoryStream(metadata, false))
                        return LovePlusModelIdentity.ReadDocument(json, metadataOnly: true);
                }
                finally
                {
                    decompressor?.Dispose();
                    compressedBuffer?.Dispose();
                }
            }
        }

        public byte[] ReadModelBytes()
        {
            if (!IsAvailable)
            {
                throw new InvalidDataException("Verified model content is required.");
            }
            byte[] bytes;
            if (Entry.store_length <= 0)
            {
                bytes = File.ReadAllBytes(StoreFile.FullPath);
            }
            else
            {
                bytes = new byte[Entry.store_length];
                using (var stream = new FileStream(
                           StoreFile.FullPath,
                           FileMode.Open,
                           FileAccess.Read,
                           FileShare.Read))
                {
                    stream.Seek(Entry.store_offset, SeekOrigin.Begin);
                    var cursor = 0;
                    while (cursor < bytes.Length)
                    {
                        var read = stream.Read(bytes, cursor, bytes.Length - cursor);
                        if (read <= 0)
                        {
                            throw new EndOfStreamException(
                                "Packed model entry ended early: " + Entry.id);
                        }
                        cursor += read;
                    }
                }
            }
            if (!string.IsNullOrEmpty(Entry.store_compression) && Entry.store_compression != "none")
            {
                return LovePlusRomDirectStore.Decompress(bytes, Entry.store_compression,
                    Entry.store_uncompressed_length, Entry.id);
            }
            return bytes;
        }

        private static bool IsAvailableFile(LovePlusContentFileResult file) =>
            file != null && file.Status == LovePlusContentFileStatus.Available;

        private static bool IsAvailableOptional(
            LovePlusContentFileResult file,
            string requiredFileId) =>
            string.IsNullOrWhiteSpace(requiredFileId) || IsAvailableFile(file);
    }

    public sealed class LovePlusModelDebugLibrary
    {
        public const string PackageId = "model-baselines";
        public const string CatalogFileId = "model-debug-catalog";

        private sealed class CachedModelLibrary
        {
            public string RootPath;
            public string CatalogFullPath;
            public long CatalogLength;
            public long CatalogWriteTicks;
            public LovePlusModelDebugLibrary Instance;
        }

        private static readonly object SharedCacheLock = new object();
        private static readonly List<CachedModelLibrary> SharedCache = new List<CachedModelLibrary>(2);

        public static void ClearSharedCache()
        {
            lock (SharedCacheLock)
                SharedCache.Clear();
        }

        public static bool TryAcquireShared(
            LovePlusContentScanResult scan,
            out LovePlusModelDebugLibrary library,
            out string error)
        {
            library = null;
            error = null;
            var catalogFile = scan?.FindFile(PackageId, CatalogFileId);
            if (IsAvailable(catalogFile))
            {
                try
                {
                    var fullCatalog = Path.GetFullPath(catalogFile.FullPath);
                    var rootPath = string.IsNullOrEmpty(scan.RootPath) ? string.Empty : Path.GetFullPath(scan.RootPath);
                    var info = new FileInfo(fullCatalog);
                    if (info.Exists)
                    {
                        var len = info.Length;
                        var ticks = info.LastWriteTimeUtc.Ticks;
                        lock (SharedCacheLock)
                        {
                            for (var i = 0; i < SharedCache.Count; i++)
                            {
                                var cached = SharedCache[i];
                                if (string.Equals(cached.CatalogFullPath, fullCatalog, StringComparison.Ordinal) &&
                                    string.Equals(cached.RootPath, rootPath, StringComparison.Ordinal) &&
                                    cached.CatalogLength == len &&
                                    cached.CatalogWriteTicks == ticks)
                                {
                                    library = cached.Instance;
                                    return true;
                                }
                            }
                        }
                        if (!TryCreate(scan, out library, out error))
                            return false;
                        lock (SharedCacheLock)
                        {
                            for (var i = SharedCache.Count - 1; i >= 0; i--)
                            {
                                if (string.Equals(SharedCache[i].CatalogFullPath, fullCatalog, StringComparison.Ordinal) &&
                                    string.Equals(SharedCache[i].RootPath, rootPath, StringComparison.Ordinal))
                                    SharedCache.RemoveAt(i);
                            }
                            if (SharedCache.Count >= 2)
                                SharedCache.RemoveAt(0);
                            SharedCache.Add(new CachedModelLibrary
                            {
                                RootPath = rootPath,
                                CatalogFullPath = fullCatalog,
                                CatalogLength = len,
                                CatalogWriteTicks = ticks,
                                Instance = library,
                            });
                        }
                        return true;
                    }
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
                {
                    // Fall back to direct unshared TryCreate validation.
                }
            }
            return TryCreate(scan, out library, out error);
        }

        private readonly Dictionary<string, LovePlusModelDebugAsset> assetsById;

        private LovePlusModelDebugLibrary(
            LovePlusModelDebugCatalog document,
            IReadOnlyList<LovePlusModelDebugAsset> assets)
        {
            Document = document;
            Assets = assets;
            assetsById = assets.ToDictionary(asset => asset.Entry.id, StringComparer.Ordinal);
        }

        public LovePlusModelDebugCatalog Document { get; }
        public IReadOnlyList<LovePlusModelDebugAsset> Assets { get; }

        public LovePlusModelDebugAsset Find(string id) =>
            id != null && assetsById.TryGetValue(id, out var asset) ? asset : null;

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusModelDebugLibrary library,
            out string error)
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
                error = "The model-baselines package is unavailable.";
                return false;
            }
            var catalogFile = scan.FindFile(PackageId, CatalogFileId);
            if (!IsAvailable(catalogFile))
            {
                error = "The model debug catalog is unavailable.";
                return false;
            }

            try
            {
                var document = LovePlusCatalogJson.Deserialize<LovePlusModelDebugCatalog>(
                    File.ReadAllText(catalogFile.FullPath));
                var packedStore =
                    document?.schema == LovePlusModelDebugCatalog.SupportedSchema;
                var storeFile = packedStore
                    ? scan.FindFile(PackageId, document.store_file_id)
                    : null;
                Validate(document, storeFile, scan);
                var assets = document.entries.Select(entry => new LovePlusModelDebugAsset
                {
                    Entry = entry,
                    StoreFile = packedStore
                        ? storeFile
                        : scan.FindFile(PackageId, entry.file_id),
                    EyeWetFile = FindOptional(
                        scan, entry.face_layers?.eye_wet_file_id),
                    EyeLightFile = FindOptional(
                        scan, entry.face_layers?.eye_light_file_id),
                    FaceOverlayFile = FindOptional(
                        scan, entry.face_layers?.face_overlay_file_id)
                }).ToArray();
                library = new LovePlusModelDebugLibrary(document, assets);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException)
            {
                error = exception.Message;
                return false;
            }
        }

        private static void Validate(
            LovePlusModelDebugCatalog document,
            LovePlusContentFileResult storeFile,
            LovePlusContentScanResult scan)
        {
            if (document == null)
            {
                throw new InvalidDataException("Unsupported model debug catalog schema.");
            }
            if (document.schema == LovePlusModelDebugCatalog.LegacySchema)
            {
                ValidateLegacy(document, scan);
                return;
            }
            if (document.schema != LovePlusModelDebugCatalog.SupportedSchema)
            {
                throw new InvalidDataException("Unsupported model debug catalog schema.");
            }
            if (document.entries == null || document.entries.Length != document.entry_count ||
                document.entry_count < 2971 ||
                document.previewable_count <= 0 ||
                document.previewable_count + document.unavailable_count != document.entry_count)
            {
                throw new InvalidDataException("Model debug catalog has invalid inventory counts.");
            }
            if (!IsAvailable(storeFile) || storeFile.ActualSize != document.store_size)
            {
                throw new InvalidDataException("The packed model store is unavailable.");
            }
            VerifyStoreMagic(storeFile.FullPath, document.store_magic);
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var previewable = 0;
            foreach (var entry in document.entries)
            {
                if (entry == null || string.IsNullOrWhiteSpace(entry.id) || !ids.Add(entry.id))
                {
                    throw new InvalidDataException("Model debug catalog contains an invalid model id.");
                }
                if (string.IsNullOrWhiteSpace(entry.display_name) ||
                    string.IsNullOrWhiteSpace(entry.kind) ||
                    string.IsNullOrWhiteSpace(entry.domain) ||
                    string.IsNullOrWhiteSpace(entry.component_role) ||
                    entry.component_roles == null || entry.component_roles.Length == 0)
                {
                    throw new InvalidDataException("Incomplete model contract for " + entry.id + ".");
                }
                if (entry.status != "previewable")
                {
                    continue;
                }
                previewable++;
                if (entry.store_offset < 0 || entry.store_length <= 0 ||
                    entry.store_offset + entry.store_length > document.store_size)
                {
                    throw new InvalidDataException("Packed model range is invalid for " + entry.id + ".");
                }
                if (!string.IsNullOrEmpty(entry.store_compression) && entry.store_compression != "none")
                {
                    if ((entry.store_compression != "deflate" && entry.store_compression != "gzip") ||
                        entry.store_uncompressed_length < 20)
                    {
                        throw new InvalidDataException("Packed model compression metadata is invalid for " + entry.id + ".");
                    }
                }
            }
            if (previewable != document.previewable_count ||
                !ids.Contains("manaka") || !ids.Contains("rinko") || !ids.Contains("nene"))
            {
                throw new InvalidDataException("Model debug catalog baseline or preview counts are invalid.");
            }
        }

        private static void ValidateLegacy(
            LovePlusModelDebugCatalog document,
            LovePlusContentScanResult scan)
        {
            if (document.entries == null || document.entries.Length != 3)
            {
                throw new InvalidDataException(
                    "Legacy model debug catalog must contain three baselines.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in document.entries)
            {
                if (entry == null ||
                    string.IsNullOrWhiteSpace(entry.id) ||
                    !ids.Add(entry.id) ||
                    string.IsNullOrWhiteSpace(entry.display_name) ||
                    string.IsNullOrWhiteSpace(entry.file_id) ||
                    entry.expected == null ||
                    entry.component_roles == null ||
                    entry.component_roles.Length == 0 ||
                    !IsAvailable(scan.FindFile(PackageId, entry.file_id)))
                {
                    throw new InvalidDataException(
                        "Legacy model debug catalog contains an invalid baseline.");
                }
            }
            if (!ids.SetEquals(new[] { "manaka", "rinko", "nene" }))
            {
                throw new InvalidDataException(
                    "Legacy model debug catalog heroine baselines are incomplete.");
            }
            document.entry_count = document.entries.Length;
            document.previewable_count = document.entries.Length;
            document.unavailable_count = 0;
        }

        private static LovePlusContentFileResult FindOptional(
            LovePlusContentScanResult scan,
            string fileId) =>
            string.IsNullOrWhiteSpace(fileId) ? null : scan.FindFile(PackageId, fileId);

        private static void VerifyStoreMagic(string path, string magic)
        {
            if (string.IsNullOrWhiteSpace(magic))
            {
                throw new InvalidDataException("Packed model store magic is missing.");
            }
            var expected = System.Text.Encoding.ASCII.GetBytes(magic + "\n");
            var actual = new byte[expected.Length];
            using (var stream = File.OpenRead(path))
            {
                if (stream.Read(actual, 0, actual.Length) != actual.Length ||
                    !actual.SequenceEqual(expected))
                {
                    throw new InvalidDataException("Packed model store magic does not match.");
                }
            }
        }

        private static bool IsAvailable(LovePlusContentFileResult file) =>
            file != null && file.Status == LovePlusContentFileStatus.Available;
    }

    [Serializable]
    public sealed class LovePlusModelRoleDiagnostics
    {
        public string role;
        public int renderers;
        public int vertices;
        public int triangles;
        public string[] renderer_names;
    }

    [Serializable]
    public sealed class LovePlusModelMeshDiagnostics
    {
        public string role;
        public string renderer_path;
        public string mesh_name;
        public int vertices;
        public int triangles;
        public int sub_meshes;
        public bool has_normals;
        public bool has_tangents;
        public bool has_uv;
        public float[] bounds_center;
        public float[] bounds_size;
        public string[] materials;
    }

    [Serializable]
    public sealed class LovePlusModelTextureDiagnostics
    {
        public string property;
        public string name;
        public int width;
        public int height;
        public string format;
    }

    [Serializable]
    public sealed class LovePlusModelMaterialDiagnostics
    {
        public string name;
        public string shader;
        public int render_queue;
        public string[] keywords;
        public float? cutoff;
        public float? zwrite;
        public float? cull;
        public LovePlusModelTextureDiagnostics[] textures;
    }

    [Serializable]
    public sealed class LovePlusModelDiagnostics
    {
        public string model_id;
        public int renderers;
        public int meshes;
        public int materials;
        public int textures;
        public int bones;
        public int vertices;
        public int triangles;
        public int missing_normals;
        public int missing_tangents;
        public int missing_material_slots;
        public float[] world_bounds_center;
        public float[] world_bounds_size;
        public LovePlusModelRoleDiagnostics[] roles;
        public LovePlusModelMeshDiagnostics[] mesh_rows;
        public LovePlusModelMaterialDiagnostics[] material_rows;
        public string[] issues;

        public bool Matches(LovePlusModelDebugExpected expected) =>
            expected != null &&
            meshes == expected.meshes &&
            materials == expected.materials &&
            textures == expected.textures &&
            bones == expected.bones &&
            vertices == expected.vertices &&
            triangles == expected.triangles;
    }

    public static class LovePlusModelDiagnosticsBuilder
    {
        public static LovePlusModelDiagnostics Analyze(
            string modelId,
            GameObject root,
            LovePlusModelDebugExpected expected = null)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }
            var renderers = root.GetComponentsInChildren<Renderer>(true)
                .OrderBy(renderer => PathOf(root.transform, renderer.transform), StringComparer.Ordinal)
                .ToArray();
            var meshes = renderers.Select(renderer => new
            {
                Renderer = renderer,
                Mesh = MeshFor(renderer),
                Role = RoleFor(renderer.transform)
            }).Where(item => item.Mesh != null).ToArray();
            var materials = renderers
                .SelectMany(renderer => renderer.sharedMaterials)
                .Where(material => material != null)
                .GroupBy(material => material.GetInstanceID())
                .Select(group => group.First())
                .OrderBy(material => material.name, StringComparer.Ordinal)
                .ToArray();
            var textures = materials
                .SelectMany(MaterialTextures)
                .Select(value => value.Texture)
                .Where(texture => texture != null)
                .GroupBy(texture => texture.GetInstanceID())
                .Select(group => group.First())
                .ToArray();
            var bones = renderers.OfType<SkinnedMeshRenderer>()
                .SelectMany(renderer => renderer.bones ?? Array.Empty<Transform>())
                .Where(bone => bone != null)
                .Distinct()
                .Count();
            var bounds = CombinedBounds(renderers);
            var issues = new List<string>();
            var missingNormals = meshes.Count(item => item.Mesh.normals.Length != item.Mesh.vertexCount);
            var missingTangents = meshes.Count(item => item.Mesh.tangents.Length != item.Mesh.vertexCount);
            var missingMaterials = renderers.Sum(renderer => renderer.sharedMaterials.Count(material => material == null));
            if (missingNormals > 0) issues.Add("missing_normals=" + missingNormals);
            if (missingTangents > 0) issues.Add("missing_tangents=" + missingTangents);
            if (missingMaterials > 0) issues.Add("missing_material_slots=" + missingMaterials);

            var result = new LovePlusModelDiagnostics
            {
                model_id = modelId,
                renderers = renderers.Length,
                meshes = meshes.Length,
                materials = materials.Length,
                textures = textures.Length,
                bones = bones,
                vertices = meshes.Sum(item => item.Mesh.vertexCount),
                triangles = meshes.Sum(item => TriangleCount(item.Mesh)),
                missing_normals = missingNormals,
                missing_tangents = missingTangents,
                missing_material_slots = missingMaterials,
                world_bounds_center = Vector(bounds.center),
                world_bounds_size = Vector(bounds.size),
                roles = meshes.GroupBy(item => item.Role, StringComparer.Ordinal)
                    .OrderBy(group => group.Key, StringComparer.Ordinal)
                    .Select(group => new LovePlusModelRoleDiagnostics
                    {
                        role = group.Key,
                        renderers = group.Count(),
                        vertices = group.Sum(item => item.Mesh.vertexCount),
                        triangles = group.Sum(item => TriangleCount(item.Mesh)),
                        renderer_names = group.Select(item => item.Renderer.name).ToArray()
                    }).ToArray(),
                mesh_rows = meshes.Select(item => new LovePlusModelMeshDiagnostics
                {
                    role = item.Role,
                    renderer_path = PathOf(root.transform, item.Renderer.transform),
                    mesh_name = item.Mesh.name,
                    vertices = item.Mesh.vertexCount,
                    triangles = TriangleCount(item.Mesh),
                    sub_meshes = item.Mesh.subMeshCount,
                    has_normals = item.Mesh.normals.Length == item.Mesh.vertexCount,
                    has_tangents = item.Mesh.tangents.Length == item.Mesh.vertexCount,
                    has_uv = item.Mesh.uv.Length == item.Mesh.vertexCount,
                    bounds_center = Vector(item.Mesh.bounds.center),
                    bounds_size = Vector(item.Mesh.bounds.size),
                    materials = item.Renderer.sharedMaterials
                        .Select(material => material != null ? material.name : "<missing>")
                        .ToArray()
                }).ToArray(),
                material_rows = materials.Select(MaterialRow).ToArray(),
                issues = issues.ToArray()
            };
            if (expected != null && !result.Matches(expected))
            {
                issues.Add(
                    $"contract expected mesh/material/texture/bone/vertex/triangle=" +
                    $"{expected.meshes}/{expected.materials}/{expected.textures}/" +
                    $"{expected.bones}/{expected.vertices}/{expected.triangles}, actual=" +
                    $"{result.meshes}/{result.materials}/{result.textures}/" +
                    $"{result.bones}/{result.vertices}/{result.triangles}");
                result.issues = issues.ToArray();
            }
            return result;
        }

        public static string RoleFor(Transform transform)
        {
            for (var current = transform; current != null; current = current.parent)
            {
                var separator = current.name.IndexOf("::", StringComparison.Ordinal);
                if (separator > 0)
                {
                    return current.name.Substring(0, separator);
                }
            }
            return "unclassified";
        }

        public static Mesh MeshFor(Renderer renderer)
        {
            if (renderer is SkinnedMeshRenderer skinned)
            {
                return skinned.sharedMesh;
            }
            return renderer.GetComponent<MeshFilter>()?.sharedMesh;
        }

        private static LovePlusModelMaterialDiagnostics MaterialRow(Material material)
        {
            return new LovePlusModelMaterialDiagnostics
            {
                name = material.name,
                shader = material.shader != null ? material.shader.name : "<missing>",
                render_queue = material.renderQueue,
                keywords = material.shaderKeywords.OrderBy(value => value, StringComparer.Ordinal).ToArray(),
                cutoff = FloatProperty(material, "_Cutoff"),
                zwrite = FloatProperty(material, "_ZWrite"),
                cull = FloatProperty(material, "_Cull"),
                textures = MaterialTextures(material).Select(item => new LovePlusModelTextureDiagnostics
                {
                    property = item.Property,
                    name = item.Texture.name,
                    width = item.Texture.width,
                    height = item.Texture.height,
                    format = item.Texture is Texture2D texture2D
                        ? texture2D.format.ToString()
                        : item.Texture.GetType().Name
                }).ToArray()
            };
        }

        private static IEnumerable<(string Property, Texture Texture)> MaterialTextures(Material material)
        {
            foreach (var property in material.GetTexturePropertyNames())
            {
                var texture = material.GetTexture(property);
                if (texture != null)
                {
                    yield return (property, texture);
                }
            }
        }

        private static float? FloatProperty(Material material, string name) =>
            material.HasProperty(name) ? material.GetFloat(name) : (float?)null;

        private static int TriangleCount(Mesh mesh)
        {
            var count = 0L;
            for (var index = 0; index < mesh.subMeshCount; index++)
            {
                if (mesh.GetTopology(index) == MeshTopology.Triangles)
                {
                    count += (long)mesh.GetIndexCount(index) / 3L;
                }
            }
            return checked((int)count);
        }

        private static Bounds CombinedBounds(Renderer[] renderers)
        {
            if (renderers.Length == 0)
            {
                return new Bounds(Vector3.zero, Vector3.zero);
            }
            var bounds = renderers[0].bounds;
            for (var index = 1; index < renderers.Length; index++)
            {
                bounds.Encapsulate(renderers[index].bounds);
            }
            return bounds;
        }

        private static string PathOf(Transform root, Transform value)
        {
            var names = new Stack<string>();
            for (var current = value; current != null && current != root; current = current.parent)
            {
                names.Push(current.name);
            }
            return string.Join("/", names);
        }

        private static float[] Vector(Vector3 value) => new[] { value.x, value.y, value.z };
    }
}
