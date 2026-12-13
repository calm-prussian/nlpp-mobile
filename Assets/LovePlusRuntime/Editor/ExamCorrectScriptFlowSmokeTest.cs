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
    /// <summary>Original p971/12 and three-girl971/3..8 CFG, with real Quiz
    /// questions/answers and1078/1079. Visual/audio/wait callees are explicit
    /// terminal services. This does not establish natural exam qualification.</summary>
    public static class ExamCorrectScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/exam_correct_formal_flow.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" &&
                proof["calls"].Count() == 20 && proof["parents"].Count() == 18, "Wrong formal exam proof scope.");
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in proof["sources"])
            {
                Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)source["sbin_path"]))) == (string)source["sbin_sha256"],
                    "Original formal SBIN changed: " + source["script"]);
                var compressed = File.ReadAllBytes(Path.Combine(content, (string)source["ir_path"]));
                Need(compressed.Length == (int)source["ir_size"] && Digest(compressed) == (string)source["ir_sha256"],
                    "Original formal IR changed: " + source["script"]);
                using var memory = new MemoryStream(compressed);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + source["script"] + ".sbin2", StringComparison.Ordinal),
                    "Exam fixture mixed a different script bank.");
                documents.Add((string)source["script"], document);
            }
            foreach (var site in proof["calls"])
            {
                var obj = documents[(string)site["script"]].RequireObject((int)site["object"]);
                var op = obj.blocks.SelectMany(b => b.operations).Single(o => o.op == "call_native" &&
                    o.source_offsets[0] == (int)site["offset"]);
                Need(op.function_id == (int)site["native"] && op.argument_count == (int)site["argument_count"], "Formal native site differs.");
            }
            var quiz = documents["p971"].RequireObject(12);
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var correct in new[] { 0, 1, 2, 3, -1 })
            {
                using var fixture = new Fixture(documents, proof, girl, correct);
                //One explicit component root calls both original entrypoints.
                //The first11 establishes p971's actual local girl for21.
                var firstRead = LoverDateScriptSmokeTest.Call(1079); firstRead.source_offsets = new[] { 20 };
                var secondRead = LoverDateScriptSmokeTest.Call(1079); secondRead.source_offsets = new[] { 40 };
                var wrapper = new ScenarioObjectIr
                {
                    route = new ScenarioDispatchRoute { dispatch_route_high = 0x10000000, dispatch_route_low = 0x11000000 },
                    entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "fixture" } },
                    blocks = new[] { new ScenarioBasicBlock { label = "fixture", operations = new[]
                    { Dispatch(quiz, 11, 10), firstRead, Dispatch(quiz, 21, 30), secondRead },
                        state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                        terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } }
                };
                fixture.Run(wrapper, 0);
                var expected = (uint)Math.Max(0, correct);
                Need(fixture.Answers == 6 && fixture.Writes.SequenceEqual(new[] { expected, expected }) &&
                    fixture.Reads.SequenceEqual(new[] { expected, expected }), "11/21 did not retain the actual nested Process counter.");
                Need(fixture.Runtime.GameState.ReadGlobal(35) == expected && fixture.Quiz.Correct == expected,
                    "Script accumulator and actual Quiz producer disagree.");
                cases++;
            }
            foreach (var parent in proof["parents"])
            foreach (var correct in new[] { 0, 1, 2, 3, -1 })
            {
                var script = (string)parent["script"];
                var girl = script[0] == 't' ? 0 : script[0] == 'k' ? 1 : 2;
                using var fixture = new Fixture(documents, proof, girl, correct);
                fixture.Run(documents[script].RequireObject((int)parent["object"]), 41);
                var expected = (uint)Math.Max(0, correct);
                var response = (string)parent[correct == 3 ? "good" : correct == 2 ? "middle" : "poor"];
                Need(fixture.Answers == 3 && fixture.Writes.SequenceEqual(new[] { expected }) && fixture.Reads.SequenceEqual(new[] { expected }),
                    "Original girl parent lost the actual three-answer count: " + script + "/" + parent["object"]);
                Need(fixture.TerminalCalls.SequenceEqual(new[] { "0x1000490af0000000", (string)parent["intro"], response }),
                    "Original1079 selected a different response: " + script + "/" + parent["object"]);
                cases++;
            }
            Debug.Log("LOVEPLUS_EXAM_CORRECT_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases +
                " original20-sites/p971-11-21/girl18-parents/real783-788-784-785/1078-1079/nested-process; visual_audio_wait_terminals=1 natural_exam=0 device=0");
        }

        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioOperation Dispatch(ScenarioObjectIr obj, int selector, int offset) => new ScenarioOperation
        { op = "dispatch_token64", target_route_high = obj.route.dispatch_route_high, target_route_low = obj.route.dispatch_route_low,
            token_hex = "0x" + (obj.route.Key | (uint)selector).ToString("x16"),
            entry_selector = selector, source_offsets = new[] { offset } };
        private static string Digest(byte[] bytes)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }

        internal sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink
        {
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly HashSet<ulong> terminals = new HashSet<ulong>();
            private readonly int correct;
            private readonly LovePlusLoverScriptProcessState process = new LovePlusLoverScriptProcessState(0);
            public readonly ScenarioRuntime Runtime;
            public readonly NativeCommandRegistry Commands;
            public LovePlusLoverQuizSession Quiz => LovePlusLoverQuizRuntime.Session(Runtime);
            public readonly List<uint> Writes = new List<uint>(), Reads = new List<uint>();
            public readonly List<uint> AnswerValues = new List<uint>();
            public ScenarioAsyncTicket LastAnswerTicket { get; private set; }
            public readonly List<string> TerminalCalls = new List<string>();
            public int Answers { get; private set; }

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, JObject proof, int girl, int correct)
            {
                this.correct = correct;
                scripts.Add(documents["p971"].RequireObject(12));
                foreach (var script in new[] { "t971", "k971", "a971" })
                foreach (var index in Enumerable.Range(3, 6)) scripts.Add(documents[script].RequireObject(index));
                foreach (var row in proof["presentation_terminals"])
                {
                    var token = Convert.ToUInt64(((string)row["token"]).Substring(2), 16); var route = token & 0xffffffffffff0000UL;
                    if (!terminals.Add(route)) continue;
                    scripts.Add(new ScenarioObjectIr
                    {
                        index = (int)row["object"],
                        route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(route >> 32), dispatch_route_low = (uint)route },
                        entry_points = new[] { new ScenarioEntryPoint { selector = (int)row["selector"], target = "terminal" } },
                        blocks = new[] { new ScenarioBasicBlock { label = "terminal", operations = Array.Empty<ScenarioOperation>(),
                            state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                            terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } }
                    });
                }
                var state = new ScenarioGameState();
                new LovePlusLoverStatisticsState(state).InitializeNewSave();
                new LovePlusPlayerAbilityState(state).Set(1, 0); //Actual four-choice branch, including don't know.
                var commands = LovePlusNativeCommands.CreateDefault(this);
                Commands = commands;
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Exam generic fallback: " + fallback.FunctionId);
                Runtime = new ScenarioRuntime(state, commands, scriptResolver: this) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Runtime.BindScriptInputs(new DateTime(2026, 11, 9, 9, 0, 0), new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1));
                //Explicit captured Clock/Relationship service inputs; no native
                //Quiz answer,1078 write or1079 result is replaced.
                commands.Register(3, _ => ScenarioCommandResult.Completed(0), replace: true);
                commands.Register(90, _ => ScenarioCommandResult.Completed((uint)girl), replace: true);
                commands.Register(746, _ => ScenarioCommandResult.Completed((uint)Runtime.ScriptInputClock.Value.DayOfWeek), replace: true);
                foreach (var native in new uint[] { 1, 5, 6 })
                    commands.Register(native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                Runtime.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 1078) Writes.Add(context.RequireLastArgument());
                    if (context.Operation.function_id == 1079) Reads.Add(result.ReturnValue);
                };
                Runtime.ScriptCallStarted += (operation, target) =>
                {
                    Need(ReferenceEquals(Runtime.LoverScriptProcess, process), "A nested script replaced the exam Process.");
                    if (terminals.Contains(target.route.Key))
                        TerminalCalls.Add("0x" + (target.route.Key | (uint)operation.entry_selector).ToString("x16"));
                };
            }

            public void Run(ScenarioObjectIr obj, int selector)
            {
                var status = Runtime.Start(obj, selector);
                while (status == ScenarioRuntimeStatus.Suspended && Answers < 12)
                {
                    var ticket = Runtime.PendingTicket;
                    Need(ticket.Label == "quizShow" && ticket.Kind == ScenarioTicketKind.Choice && ticket.Payload == 4,
                        "Exam suspended outside its actual Quiz menu.");
                    var turn = Answers++ % 3;
                    var choice = correct < 0 ? 4u : turn < correct ? (uint)Quiz.CorrectChoiceIndex + 1 :
                        (uint)((Quiz.CorrectChoiceIndex + 1) % 3) + 1;
                    AnswerValues.Add(choice); LastAnswerTicket = ticket;
                    status = Runtime.Resume(ticket, choice);
                }
                Need(status == ScenarioRuntimeStatus.Completed, "Original exam CFG failed: " + Runtime.Error);
            }

            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void Dispose() { }
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) { Need(!string.IsNullOrWhiteSpace(line.Text), "Actual Quiz question text is empty."); }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { Need(choices.Count == 4, "Actual Quiz menu differs."); }
        }
    }
}
