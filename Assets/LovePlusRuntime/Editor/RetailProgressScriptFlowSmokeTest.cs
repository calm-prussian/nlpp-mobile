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
    /// <summary>Original060/2,060/4,938/0-1 and954/12 CFG with actual
    /// 403/404/405/488 handlers, real SceneData dialogue/choice tickets and VM
    /// resume. Unrelated060 conversations, p900 reflection waits and the final
    /// old-skinship callee are explicit RETURN boundaries. Audio, graphics,
    /// timings and unrelated EVS/season/Fashion inputs are controlled services.
    /// No target return is substituted, no high completion value is injected,
    /// and this does not establish natural eligibility or device acceptance.</summary>
    public static class RetailProgressScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly long[] TargetNatives = { 403, 404, 405, 488 };
        private static readonly uint[] PresentationTerminals =
            { 1, 5, 6, 7, 9, 10, 11, 12, 13, 14, 21, 24, 26, 34, 43, 50, 52, 53, 54, 55, 75, 279, 334, 484 };
        private sealed class Source
        {
            public readonly string Script, Sbin, Dbin, Ir;
            public Source(string script, string sbin, string dbin, string ir)
            { Script = script; Sbin = sbin; Dbin = dbin; Ir = ir; }
        }
        private static readonly Source[] Sources =
        {
            new Source("t060", "1873b2ad65c59d43494508306c6fb98ae9298897f3dc67697a90b0126b47e3b1", "01c8577120057731d937e63fb779bc47f7e0dc057e7466248467c9e3269d2092", "efe2bfac903d6dd2c6a8cd2a34cf6c89de0405fdf610e6714000a73b1ab76891"),
            new Source("t938", "ce9e89088c6c9d38fc4caf37875c7670d9ba587e78949ced1deea091c5a4da1a", "7d9257d9f989badb486a0d0bd6ef8e081951593f4499f87461f8fce1c133cb16", "d6ae6159fe3a6d8fa24438b92cf60eccbfad6404d3e6f8ef722b1de4aecbcfe5"),
            new Source("t954", "5ea18242fb2ccee5a713063539f840c9deefc672e88186ca885ee46a9f6c21d3", "b78296c77c3bafbcdb5ab37318bffffcfa596c35fb77e546c5cf171d294b0d26", "de8cc8ff153155305371b115bcddfc778e64c077a08f3f28465c2599667d37a2"),
            new Source("t072", "cddd52691024ee4ed51474286dbeab247805c7e60b0f308b8597aac107f7f3aa", "91736d871e876b9f68b8731ba55eebeac570aa605fac504345743920afb725a2", "5a128e8c6a2608cb82f319f442f1aa077be96621655aa24a0ccdcccaca6e81e1"),
            new Source("t141", "a6054aead78ba9333ec60b810da9167d8bc5a1a289714a0414d774535b126c19", "008098890183902a768868ac1c9431e79989fcacf4f917f167a11fdcb52113d1", "cbc5470b22221cc884166d5a9ab2532880c9b06f296baa5e99b610816623eb8e"),
            new Source("k060", "b0b549ae2e2b9b65c75fda48d98f8fc9dd5787265da8c9bd4642a0d70f123fb3", "38ec1ef18587f92981bc7308605b9bf51ee752a9f212d4556da0e683c658337a", "97f88c623646ad68493f815d12c7c8dbb368537402714acbe0872fde9ba27098"),
            new Source("k938", "c6ea53894e69b4c9decdeee730551a1932ba3a8f7b5d0e4aa62b3fc1f4ed7167", "05dfef8983fa97d50c0e478f5831316b665000ea5fa377f9527726b66d099d93", "331dae0c62a4b02efd7bbeb533d864eca0598bedd020e10d2da70337aed2a3c5"),
            new Source("k954", "7786a4e14c3f8a8052dff0b1efe1e4ff63fa099e2325a97147448d1656db5d53", "21ac5bd1a225b377682f508911f48f4804badf34dec3ab83e54597da18671463", "ed4d75cac6402787d2904c0010a1fb8f50f6beace6b2f095f6c96d3a6075af50"),
            new Source("k072", "b3959484775f57bdb59ce2a5ecbe42ae08861b6a3825b262fb827700835e6bed", "c0d242f83709351a90ca2458a2ecb3dca53bf4ea5818b45a2c70cf29d7013afc", "f3569830a2b6ec81161dc6511ef52dd2b1ea1b604a773a6c83a282cc9d81dfbe"),
            new Source("k141", "5abc1cd2bc1b7f9e4c41d4e3f7fe7fef28f7d80d953ce3dabee6ab6a50bf5831", "fd478328fe9917054d1740aaf695d810b76f06a2495b9012b0277507e20ea538", "686ece6c35f7b98e558243d45bc725986e8a5525e14b6a483ae6375cae2f7240"),
            new Source("a060", "62a145b45ec76113685be125d5a5edcd15e5f5dddf2674d58e3d845824e7789f", "90e57283a2a52df9bb053baebe5f5ec965de4a99a2b4ada63825971e91b28966", "fd9ae5d36873661d5eb3e22a6aeb01a715fde67eea51a8356d3369ca0adc7a94"),
            new Source("a938", "a785829ed2c4467acbc359f18a519591b28dde55e04abdd7e60cc8036ce2277b", "a83fe70f266ac5aa9564d40fbbe22cfe79e291c7dc0af0394d41ebea3e9c615e", "4e39febfa3292c2039088504be7fb38b8266910a431f8b158aaae769bddc0ff9"),
            new Source("a954", "2d66db38b27440a16dbd66b2873e52eb091f89017e3f1ad39e3a2d203c9f1a28", "72c5fb51c826f8e30f28fb64f5d0a246a1d3f92ca32e27fec72303d5813f2371", "f113900631ab03b8d28c7062a88841d2fbfd98008080984dbdefa0dafaa04341"),
            new Source("a072", "8fe986b598b3849f36316dfdb4fe88f6e9a638ecfd3dc55356309dfc36b47e0e", "8d3d591022654bcc557e9188de16eed7e36678dff07837961937fdb2012c6224", "20d199e895ec82de6a549370ef53bd849dcaf33f5e9d130e3df54c7b876a0beb"),
            new Source("a141", "c01ff2f3afad2e74078f57380136cb1175c93901fc744bb8f94b42799f7fe543", "511b8b70293cd5196cb044f837bc6379be3043343773410483dc885b8e882c77", "5f7c0b79640a433d58c24492c31cfdbfc2988516119a10754abc23c789d275f7"),
            new Source("p938", "41c3ef63a5743489ad9c1a3bf1119191ec832369816b23c735322134936b349c", "9cf63e69ba7f3421ef68b7802a5af95ac53e1d3fd980a8dd24e9d7b17bb03311", "fb68f04f52fa2ddabbad4fcb9e2a50ac8d60aba1b4500ed40d539efb7399fe76"),
            new Source("p900", "419117298467a713a41dc1887377125822012d1af7d0be3557e71e372a63c24a", "88d317318ddb741ed43efe3647c5d604fd438709217223946ff43640e7ccd935", "82781d722b3ecee9c2aed770358dfc47bfac39df7ed021cb99a9100edc4702e8"),
        };

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "The original code image changed.");
            var catalog = JObject.Parse(File.ReadAllText(Path.Combine(content, "catalog.json")));
            var declared = catalog["packages"].SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in Sources)
            {
                var basePath = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", source.Script);
                Need(Digest(File.ReadAllBytes(basePath + ".sbin2")) == source.Sbin &&
                    Digest(File.ReadAllBytes(basePath + ".dbin2")) == source.Dbin, "Formal retail SBN/DBN changed: " + source.Script);
                var relative = "scenarios/script/" + source.Script + ".scenario.json.gz";
                var bytes = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(bytes) == source.Ir && (string)declared[relative]["sha256"] == source.Ir &&
                    bytes.Length == (int)declared[relative]["size"], "Verified formal IR changed: " + source.Script);
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source.Script + ".sbin2", StringComparison.Ordinal),
                    "Progress fixture mixed a non-retail bank.");
                documents.Add(source.Script, document);
            }
            Need(Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/scene_data_index_v1.json"))) ==
                "8ae61b90ea489acd8e5a9fa0f75b187aa74fc7661c0ef75f09bec8c41f19f39c" &&
                Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack"))) ==
                "0b437653a9fc1689d4f0e62c3e9758948b9be318120fd82501c9519d12973bf6", "Formal SceneData changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")),
                Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var item in documents) scenes.Add(item.Value, pack.ReadScene("lp2:script:" + item.Key));
            var expectedCoverage = VerifySites(documents);
            var coverage = new HashSet<string>();
            for (var girl = 0; girl < 3; girl++)
            {
                Run(documents, scenes, girl, "060", 2, 1, 0, 1, coverage);
                Run(documents, scenes, girl, "060", 4, 1, 0, 1, coverage);
                Run(documents, scenes, girl, "938", 1, 1, 0, 1, coverage);
                Run(documents, scenes, girl, "938", 1, 2, 0, 1, coverage);
                Run(documents, scenes, girl, "938", 0, 1, 0, 1, coverage);
                for (var fashion = 0; fashion < 4; fashion++)
                    Run(documents, scenes, girl, "954", 12, 1, fashion, (uint)(fashion + 1), coverage);
            }
            Need(coverage.SetEquals(expectedCoverage) && coverage.Count == 18,
                "Actual retail constants must execute18 of27 static sites; nine higher-threshold query sites stay unreachable.");
            Debug.Log("LOVEPLUS_RETAIL_PROGRESS_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases +
                " static27/executed18/high-threshold-unreachable9/060-low-spot-and-memory/060-first-travel/938-EVS-choice-present-absent/938-minigame-topic/954-self6-7/real-dialogue-choice-resume;" +
                " unrelated_calls_and_presentation_terminals=1 controlled_EVS_season_Fashion=1 natural_eligibility=0 pixels=0 device=0");
        }

        private static HashSet<string> VerifySites(Dictionary<string, ScenarioIrDocument> documents)
        {
            var reached = new HashSet<string>();
            var counts = new Dictionary<long, int>();
            foreach (var source in documents)
            foreach (var obj in source.Value.objects)
            foreach (var op in obj.blocks.SelectMany(block => block.operations).Where(op => op.op == "call_native" && TargetNatives.Contains(op.function_id)))
            {
                counts.TryGetValue(op.function_id, out var count); counts[op.function_id] = count + 1;
                var girl = Array.IndexOf(Girls, source.Key.Substring(0, 1));
                Need(girl >= 0, "A target unexpectedly moved to a common script.");
                Need(obj.entry_points.Any(e => e.selector == 0), "Original target has no declared selector0.");
                if (op.function_id == 403 || op.function_id == 404)
                    Need(op.argument_count == 0, "Original403/404 arity changed.");
                else
                    Need(op.argument_count == 1 && op.arguments.Single().value.kind == "constant" &&
                        (uint)op.arguments.Single().value.value == (uint)(op.function_id == 405 ? girl : 3), "Original405/488 literal input changed.");
                //Retail404/405 always return0, so only each girl's first
                //call before the higher-threshold chain actually executes.
                if (op.function_id == 404 || op.function_id == 405)
                {
                    var first = obj.blocks.SelectMany(block => block.operations)
                        .Where(other => other.op == "call_native" && other.function_id == op.function_id)
                        .Min(other => other.source_offsets[0]);
                    if (op.source_offsets[0] != first) continue;
                }
                reached.Add(Site(source.Key, obj.index, op.source_offsets[0]));
            }
            Need(counts.Count == 4 && counts[403] == 9 && counts[404] == 6 && counts[405] == 9 && counts[488] == 3,
                "Original27 static progress sites changed.");
            return reached;
        }

        private static void Run(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
            int girl, string suffix, int index, int evs, int fashion, uint seed, HashSet<string> coverage)
        {
            using var fixture = new Fixture(documents, scenes, girl, evs, fashion, seed);
            fixture.Run(suffix, index, coverage); cases++;
        }

        private sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink
        {
            private readonly Dictionary<string, ScenarioIrDocument> documents;
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly SceneDataPresentationCatalog scenes;
            private readonly Dictionary<ulong, string> names;
            private readonly HashSet<ulong> terminals = new HashSet<ulong>();
            private readonly string prefix;
            private readonly int girl, evs;
            private readonly ScenarioGameState state = new ScenarioGameState();
            private readonly ScenarioRuntime runtime;
            private readonly List<string> dialogue = new List<string>();
            private readonly List<(string Script, int Object, int Selector)> calls = new List<(string, int, int)>();
            private readonly List<(string Site, long Native, uint[] Arguments, uint Result)> queries = new List<(string, long, uint[], uint)>();
            private readonly List<string> events = new List<string>();
            private int choices, dialogueResumes, choiceResumes;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
                int girl, int evs, int fashion, uint seed)
            {
                this.documents = documents; this.scenes = scenes; this.girl = girl; this.evs = evs; prefix = Girls[girl];
                names = documents.SelectMany(source => source.Value.objects.Select(obj => (obj.route.Key, Script: source.Key)))
                    .ToDictionary(row => row.Key, row => row.Script);
                foreach (var source in documents)
                foreach (var obj in source.Value.objects)
                {
                    if (source.Key.EndsWith("060", StringComparison.Ordinal) && !new[] { 2, 4, 9 }.Contains(obj.index) ||
                        source.Key == "p900")
                    {
                        terminals.Add(obj.route.Key); scripts.Add(Terminal(obj));
                    }
                    else scripts.Add(obj);
                }
                //The unrelated final old-interaction call is identified by
                //its actual immutable938 operand. Its body/UI is not tested.
                var old = documents[prefix + "938"].RequireObject(0).blocks.SelectMany(block => block.operations)
                    .Single(op => op.op == "dispatch_token64" && (op.target_route_high >> 8 & 0xffffu) == 913);
                var oldRoute = ((ulong)old.target_route_high << 32) | old.target_route_low;
                terminals.Add(oldRoute); names.Add(oldRoute, "old-interaction-terminal");
                scripts.Add(new ScenarioObjectIr
                {
                    route = new ScenarioDispatchRoute { dispatch_route_high = old.target_route_high, dispatch_route_low = old.target_route_low },
                    entry_points = new[] { new ScenarioEntryPoint { selector = old.entry_selector, target = "terminal" } },
                    blocks = TerminalBlocks()
                });
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                state.BindRandomStream(new ScenarioRandomStream(seed));
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                runtime = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(0), RejectGenericPortableCommands = true };
                runtime.BindScriptInputs(new DateTime(2026, 11, 13, 20, 0, 0), new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1));
                foreach (var native in PresentationTerminals)
                    commands.Register(native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                //Explicit unrelated owner inputs, not the four target results.
                commands.Register(29, _ => ScenarioCommandResult.Completed(0), replace: true); //Camera group query.
                commands.Register(56, _ => ScenarioCommandResult.Completed(37), replace: true); //938 scene spot.
                LovePlusLoverPlayerNameSession.InitializeNativeConstructor(state);
                state.WriteNativeValue(0x4c510186, (uint)evs);
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs());
                commands.Register(128, _ => ScenarioCommandResult.Completed(0), replace: true); //Seasonal scene resource branch.
                commands.Register(402, _ => ScenarioCommandResult.Completed(0), replace: true); //Exclude unrelated long-court topics.
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.Appearance.style_263 = checked((sbyte)fashion);
                LovePlusRelationshipParameterCommands.Bind(runtime,
                    new LovePlusRelationshipParameterCommands.Inputs { Lover = progression.LoverMode });
                LovePlusSharedFlagProcessOwners.BindState(runtime, 0, 0, null);
                foreach (var native in new uint[] { 83, 335, 336, 409 })
                {
                    var id = native;
                    commands.Register(id, _ => throw new InvalidOperationException("Unexpected unrelated query branch: " + id), replace: true);
                }
                commands.CompatibilityFallbackApplied += (_, fallback) =>
                    throw new InvalidOperationException("Retail progress generic fallback: " + fallback.FunctionId);
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var native = context.Operation.function_id;
                    if (!TargetNatives.Contains(native)) return;
                    var active = runtime.CurrentScenarioObject;
                    var expected = native == 403 || native == 488 ? (uint)context.Arguments.Count : 0u;
                    Need(result.ReturnValue == expected, "A real target handler disagrees with retail return semantics.");
                    queries.Add((Site(names[active.route.Key], active.index, context.Operation.source_offsets[0]),
                        native, context.Arguments.ToArray(), result.ReturnValue));
                };
                runtime.ScriptCallStarted += (operation, target) =>
                {
                    var script = names[target.route.Key];
                    calls.Add((script, target.index, operation.entry_selector));
                    if (!terminals.Contains(target.route.Key)) events.Add("C:" + script + ":" + target.index + ":" + operation.entry_selector);
                };
            }

            public void Run(string suffix, int index, HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors();
                var before = state.CaptureRandomState();
                var status = runtime.Start(documents[prefix + suffix].RequireObject(index), 0);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 160)
                {
                    var ticket = runtime.PendingTicket;
                    Need(ticket != null, "A formal wait lost its actual ticket.");
                    if (ticket.Kind == ScenarioTicketKind.Choice)
                    {
                        Need(ticket.Payload == 5 && choices == 1, "938 did not present its actual five-item SceneData choice.");
                        choiceResumes++; status = runtime.Resume(ticket, 5);
                    }
                    else
                    {
                        Need(ticket.Kind == ScenarioTicketKind.Dialogue, "Progress flow opened an unproved modal/timing wait.");
                        dialogueResumes++; status = runtime.Resume(ticket, 0);
                    }
                }
                Need(status == ScenarioRuntimeStatus.Completed && runtime.PendingTicket == null,
                    "Original progress CFG did not complete: " + prefix + suffix + "/" + index + " " + runtime.Error);
                Need(dialogueResumes == dialogue.Count && choiceResumes == choices,
                    "Actual SceneData dialogue/choice wait and Resume counts differ.");
                foreach (var query in queries) coverage.Add(query.Site);
                if (suffix == "060" && index == 2)
                {
                    Need(dialogue.SequenceEqual(Records(prefix + "060", 2, 0, 1, 4, 8)), "404/405 did not select the original two low-completion records.");
                    Need(queries.Select(q => q.Native).SequenceEqual(new long[] { 404, 405 }) &&
                        queries[1].Arguments.SequenceEqual(new[] { (uint)girl }), "Original060 progress query order/girl literal changed.");
                }
                else if (suffix == "060")
                {
                    Need(dialogue.SequenceEqual(Records(prefix + "060", 4, 0, 1, 2, 3, 6, 7, 10)), "403 did not select the long first-travel dialogue.");
                    Need(queries.Count == 1 && queries[0].Native == 403, "060/4 called a different query chain.");
                }
                else if (suffix == "938" && index == 1)
                {
                    Need(dialogue.SequenceEqual(EntryDialogue()), "403/EVS chose another actual938 calling-name dialogue sequence.");
                    Need(queries.Count == 1 && queries[0].Native == 403 && choices == (evs >= 2 ? 1 : 0),
                        "938 EVS owner did not independently gate the existing choice.");
                    Need(calls.Count(c => c.Script == "p938" && c.Selector == 2) == choices,
                        "938 invented or skipped the original p938 selector2 choice call.");
                }
                else if (suffix == "938")
                {
                    var expected = EntryDialogue().Concat(Records(prefix + "060", 2, 0, 1, 4, 8))
                        .Concat(Records(prefix + "060", 4, 0, 1, 2, 3, 6, 7, 10))
                        .Concat(Records(prefix + "060", 9, 0, 1, 2, 3));
                    Need(dialogue.SequenceEqual(expected), "938 root did not restore its real060 progress/travel/game-topic dialogue order.");
                    Need(queries.Select(q => q.Native).SequenceEqual(new long[] { 403, 404, 405, 403, 403 }),
                        "938 root queried another bridge/progress order.");
                    Need(calls.Count(c => c.Script == prefix + "060" && c.Object == 9) == 1,
                        "403 zero did not include the original minigame invitation topic.");
                }
                else VerifyBath();
                Need(suffix == "954" ? !state.CaptureRandomState().SequenceEqual(before) : state.CaptureRandomState().SequenceEqual(before),
                    "Only954's real random conversation should consume the shared stream.");
            }

            private IEnumerable<string> EntryDialogue()
            {
                var expected = new List<string> { Record("p938", 0, 0), Record(prefix + "938", 1, 0), Record("p938", 0, 1) };
                if (evs >= 2)
                { expected.Add(Record(prefix + "938", 1, 1)); expected.Add(Record("p938", 0, 10)); }
                expected.AddRange(Records("p938", 0, 11, 0, 12, 13));
                return expected;
            }

            private void VerifyBath()
            {
                Need(queries.Count == 1 && queries[0].Native == 488 && queries[0].Arguments.SequenceEqual(new uint[] { 3 }) &&
                    queries[0].Result == 1, "The formal488(3) did not retain arity1.");
                var self = calls.Where(c => c.Script == prefix + "954" && c.Object == 12).Select(c => c.Selector).ToArray();
                Need(self.Length >= 5 && self.Count(s => s == 3) >= 1 && self.Count(s => s == 4) >= 1 &&
                    self.SkipWhile(s => s != 5).SequenceEqual(new[] { 5, 6, 7 }), "954 did not return from its real5->6->7 nested calls in order.");
                var six = events.IndexOf("C:" + prefix + "954:12:6");
                var seven = events.IndexOf("C:" + prefix + "954:12:7");
                Need(six >= 0 && seven > six, "488 skipped/reordered the original self6/self7 branches.");
                var body = events.Skip(six + 1).Take(seven - six - 1).Where(e => e.StartsWith("D:", StringComparison.Ordinal)).ToArray();
                var clothes = events.Skip(seven + 1).Where(e => e.StartsWith("D:", StringComparison.Ordinal)).ToArray();
                Need(body.Length == 2 && clothes.Length == 2, "954 body and clothing conversations lost their actual dialogue resumes.");
                var bodyIds = body.Select(e => e.Substring(2)).ToArray();
                var gain = Records(prefix + "072", 235, 0).Concat(Records(prefix + "141", 148, 0)).Concat(Records(prefix + "141", 149, 0));
                var loss = Records(prefix + "072", 236, 0).Concat(Records(prefix + "141", 150, 0)).Concat(Records(prefix + "141", 151, 0));
                Need(gain.Contains(bodyIds[0]) && (bodyIds[1] == Record(prefix + "072", 237, 0) || bodyIds[1] == Record(prefix + "141", 152, 0)) ||
                    loss.Contains(bodyIds[0]) && (bodyIds[1] == Record(prefix + "072", 238, 0) || bodyIds[1] == Record(prefix + "141", 153, 0)),
                    "954 selected an inconsistent pair of original body-comment leaves.");
                Need(Enumerable.Range(239, 3).Any(o => clothes[0] == "D:" + Record(prefix + "072", o, 0)) &&
                    Enumerable.Range(242, 5).Any(o => clothes[1] == "D:" + Record(prefix + "072", o, 0)),
                    "954 did not resume its actual clothing/underwear dialogue leaves.");
                var leaves = calls.Where(c => c.Script == prefix + "072" || c.Script == prefix + "141").ToArray();
                Need(dialogue.SequenceEqual(leaves.Select(c => Record(c.Script, c.Object, 0))),
                    "A954 nested return reordered or duplicated the original single-record voice leaves.");
            }

            public void ShowDialogue(SceneDialogueLine line)
            {
                Need(!string.IsNullOrWhiteSpace(line.Text), "Formal SceneData text is empty.");
                var active = runtime.CurrentScenarioObject;
                var script = names[active.route.Key];
                if (script.EndsWith("072", StringComparison.Ordinal) || script.EndsWith("141", StringComparison.Ordinal))
                {
                    var flags = active.blocks.SelectMany(block => block.operations).Where(op => op.op == "call_native" && op.function_id == 76).ToArray();
                    Need(flags.Length == 1 && state.ReadBitFlag((uint)flags[0].arguments.Last().value.value) == 1,
                        "The real leaf76 flag was bypassed before its dialogue.");
                }
                dialogue.Add(line.RecordId); events.Add("D:" + line.RecordId);
            }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> candidates)
            {
                Need(candidates.Count == 5 && candidates.Select(c => c.RecordId).SequenceEqual(Records("p938", 0, 2, 3, 4, 5, 6)) &&
                    candidates.All(c => !string.IsNullOrWhiteSpace(c.Text)), "The existing p938 SceneData choice records changed.");
                choices++;
            }
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void Dispose() { }
        }

        private static ScenarioObjectIr Terminal(ScenarioObjectIr source) => new ScenarioObjectIr
        {
            index = source.index, route = source.route,
            entry_points = source.entry_points.Select(e => new ScenarioEntryPoint { selector = e.selector, target = "terminal" }).ToArray(),
            blocks = TerminalBlocks()
        };
        private static ScenarioBasicBlock[] TerminalBlocks() => new[]
        {
            new ScenarioBasicBlock { label = "terminal", operations = Array.Empty<ScenarioOperation>(),
                state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = Constant(0) } }
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static IEnumerable<string> Records(string script, int obj, params int[] records) => records.Select(r => Record(script, obj, r));
        private static string Record(string script, int obj, int record) => "lp2:script:" + script + ":object:" + obj.ToString("D4") + ":record:" + record.ToString("D3");
        private static string Site(string script, int obj, int offset) => script + ":" + obj + ":" + offset;
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
