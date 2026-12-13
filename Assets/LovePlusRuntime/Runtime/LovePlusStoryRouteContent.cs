using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;

namespace LovePlus.StoryReview
{
    [Serializable]
    public sealed class LovePlusStoryAuditDocument
    {
        public const string SupportedSchema = "loveplus-story-candidate-audit-v1";

        public string schema;
        public string milestone;
        public string character;
        public string source_scene;
        public int candidate_count;
        public int approved_count;
        public LovePlusStoryAuditPolicy policy;
        public LovePlusStoryCandidate[] candidates = Array.Empty<LovePlusStoryCandidate>();
        public LovePlusStoryExclusion[] explicit_exclusions = Array.Empty<LovePlusStoryExclusion>();
    }

    [Serializable]
    public sealed class LovePlusStoryAuditPolicy
    {
        public string[] excluded_modes = Array.Empty<string>();
        public bool manual_review_required;
        public bool route_order_is_original_chronology;
        public string strict_unknown_command_policy;
    }

    [Serializable]
    public sealed class LovePlusStoryCandidate
    {
        public string id;
        public string scene_id;
        public int object_index;
        public string title_zh;
        public string decision;
        public string manual_review;
        public int text_count;
        public int dialogue_count;
        public int choice_count;
        public int voice_reference_count;
        public int native_call_count;
        public string[] dispatch_tokens = Array.Empty<string>();
        public LovePlusStoryCommand[] development_blockers = Array.Empty<LovePlusStoryCommand>();
        public LovePlusStoryCommand[] release_blockers = Array.Empty<LovePlusStoryCommand>();
        public LovePlusStoryRiskEvidence[] risk_evidence = Array.Empty<LovePlusStoryRiskEvidence>();
        public string[] preview = Array.Empty<string>();
        public string readable_source;
    }

    [Serializable]
    public sealed class LovePlusStoryCommand
    {
        public int id;
        public string name;
    }

    [Serializable]
    public sealed class LovePlusStoryRiskEvidence
    {
        public string category;
        public Dictionary<string, int> hits = new Dictionary<string, int>();
    }

    [Serializable]
    public sealed class LovePlusStoryExclusion
    {
        public string scene_id;
        public int object_index;
        public string reason;
    }

    [Serializable]
    public sealed class LovePlusDemoStoryGraph
    {
        public const string SupportedSchema = "loveplus-demo-story-graph-v1";

        public string schema;
        public string route_id;
        public string status;
        public string character;
        public bool non_romantic;
        public bool original_chronology_claimed;
        public string save_boundary;
        public bool replay_updates_story_progress;
        public LovePlusDemoStoryNode[] nodes = Array.Empty<LovePlusDemoStoryNode>();
        public LovePlusDemoStoryEdge[] edges = Array.Empty<LovePlusDemoStoryEdge>();
    }

    [Serializable]
    public sealed class LovePlusDemoStoryNode
    {
        public string id;
        public string kind;
        public string scene_id;
        public int object_index;
        public string scenario_ir;
        public string title_zh;
    }

    [Serializable]
    public sealed class LovePlusDemoStoryEdge
    {
        public string from;
        public string to;
        public string condition;
    }

    public sealed class LovePlusStoryReadableLine
    {
        internal LovePlusStoryReadableLine(string kind, string text, bool portableEffect)
        {
            Kind = kind;
            Text = text;
            PortableEffect = portableEffect;
        }

        public string Kind { get; }
        public string Text { get; }
        public bool PortableEffect { get; }
    }

    public sealed class LovePlusStoryRouteAuditLibrary
    {
        public const string PackageId = "story-route-audit";
        public const string ScenarioPackageId = "scenario-manaka-friend-route";
        public const string AuditFileId = "story-candidate-audit";
        public const string GraphFileId = "demo-story-graph";
        public const string ReadableFileId = "nlp01-t001-readable";

        public static string ScenarioFileId(int objectIndex) =>
            "nlp01-t001-object" + objectIndex.ToString("D2");

