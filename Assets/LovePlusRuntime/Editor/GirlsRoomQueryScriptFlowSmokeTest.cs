using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Unmodified retail937 entry0 prefixes and complete object18,
    /// real native75 map production,355/372/88/76 and SceneData suspension.
    /// The debugger stops the entry prefix before native3, after both room
    /// queries, the real room visit write and its invitation dialogue. This
    /// does not execute or claim the later Quiz reward/skinship activity.
    /// Entry selection, Style/Feeling and RNG seed are controlled fixtures;
    /// graphical, audio and timer services are explicit terminal seams.</summary>
    public static class GirlsRoomQueryScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly uint[] PresentationTerminals = { 1, 5, 6, 7, 23, 26, 31, 33, 34, 50, 52, 53, 54 };
        private sealed class Source
        {
            public readonly string Name, Sbin, Dbin, Ir;
            public Source(string name, string sbin, string dbin, string ir)
            { Name = name; Sbin = sbin; Dbin = dbin; Ir = ir; }
        }
        private static readonly Source[] Sources =
        {
            new Source("t937", "4b2e01cde33c196517251e25d6e916fa143db20fdb3777cb5947b569047f592e", "e31b3a259aa6c79f8e9e6d2049746042cf3aa65caf7c993908343ab1820127fa", "4621cc600a73b39a85f63fcccf0161f1f816c71a2e2c7ba1213141da0caa5239"),
            new Source("t015", "95fbbcf4034cc9e8a7e41df083f0935241b217ad87f5b2adf2ae50f5def96056", "70be540bd164e7f1fa3250db42831be59562b9d303b953551b69fcac7113d0b2", "a2cdfb674e10a0313c58224f65309cfcdff358b929fe112e983f5f14daae94af"),
            new Source("t129", "6af4785fa7659290933e05e90455dd84b6b99984223a740cc97d6b1a3dc40c7f", "6f6f749475e2b533a533a8a176193cbb99913effe31d45c8d9e554b88b9aa585", "ede9e8c74dac40116d8ccd5139bebb9c66825841ab90599aec9e156fc93d0f7a"),
            new Source("t800", "8e324c4a432bbff715a1b35450eb3fa84c98315f6ce8a4a3843409bb09d9f7ea", "b34f15d5c6a24ebac6a3488ba0500a8b4fec0fc9f45d975e8fdbaf1a8029b805", "30075308ae6e73ba598f33777bd0cbf340df534ad2b6bf39884d91b6298838fb"),
            new Source("k937", "5dd637b13043ecd06d61c622793bdd3dee6887458f717b5c5c991ae11dcecd02", "b8231b39fec487a95dd9291d4562d67973d3619c670e351161600b75077ab219", "633cdc1f0aa4f5ea98fcbc2fd22cab8c2a32afff47458a15dce1e8a27451e9b0"),
            new Source("k015", "0b72913a907b048ed4437c530f794df94a165bfa0cd122b61bacd3e976cbfcb5", "9f4ae673e42fa7a221ed642961899b686ba281a87f81eaa9d05367048e01d3a1", "3e699df742df657d7847162c4457ff55d93015eac62a1c18fbd33cd30d7b5859"),
            new Source("k129", "1f255cfa708ef3deb16cdc444b90659c74057b483bc203743f54b1abd4a41878", "2ebdf523a1b66261d44877549d69bf497971c6f6ecb6004868d694185851bb6c", "b583acbc174620a783e341fe839064486b4fdbace3c94a48891fc8bbe41d76ef"),
            new Source("k800", "6f346dd4fe95be414955a5b4e3b99704db7a12e778e31ce5163b84e017ffd915", "cff6c82fd06c8f14ab424ca3bf3a02ead744098f1b9e8154b11807142c5e243e", "91cdfd8df4aadd5dffe6d07429c1aefc2d5a9876d796c642a4f73e11a13e07a2"),
            new Source("a937", "660788f34e3e4f7cd57f934b720fe19a5c34fbd5f1d5828a31bfa5c488297346", "6d0faac5aa33f459e7d60be3c513577fe3f9bac3f94732a06849fc4b705fba48", "f1019a61eec92c139fd94feb2bc98a7a8e148a3970b147d2070486dab3a600a7"),
            new Source("a015", "45b33c50a5ec3154836d38bde64b6975d50b6b3f1b0e1a798838d6e2caa444c2", "ff87b44be85e311f330e22e04b4e115025a539952e92247a5da792601254a098", "a1e5d343fd2db47473841a883cad7f94f826092fcfb38069549d18ef6c9acfea"),
            new Source("a129", "6331687791c97a27a0cc7df155b86e60935c02e1a1c44472200ac28d1ca51a59", "d381b0a4f9d9ca8a4e9d61abdef339afcf6e64185bdbec65eaeea5b3a863c110", "69dd2e9b0f152f23bbefce3d2309e87befb613d48feb329f7309fd64b2dd965f"),
            new Source("a800", "36470dda978e5c42bea2e517706a532f0ca72ba462ac72ec406615b267b63304", "567441b7e0d5679939221a3f027dcf5965333c1a1a36223ba1f9af3e40008712", "e4ea9e14ab8f0649776eed648aba4b327ebd66725071ab83d949f1e5d9d04bce"),
        };

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "Native input identity changed.");
            var documents = LoadDocuments(root, content);
            Need(Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/scene_data_index_v1.json"))) ==
                "8ae61b90ea489acd8e5a9fa0f75b187aa74fc7661c0ef75f09bec8c41f19f39c" &&
                Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack"))) ==
                "0b437653a9fc1689d4f0e62c3e9758948b9be318120fd82501c9519d12973bf6", "SceneData identity changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")),
                Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var document in documents) scenes.Add(document.Value, pack.ReadScene("lp2:script:" + document.Key));
            VerifySites(documents);
            var coverage = new HashSet<string>();
            var randomBranches = new HashSet<string>();
            var dialogueBranches = new HashSet<string>();
            for (var girl = 0; girl < 3; girl++)
            for (var variant = 0; variant < 3; variant++)
            {
                var map = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(map);
                using (var first = new Fixture(documents, scenes, map, girl, variant, -1, 207, 99))
                    first.RunVisit(0, coverage, randomBranches);
                byte previous = 1;
                foreach (var seed in new uint[] { 1, 2, 3, 5 })
                {
                    using var again = new Fixture(documents, scenes, map, girl, variant, -1, 207, seed);
                    again.RunVisit(previous++, coverage, randomBranches);
                }
            }
            for (var girl = 0; girl < 3; girl++)
            foreach (var style in new sbyte[] { -1, 0, 1, 2, 3 })
            foreach (var feeling in new[] { 207, 208, 239, 240 })
            {
                var map = new ScenarioGameState();
                LovePlusSharedMapState.InitializeNewPlayer(map);
                using var fixture = new Fixture(documents, scenes, map, girl, 0, style, feeling, 71);
                fixture.RunCostume(coverage, dialogueBranches);
            }
            Need(coverage.Count == 21, "Real execution missed one of the21 retail query sites.");
            Need(randomBranches.SetEquals(new[] { "0:0", "0:1", "1:0", "1:1" }), "Actual repeat RNG missed a greeting combination.");
            Need(dialogueBranches.Count == 18, "Actual style/Feeling did not exercise all six dialogue routes for every girl.");
            Debug.Log("LOVEPLUS_GIRLSROOM_QUERY_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases +
                " original21-sites/937-12-13-14-entry0-prefix/937-18-complete/75-real-shared-map/355-first-repeat/372-Style-Feeling/88/76/real-SceneData-dialogue-resume;" +
                " controlled_entry_style_feeling_seed=1 debugger_prefix_boundary=before-native3 later_Quiz_rewards=0 graphics_audio_timing=0 natural_eligibility=0 device=0");
        }

        private static Dictionary<string, ScenarioIrDocument> LoadDocuments(string root, string content)
        {
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(content, "catalog.json")));
            var declared = catalog["packages"].SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var result = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in Sources)
            {
                var path = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", source.Name);
                Need(Digest(File.ReadAllBytes(path + ".sbin2")) == source.Sbin &&
                    Digest(File.ReadAllBytes(path + ".dbin2")) == source.Dbin, "Formal SBN/DBN identity changed: " + source.Name);
                var relative = "scenarios/script/" + source.Name + ".scenario.json.gz";
                var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == source.Ir && (string)declared[relative]["sha256"] == source.Ir &&
                    bytes.Length == (int)declared[relative]["size"], "Verified formal IR changed: " + source.Name);
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source.Name + ".sbin2", StringComparison.Ordinal),
                    "A non-retail script bank was loaded.");
                result.Add(source.Name, document);
            }
            return result;
        }

        private static void VerifySites(Dictionary<string, ScenarioIrDocument> documents)
        {
            for (var girl = 0; girl < Girls.Length; girl++)
            {
                var sites = documents[Girls[girl] + "937"].objects.SelectMany(obj => obj.blocks.SelectMany(block => block.operations)
                    .Where(op => op.op == "call_native" && (op.function_id == 355 || op.function_id == 372))
                    .Select(op => (Object: obj.index, Offset: op.source_offsets[0], Native: op.function_id, Arity: op.argument_count,
                        Girl: op.arguments.Single().value.value))).ToArray();
                Need(sites.Length == 7 && sites.All(site => site.Arity == 1 && (uint)site.Girl == (uint)girl), "Retail query site/arity/girl changed.");
                foreach (var index in new[] { 12, 13, 14 })
                    foreach (var offset in new[] { 0x100, 0x220 })
                        Need(sites.Any(site => site.Object == index && site.Offset == offset && site.Native == 355), "Retail355 site moved.");
                Need(sites.Any(site => site.Object == 18 && site.Offset == 0x54 && site.Native == 372), "Retail372 site moved.");
            }
        }

        private sealed class Fixture : IDisposable, IScenarioPresentationSink, IScenarioScriptResolver
        {
            private readonly Dictionary<string, ScenarioIrDocument> documents;
            private readonly SceneDataPresentationCatalog scenes;
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly Dictionary<ulong, string> names;
            private readonly ScenarioGameState map;
            private readonly ScenarioRuntime runtime;
            private readonly LovePlusLoverModeState lover;
            private readonly string prefix;
            private readonly int girl, variant, feeling;
            private readonly sbyte style;
            private readonly List<(string Script, int Object, int Selector)> calls = new List<(string, int, int)>();
            private readonly List<string> dialogue = new List<string>();
            private readonly List<(uint Native, int Object, int Offset, uint Argument, uint Result)> queries = new List<(uint, int, int, uint, uint)>();
            private readonly List<uint[]> visits = new List<uint[]>();
            private readonly List<uint> random = new List<uint>();
            private readonly uint[] randomBefore;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
                ScenarioGameState map, int girl, int variant, sbyte style, int feeling, uint seed)
            {
                this.documents = documents; this.scenes = scenes; this.map = map;
                this.girl = girl; this.variant = variant; this.style = style; this.feeling = feeling; prefix = Girls[girl];
                map.BindRandomStream(new ScenarioRandomStream(seed));
                names = documents.SelectMany(item => item.Value.objects.Select(obj => (Route: obj.route.Key, Name: item.Key)))
                    .ToDictionary(item => item.Route, item => item.Name);
                foreach (var document in documents.Values) scripts.Add(document);
                var progression = new LovePlusProgressionState();
                progression.FriendMode.Complete(girl);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                lover = progression.LoverMode;
                lover.Appearance.style_263 = style;
                lover.ApplyClockFeeling(feeling);
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                runtime = new ScenarioRuntime(map, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(0) };
                var visit = new LovePlusFriendSpotVisitContext(progression.Calendar.OriginalDate, lover: lover,
                    nativeDateContextPresent: false);
                //Real standalone937 owner configuration, including its88 and
                //the reviewed355/372 binding. Neither query is replaced here.
                LovePlusLoverQuizContext.Configure(commands, runtime, lover, visit, sharedMapPresent: true);
                foreach (var native in PresentationTerminals)
                    commands.Register(native, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Room query used a fallback: " + fallback.FunctionId);
                runtime.ScriptCallStarted += (operation, target) => calls.Add((names[target.route.Key], target.index, operation.entry_selector));
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var native = (uint)context.Operation.function_id;
                    if (native == 355 || native == 372)
                    {
                        Need(context.Arguments.Count == 1, "A retail query changed its arity.");
                        queries.Add((native, runtime.ObjectIndex, context.Operation.source_offsets[0], context.RequireLastArgument(), result.ReturnValue));
                    }
                    if (native == 75) visits.Add(context.Arguments.ToArray());
                    if (native == 82) random.Add(result.ReturnValue);
                };
                randomBefore = map.CaptureRandomState();
            }

            public void RunVisit(byte previous, HashSet<string> coverage, HashSet<string> randomBranches)
            {
                Need(LovePlusFriendSpotCounts.ReadAggregate(map, 0, girl + 3) == previous, "Real previous room visit count differs.");
                var playerRoom = LovePlusFriendSpotCounts.ReadAggregate(map, 0, girl);
                scenes.ResetPresentationCursors();
                runtime.Debugger.AddNativeBreakpoint(3);
                var status = RunDialogue(runtime.Start(documents[prefix + "937"].RequireObject(12 + variant), 0));
                Need(status == ScenarioRuntimeStatus.DebugPaused && runtime.ObjectIndex == 12 + variant &&
                    runtime.CurrentDebugOperation?.function_id == 3 && runtime.CurrentDebugPause.location.sourceOffset == 0x2ba,
                    "Retail visit prefix did not stop at its actual native3 boundary: " + runtime.Error);
                Need(queries.Count == 2 && queries.All(query => query.Native == 355 && query.Object == 12 + variant &&
                    query.Argument == girl && query.Result == previous) && queries[0].Offset == 0x100 && queries[1].Offset == 0x220,
                    "Original355 did not read the same pre-increment history at both sites.");
                foreach (var query in queries) coverage.Add(prefix + ":" + query.Object + ":" + query.Offset);
                var playerBackground = girl == 0 ? 36u : girl == 1 ? 40u : 43u;
                var roomBackground = girl == 0 ? 37u : girl == 1 ? 41u : 44u;
                Need(visits.Count == 2 && visits[0].SequenceEqual(new[] { 0u, playerBackground }) &&
                    visits[1].SequenceEqual(new[] { 0u, roomBackground }), "The actual two native75 writes were bypassed or reordered.");
                Need(LovePlusFriendSpotCounts.ReadAggregate(map, 0, girl + 3) == previous + 1 &&
                    LovePlusFriendSpotCounts.ReadAggregate(map, 0, girl) == playerRoom + 1, "Native75 did not publish the proper separate map aggregates.");
                for (var other = 0; other < 3; other++)
                    if (other != girl) Need(LovePlusFriendSpotCounts.ReadAggregate(map, 0, other + 3) == 0, "A room visit incremented another girl's history.");
                Need(random.Count == (previous == 0 ? 0 : 2), "Retail first/repeat branch changed its shared RNG draw count.");
                var expectedCalls = new List<(string, int, int)> { (prefix + "800", 0, 0) };
                var leaves = new List<(string, int)>();
                var first = previous == 0 ? (prefix + "015", 21 + variant) : random[0] == 0 ?
                    (prefix + "015", 24 + variant) : (prefix + "129", 9 + variant);
                var second = previous == 0 ? (prefix + "015", 27 + variant) : random[1] == 0 ?
                    (prefix + "015", 30 + variant) : (prefix + "129", 12 + variant);
                leaves.Add(first); expectedCalls.Add((first.Item1, first.Item2, 0)); expectedCalls.Add((prefix + "800", 0, 0));
                leaves.Add(second); expectedCalls.Add((second.Item1, second.Item2, 0));
                leaves.Add((prefix + "015", 33 + variant)); expectedCalls.Add((prefix + "015", 33 + variant, 0));
                Need(calls.SequenceEqual(expectedCalls), "Retail first/repeat nested routes differ: " + string.Join("|", calls));
                Need(dialogue.SequenceEqual(DialogueRecords(leaves)), "Retail first/repeat dialogue record order differs: " + string.Join("|", dialogue));
                var expectedRandom = new ScenarioGameState(); expectedRandom.BindRandomStream(new ScenarioRandomStream(
                    randomBefore[0]));
                foreach (var draw in random) Need(expectedRandom.NextRandom(2) == draw, "Repeat greeting did not use the actual shared RNG sequence.");
                Need(map.CaptureRandomState().SequenceEqual(expectedRandom.CaptureRandomState()), "The query/prefix consumed extra RNG.");
                if (previous != 0) randomBranches.Add(random[0] + ":" + random[1]);
                Need(lover.Appearance.style_263 == style && lover.Feeling == feeling, "Room query/prefix changed relationship state.");
                cases++;
            }

            public void RunCostume(HashSet<string> coverage, HashSet<string> dialogueBranches)
            {
                var before = map.SnapshotNativeValues();
                scenes.ResetPresentationCursors();
                var status = RunDialogue(runtime.Start(documents[prefix + "937"].RequireObject(18), 0));
                Need(status == ScenarioRuntimeStatus.Completed && runtime.PendingTicket == null, "Original372 dialogue object did not reach END: " + runtime.Error);
                var special = style == -1 || style == 3;
                Need(queries.Count == 1 && queries[0].Native == 372 && queries[0].Object == 18 && queries[0].Offset == 0x54 &&
                    queries[0].Argument == girl && queries[0].Result == (special ? 1u : 0u), "Original372 did not read the actual signed Style field.");
                coverage.Add(prefix + ":18:84");
                var band = feeling >= 240 ? 2 : feeling >= 208 ? 1 : 0;
                var leaf = (special ? 112 : 70) + band;
                Need(calls.SequenceEqual(new[] { (prefix + "015", leaf, 0) }) &&
                    dialogue.SequenceEqual(DialogueRecords(new[] { (prefix + "015", leaf) })),
                    "Original Style/Feeling selected another dialogue token/record: " + string.Join("|", calls));
                dialogueBranches.Add(prefix + ":" + (special ? 1 : 0) + ":" + band);
                Need(visits.Count == 0 && random.Count == 0 && map.CaptureRandomState().SequenceEqual(randomBefore), "Costume dialogue query produced a visit or RNG draw.");
                Need(lover.Appearance.style_263 == style && lover.Feeling == feeling, "Costume query changed the actual Style/Feeling owner.");
                var after = map.SnapshotNativeValues();
                Need(before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out var value) && value == pair.Value),
                    "Costume query/dialogue created generic native KVS writes.");
                cases++;
            }

            private ScenarioRuntimeStatus RunDialogue(ScenarioRuntimeStatus status)
            {
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 30)
                {
                    var ticket = runtime.PendingTicket;
                    Need(ticket.Kind == ScenarioTicketKind.Dialogue, "The bounded room query flow opened another UI/wait.");
                    status = runtime.Resume(ticket, 0);
                }
                Need(resumes == dialogue.Count && resumes > 0, "Actual SceneData dialogue suspension/resume was bypassed.");
                return status;
            }
            private IEnumerable<string> DialogueRecords(IEnumerable<(string Script, int Object)> leaves) =>
                leaves.SelectMany(leaf => documents[leaf.Script].RequireObject(leaf.Object).blocks.SelectMany(block => block.operations)
                    .Where(operation => operation.op == "dispatch_id").OrderBy(operation => operation.source_offsets[0])
                    .Select(operation => Record(leaf.Script, leaf.Object, operation.dispatch_id)));
            public void ShowDialogue(SceneDialogueLine line)
            {
                Need(!string.IsNullOrWhiteSpace(line.Text), "The original room SceneData dialogue is empty.");
                var active = runtime.CurrentScenarioObject;
                var flag = active.blocks.SelectMany(block => block.operations).Single(operation => operation.op == "call_native" && operation.function_id == 76);
                Need(map.ReadBitFlag((uint)flag.arguments.Last().value.value) == 1, "The real leaf native76 was bypassed before dialogue.");
                dialogue.Add(line.RecordId);
            }
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr target) => scripts.TryResolve(high, low, out target);
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) => throw new InvalidOperationException("The bounded query path invented a choice UI.");
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void Dispose()
            {
                if (runtime.Status == ScenarioRuntimeStatus.DebugPaused || runtime.Status == ScenarioRuntimeStatus.Suspended)
                    runtime.ReportExternalFailure(new OperationCanceledException("Controlled937 prefix ends at the documented debugger boundary."));
            }
        }
        private static string Record(string script, int index, int record) => "lp2:script:" + script + ":object:" + index.ToString("D4") + ":record:" + record.ToString("D3");
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
