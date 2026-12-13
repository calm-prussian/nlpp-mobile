using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual live Quiz -> ordinary capture/writer -> private ordinary
    /// replay ->1082 -> recorded1079. The formal CFG is unchanged; its existing
    /// visual/audio/wait terminal seams are shared with the105-route suite.</summary>
    public static class ReplaySelectSkipScriptFlowSmokeTest
    {
        private static int checks, streams, replays;
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
        private static void Reject(Action action, string message)
        {
            var rejected = false;
            try { action(); } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, message);
        }

        public static void RunFromCommandLine()
        {
            checks = streams = replays = 0;
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var configured = Environment.GetEnvironmentVariable("LOVEPLUS_TEST_ORIGINAL_CONTENT");
            var content = string.IsNullOrWhiteSpace(configured) ? Path.Combine(root, "build/LovePlusContentFull/v1") : configured;
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/exam_correct_formal_flow.json")));
            var documents = LoadFormal(root, content, proof);
            foreach (var parent in proof["parents"])
            foreach (var correct in new[] { 0, 1, 2, 3, -1 })
            {
                var script = (string)parent["script"];
                var girl = script[0] == 't' ? 0 : script[0] == 'k' ? 1 : 2;
                var obj = documents[script].RequireObject((int)parent["object"]);
                Verify(documents, proof, girl, correct, obj, 41, script + "/" + obj.index + "/41");
            }
            //Explicit component roots also retain the second formal1082 site.
            //21 reads p971's existing local girl, so establish it through the
            //actual selector1 first. No question/check/result is replaced.
            foreach (var girl in Enumerable.Range(0, 3))
            foreach (var selector in new[] { 11, 21 })
            foreach (var correct in new[] { 0, 1, 2, 3, -1 })
                Verify(documents, proof, girl, correct, QuizRoot(documents["p971"].RequireObject(12), selector),
                    0, "component-p971/12/" + selector);
            Debug.Log("LOVEPLUS_REPLAY_SELECT_SKIP_FORMAL_FLOW_PASS checks=" + checks + " streams=" + streams + " replays=" + replays +
                " actual-live-Quiz/capture-writer/all-query-words/primary1082/recorded1079/response/no-replay-question/source-isolation/stale; natural_exam=0 pixels=0 device=0");
        }

        private static void Verify(Dictionary<string, ScenarioIrDocument> documents, JObject proof, int girl, int correct,
            ScenarioObjectIr obj, int selector, string label)
        {
            using var live = new ExamCorrectScriptFlowSmokeTest.Fixture(documents, proof, girl, correct);
            var clock = live.Runtime.ScriptInputClock.Value;
            var state = live.Runtime.GameState;
            var processRandom = new ScenarioRandomStream(unchecked(0x12345678u + (uint)girl));
            state.BindRandomStream(processRandom);
            var progression = new LovePlusProgressionState(originalDate: new LovePlusOriginalCalendarDate(
                clock.Year, clock.Month, clock.Day, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl), progression.Calendar.OriginalDate);
            var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
            //This is a fresh explicit source owner; all four captured abilities
            //are known. Knowledge0 selects the real four-answer Quiz branch.
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, 0);
            var diary = new LovePlusLoverDiaryArchive(); diary.BeginCurrentDay(clock);
            var untouchedDiary = JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot());
            var token = obj.route.Key | (uint)selector;
            var slot = LovePlusLoverScheduleDirectory.SlotAt(clock);
            var plan = LovePlusLoverSchedulePlanState.CreateFresh().CaptureSnapshot(); plan.active_slot = (byte)slot;
            plan.slots[slot].category = 0x21;
            plan.slots[slot].event_state = new LovePlusLoverSchedulePlanEventSnapshot
                { type = 3, subtype = 40, token = token, date = clock.ToString("O", System.Globalization.CultureInfo.InvariantCulture) };
            live.Runtime.ScriptWeather = 2;
            var queries = new List<(uint Native, uint Value)>();
            live.Runtime.NativeCommandExecuted += (command, result) =>
            {
                var native = (uint)command.Operation.function_id;
                if (LovePlusLoverEventArchiveQueries.Records(native)) queries.Add((native, result.ReturnValue));
            };
            LovePlusLoverDiaryArchive completed;
            using (var capture = new LovePlusLoverEventArchiveCapture(live.Runtime, live.Commands, diary, clock,
                token, 40, LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, state), plan, slot,
                _ => throw new InvalidOperationException("This exam component must not manufacture a shown outfit."), () => 17))
            {
                live.Run(obj, selector);
                Need(capture.UnavailableReason == null && live.Answers == 3, "Live exam capture failed: " + label);
                completed = capture.Complete(live.Runtime);
                Need(completed != null, "Actual live Quiz result was not published to the private capture: " + label);
            }
            Need(queries.Select(q => q.Native).SequenceEqual(new uint[] { 90, 1079 }) &&
                queries[0].Value == girl && queries[1].Value == (uint)Math.Max(0, correct),
                "Live exam did not produce the original query sequence: " + label);
            Need(completed.Current.TryGetArchiveOwners(out var summaries, out var archive, out var indices) && indices.Length == 1,
                "Live capture did not produce one real summary and typed archive: " + label);
            var entry = summaries.Get(indices[0]);
            Need(entry.root.HasValue && entry.prefetch == 0 && entry.subtype == 40,
                "Actual exam capture selected a different archive mode: " + label);
            //Build the expected layout from actual completed inputs and query
            //results. The final score is never injected into a writer or VM.
            var words = new List<ushort> { (ushort)queries[0].Value, (ushort)(queries[0].Value >> 16) };
            words.AddRange(live.AnswerValues.Select(v => (ushort)v));
            words.Add((ushort)queries[1].Value); words.Add((ushort)(queries[1].Value >> 16));
            Need(archive.ReadWords(entry.root.Value).SequenceEqual(words) && words.Count == 7,
                "Actual capture/writer did not interleave two query pairs and three answer words: " + label);
            var source = SourceFingerprint(state, progression);
            var pools = JsonConvert.SerializeObject(archive.CaptureSnapshot());
            var history = JsonConvert.SerializeObject(completed.CaptureCurrentSnapshot());
            Reject(() => live.Runtime.Resume(live.LastAnswerTicket, 1), "Completed live exam accepted an old answer.");
            Need(untouchedDiary == JsonConvert.SerializeObject(diary.CaptureCurrentSnapshot()), "Unpublished source diary was changed by capture.");
            for (var attempt = 0; attempt < 2; attempt++)
            {
                using var context = LovePlusLoverDiaryReplayContext.Apply(entry, state, progression, profile);
                using var reader = new LovePlusLoverDateArchiveReader(archive);
                Need(reader.Select(entry.root.Value, entry.prefetch.Value), "Actual recorded root could not be selected.");
                using var session = new LovePlusLoverEventReplaySession(context, reader, 2, processRandom: processRandom);
                Need(session.UsesSharedProcessRandom, "Replay did not borrow the actual shared process RNG.");
                var commands = LovePlusNativeCommands.CreateDefault(new NoQuestionPresentation());
                foreach (var native in new uint[] { 1, 5, 6 })
                    commands.Register(native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                commands.CompatibilityFallbackApplied += (_, fallback) => throw new InvalidOperationException("Exam replay fallback: " + fallback.FunctionId);
                var runtime = new ScenarioRuntime(context.State, commands, scriptResolver: live) { RejectGenericPortableCommands = true };
                session.Bind(commands, runtime, (_, __) => throw new InvalidOperationException("Exam component has no archived Actor show."), _ => { });
                var replayQueries = new List<(uint Native, uint Value)>(); var skipped = new List<uint>(); var questionCalls = 0;
                var terminals = new List<string>();
                var originalTerminals = new HashSet<ulong>(proof["presentation_terminals"].Select(t =>
                    Convert.ToUInt64(((string)t["token"]).Substring(2), 16) & 0xffffffffffff0000UL));
                runtime.NativeCommandExecuted += (command, result) =>
                {
                    var native = (uint)command.Operation.function_id;
                    if (native == 784) questionCalls++;
                    if (native == 1082)
                    {
                        skipped.Add(result.ReturnValue);
                        Need(reader.HasReadableWord, "1082 consumed the pending1079 query words: " + label);
                    }
                    if (LovePlusLoverEventArchiveQueries.Records(native)) replayQueries.Add((native, result.ReturnValue));
                };
                runtime.ScriptCallStarted += (operation, target) =>
                {
                    Need(ReferenceEquals(runtime.LoverScriptProcess, session.Process), "Replay nested call changed its actual Process.");
                    if (originalTerminals.Contains(target.route.Key)) terminals.Add("0x" +
                        (target.route.Key | (uint)operation.entry_selector).ToString("x16"));
                };
                var wrongVm = new ScenarioRuntime(context.State, commands);
                Reject(() => LoverDateScriptSmokeTest.Execute(wrongVm, LoverDateScriptSmokeTest.Call(1082, 3)),
                    "An unrelated VM consumed the replay's primary words.");
                Need(runtime.Start(obj, selector) == ScenarioRuntimeStatus.Completed,
                    "Actual ordinary replay failed: " + label + ": " + runtime.Error);
                Need(questionCalls == 0 && runtime.PendingTicket == null && skipped.SequenceEqual(new[] { live.AnswerValues[2] }) &&
                    replayQueries.SequenceEqual(queries) && terminals.SequenceEqual(live.TerminalCalls),
                    "Replay did not skip the actual three answers and select the same recorded result: " + label);
                Need(!reader.HasReadableWord, "Replay did not consume the complete seven-word stream: " + label);
                ushort sentinel = 0xa55a;
                Need(!reader.ReadWord(ref sentinel) && sentinel == 0xa55a, "EOF lost the original reader's retained-ref behavior.");
                session.Complete(runtime); session.Dispose();
                Reject(() => LoverDateScriptSmokeTest.Execute(runtime, LoverDateScriptSmokeTest.Call(1082, 3)),
                    "A retired replay VM resumed primary consumption.");
                Need(source == SourceFingerprint(state, progression) && pools == JsonConvert.SerializeObject(archive.CaptureSnapshot()) &&
                    history == JsonConvert.SerializeObject(completed.CaptureCurrentSnapshot()),
                    "Replay or old VM changed its source player, RNG or diary archive: " + label);
                replays++;
            }
            streams++;
        }

        private static Dictionary<string, ScenarioIrDocument> LoadFormal(string root, string content, JObject proof)
        {
            var documents = new Dictionary<string, ScenarioIrDocument>();
            foreach (var source in proof["sources"])
            {
                Need(Digest(File.ReadAllBytes(Path.Combine(root, (string)source["sbin_path"]))) == (string)source["sbin_sha256"], "Changed formal SBIN.");
                var bytes = File.ReadAllBytes(Path.Combine(content, (string)source["ir_path"]));
                Need(bytes.Length == (int)source["ir_size"] && Digest(bytes) == (string)source["ir_sha256"], "Changed formal IR.");
                using var memory = new MemoryStream(bytes); using var gzip = new GZipStream(memory, CompressionMode.Decompress);
                using var reader = new StreamReader(gzip);
                documents.Add((string)source["script"], ScenarioIrDocument.FromJson(reader.ReadToEnd()));
            }
            return documents;
        }
        private static string Digest(byte[] bytes)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant(); }
        private static string SourceFingerprint(ScenarioGameState state, LovePlusProgressionState progression) =>
            JsonConvert.SerializeObject(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioOperation Dispatch(ScenarioObjectIr target, int selector, int offset) => new ScenarioOperation
        {
            op = "dispatch_token64", token_hex = "0x" + (target.route.Key | (uint)selector).ToString("x16"),
            target_route_high = target.route.dispatch_route_high, target_route_low = target.route.dispatch_route_low,
            entry_selector = selector, source_offsets = new[] { offset }
        };
        private static ScenarioObjectIr QuizRoot(ScenarioObjectIr quiz, int selector)
        {
            var operations = new List<ScenarioOperation>();
            if (selector == 21) operations.Add(Dispatch(quiz, 1, 10));
            operations.Add(Dispatch(quiz, selector, 20));
            var read = LoverDateScriptSmokeTest.Call(1079); read.source_offsets = new[] { 30 }; operations.Add(read);
            return new ScenarioObjectIr
            {
                route = new ScenarioDispatchRoute { dispatch_route_high = 0x10000000, dispatch_route_low = 0x11000000 },
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "fixture" } },
                blocks = new[] { new ScenarioBasicBlock { label = "fixture", operations = operations.ToArray(),
                    state_out = new ScenarioBlockState { accumulator = Constant(0), condition_flag = Constant(0) },
                    terminator = new ScenarioTerminator { op = "return", value = Constant(0) } } }
            };
        }
        private sealed class NoQuestionPresentation : IScenarioPresentationSink
        {
            public void PlayVoice(uint value) { }
            public void PlayMotion(uint value, bool queued) { }
            public void SetFace(uint value, bool queued) { }
            public void SetBackground(uint value) { }
            public void ShowDialogue(SceneDialogueLine line) => throw new InvalidOperationException("Replay tried to show a live Quiz question.");
            public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) => throw new InvalidOperationException("Replay tried to request a live answer.");
        }
    }
}
