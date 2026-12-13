using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using LovePlus.Content;
using Newtonsoft.Json;

namespace LovePlus.Scenario
{
    [Serializable]
    public sealed class LovePlusScenarioPlayerCatalogDocument
    {
        public const string SupportedSchema = "loveplus-scenario-player-catalog-v1";

        public string schema;
        public string catalogVersion;
        public LovePlusScenarioPlayerCatalogEntry[] entries =
            Array.Empty<LovePlusScenarioPlayerCatalogEntry>();
        [NonSerialized]
        private Dictionary<ulong, LovePlusScenarioPlayerCatalogEntry> routeOwners;

        public static LovePlusScenarioPlayerCatalogDocument FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                throw new ArgumentException("Scenario player catalog JSON is empty.", nameof(json));
            }
            var document = JsonConvert.DeserializeObject<LovePlusScenarioPlayerCatalogDocument>(json);
            if (document == null || document.schema != SupportedSchema)
            {
                throw new FormatException(
                    "Unsupported scenario player catalog schema: " +
                    (document?.schema ?? "<missing>"));
            }
            RequireText(document.catalogVersion, "catalogVersion");
            document.entries = document.entries ?? Array.Empty<LovePlusScenarioPlayerCatalogEntry>();
            if (document.entries.Length == 0)
            {
                throw new FormatException("Scenario player catalog has no entries.");
            }
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var identities = new HashSet<string>(StringComparer.Ordinal);
            document.routeOwners = new Dictionary<ulong, LovePlusScenarioPlayerCatalogEntry>();
            foreach (var entry in document.entries)
            {
                entry?.Validate();
                if (!ids.Add(entry.id))
                {
                    throw new FormatException("Duplicate scenario entry id: " + entry.id);
                }
                var identity = entry.packageId + "/" + entry.fileId + ":" +
                    entry.defaultObjectIndex + ":" + entry.defaultEntrySelector;
                if (!identities.Add(identity))
                {
                    throw new FormatException("Duplicate scenario source identity: " + identity);
                }
                foreach (var routeKey in entry.routeKeys)
                {
                    var key = ParseRouteKey(routeKey, entry.id);
                    if (!document.routeOwners.TryAdd(key, entry))
                    {
                        throw new FormatException(
                            $"Scenario route {routeKey} has more than one catalog owner.");
                    }
                }
            }
            return document;
        }

        public LovePlusScenarioPlayerCatalogEntry RequireEntry(string id)
        {
            var entry = entries.FirstOrDefault(value => value.id == id);
            return entry ?? throw new KeyNotFoundException("Unknown scenario entry: " + id);
        }

        public IReadOnlyList<LovePlusScenarioPlayerCatalogEntry> Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return entries;
            }
            var normalized = query.Trim();
            return entries.Where(entry =>
                    Contains(entry.id, normalized) ||
                    Contains(entry.title, normalized) ||
                    Contains(entry.bank, normalized) ||
                    Contains(entry.script, normalized))
                .ToArray();
        }

        public bool TryFindRouteOwner(
            uint routeHigh,
            uint routeLow,
            out LovePlusScenarioPlayerCatalogEntry entry)
        {
            if ((routeLow & 0xffffu) != 0)
            {
                entry = null;
                return false;
            }
            if (routeOwners == null)
            {
                entry = null;
                return false;
            }
            return routeOwners.TryGetValue(((ulong)routeHigh << 32) | routeLow, out entry);
        }

        public bool TryFindTokenOwner(
            ulong token,
            out LovePlusScenarioPlayerCatalogEntry entry)
        {
            var routeHigh = checked((uint)(token >> 32));
            var routeLow = (uint)(token & uint.MaxValue) & 0xffff0000u;
            return TryFindRouteOwner(routeHigh, routeLow, out entry);
        }

        private static ulong ParseRouteKey(string value, string owner)
        {
            if (string.IsNullOrWhiteSpace(value) ||
                !value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                !ulong.TryParse(
                    value.Substring(2),
                    System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out var key) ||
                (((uint)key) & 0xffffu) != 0)
            {
                throw new FormatException(
                    $"Scenario {owner} has invalid route key: {value ?? "<null>"}");
            }
            return key;
        }

        private static bool Contains(string value, string query) =>
            value?.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        internal static void RequireText(string value, string field)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new FormatException(field + " must be a non-empty string.");
            }
        }
    }

    [Serializable]
    public sealed class LovePlusScenarioPlayerCatalogEntry
    {
        public string id;
        public string title;
        public string bank;
        public string script;
        public string packageId;
        public string fileId;
        public string sceneId;
        public string readablePackageId;
        public string readableFileId;
        public int defaultObjectIndex;
        public int defaultEntrySelector;
        public string[] routeKeys = Array.Empty<string>();
        public LovePlusScenarioPlayerDependency[] dependencies =
            Array.Empty<LovePlusScenarioPlayerDependency>();

        internal void Validate()
        {
            LovePlusScenarioPlayerCatalogDocument.RequireText(id, "scenario id");
            LovePlusScenarioPlayerCatalogDocument.RequireText(title, "scenario title");
            LovePlusScenarioPlayerCatalogDocument.RequireText(bank, "scenario bank");
            LovePlusScenarioPlayerCatalogDocument.RequireText(script, "scenario script");
            LovePlusScenarioPlayerCatalogDocument.RequireText(packageId, "scenario packageId");
            LovePlusScenarioPlayerCatalogDocument.RequireText(fileId, "scenario fileId");
            ValidateReadableIdentity(readablePackageId, readableFileId, id);
            if (defaultObjectIndex < 0 || defaultEntrySelector < 0)
            {
                throw new FormatException("Scenario defaults cannot be negative: " + id);
            }
            dependencies = dependencies ?? Array.Empty<LovePlusScenarioPlayerDependency>();
            routeKeys = routeKeys ?? Array.Empty<string>();
            if (routeKeys.Distinct(StringComparer.OrdinalIgnoreCase).Count() != routeKeys.Length)
            {
                throw new FormatException("Scenario repeats route keys: " + id);
            }
            var identities = new HashSet<string>(StringComparer.Ordinal);
            foreach (var dependency in dependencies)
            {
                dependency?.Validate(id);
                if (!identities.Add(dependency.packageId + "/" + dependency.fileId))
                {
                    throw new FormatException("Scenario repeats dependency: " + id);
                }
            }
        }

        internal static void ValidateReadableIdentity(
            string packageId,
            string fileId,
            string owner)
        {
            if (string.IsNullOrWhiteSpace(packageId) != string.IsNullOrWhiteSpace(fileId))
            {
                throw new FormatException(
                    "Readable source identity must provide packageId and fileId together: " + owner);
            }
        }
    }

    [Serializable]
    public sealed class LovePlusScenarioPlayerDependency
    {
        public string packageId;
        public string fileId;
        public string sceneId;
        public string readablePackageId;
        public string readableFileId;

        internal void Validate(string owner)
        {
            LovePlusScenarioPlayerCatalogDocument.RequireText(
                packageId, "dependency packageId for " + owner);
            LovePlusScenarioPlayerCatalogDocument.RequireText(
                fileId, "dependency fileId for " + owner);
            LovePlusScenarioPlayerCatalogEntry.ValidateReadableIdentity(
                readablePackageId, readableFileId, owner + "/" + fileId);
        }
    }

    public sealed class LovePlusLoadedScenario
    {
        public LovePlusLoadedScenario(
            LovePlusScenarioPlayerCatalogEntry entry,
            ScenarioIrDocument document,
            ScenarioObjectIr scenarioObject,
            IScenarioScriptResolver scripts,
            SceneDataPresentationCatalog presentations,
            SceneDataDocument sceneData,
            IReadOnlyDictionary<ScenarioObjectIr, ScenarioReadableSource> readableSources = null)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            Document = document ?? throw new ArgumentNullException(nameof(document));
            ScenarioObject = scenarioObject ?? throw new ArgumentNullException(nameof(scenarioObject));
            Scripts = scripts ?? throw new ArgumentNullException(nameof(scripts));
            Presentations = presentations;
            SceneData = sceneData;
            ReadableSources = readableSources ??
                new Dictionary<ScenarioObjectIr, ScenarioReadableSource>();
        }

        public LovePlusScenarioPlayerCatalogEntry Entry { get; }
        public ScenarioIrDocument Document { get; }
        public ScenarioObjectIr ScenarioObject { get; }
        public IScenarioScriptResolver Scripts { get; }
        public SceneDataPresentationCatalog Presentations { get; }
        public SceneDataDocument SceneData { get; }
        public IReadOnlyDictionary<ScenarioObjectIr, ScenarioReadableSource> ReadableSources { get; }

        public bool TryResolveReadableSource(
            ScenarioObjectIr scenarioObject,
            IEnumerable<int> sourceOffsets,
            out ScenarioReadableSourceLocation location)
        {
            if (scenarioObject != null &&
                ReadableSources.TryGetValue(scenarioObject, out var readable))
            {
                return readable.TryResolve(scenarioObject.index, sourceOffsets, out location);
            }
            location = null;
            return false;
        }
    }

    public static class LovePlusScenarioPlayerLoader
    {
        public const string CatalogPackageId = "scenario-player";
        public const string CatalogFileId = "scenario-catalog";

        public static LovePlusScenarioPlayerCatalogDocument LoadCatalog(
            LovePlusContentScanResult scan)
        {
            var resolver = new LovePlusExternalContentResolver(scan);
            return LovePlusScenarioPlayerCatalogDocument.FromJson(
                ReadExternalText(Resolve(resolver, CatalogPackageId, CatalogFileId)));
        }

        public static LovePlusLoadedScenario Load(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogEntry entry,
            int? objectIndex = null,
            int? entrySelector = null) =>
            Load(scan, null, entry, objectIndex, entrySelector);

        public static LovePlusLoadedScenario Load(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            LovePlusScenarioPlayerCatalogEntry entry,
            int? objectIndex = null,
            int? entrySelector = null)
        {
            if (entry == null)
            {
                throw new ArgumentNullException(nameof(entry));
            }
            var resolver = new LovePlusExternalContentResolver(scan);
            var scripts = new ScenarioScriptCatalog();
            var readableSources = new Dictionary<ScenarioObjectIr, ScenarioReadableSource>();
            var presentations = string.IsNullOrEmpty(entry.sceneId)
                ? null
                : new SceneDataPresentationCatalog();
            var lazyScripts = new LazyScenarioScriptResolver(
                resolver, catalog, scripts, presentations, readableSources);
            var document = lazyScripts.Load(entry, out var selectedScene);
            var selectedObject = document.RequireObject(objectIndex ?? entry.defaultObjectIndex);
            selectedObject.RequireEntryBySelector(entrySelector ?? entry.defaultEntrySelector);
            foreach (var dependency in entry.dependencies)
            {
                lazyScripts.Load(dependency);
            }
            presentations?.ResetPresentationCursors();
            return new LovePlusLoadedScenario(
                entry, document, selectedObject, lazyScripts, presentations, selectedScene,
                readableSources);
        }

        public static LovePlusLoadedScenario LoadRoute(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            ulong token)
        {
            if (catalog == null)
            {
                throw new ArgumentNullException(nameof(catalog));
            }
            if (!catalog.TryFindTokenOwner(token, out var owner))
            {
                throw new KeyNotFoundException(
                    $"No script-bank owner exists for route token 0x{token:x16}.");
            }

            var resolver = new LovePlusExternalContentResolver(scan);
            var scripts = new ScenarioScriptCatalog();
            var readableSources = new Dictionary<ScenarioObjectIr, ScenarioReadableSource>();
            var presentations = string.IsNullOrEmpty(owner.sceneId)
                ? null
                : new SceneDataPresentationCatalog();
            var lazyScripts = new LazyScenarioScriptResolver(
                resolver, catalog, scripts, presentations, readableSources);
            var document = lazyScripts.Load(owner, out var selectedScene);
            foreach (var dependency in owner.dependencies)
            {
                lazyScripts.Load(dependency);
            }

            var routeHigh = checked((uint)(token >> 32));
            var routeLow = (uint)(token & uint.MaxValue) & 0xffff0000u;
            var entrySelector = checked((int)(token & 0xffffu));
            if (!lazyScripts.TryResolve(routeHigh, routeLow, out var selectedObject) ||
                selectedObject == null)
            {
                throw new FormatException(
                    $"Catalog owner {owner.id} did not provide route 0x{token:x16}.");
            }
            selectedObject.RequireEntryBySelector(entrySelector);
            presentations?.ResetPresentationCursors();
            return new LovePlusLoadedScenario(
                owner,
                document,
                selectedObject,
                lazyScripts,
                presentations,
                selectedScene,
                readableSources);
        }

        private sealed class LazyScenarioScriptResolver : IScenarioScriptResolver
        {
            private readonly LovePlusExternalContentResolver resolver;
            private readonly LovePlusScenarioPlayerCatalogDocument catalog;
            private readonly ScenarioScriptCatalog scripts;
            private readonly SceneDataPresentationCatalog presentations;
            private readonly IDictionary<ScenarioObjectIr, ScenarioReadableSource> readableSources;
            private readonly Dictionary<string, ScenarioIrDocument> documents =
                new Dictionary<string, ScenarioIrDocument>(StringComparer.Ordinal);
            private readonly string sceneIndexPath;
            private readonly string scenePackPath;

            public LazyScenarioScriptResolver(
                LovePlusExternalContentResolver resolver,
                LovePlusScenarioPlayerCatalogDocument catalog,
                ScenarioScriptCatalog scripts,
                SceneDataPresentationCatalog presentations,
                IDictionary<ScenarioObjectIr, ScenarioReadableSource> readableSources)
            {
                this.resolver = resolver;
                this.catalog = catalog;
                this.scripts = scripts;
                this.presentations = presentations;
                this.readableSources = readableSources;
                if (presentations != null)
                {
                    sceneIndexPath = Resolve(resolver, "core", "scene-data-index");
                    scenePackPath = Resolve(resolver, "core", "scene-data-pack");
                }
            }

            public ScenarioIrDocument Load(
                LovePlusScenarioPlayerCatalogEntry entry,
                out SceneDataDocument sceneData) =>
                Load(
                    entry.packageId,
                    entry.fileId,
                    entry.readablePackageId,
                    entry.readableFileId,
                    entry.sceneId,
                    out sceneData);

            public ScenarioIrDocument Load(LovePlusScenarioPlayerDependency dependency)
            {
                if (presentations != null && string.IsNullOrEmpty(dependency.sceneId))
                {
                    throw new FormatException(
                        "Scenario dependency has no SceneData identity: " +
                        dependency.packageId + "/" + dependency.fileId);
                }
                return Load(
                    dependency.packageId,
                    dependency.fileId,
                    dependency.readablePackageId,
                    dependency.readableFileId,
                    dependency.sceneId,
                    out _);
            }

            public bool TryResolve(
                uint routeHigh,
                uint routeLow,
                out ScenarioObjectIr scenarioObject)
            {
                if (scripts.TryResolve(routeHigh, routeLow, out scenarioObject))
                {
                    return true;
                }
                if (catalog == null ||
                    !catalog.TryFindRouteOwner(routeHigh, routeLow, out var owner))
                {
                    return false;
                }
                Load(owner, out _);
                return scripts.TryResolve(routeHigh, routeLow, out scenarioObject);
            }

            private ScenarioIrDocument Load(
                string packageId,
                string fileId,
                string readablePackageId,
                string readableFileId,
                string sceneId,
                out SceneDataDocument sceneData)
            {
                var identity = packageId + "/" + fileId;
                if (documents.TryGetValue(identity, out var existing))
                {
                    sceneData = null;
                    return existing;
                }
                if (!string.IsNullOrEmpty(sceneId) && presentations == null)
                    throw new FormatException("Scenario has SceneData but the selected catalog entry does not: " + identity);
                var prepared = LovePlusScenarioContentCache.Get(
                    Resolve(resolver, packageId, fileId),
                    string.IsNullOrWhiteSpace(readablePackageId) ? null : Resolve(resolver, readablePackageId, readableFileId),
                    readablePackageId + "/" + readableFileId, sceneId,
                    string.IsNullOrEmpty(sceneId) ? null : sceneIndexPath,
                    string.IsNullOrEmpty(sceneId) ? null : scenePackPath, ReadExternalText);
                var document = prepared.Document;
                scripts.Add(document);
                if (prepared.Readable != null)
                    foreach (var scenarioObject in document.objects ?? Array.Empty<ScenarioObjectIr>())
                        if (scenarioObject != null) readableSources[scenarioObject] = prepared.Readable;
                sceneData = prepared.Scene;
                if (sceneData != null) presentations.Add(document, sceneData);
                documents.Add(identity, document);
                return document;
            }
        }

        public static void ClearPreparedContent() => LovePlusScenarioContentCache.Clear();
        public static long PreparedContentParseCount => LovePlusScenarioContentCache.ParseCount;
        public static void ConfigureBinaryCacheRoot(string root) =>
            LovePlusScenarioContentCache.ConfigureBinaryCacheRoot(root);

        /// <summary>
        /// Pure read-only lookahead during dialogue idle: scans up to 32 reachable blocks
        /// from the active block (including branch targets) and pre-warms up to 4 upcoming
        /// cross-script dispatch_token64 owners into LovePlusScenarioContentCache.
        /// Never touches VM state, RNG, or Unity objects.
        /// </summary>
        public static void PrepareLookaheadTargets(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogDocument catalog,
            ScenarioObjectIr currentObject,
            string currentBlockLabel)
        {
            if (scan == null || catalog == null || currentObject?.blocks == null || string.IsNullOrEmpty(currentBlockLabel))
                return;
            var blockByLabel = new Dictionary<string, ScenarioBasicBlock>(currentObject.blocks.Length, StringComparer.Ordinal);
            foreach (var block in currentObject.blocks)
                if (block != null && !string.IsNullOrEmpty(block.label) && !blockByLabel.ContainsKey(block.label))
                    blockByLabel.Add(block.label, block);
            if (!blockByLabel.TryGetValue(currentBlockLabel, out var startBlock)) return;

            var resolver = new LovePlusExternalContentResolver(scan);
            string sceneIndexPath = null;
            string scenePackPath = null;
            var visitedBlocks = new HashSet<string>(StringComparer.Ordinal) { currentBlockLabel };
            var queue = new Queue<ScenarioBasicBlock>();
            queue.Enqueue(startBlock);
            var warmedIdentities = new HashSet<string>(StringComparer.Ordinal);
            var warmedCount = 0;

            while (queue.Count > 0 && visitedBlocks.Count <= 32 && warmedCount < 4)
            {
                var block = queue.Dequeue();
                foreach (var op in block.operations ?? Array.Empty<ScenarioOperation>())
                {
                    if (op == null || op.op != "dispatch_token64") continue;
                    if (!catalog.TryFindRouteOwner(op.target_route_high, op.target_route_low, out var owner)) continue;
                    var identity = owner.packageId + "/" + owner.fileId;
                    if (!warmedIdentities.Add(identity)) continue;
                    try
                    {
                        if (!string.IsNullOrEmpty(owner.sceneId) && sceneIndexPath == null)
                        {
                            sceneIndexPath = Resolve(resolver, "core", "scene-data-index");
                            scenePackPath = Resolve(resolver, "core", "scene-data-pack");
                        }
                        LovePlusScenarioContentCache.Get(
                            Resolve(resolver, owner.packageId, owner.fileId),
                            string.IsNullOrWhiteSpace(owner.readablePackageId) ? null : Resolve(resolver, owner.readablePackageId, owner.readableFileId),
                            owner.readablePackageId + "/" + owner.readableFileId,
                            owner.sceneId,
                            string.IsNullOrEmpty(owner.sceneId) ? null : sceneIndexPath,
                            string.IsNullOrEmpty(owner.sceneId) ? null : scenePackPath,
                            ReadExternalText);
                        warmedCount++;
                        if (warmedCount >= 4) break;
                    }
                    catch
                    {
                        // Lookahead warming is strictly best-effort.
                    }
                }
                var term = block.terminator;
                if (term == null) continue;
                if (!string.IsNullOrEmpty(term.target) && visitedBlocks.Add(term.target) &&
                    blockByLabel.TryGetValue(term.target, out var nextTarget))
                    queue.Enqueue(nextTarget);
                if (!string.IsNullOrEmpty(term.fallthrough) && visitedBlocks.Add(term.fallthrough) &&
                    blockByLabel.TryGetValue(term.fallthrough, out var nextFallthrough))
                    queue.Enqueue(nextFallthrough);
            }
        }

        // Read-only lookahead along the selected entry's unconditional prefix.
        // Never walk both sides of a branch: the extra file work delays entry.
        // Run on a worker before VM playback, never against a live resolver.
        public static void PrepareStaticDependencies(LovePlusLoadedScenario loaded,
            LovePlusContentScanResult scan, LovePlusScenarioPlayerCatalogDocument catalog, int entrySelector = 0)
        {
            if (loaded == null || catalog == null) return;
            var pending = new Queue<(ScenarioObjectIr source, int selector)>();
            var visited = new HashSet<ulong>();
            var owners = new HashSet<string>(StringComparer.Ordinal) { loaded.Entry.id };
            var prepared = new Dictionary<string, LovePlusLoadedScenario>(StringComparer.Ordinal)
                { [loaded.Entry.id] = loaded };
            pending.Enqueue((loaded.ScenarioObject, entrySelector));
            // Bound speculative file work to the retained script working set.
            // These limits do not limit or otherwise change VM execution.
            while (pending.Count > 0 && visited.Count < 128)
            {
                var next = pending.Dequeue();
                var source = next.source;
                if (source.route == null || !visited.Add(source.route.Key | (uint)next.selector)) continue;
                foreach (var operation in EntryPrefixOperations(source, next.selector))
                {
                    if (operation.op != "dispatch_token64" ||
                        (operation.target_route_low & 0xffffu) != 0 ||
                        operation.entry_selector < 0 || operation.entry_selector > ushort.MaxValue ||
                        !catalog.TryFindRouteOwner(operation.target_route_high, operation.target_route_low, out var owner)) continue;
                    var key = ((ulong)operation.target_route_high << 32) | operation.target_route_low;
                    if (visited.Contains(key | (uint)operation.entry_selector) ||
                        (!owners.Contains(owner.id) && owners.Count >= 4)) continue;
                    owners.Add(owner.id);
                    try
                    {
                        // A private resolver keeps a failed/unselected branch
                        // from changing the actual playback's error behavior.
                        if (!prepared.TryGetValue(owner.id, out var dependency))
                        {
                            dependency = LoadRoute(scan, catalog, key | checked((ushort)operation.entry_selector));
                            prepared.Add(owner.id, dependency);
                        }
                        var target = dependency.Document.objects.FirstOrDefault(value => value?.route?.Key == key);
                        if (target != null) pending.Enqueue((target, operation.entry_selector));
                    }
                    catch (Exception exception) when (exception is IOException ||
                        exception is FormatException || exception is JsonException ||
                        exception is KeyNotFoundException || exception is ArgumentException)
                    {
                        // The VM still reports this error if it executes the call.
                    }
                }
            }
        }

        private static IEnumerable<ScenarioOperation> EntryPrefixOperations(ScenarioObjectIr source, int selector)
        {
            var label = source.entry_points?.FirstOrDefault(entry => entry?.selector == selector)?.target;
            var blocks = source.blocks ?? Array.Empty<ScenarioBasicBlock>();
            var visited = new HashSet<string>(StringComparer.Ordinal);
            while (label != null && visited.Count < 128 && visited.Add(label))
            {
                var block = blocks.FirstOrDefault(value => value?.label == label);
                if (block == null) yield break;
                foreach (var operation in block.operations ?? Array.Empty<ScenarioOperation>())
                    if (operation != null) yield return operation;
                var end = block.terminator;
                if (end == null || (end.op != "jump" && end.op != "fallthrough")) yield break;
                label = end.target;
            }
        }

        private static string ReadExternalText(string path)
        {
            if (!path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                return File.ReadAllText(path);
            }
            using (var file = File.OpenRead(path))
            using (var gzip = new GZipStream(file, CompressionMode.Decompress))
            using (var reader = new StreamReader(gzip, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        public static bool TryReadObjectEntrySelectors(
            LovePlusContentScanResult scan,
            LovePlusScenarioPlayerCatalogEntry entry,
            out Dictionary<int, int[]> objectEntries)
        {
            objectEntries = null;
            if (scan == null || entry == null ||
                string.IsNullOrWhiteSpace(entry.packageId) ||
                string.IsNullOrWhiteSpace(entry.fileId))
            {
                return false;
            }
            try
            {
                var resolver = new LovePlusExternalContentResolver(scan);
                var path = Resolve(resolver, entry.packageId, entry.fileId);
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                var map = new Dictionary<int, int[]>();
                using (var file = File.OpenRead(path))
                using (Stream stream = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                    ? (Stream)new GZipStream(file, CompressionMode.Decompress)
                    : file)
                using (var textReader = new StreamReader(stream, Encoding.UTF8, true))
                using (var json = new JsonTextReader(textReader))
                {
                    while (json.Read())
                    {
                        if (json.TokenType != JsonToken.PropertyName ||
                            !string.Equals((string)json.Value, "objects", StringComparison.Ordinal))
                            continue;
                        if (!json.Read() || json.TokenType != JsonToken.StartArray) break;
                        while (json.Read() && json.TokenType != JsonToken.EndArray)
                        {
                            if (json.TokenType != JsonToken.StartObject)
                            {
                                json.Skip();
                                continue;
                            }
                            var objectIndex = -1;
                            List<int> selectors = null;
                            while (json.Read() && json.TokenType != JsonToken.EndObject)
                            {
                                if (json.TokenType != JsonToken.PropertyName) continue;
                                var prop = (string)json.Value;
                                if (string.Equals(prop, "index", StringComparison.Ordinal))
                                {
                                    if (json.Read() && json.Value != null)
                                        objectIndex = Convert.ToInt32(json.Value);
                                }
                                else if (string.Equals(prop, "entry_points", StringComparison.Ordinal))
                                {
                                    if (!json.Read()) break;
                                    if (json.TokenType == JsonToken.StartArray)
                                    {
                                        selectors = new List<int>();
                                        while (json.Read() && json.TokenType != JsonToken.EndArray)
                                        {
                                            if (json.TokenType != JsonToken.StartObject)
                                            {
                                                json.Skip();
                                                continue;
                                            }
                                            while (json.Read() && json.TokenType != JsonToken.EndObject)
                                            {
                                                if (json.TokenType != JsonToken.PropertyName) continue;
                                                if (string.Equals((string)json.Value, "selector", StringComparison.Ordinal))
                                                {
                                                    if (json.Read() && json.Value != null)
                                                        selectors.Add(Convert.ToInt32(json.Value));
                                                }
                                                else
                                                {
                                                    json.Skip();
                                                }
                                            }
                                        }
                                    }
                                    else
                                    {
                                        json.Skip();
                                    }
                                }
                                else
                                {
                                    json.Skip();
                                }
                            }
                            if (objectIndex >= 0)
                            {
                                map[objectIndex] = selectors == null
                                    ? Array.Empty<int>()
                                    : selectors.Distinct().OrderBy(v => v).ToArray();
                            }
                        }
                        break;
                    }
                }
                objectEntries = map;
                return true;
            }
            catch
            {
                objectEntries = null;
                return false;
            }
        }

        private static string Resolve(
            LovePlusExternalContentResolver resolver,
            string packageId,
            string fileId)
        {
            string path;
            string error;
            if (!resolver.TryResolve(packageId, fileId, out path, out error))
            {
                throw new FileNotFoundException(error, packageId + "/" + fileId);
            }
            return path;
        }
    }

    public sealed class LovePlusScenarioCommandCoverage
    {
        public uint FunctionId { get; internal set; }
        public string Name { get; internal set; }
        public int Calls { get; internal set; }
        public NativeCommandImplementationStatus Status { get; internal set; }
    }

    public sealed class LovePlusScenarioPreflightReport
    {
        public int ObjectCount { get; internal set; }
        public int EntryCount { get; internal set; }
        public int TextCount { get; internal set; }
        public int ChoiceCount { get; internal set; }
        public int ChoiceOptionCount { get; internal set; }
        public int VoiceCount { get; internal set; }
        public int TokenCallCount { get; internal set; }
        public int NativeCallCount { get; internal set; }
        public IReadOnlyList<LovePlusScenarioCommandCoverage> Commands { get; internal set; }
        public int PortableCommandCount => Commands.Count(value =>
            value.Status == NativeCommandImplementationStatus.Portable);
        public int UnimplementedCommandCount => Commands.Count(value =>
            value.Status == NativeCommandImplementationStatus.Unimplemented);
    }

    public static class LovePlusScenarioPreflight
    {
        public static LovePlusScenarioPreflightReport Analyze(
            LovePlusLoadedScenario loaded,
            NativeCommandRegistry commands)
        {
            if (loaded == null)
            {
                throw new ArgumentNullException(nameof(loaded));
            }
            if (commands == null)
            {
                throw new ArgumentNullException(nameof(commands));
            }
            var scenarioObject = loaded.ScenarioObject;
            var operations = (scenarioObject.blocks ?? Array.Empty<ScenarioBasicBlock>())
                .Where(block => block != null)
                .SelectMany(block => block.operations ?? Array.Empty<ScenarioOperation>())
                .Where(operation => operation != null)
                .ToArray();
            var nativeCalls = operations.Where(operation => operation.op == "call_native").ToArray();
            var coverage = nativeCalls
                .GroupBy(operation => checked((uint)operation.function_id))
                .Select(group => new LovePlusScenarioCommandCoverage
                {
                    FunctionId = group.Key,
                    Name = group.Select(value => value.function)
                        .FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "unknown",
                    Calls = group.Count(),
                    Status = commands.GetImplementationStatus(group.Key)
                })
                .OrderByDescending(value => value.Calls)
                .ThenBy(value => value.FunctionId)
                .ToArray();
            var sceneObject = loaded.SceneData?.RequireObject(scenarioObject.index);
            var records = sceneObject?.records ?? Array.Empty<SceneDataRecord>();
            return new LovePlusScenarioPreflightReport
            {
                ObjectCount = loaded.Document.objects?.Length ?? 0,
                EntryCount = scenarioObject.entry_points?.Length ?? 0,
                TextCount = sceneObject?.texts?.Length ?? 0,
                ChoiceCount = operations.Count(operation => operation.op == "dispatch_id_group"),
                ChoiceOptionCount = records.Count(record => record?.kind == "choice_option"),
                VoiceCount = records
                    .Where(record => record != null)
                    .SelectMany(record => record.values ?? Array.Empty<SceneDataValue>())
                    .Count(value => value?.voice != null),
                TokenCallCount = operations.Count(operation => operation.op == "dispatch_token64"),
                NativeCallCount = nativeCalls.Length,
                Commands = coverage
            };
        }
    }

    public sealed class LovePlusScenarioStaticCoverageReport
    {
        public int ReachableObjectCount { get; internal set; }
        public int NativeCallCount { get; internal set; }
        public int TokenCallCount { get; internal set; }
        public bool IsTruncated { get; internal set; }
        public IReadOnlyList<LovePlusScenarioCommandCoverage> Commands { get; internal set; }
    }

    public static class LovePlusScenarioStaticCoverage
    {
        public static LovePlusScenarioStaticCoverageReport Analyze(
            LovePlusLoadedScenario loaded,
            NativeCommandRegistry commands,
            int maxReachableObjects = int.MaxValue)
        {
            if (loaded == null)
            {
                throw new ArgumentNullException(nameof(loaded));
            }
            if (commands == null)
            {
                throw new ArgumentNullException(nameof(commands));
            }
            if (maxReachableObjects <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxReachableObjects));
            }

            var queue = new Queue<ScenarioObjectIr>();
            var visited = new HashSet<ulong>();
            var nativeCalls = new List<ScenarioOperation>();
            var tokenCalls = 0;
            queue.Enqueue(loaded.ScenarioObject);
            while (queue.Count > 0 && visited.Count < maxReachableObjects)
            {
                var scenarioObject = queue.Dequeue();
                if (scenarioObject?.route == null || !visited.Add(scenarioObject.route.Key))
                {
                    continue;
                }
                foreach (var operation in (scenarioObject.blocks ?? Array.Empty<ScenarioBasicBlock>())
                    .Where(block => block != null)
                    .SelectMany(block => block.operations ?? Array.Empty<ScenarioOperation>())
                    .Where(operation => operation != null))
                {
                    if (operation.op == "call_native")
                    {
                        nativeCalls.Add(operation);
                    }
                    else if (operation.op == "dispatch_token64")
                    {
                        tokenCalls++;
                        if (loaded.Scripts.TryResolve(
                                operation.target_route_high,
                                operation.target_route_low,
                                out var target))
                        {
                            queue.Enqueue(target);
                        }
                    }
                }
            }

            return new LovePlusScenarioStaticCoverageReport
            {
                ReachableObjectCount = visited.Count,
                NativeCallCount = nativeCalls.Count,
                TokenCallCount = tokenCalls,
                IsTruncated = queue.Count > 0,
                Commands = nativeCalls
                    .GroupBy(operation => checked((uint)operation.function_id))
                    .Select(group => new LovePlusScenarioCommandCoverage
                    {
                        FunctionId = group.Key,
                        Name = group.Select(value => value.function)
                            .FirstOrDefault(value => !string.IsNullOrEmpty(value)) ?? "unknown",
                        Calls = group.Count(),
                        Status = commands.GetImplementationStatus(group.Key)
                    })
                    .OrderByDescending(value => value.Calls)
                    .ThenBy(value => value.FunctionId)
                    .ToArray()
            };
        }
    }
}
