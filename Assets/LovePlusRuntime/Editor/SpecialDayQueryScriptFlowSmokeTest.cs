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
    /// <summary>Immutable retail CFG and SceneData, actual317/388/494 handlers.
    /// 317 stops before318;388 before the birthday061 CALL.494 executes the
    /// complete954/23 root and072 leaves, with actual timer tickets advancing
    /// a controlled live RTC. Graphics/audio and unrelated owner inputs are
    /// explicit component boundaries; natural qualification is not claimed.</summary>
    public static class SpecialDayQueryScriptFlowSmokeTest
    {
        private static int checks, cases;
        private static readonly string[] Girls = { "t", "k", "a" };
        private static readonly int[] BirthdayObjects = { 2, 17, 26, 29, 33 };
        private static readonly long[] Targets = { 317, 388, 494 };
        private static readonly uint[] Services = { 1, 3, 6, 7, 9, 10, 11, 12, 14, 17, 21, 23, 24, 25, 26, 27, 33, 34,
            36, 37, 38, 43, 46, 48, 49, 50, 51, 52, 53, 54, 55, 66, 67, 75, 84, 128, 279, 350, 484, 489, 952, 1000 };

        public static void RunFromCommandLine()
        {
            checks = cases = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proofBytes = File.ReadAllBytes(Path.Combine(root, "tools/data/special_day_formal_flow.json"));
            Need(Digest(proofBytes) == "f4899794adc181cd16cf1b3a73b9891369ced9ee852ef5b6b6869b3aa7aa81d7", "Special-day formal proof changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(proofBytes));
            Need((string)proof["schema"] == "loveplus-special-day-formal-flow-v1" &&
                Digest(File.ReadAllBytes(Path.Combine(root, "extracted/partition0/exefs/code.bin"))) == (string)proof["code_sha256"], "Original code identity changed.");
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            var catalogBytes = File.ReadAllBytes(Path.Combine(content, "catalog.json"));
            Need(Digest(catalogBytes) == (string)proof["catalog_sha256"], "Original content catalog changed.");
            var catalog = JObject.Parse(System.Text.Encoding.UTF8.GetString(catalogBytes));
            var declared = catalog["packages"].SelectMany(package => package["files"]).ToDictionary(row => (string)row["path"]);
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in proof["sources"])
            {
                var name = (string)source["script"];
                var original = Path.Combine(root, "extracted/partition0/romfs/script/bin/script", name);
                Need(Digest(File.ReadAllBytes(original + ".sbin2")) == (string)source["sbin"] &&
                    Digest(File.ReadAllBytes(original + ".dbin2")) == (string)source["dbin"], "Original formal SBIN/DBIN changed: " + name);
                var relative = "scenarios/script/" + name + ".scenario.json.gz";
                var compressed = File.ReadAllBytes(Path.Combine(content, relative));
                Need(Digest(compressed) == (string)source["ir"] && (string)declared[relative]["sha256"] == (string)source["ir"] &&
                    compressed.Length == (int)declared[relative]["size"], "Verified formal IR changed: " + name);
                using var memory = new MemoryStream(compressed);
                using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                var document = ScenarioIrDocument.FromJson(reader.ReadToEnd());
                Need(document.source.Replace('\\', '/').EndsWith("/script/" + name + ".sbin2", StringComparison.Ordinal), "A non-retail bank entered the fixture.");
                documents.Add(name, document);
            }
            foreach (var scene in (JObject)proof["scene_data"])
                Need(Digest(File.ReadAllBytes(Path.Combine(content, scene.Key))) == (string)scene.Value, "Original SceneData changed.");
            var scenes = new SceneDataPresentationCatalog();
            using (var pack = new SceneDataPackReader(File.ReadAllText(Path.Combine(content, "scene-data/scene_data_index_v1.json")),
                Path.Combine(content, "scene-data/loveplus_scene_data_v1.pack")))
                foreach (var source in documents) scenes.Add(source.Value, pack.ReadScene("lp2:script:" + source.Key));
            VerifySites(proof, documents);
            var coverage = new HashSet<string>();
            for (var girl = 0; girl < 3; girl++)
            {
                using (var fixture = new Fixture(documents, scenes, proof, girl)) fixture.RunPresent(coverage);
                foreach (var index in BirthdayObjects)
                foreach (var birthday in proof["birthday_calls"].Where(row => (string)row["script"] == Girls[girl] + "062" && (int)row["object"] == index))
                    using (var fixture = new Fixture(documents, scenes, proof, girl, (uint)birthday["personality"])) fixture.RunBirthday(index, coverage);
                foreach (var seconds in new[] { 340, 45, 15 })
                    using (var fixture = new Fixture(documents, scenes, proof, girl)) fixture.RunCountdown(seconds, coverage);
            }
            var expected = proof["sites"].Where(row => (int)row["native"] != 317 || (int)row["offset"] == 0x90)
                .Select(row => Site((string)row["script"], (int)row["object"], (int)row["offset"])).ToHashSet();
            Need(coverage.SetEquals(expected) && coverage.Count == 36, "Actual bounded CFG coverage differs from36 of42 static target sites.");
            Debug.Log("LOVEPLUS_SPECIAL_DAY_FORMAL_FLOW_PASS checks=" + checks + " cases=" + cases +
                " static42/executed36/317-prefix3/388-prefix45/494-complete9; real_SceneData_timer_and_RTC=1 controlled_choice_and_unrelated_owners=1 countdown_voice_duration_boundary=10s; natural_eligibility=0 graphics_audio_pixels=0 device=0");
        }

        private static void VerifySites(JObject proof, Dictionary<string, ScenarioIrDocument> documents)
        {
            Need(proof["sites"].Count() == 42 && proof["birthday_calls"].Count() == 45, "Formal site counts changed.");
            foreach (var row in proof["sites"])
            {
                var obj = documents[(string)row["script"]].RequireObject((int)row["object"]);
                var op = obj.blocks.SelectMany(block => block.operations).Single(operation => operation.op == "call_native" && operation.source_offsets[0] == (int)row["offset"]);
                Need(op.function_id == (long)row["native"] && op.argument_count == row["arguments"].Count() &&
                    op.arguments.Select(argument => (uint)argument.value.value).SequenceEqual(row["arguments"].Values<uint>()), "Original raw-opcode proof and IR operands differ.");
            }
            Need(proof["calls"].Count() == 187 && proof["external_terminals"].Count() == 3, "The complete original CALL inventory changed.");
            foreach (var row in proof["calls"])
            {
                var obj = documents[(string)row["script"]].RequireObject((int)row["object"]);
                var op = obj.blocks.SelectMany(block => block.operations).Single(operation => operation.op == "dispatch_token64" && operation.source_offsets[0] == (int)row["offset"]);
                Need(op.target_route_high == (uint)row["high"] && op.target_route_low == (uint)row["low"] && op.entry_selector == (int)row["selector"],
                    "An original CALL operand differs from its raw SBIN proof.");
            }
        }

        private sealed class Fixture : IDisposable, IScenarioScriptResolver, IScenarioPresentationSink
        {
            private readonly Dictionary<string, ScenarioIrDocument> documents;
            private readonly SceneDataPresentationCatalog scenes;
            private readonly JObject proof;
            private readonly string prefix;
            private readonly uint personality;
            private readonly ScenarioScriptCatalog scripts = new ScenarioScriptCatalog();
            private readonly Dictionary<ulong, string> names;
            private readonly ScenarioGameState state = new ScenarioGameState();
            private readonly ScenarioRuntime runtime;
            private readonly LovePlusLplusScriptState lplus;
            private readonly List<(string Site, long Native, uint Result)> queries = new List<(string, long, uint)>();
            private readonly List<(int Object, int Selector, DateTime Time)> calls = new List<(int, int, DateTime)>();
            private readonly List<string> dialogue = new List<string>();
            private readonly List<int> leaves = new List<int>();
            private readonly List<uint> timers = new List<uint>();
            private DateTime now = new DateTime(2026, 11, 14, 12, 0, 0);
            private int choices, dialogueResumes, timerResumes;
            private bool countdown;

            public Fixture(Dictionary<string, ScenarioIrDocument> documents, SceneDataPresentationCatalog scenes, JObject proof, int girl, uint personality = 3)
            {
                this.documents = documents; this.scenes = scenes; this.proof = proof; this.personality = personality; prefix = Girls[girl];
                names = documents.SelectMany(source => source.Value.objects.Select(obj => (obj.route.Key, Script: source.Key))).ToDictionary(row => row.Key, row => row.Script);
                foreach (var source in documents)
                foreach (var obj in source.Value.objects)
                {
                    var actual = source.Key == prefix + "936" && obj.index == 0 || source.Key == prefix + "062" && BirthdayObjects.Contains(obj.index) ||
                        source.Key == prefix + "954" && obj.index == 23 || source.Key == prefix + "072" && obj.index >= 288 && obj.index <= 296;
                    scripts.Add(actual ? obj : Terminal(obj));
                }
                foreach (var row in proof["external_terminals"])
                {
                    var high = (uint)row["high"]; var low = (uint)row["low"];
                    Need(!scripts.TryResolve(high, low, out _) && (high >> 8 & 0xffffu) == 913,
                        "An explicit unrelated913 terminal would replace an already loaded or target route.");
                    var terminal = Terminal(new ScenarioObjectIr
                    {
                        route = new ScenarioDispatchRoute { dispatch_route_high = high, dispatch_route_low = low },
                        entry_points = row["selectors"].Values<int>().Select(selector => new ScenarioEntryPoint { selector = selector, target = "terminal" }).ToArray()
                    });
                    scripts.Add(terminal); names.Add(terminal.route.Key, "unrelated-913-terminal");
                }
                //Audit every CALL in every actual root up front. Unknown routes
                //remain errors unless the immutable proof declares their exact
                //raw route/selector as an unrelated terminal boundary.
                foreach (var row in proof["calls"])
                    Need(scripts.TryResolve((uint)row["high"], (uint)row["low"], out var target) &&
                        target.entry_points.Any(entry => entry.selector == (int)row["selector"]), "The original CALL inventory contains an undeclared route/selector boundary.");
                state.BindRandomStream(new ScenarioRandomStream(4));
                var commands = LovePlusNativeCommands.CreateDefault(this, sceneDataCatalog: scenes);
                runtime = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(scenes, this), this)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(0), RejectGenericPortableCommands = true };
                var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
                runtime.BindScriptInputs(new DateTime(2026, 11, 14, 12, 0, 0), profile);
                lplus = new LovePlusLplusScriptState(() => now, () => null, profile);
                lplus.Configure(commands, runtime, _ => { });
                foreach (var native in Services)
                    commands.Register(native, context => ScenarioCommandResult.Completed((uint)context.Arguments.Count), replace: true);
                commands.Register(56, _ => ScenarioCommandResult.Completed(102), replace: true); //Controlled shop renderer/spot input.
                commands.Register(91, _ => ScenarioCommandResult.Completed(this.personality), replace: true); //Birthday personality input.
                commands.Register(386, context => ScenarioCommandResult.Completed(context.RequireLastArgument() == 1 ? 1u : 0u), replace: true); //Today birthday eligibility is a controlled input.
                foreach (var native in new uint[] { 318, 319, 325 })
                    commands.Register(native, context => throw new InvalidOperationException("A bounded prefix crossed its deferred shop service: " + context.Operation.function_id), replace: true);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Formal special-day generic fallback: " + fallback.FunctionId);
                runtime.NativeCommandExecuted += (context, result) =>
                {
                    var native = context.Operation.function_id;
                    if (native == 5) timers.Add(context.RequireLastArgument());
                    if (!Targets.Contains(native)) return;
                    var expected = native == 317 ? (uint)context.Arguments.Count : native == 388 ? 0u :
                        checked((uint)((new DateTime(now.Year + 1, 1, 1) - now).Ticks / TimeSpan.TicksPerSecond));
                    Need(!result.IsSuspended && result.ReturnValue == expected, "A real target handler differs at " + prefix + ":" + runtime.ObjectIndex + ":" + context.Operation.source_offsets[0]);
                    queries.Add((Site(names[runtime.CurrentScenarioObject.route.Key], runtime.ObjectIndex, context.Operation.source_offsets[0]), native, result.ReturnValue));
                };
                runtime.ScriptCallStarted += (operation, target) =>
                {
                    var name = names[target.route.Key];
                    if (name == prefix + "954" && target.index == 23) calls.Add((target.index, operation.entry_selector, now));
                    if (name == prefix + "072") leaves.Add(target.index);
                };
            }

            public void RunPresent(HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors();
                runtime.Debugger.AddNativeBreakpoint(318);
                var status = Drive(runtime.Start(documents[prefix + "936"].RequireObject(0), 0));
                Need(status == ScenarioRuntimeStatus.DebugPaused && runtime.CurrentDebugOperation?.function_id == 318 && runtime.CurrentDebugOperation.source_offsets[0] == 0x81a,
                    "Original317 prefix did not stop before its original shop318: " + runtime.Error);
                Need(queries.Count == 1 && queries[0].Native == 317 && queries[0].Result == 1 && queries[0].Site == Site(prefix + "936", 0, 0x90), "317(0) did not execute real arity1.");
                Need(dialogue.SequenceEqual(new[] { Record(prefix + "936", 0, 20), Record(prefix + "936", 0, 21) }) && choices == 1,
                    "Retail317 arity1 did not select original936 records20/21 and its actual three-shop choice.");
                AddCoverage(coverage); cases++;
            }

            public void RunBirthday(int index, HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors();
                var boundaries = proof["birthday_calls"].Where(row => (string)row["script"] == prefix + "062" && (int)row["object"] == index).ToArray();
                foreach (var row in boundaries) runtime.Debugger.AddSourceOffsetBreakpoint((int)row["offset"]);
                var status = Drive(runtime.Start(documents[prefix + "062"].RequireObject(index), 0));
                Need(status == ScenarioRuntimeStatus.DebugPaused && runtime.CurrentDebugOperation?.op == "dispatch_token64", "Birthday prefix did not reach its original child CALL: " + prefix + "/" + index + " " + runtime.Error);
                var call = runtime.CurrentDebugOperation;
                var selected = boundaries.Single(row => (int)row["offset"] == call.source_offsets[0]);
                Need(call.target_route_high == (uint)selected["high"] && call.target_route_low == (uint)selected["low"] && call.entry_selector == 0,
                    "The selected birthday CALL differs from its raw SBIN witness.");
                Need((uint)selected["personality"] == personality && scripts.TryResolve(call.target_route_high, call.target_route_low, out var child) &&
                    names[child.route.Key] == (string)selected["target_script"] && child.index == (int)selected["target_object"],
                    "Actual388 zero selected another061 birthday branch than its original character-specific91 comparison.");
                Need(queries.Count == 1 && queries[0].Native == 388 && queries[0].Result == 0 && dialogue.Count > 0 && choices == 0,
                    "The real388 birthday prefix lost its query or original dialogue.");
                AddCoverage(coverage); cases++;
            }

            public void RunCountdown(int seconds, HashSet<string> coverage)
            {
                scenes.ResetPresentationCursors(); countdown = true;
                var deadline = new DateTime(2027, 1, 1);
                now = deadline.AddSeconds(-seconds).AddMilliseconds(-500);
                var initialRandom = state.CaptureRandomState();
                var status = Drive(runtime.Start(documents[prefix + "954"].RequireObject(23), 0));
                Need(status == ScenarioRuntimeStatus.Completed && runtime.PendingTicket == null, "Original494 CFG did not finish: " + prefix + "/" + seconds + " " + runtime.Error);
                Need(queries.Count > 1 && queries.All(query => query.Native == 494) && queries[0].Result == seconds,
                    "The countdown did not use the real live RTC/494 handler.");
                Need(calls.Count(call => call.Selector == 3) == (seconds == 340 ? 1 : 0) && calls.Count(call => call.Selector == 4) == 1 &&
                    calls.Where(call => call.Selector == 5 || call.Selector == 6).Select(call => call.Selector).SequenceEqual(new[] { 5, 6 }), "Original494 self-selector transitions changed.");
                foreach (var call in calls.Where(call => call.Selector == 3 || call.Selector == 4 || call.Selector == 5))
                {
                    var threshold = call.Selector == 3 ? 300 : call.Selector == 4 ? 30 : 10;
                    Need(call.Time < deadline && (deadline - call.Time).TotalSeconds < threshold + 1,
                        "A stage entered before its real integer RTC threshold or after the year boundary: " + prefix + "/" + seconds + "/" + call.Selector + " " + call.Time.ToString("o"));
                }
                Need(leaves.TakeLast(3).SequenceEqual(new[] { 294, 295, 296 }) && leaves.All(leaf => new[] { 288, 289, 290, 291, 293, 294, 295, 296 }.Contains(leaf)),
                    "The original countdown/Happy New Year leaf order changed (292 is not called by this root).");
                //The original k072/295 says Happy New Year in two separately
                //dispatched pages (0 then1). Other girls'295 has only page0.
                //Derive the complete immutable leaf sequence, then resolve
                //each page against the actual paired SceneData binding.
                var expectedDialogue = leaves.SelectMany(leaf =>
                {
                    var obj = documents[prefix + "072"].RequireObject(leaf);
                    var binding = scenes.RequirePresentationBinding(obj);
                    return obj.blocks.SelectMany(block => block.operations).Where(operation => operation.op == "dispatch_id")
                        .OrderBy(operation => operation.source_offsets[0]).Select(operation =>
                        {
                            var line = binding.RequireDialogueRecord(operation.dispatch_id);
                            Need(!string.IsNullOrWhiteSpace(line.Text), "An expected original countdown SceneData page is empty.");
                            return line.RecordId;
                        });
                }).ToArray();
                Need(dialogue.SequenceEqual(expectedDialogue) && dialogueResumes == dialogue.Count,
                    "The actual072 dialogue tickets/returns were bypassed or reordered: prefix=" + prefix + " seconds=" + seconds +
                    " leaves=[" + string.Join(",", leaves) + "] dialogue_resumes=" + dialogueResumes +
                    " expected=[" + string.Join(",", expectedDialogue) + "] actual=[" + string.Join(",", dialogue) + "]");
                Need(timerResumes == timers.Count && timerResumes > 0 && timers.Contains(1000) && !initialRandom.SequenceEqual(state.CaptureRandomState()),
                    "The original waitTime loop or shared random conversation was bypassed.");
                AddCoverage(coverage); cases++;
            }

            private ScenarioRuntimeStatus Drive(ScenarioRuntimeStatus status)
            {
                var resumes = 0;
                while (status == ScenarioRuntimeStatus.Suspended && resumes++ < 1800)
                {
                    var ticket = runtime.PendingTicket;
                    Need(ticket != null, "The formal CFG lost its pending ticket.");
                    if (ticket.Kind == ScenarioTicketKind.Timer)
                    { now = now.AddMilliseconds(ticket.Payload); timerResumes++; status = runtime.Resume(ticket, 0); }
                    else if (ticket.Kind == ScenarioTicketKind.Dialogue)
                    {
                        //The original294 voice counts10..1. This controlled
                        //ten-second duration represents only the audio endpoint,
                        //not a recovered waveform or a fabricated494 result.
                        if (countdown && runtime.ObjectIndex == 294) now = now.AddSeconds(10);
                        dialogueResumes++; status = runtime.Resume(ticket, 0);
                    }
                    else if (ticket.Kind == ScenarioTicketKind.Choice)
                    { Need(ticket.Payload == 3 && choices == 1, "Only the original three-shop choice belongs to this prefix."); status = runtime.Resume(ticket, 1); }
                    else throw new InvalidOperationException("Unexpected modal wait in formal special-day flow: " + ticket.Kind);
                }
                return status;
            }

            private void AddCoverage(HashSet<string> coverage) { foreach (var query in queries) coverage.Add(query.Site); }
            public void ShowDialogue(SceneDialogueLine line)
            {
                Need(!string.IsNullOrWhiteSpace(line.Text), "Original SceneData text is empty.");
                if (countdown)
                {
                    var op = runtime.CurrentScenarioObject.blocks.SelectMany(block => block.operations).Single(operation => operation.op == "call_native" && operation.function_id == 76);
                    Need(state.ReadBitFlag((uint)op.arguments.Last().value.value) == 1, "The real072 leaf flag write was bypassed.");
                }
                dialogue.Add(line.RecordId);
            }
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> candidates)
            {
                Need(candidates.Count == 3 && candidates.Select(candidate => candidate.RecordId).SequenceEqual(new[] { 40, 41, 42 }.Select(record => Record(prefix + "936", 0, record))) &&
                    candidates.All(candidate => !string.IsNullOrWhiteSpace(candidate.Text)), "The actual three-shop SceneData choice changed."); choices++;
            }
            public bool TryResolve(uint high, uint low, out ScenarioObjectIr obj) => scripts.TryResolve(high, low, out obj);
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void Dispose()
            {
                lplus.Dispose();
                if (runtime.Status == ScenarioRuntimeStatus.DebugPaused || runtime.Status == ScenarioRuntimeStatus.Suspended)
                    runtime.ReportExternalFailure(new OperationCanceledException("The documented formal prefix ends before the deferred birthday/shop boundary."));
            }
        }

        private static ScenarioObjectIr Terminal(ScenarioObjectIr source) => new ScenarioObjectIr
        {
            index = source.index, route = source.route,
            entry_points = source.entry_points.Select(entry => new ScenarioEntryPoint { selector = entry.selector, target = "terminal" }).ToArray(),
            blocks = new[] { new ScenarioBasicBlock { label = "terminal", operations = Array.Empty<ScenarioOperation>(),
                state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } }
        };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static string Site(string script, int obj, int offset) => script + ":" + obj + ":" + offset;
        private static string Record(string script, int obj, int record) => "lp2:script:" + script + ":object:" + obj.ToString("D4") + ":record:" + record.ToString("D3");
        private static string Digest(byte[] bytes) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(value => value.ToString("x2"))); }
        private static void Need(bool value, string message) { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
