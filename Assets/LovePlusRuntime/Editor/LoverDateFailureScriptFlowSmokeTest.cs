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
    /// <summary>Unmodified retail900 failure endings,016 dialogue leaves,
    /// 800 presentation entry and p900 reflection text. Actual dialogue tickets
    /// are resumed normally; graphical/audio/timing native services are explicit
    /// terminal seams. Entry into an ending and branch inputs are fixtures,
    /// not natural qualification, graphical or device acceptance.</summary>
    public static class LoverDateFailureScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly uint[] PresentationTerminals = { 1, 5, 6, 7, 10, 12, 14, 26, 33, 34, 43, 50, 52, 53, 54, 64 };
        private sealed class Source
        {
            public readonly string Script, Sbin, Dbin, Ir;
            public Source(string script, string sbin, string dbin, string ir)
            { Script = script; Sbin = sbin; Dbin = dbin; Ir = ir; }
        }
        private static readonly Source[] Sources =
        {
            new Source("t900", "449a4d041a7bce887855459cefef5a3edf1b841aa9628ef7af7c3d0b0a54cfb5", "39ee82912cb072af17f8bc417253740f3ec62108a42c62cc0f1df6b1a961a03c", "451471c823150654f5e069d3a825736903f80a59baf787f0847d6259dc9130cc"),
            new Source("k900", "0d834fb6f2889ba4ffaad17a9e091fab26d95c66e2e6b52570c455c83c4f18b4", "6176124c7164fdc9df4f8a14195e718f88fa7717afc7c6ed1321240542c6bff3", "f2581f8447bee0f69d71cc00dafdd9daa05c3259de4455c0d7ca8f48699522c2"),
            new Source("a900", "e1bd90efb413d55d8734363bf0f7ca69058350a1c05281b099dd2c0837aabfdf", "16c9f6165047f26480dd0396e8aed116184980b182dbce83fc48e26b8edb45a7", "46f3d4fa4dfaa0779f0f075d98f5386a380f3eb85ad9ddaedee304fbc3793d4f"),
            new Source("t016", "adaa662afbb21664dd0bfec91f1a0b718eda2ab7f03b6977f15948f28c5a1b64", "3860b1c2d59c894475b1b334ddf5f84846a028235531884c8599a89f60377cc9", "f289139d89f424b57953af6aa9506708a839064d9f4b68e0810d93b5142d7b53"),
            new Source("k016", "de5144f253d5959e68888226c37c8da15bb72603587cbe4d117fabb65022d785", "de5950490ac5c2a238b549a445a8a1ca7c0ee9d1e3bddfb07340f20ecb9da446", "895f543f111503dc25fd6637ead8d885bb951bcc23e2e369daf5c756f57842f7"),
            new Source("a016", "6652c89c416cb8e1fdd2d9aa6ca32ac802c05c15af8d4c73d69789297116293d", "eda6d61be94566164abd6e8915fa1f53815220afa47c7e0390327add7cab976d", "84b69deccefe9feaff68f2b2267532483a27ddb97caff151e8933a59b93288e1"),
            new Source("t800", "8e324c4a432bbff715a1b35450eb3fa84c98315f6ce8a4a3843409bb09d9f7ea", "b34f15d5c6a24ebac6a3488ba0500a8b4fec0fc9f45d975e8fdbaf1a8029b805", "30075308ae6e73ba598f33777bd0cbf340df534ad2b6bf39884d91b6298838fb"),
            new Source("k800", "6f346dd4fe95be414955a5b4e3b99704db7a12e778e31ce5163b84e017ffd915", "cff6c82fd06c8f14ab424ca3bf3a02ead744098f1b9e8154b11807142c5e243e", "91cdfd8df4aadd5dffe6d07429c1aefc2d5a9876d796c642a4f73e11a13e07a2"),
            new Source("a800", "36470dda978e5c42bea2e517706a532f0ca72ba462ac72ec406615b267b63304", "567441b7e0d5679939221a3f027dcf5965333c1a1a36223ba1f9af3e40008712", "e4ea9e14ab8f0649776eed648aba4b327ebd66725071ab83d949f1e5d9d04bce"),
            new Source("p900", "419117298467a713a41dc1887377125822012d1af7d0be3557e71e372a63c24a", "88d317318ddb741ed43efe3647c5d604fd438709217223946ff43640e7ccd935", "82781d722b3ecee9c2aed770358dfc47bfac39df7ed021cb99a9100edc4702e8"),
        };

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            Need(Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) ==
                "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c", "The original native input changed.");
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
                    bytes.Length == (int)declared[relative]["size"], "Verified formal IR differs: " + source.Script);
                using var memory = new MemoryStream(bytes);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source.Script + ".sbin2", StringComparison.Ordinal),
                    "Failure ending mixed a non-retail bank.");
                documents.Add(source.Script, document);
            }
            Need(Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/scene_data_index_v1.json"))) ==
                "8ae61b90ea489acd8e5a9fa0f75b187aa74fc7661c0ef75f09bec8c41f19f39c" &&
                Digest(File.ReadAllBytes(Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack"))) ==
                "0b437653a9fc1689d4f0e62c3e9758948b9be318120fd82501c9519d12973bf6", "Formal SceneData input changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")),
                Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var item in documents) scenes.Add(item.Value, pack.ReadScene("lp2:script:" + item.Key));
            VerifySites(documents);
            var coverage = new HashSet<string>();
            for (var girl = 0; girl < 3; girl++)
            for (var variant = 0; variant < 3; variant++)
            {
                foreach (var feeling in new[] { 2, 3, 4 })
                    Run(documents, scenes, girl, 101 + variant, 0, feeling, 128, false, 0, true, coverage);
                foreach (var ability in new[] { 128, 192, 193 })
                    Run(documents, scenes, girl, 104 + variant, 0, 2, ability, false, 0, true, coverage);
                Run(documents, scenes, girl, 104 + variant, 1, 2, 128, false, 0, true, coverage);
                //The native Process gate and Date context gate are independent.
                //Use every original site, not synthetic calls, for both cases.
                foreach (var gate in new[] { (date: true, process: (byte)0), (date: false, process: (byte)1) })
                {
                    Run(documents, scenes, girl, 101 + variant, 0, 2, 128, gate.date, gate.process, true, coverage);
                    Run(documents, scenes, girl, 104 + variant, 0, 2, 128, gate.date, gate.process, true, coverage);
                    Run(documents, scenes, girl, 104 + variant, 1, 2, 128, gate.date, gate.process, true, coverage);
                }
            }
            //A missing old cumulative owner stays absent while its original
            //ending, real dialogue and Date39 handoff can still finish.
            for (var girl = 0; girl < 3; girl++)
            {
                Run(documents, scenes, girl, 101, 0, 2, 128, false, 0, false, coverage);
                Run(documents, scenes, girl, 104, 1, 2, 128, false, 0, false, coverage);
            }
            Need(coverage.Count == 27, "Formal execution missed a158/159 site.");
            Debug.Log("LOVEPLUS_DATE_FAILURE_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases +
                " original27-sites/900-complete-endings/016-and-p900-real-SceneData-waits/158-159/138/157-mail/76/133-39/independent-replay-gates/legacy-unknown;" +
                " presentation_timing_terminals=1 archive_metadata=existing_portable_adapter natural_qualification=0 pixels=0 device=0");
        }

        private static void VerifySites(Dictionary<string, ScenarioIrDocument> documents)
        {
            foreach (var girl in Girls)
            {
                var sites = documents[girl + "900"].objects.SelectMany(obj => obj.blocks.SelectMany(block => block.operations)
                    .Where(op => op.op == "call_native" && (op.function_id == 158 || op.function_id == 159))
                    .Select(op => (Object: obj.index, Offset: op.source_offsets[0], Native: op.function_id, Arity: op.argument_count))).ToArray();
                Need(sites.Length == 9 && sites.All(site => site.Arity == 0), "Formal failure command site count/arity changed.");
                foreach (var variant in Enumerable.Range(0, 3))
                {
                    Need(sites.Any(s => s.Object == 101 + variant && s.Offset == 0x2b0 && s.Native == 159), "Formal159 site moved.");
                    foreach (var offset in new[] { 0x22e, 0x488 })
                        Need(sites.Any(s => s.Object == 104 + variant && s.Offset == offset && s.Native == 158), "Formal158 site moved.");
                }
            }
        }

        private static void Run(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
            int girl, int index, int selector, int feeling, int ability, bool dateReplay, byte processReplay, bool known, HashSet<string> coverage)
        {
            using var fixture = new Fixture(documents, scenes, girl, index, selector, feeling, ability, dateReplay, processReplay, known);
            fixture.Run(coverage); cases++;
        }

        private sealed class Fixture : IDisposable, IScenarioPresentationSink, IScenarioScriptResolver
        {
            private readonly Dictionary<string, ScenarioIrDocument> documents;
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly SceneDataPresentationCatalog scenes;
            private readonly string prefix;
            private readonly int index, selector, variant, feeling, ability;
            private readonly bool dateReplay, known;
            private readonly byte processReplay;
            private readonly LovePlusLoverDateStageContext stage;
            private readonly LovePlusLoverDateScriptState date;
            private readonly LovePlusLoverDateEvaluationState evaluation;
            private readonly LovePlusLoverDateMailRequests mail;
            private readonly ScenarioGameState state = new ScenarioGameState();
            private readonly ScenarioRuntime runtime;
            private readonly List<string> dialogue = new List<string>();
            private readonly List<(string Script, int Object, int Selector)> calls = new List<(string, int, int)>();
            private readonly List<(uint Native, int Offset, uint Arity, uint Result)> failures = new List<(uint, int, uint, uint)>();
            private readonly List<uint[]> coordinate = new List<uint[]>();
            private readonly uint[] randomBefore;
            private readonly Dictionary<ulong, string> names;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes,
                int girl, int index, int selector, int feeling, int ability, bool dateReplay, byte processReplay, bool known)
            {
                this.documents = documents; this.scenes = scenes; prefix = Girls[girl]; this.index = index; this.selector = selector;
                variant = index < 104 ? index - 101 : index - 104; this.feeling = feeling; this.ability = ability;
                this.dateReplay = dateReplay; this.processReplay = processReplay; this.known = known;
                names = documents.SelectMany(item => item.Value.objects.Select(obj => (Route: obj.route.Key, Script: item.Key)))
                    .ToDictionary(item => item.Route, item => item.Script);
                foreach (var document in documents.Values) scripts.Add(document);
                if (known) new LovePlusLoverStatisticsState(state).InitializeNewSave();
                var player = new LovePlusPlayerAbilityState(state);
                for (var axis = 0; axis < 4; axis++) player.Set(axis, ability);
                var progression = new LovePlusProgressionState();
                progression.FriendMode.Complete(girl);
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
                progression.LoverMode.ApplyDateFeelingLevel((uint)feeling);
                date = new LovePlusLoverDateScriptState(dateReplay); date.SetPart(38);
                evaluation = new LovePlusLoverDateEvaluationState(dateReplay);
                var entry = LovePlusLoverDateEntryContext.FromArchive(variant == 1 ? 1 : 0, 201,
                    new DateTime(2026, 11, 13, 12, 0, 0), 12, 0);
                var power = LovePlusLoverDatePowerRules.Evaluate(new[] { 0, 0, 0, 0 }, new[] { 0, 0, 0, 0 },
                    entry.DateType, false, false);
                date.SetActionPlan(power.Effects); date.SetSelectedSkills(power.Skills);
                var relationship = new LovePlusLoverDateRelationshipContext(progression.LoverMode, date, entry.DateType,
                    progression.Relationship, progression.FriendMode.MailCallbacks);
                mail = new LovePlusLoverDateMailRequests(new LovePlusLoverDateMailRequests.Snapshot
                    { category = 0, requests = Array.Empty<LovePlusLoverDateMailRequests.Request>() });
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                runtime = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { RejectGenericPortableCommands = true };
                date.Configure(commands, processReplay == 1, relationship.FeelingLevel, processReplay);
                evaluation.Configure(commands, processReplay != 0);
                relationship.Configure(commands, processReplay != 0);
                LovePlusLoverDateMailRequests.Configure(commands, mail, processReplay);
                stage = new LovePlusLoverDateStageContext(date, entry); stage.Bind(runtime);
                var process = new LovePlusLoverScriptProcessState(processReplay);
                stage.BindProcess(commands, process); runtime.LoverScriptProcess = process;
                LovePlusLoverDateFailureCommands.Bind(runtime, date, stage);
                LovePlusReviewedStateQueryCommands.ObserveBackground(runtime, 269, -1);
                LovePlusReviewedStateQueryCommands.Bind(runtime, new LovePlusReviewedStateQueryCommands.Inputs
                {
                    Replay = processReplay, ProcessPresent = true, PlayerPresent = true,
                    RawBackground = () => LovePlusReviewedStateQueryCommands.RawBackground(runtime),
                    EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                    Clock = () => entry.ExecutedAt
                });
                commands.Register(836, _ => ScenarioCommandResult.Completed((uint)entry.DateType), replace: true);
                foreach (var native in PresentationTerminals)
                {
                    var id = native;
                    commands.Register(id, c =>
                    { if (id == 43) coordinate.Add(c.Arguments.ToArray()); return ScenarioCommandResult.Completed((uint)c.Arguments.Count); }, replace: true);
                }
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Failure ending fallback: " + fallback.FunctionId);
                runtime.ScriptCallStarted += (operation, target) => calls.Add((names[target.route.Key], target.index, operation.entry_selector));
                runtime.NativeCommandExecuted += (c, result) =>
                {
                    if (c.Operation.function_id == 158 || c.Operation.function_id == 159)
                        failures.Add(((uint)c.Operation.function_id, c.Operation.source_offsets[0], (uint)c.Arguments.Count, result.ReturnValue));
                };
                randomBefore = state.CaptureRandomState();
            }

            public void Run(HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors();
                var status = runtime.Start(documents[prefix + "900"].RequireObject(index), selector);
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 30)
                {
                    var ticket = runtime.PendingTicket;
                    Need(ticket.Kind == ScenarioTicketKind.Dialogue, "Failure ending opened an unsupported UI or wait.");
                    status = runtime.Resume(ticket, 0);
                }
                Need(status == ScenarioRuntimeStatus.Completed, "Formal failure ending did not reach original END: " + runtime.Error);
                var neglect = index < 104;
                var offset = neglect ? 0x2b0 : selector == 0 ? 0x22e : 0x488;
                var native = neglect ? 159u : 158u;
                Need(failures.Count == 1 && failures[0].Native == native && failures[0].Offset == offset &&
                    failures[0].Arity == 0 && failures[0].Result == 0, "The original failure site/arity/return differs.");
                coverage.Add(prefix + ":" + index + ":" + selector + ":" + offset);
                var expectedCalls = new List<(string, int, int)>();
                var expectedDialogue = new List<string>();
                if (neglect || selector == 0)
                {
                    var level = processReplay == 1 ? 2 : feeling;
                    var actualAbility = processReplay == 1 ? 0 : ability;
                    var leaf = neglect ? variant + (level == 3 ? 3 : level == 4 ? 6 : 0) :
                        variant + (actualAbility <= 128 ? 9 : actualAbility <= 192 ? 12 : 15);
                    if (neglect) expectedCalls.Add((prefix + "800", 0, 0));
                    expectedCalls.Add((prefix + "016", leaf, 0));
                    var leafObject = documents[prefix + "016"].RequireObject(leaf);
                    foreach (var operation in leafObject.blocks.SelectMany(block => block.operations).Where(op => op.op == "dispatch_id").OrderBy(op => op.source_offsets[0]))
                        expectedDialogue.Add(Record(prefix + "016", leaf, operation.dispatch_id));
                    if (neglect)
                    { expectedCalls.Add((prefix + "900", 0, 2)); expectedDialogue.Add(Record(prefix + "900", 0, 1)); }
                }
                var playerSelector = neglect ? 15 : selector == 0 ? 16 : 5;
                expectedCalls.Add(("p900", 0, playerSelector));
                expectedDialogue.Add(Record("p900", 0, neglect ? 17 : selector == 0 ? 18 : 5));
                expectedCalls.Add((prefix + "900", variant + 1, 4));
                Need(calls.SequenceEqual(expectedCalls), "Original nested ending/cleanup route changed: " + string.Join("|", calls));
                Need(dialogue.SequenceEqual(expectedDialogue) && resumes == dialogue.Count,
                    "Original016/900/p900 dialogue records or actual suspension/resume order differs: " + string.Join("|", dialogue));
                Need(date.Stage == 39 && runtime.PendingTicket == null, "The actual133(39) handoff did not finish.");
                Need(evaluation.Points == 0 && evaluation.PossiblePoints == (!dateReplay && processReplay == 0 && selector == 0 ? 1000 : 0),
                    "The original138(1000,0) evaluation path was replaced.");
                var angry = new LovePlusLoverDateAngerState(state); var neglected = new LovePlusLoverDateNeglectState(state);
                var increments = !dateReplay && processReplay == 0 ? 1 : 0;
                if (known)
                {
                    Need(angry.Count == (neglect ? 0 : increments) && neglected.Count == (neglect ? increments : 0),
                        "Real failure commands did not write only their actual statistics owner.");
                    Need(angry.TryReadPrevious(out var previousAnger) && previousAnger == 0 &&
                        neglected.TryReadPrevious(out var previousNeglect) && previousNeglect == 0, "Failure counters lost their original previous field.");
                }
                else Need(!angry.IsAvailable && !neglected.IsAvailable &&
                    !state.TryReadNativeValue(LovePlusLoverDateAngerState.CountKey, out _) &&
                    !state.TryReadNativeValue(LovePlusLoverDateNeglectState.CountKey, out _), "An old unknown cumulative owner was silently initialized.");
                Need(mail.Count == (neglect && processReplay == 0 ? 1 : 0) &&
                    (mail.Count == 0 || mail.CaptureSnapshot().requests.Single().kind == 14), "The real157 mail request was replaced or submitted on a gated Process.");
                Need(coordinate.Count == 1 && coordinate[0].SequenceEqual(new uint[] { variant == 1 ? 1u : 3u, (uint)Array.IndexOf(Girls, prefix) }),
                    "Original836/cleanup selected another coordinate presentation request.");
                Need(state.CaptureRandomState().SequenceEqual(randomBefore), "Failure ending consumed the shared random stream.");
            }

            public void ShowDialogue(SceneDialogueLine line)
            {
                Need(!string.IsNullOrWhiteSpace(line.Text), "Original failure SceneData dialogue is empty.");
                var active = runtime.CurrentScenarioObject;
                var script = names[active.route.Key];
                if (script.EndsWith("016", StringComparison.Ordinal))
                {
                    var flag = (uint)active.blocks.SelectMany(block => block.operations).Single(op => op.op == "call_native" && op.function_id == 76)
                        .arguments.Last().value.value;
                    Need(state.ReadBitFlag(flag) == 1, "The original016 native76 flag was bypassed before dialogue.");
                }
                dialogue.Add(line.RecordId);
            }
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) => throw new InvalidOperationException("Failure ending invented a choice UI.");
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void Dispose() => stage.Dispose();
        }
        private static string Record(string script, int index, int record) => "lp2:script:" + script + ":object:" + index.ToString("D4") + ":record:" + record.ToString("D3");
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(b => b.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