        public static LovePlusScenarioPlayerCatalogEntry CreateScenarioEntry(int objectIndex)
        {
            if (objectIndex < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(objectIndex));
            }
            return new LovePlusScenarioPlayerCatalogEntry
            {
                id = $"NLP_01/t001/object{objectIndex}",
                title = $"Manaka friendship route / object {objectIndex}",
                bank = "NLP_01",
                script = "t001",
                packageId = ScenarioPackageId,
                fileId = ScenarioFileId(objectIndex),
                sceneId = "lp2:NLP_01:t001",
                readablePackageId = PackageId,
                readableFileId = ReadableFileId,
                defaultObjectIndex = objectIndex,
                defaultEntrySelector = 0
            };
        }

        private static readonly Regex ObjectMarker = new Regex(
            @"^object\s+(\d+)\s*\{",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private static readonly Regex ChoiceOption = new Regex(
            "^\\s*(\\d+):\\s+\\\"",
            RegexOptions.Multiline | RegexOptions.CultureInvariant);
        private readonly Dictionary<int, string> readableObjects;

        private LovePlusStoryRouteAuditLibrary(
            LovePlusStoryAuditDocument audit,
            LovePlusDemoStoryGraph graph,
            LovePlusContentFileResult readableFile,
            string readableSource)
        {
            Audit = audit;
            Graph = graph;
            ReadableFile = readableFile;
            readableObjects = SplitReadableObjects(readableSource);
        }

        public LovePlusStoryAuditDocument Audit { get; }
        public LovePlusDemoStoryGraph Graph { get; }
        public LovePlusContentFileResult ReadableFile { get; }

        public string ReadableObject(int objectIndex) =>
            readableObjects.TryGetValue(objectIndex, out var value) ? value : string.Empty;

        public IReadOnlyList<LovePlusStoryReadableLine> ReviewLines(int objectIndex)
        {
            var block = ReadableObject(objectIndex);
            var result = new List<LovePlusStoryReadableLine>();
            foreach (var raw in block.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                if (line.StartsWith("friendModeAddTokimekiBySelected", StringComparison.Ordinal) ||
                    line.StartsWith("friendModeAddCharaTypePoint", StringComparison.Ordinal))
                {
                    result.Add(new LovePlusStoryReadableLine("PORTABLE EFFECT", line, true));
                    continue;
                }
                if (line.StartsWith("choice = select", StringComparison.Ordinal))
                {
                    result.Add(new LovePlusStoryReadableLine("CHOICE", "Three original choices follow", false));
                    continue;
                }
                var option = ChoiceOption.Match(line);
                if (option.Success)
                {
                    result.Add(new LovePlusStoryReadableLine("OPTION " + option.Groups[1].Value, line, false));
                    continue;
                }
                var quote = line.IndexOf('"');
                if (quote <= 0 || line.StartsWith("//", StringComparison.Ordinal) ||
                    line.StartsWith("call ", StringComparison.Ordinal))
                {
                    continue;
                }
                var speaker = line.Substring(0, quote).Trim();
                result.Add(new LovePlusStoryReadableLine(
                    string.IsNullOrEmpty(speaker) ? "TEXT" : speaker,
                    line.Substring(quote).Trim(),
                    false));
            }
            return result;
        }

        public IReadOnlyList<string> ResourceEvidence(int objectIndex)
        {
            var prefixes = new[]
            {
                "// 资源：",
                "// 加载图片：",
                "// 加载原始音序：",
                "// 加载音色库：",
                "// 镜头资源"
            };
            return ReadableObject(objectIndex)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(value => value.Trim())
                .Where(value => prefixes.Any(prefix =>
                    value.StartsWith(prefix, StringComparison.Ordinal)))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        public static bool TryCreate(
            LovePlusContentScanResult scan,
            out LovePlusStoryRouteAuditLibrary library,
            out string error)
        {
            library = null;
            error = null;
            if (scan?.FindPackage(PackageId)?.Status != LovePlusContentPackageStatus.Available)
            {
                error = "The story-route-audit package is unavailable.";
                return false;
            }
            try
            {
                var auditFile = RequireFile(scan, AuditFileId);
                var graphFile = RequireFile(scan, GraphFileId);
                var readableFile = RequireFile(scan, ReadableFileId);
                var audit = JsonConvert.DeserializeObject<LovePlusStoryAuditDocument>(
                    File.ReadAllText(auditFile.FullPath));
                var graph = JsonConvert.DeserializeObject<LovePlusDemoStoryGraph>(
                    File.ReadAllText(graphFile.FullPath));
                var source = File.ReadAllText(readableFile.FullPath);
                Validate(audit, graph, source);
                library = new LovePlusStoryRouteAuditLibrary(audit, graph, readableFile, source);
                return true;
            }
            catch (Exception exception) when (
                exception is IOException ||
                exception is UnauthorizedAccessException ||
                exception is JsonException ||
                exception is InvalidDataException ||
                exception is ArgumentException)
            {
                error = exception.Message;
                return false;
            }
        }

        private static void Validate(
            LovePlusStoryAuditDocument audit,
            LovePlusDemoStoryGraph graph,
            string source)
        {
            if (audit == null || audit.schema != LovePlusStoryAuditDocument.SupportedSchema ||
                audit.candidates == null || audit.candidates.Length != 10 ||
                audit.candidate_count != 10 || audit.approved_count != 5)
            {
                throw new InvalidDataException("The M9 story candidate audit is invalid.");
            }
            var candidateIds = new HashSet<int>(audit.candidates.Select(value => value.object_index));
            if (candidateIds.Count != 10 || audit.candidates.Any(value =>
                    value == null || string.IsNullOrWhiteSpace(value.title_zh) ||
                    string.IsNullOrWhiteSpace(value.decision)))
            {
                throw new InvalidDataException("The M9 candidate set is incomplete.");
            }
            if (graph == null || graph.schema != LovePlusDemoStoryGraph.SupportedSchema ||
                graph.route_id != "manaka-friendship-demo-v1" || !graph.non_romantic ||
                graph.original_chronology_claimed || graph.save_boundary != "after_each_node" ||
                graph.replay_updates_story_progress || graph.nodes == null || graph.nodes.Length != 8 ||
                graph.nodes.Last().kind != "portable_ending")
            {
                throw new InvalidDataException("The M9 route graph contract is invalid.");
            }
            var approved = graph.nodes
                .Where(value => value.scene_id == "lp2:NLP_01:t001")
                .Select(value => value.object_index)
                .ToArray();
            if (!approved.SequenceEqual(new[] { 0, 1, 4, 5, 12 }))
            {
                throw new InvalidDataException("The M9 friendship route order is invalid.");
            }
            if (audit.explicit_exclusions == null || !audit.explicit_exclusions.Any(value =>
                    value.scene_id == "lp2:script:t028" && value.object_index == 11))
            {
                throw new InvalidDataException("The t028/object11 exclusion is missing.");
            }
            var blocks = SplitReadableObjects(source);
            if (candidateIds.Any(value => !blocks.ContainsKey(value)))
            {
                throw new InvalidDataException("The readable t001 source is missing a candidate object.");
            }
            var objectFour = blocks[4];
            if (ChoiceOption.Matches(objectFour).Count != 3 ||
                !objectFour.Contains("friendModeAddTokimekiBySelected") ||
                objectFour.Split(new[] { "friendModeAddCharaTypePoint" }, StringSplitOptions.None).Length - 1 < 3)
            {
                throw new InvalidDataException("Object 4 portable choice evidence is incomplete.");
            }
        }

        private static Dictionary<int, string> SplitReadableObjects(string source)
        {
            if (string.IsNullOrWhiteSpace(source))
            {
                throw new InvalidDataException("The readable t001 source is empty.");
            }
            var matches = ObjectMarker.Matches(source);
            var result = new Dictionary<int, string>();
            for (var index = 0; index < matches.Count; index++)
            {
                var start = matches[index].Index;
                var end = index + 1 < matches.Count ? matches[index + 1].Index : source.Length;
                var objectIndex = int.Parse(matches[index].Groups[1].Value);
                result.Add(objectIndex, source.Substring(start, end - start).Trim());
            }
            return result;
        }

        private static LovePlusContentFileResult RequireFile(
            LovePlusContentScanResult scan,
            string fileId)
        {
            var file = scan.FindFile(PackageId, fileId);
            if (file == null || file.Status != LovePlusContentFileStatus.Available)
            {
                throw new InvalidDataException("Missing verified M9 file: " + fileId);
            }
            return file;
        }
    }
}
