using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class QuizCommandCompletionSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());

        public static string RunChecks(string root = null)
        {
            var checks = 0;
            root ??= Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/quiz_command_native.json")));
            Need((string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Unexpected original Quiz oracle revision.", ref checks);
            foreach (var row in proof["rows"])
            {
                var state = NewState();
                state.WriteNativeValue(LovePlusLoverStatisticsState.QuizCountKey, 7);
                var vm = NewVm(state, (bool)row["process_present"], (byte)row["replay"]);
                var native = (int)row["native"];
                var args = row["arguments"].Values<uint>().ToArray();
                LovePlusLoverQuizSession quiz = null;
                if ((bool)row["process_present"])
                {
                    quiz = LovePlusQuizCommands.Session(vm);
                    Set(quiz, "Girl", 1u); Set(quiz, "Category", (byte)9); Set(quiz, "Attempts", 2u);
                    Set(quiz, "Answered", 2u); Set(quiz, "Correct", 1u); Set(quiz, "CorrectChoiceIndex", 1);
                }
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                uint result;
                if (native == 784 && quiz != null)
                {
                    // The native ABI oracle terminates358fe0. Execute the real
                    // managed question body here, retaining its arity/answer ABI;
                    // the existing selection fixture checks question/RNG values.
                    result = uint.MaxValue;
                    vm.NativeCommandExecuted += (context, command) =>
                    { if (context.Operation.function_id == 784) result = command.ReturnValue; };
                    try { Execute(vm, Call(native, args)); }
                    catch (InvalidOperationException) when (vm.Status == ScenarioRuntimeStatus.Suspended) { }
                    Need(vm.Status == ScenarioRuntimeStatus.Suspended && vm.PendingTicket?.Kind == ScenarioTicketKind.Choice &&
                        vm.RegisteredAsyncCommands.Contains(784u), "Actual Quiz question did not retain its blocking registration.", ref checks);
                    Need(vm.Resume(vm.PendingTicket, 1) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == args.Length,
                        "Question choice overwrote784's original arity.", ref checks);
                }
                else result = Execute(vm, Call(native, args));
                Need(result == (uint)row["result"], "Original Quiz opcode arity/scalar result differs: " + native, ref checks);
                if (quiz != null)
                {
                    var raw = Hex((string)row["after"]);
                    Need(quiz.Girl == U32(raw, 0x44) && quiz.Category == raw[0x48] &&
                        quiz.Attempts == U32(raw, 0x50) && quiz.Answered == U32(raw, 0x58) && quiz.Correct == U32(raw, 0x5c),
                        "Original Quiz child scalar state differs: " + native, ref checks);
                }
                else Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "A missing Quiz Process changed persistent state.", ref checks);
                Need(new LovePlusLoverStatisticsState(state).TryRead(203, 0, out var count) && count == (uint)row["count"],
                    "Quiz initialization lost its original replay/statistics gate.", ref checks);
            }
            foreach (var row in proof["primitives"])
            {
                var vm = NewVm(NewState(), true, 0);
                var quiz = LovePlusQuizCommands.Session(vm);
                var finished = (string)row["target"] == "0x359104";
                Set(quiz, finished ? "Answered" : "Attempts", (uint)row["value"]);
                Need(Execute(vm, Call(finished ? 844 : 845)) == (uint)row["result"],
                    "Quiz comparison did not preserve original signed32 semantics.", ref checks);
            }
            VerifyWeekdayText(proof["week_text"], ref checks);
            VerifyOwners(ref checks);
            VerifyStartHistory(ref checks);
            VerifyTextReplacement(ref checks);
            return "LOVEPLUS_QUIZ_COMMAND_COMPLETION_OK checks=" + checks +
                " original216 ABI/12 signed/96 subject slots, actual Process sharing, text replacement and retirement";
        }

        private static void VerifyWeekdayText(JToken rows, ref int checks)
        {
            foreach (var row in rows)
            {
                var vm = NewVm(NewState(), true, 2);
                var quiz = LovePlusQuizCommands.Session(vm);
                //The native probe supplies a raw existing byte, bypassing787's
                //category8-to-current-girl conversion.
                Set(quiz, "Category", (byte)row["before"]);
                var trace = new List<string>();
                LovePlusQuizCommands.Bind(vm, new LovePlusQuizCommands.Inputs
                {
                    TextManagerPresent = (bool)row["text_owner"],
                    ReadText = (table, item) => { trace.Add("read:" + table + ":" + item); return table + ":" + item; },
                    SetTextSlot = (slot, value) => trace.Add("write:" + slot + ":" + value)
                });
                Need(Execute(vm, Call(788, (uint)row["weekday"])) == (uint)row["result"] &&
                    quiz.Category == (byte)row["category"], "Weekday category narrowing/preservation differs.", ref checks);
                var expected = new List<string>();
                foreach (var load in row["loads"]) expected.Add("read:" + (int)load[0] + ":" + (int)load[1]);
                foreach (var write in row["writes"])
                    expected.Add("write:" + (int)write[0] + ":" + (quiz.Category < 5 ? "521:" + quiz.Category : ""));
                Need(trace.SequenceEqual(expected), "Weekday subject failed TRB209-before-slot33 output ordering.", ref checks);
            }
        }

        private static void VerifyOwners(ref int checks)
        {
            var state = NewState();
            var bare = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null));
            Need(Execute(bare, Call(786, 17, 19)) == 2 && Execute(bare, Call(845)) == 0,
                "A default ownerless VM invented a Quiz Process.", ref checks);
            Need(Fails(() => LovePlusQuizCommands.Session(bare)), "The direct Session helper guessed unobserved presence.", ref checks);
            var process = new LovePlusLoverScriptProcessState(2);
            var first = NewVm(state, true, 2, process);
            var quiz = LovePlusQuizCommands.Session(first);
            Need(quiz.CheckAnswer(1) == 0 && quiz.Answered == 1 && quiz.Correct == 1,
                "Native constructor-state answer was rejected by an invented HasQuestion gate.", ref checks);
            quiz.SetCategory(4);
            Set(quiz, "Attempts", uint.MaxValue); quiz.Retry();
            Need(quiz.Attempts == 0 && quiz.Answered == 0 && quiz.Correct == 0 && quiz.Category == 4,
                "Retry did not wrap its independent attempt counter or preserved the wrong fields.", ref checks);
            Set(quiz, "Answered", uint.MaxValue); Set(quiz, "Correct", uint.MaxValue);
            Need(quiz.CheckAnswer(1) == 0 && quiz.Answered == 0 && quiz.Correct == 0,
                "Answer and correct counters did not wrap independently.", ref checks);
            var second = NewVm(state, true, 2, process);
            Need(ReferenceEquals(quiz, LovePlusQuizCommands.Session(second)) &&
                Execute(second, Call(787, 3)) == 1 && quiz.Category == 3,
                "A second VM replaced the same Process+158 child.", ref checks);
            LovePlusQuizCommands.Retire(first);
            Need(Fails(() => Execute(first, Call(783))) && Fails(() => Execute(first, Call(786))) &&
                Execute(second, Call(846)) == 0 && quiz.Attempts == 1,
                "VM retirement retained old handlers or destroyed the shared parent child.", ref checks);
            second.LoverScriptProcess = new LovePlusLoverScriptProcessState(2);
            Need(Fails(() => Execute(second, Call(786))), "A replacement Process reused the old Quiz child.", ref checks);
            process.Kvs.Dispose();
            Need(Fails(() => quiz.CheckAnswer(1)), "A destroyed Process retained a mutable Quiz child.", ref checks);
            var directReturn = NewVm(NewState(), true, 2);
            try { Execute(directReturn, Call(784)); }
            catch (InvalidOperationException) when (directReturn.Status == ScenarioRuntimeStatus.Suspended) { }
            var directTicket = directReturn.PendingTicket;
            Need(directTicket?.Kind == ScenarioTicketKind.Choice, "Direct-return fixture did not reach784.", ref checks);
            LovePlusQuizCommands.Retire(directReturn);
            Need(directReturn.Resume(directTicket, 1) == ScenarioRuntimeStatus.Faulted,
                "A retired784 input completed a script without another command to validate its owner.", ref checks);
            var waiting = NewVm(NewState(), true, 2);
            var waitingQuiz = LovePlusQuizCommands.Session(waiting);
            var nextAnswer = Call(785, 1); nextAnswer.source_offsets = new[] { 2, 3 };
            var result = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 2 };
            var followed = false;
            waiting.NativeCommandExecuted += (context, command) =>
            { if (context.Operation.function_id == 785) followed = true; };
            waiting.Start(new ScenarioObjectIr
            {
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { Call(784), nextAnswer },
                    state_out = new ScenarioBlockState { accumulator = result, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = result } } }
            });
            var oldQuestion = waiting.PendingTicket;
            Need(oldQuestion?.Kind == ScenarioTicketKind.Choice, "Late-callback fixture did not reach an actual784 ticket.", ref checks);
            var successor = NewVm(waiting.GameState, true, 2, waiting.LoverScriptProcess);
            var sharedQuiz = LovePlusQuizCommands.Session(successor);
            var successorBefore = JsonConvert.SerializeObject(successor.GameState.CaptureSnapshot());
            LovePlusQuizCommands.Retire(waiting);
            Need(waiting.Resume(oldQuestion, 1) == ScenarioRuntimeStatus.Faulted && !followed &&
                ReferenceEquals(waitingQuiz, sharedQuiz) && sharedQuiz.Answered == 0 &&
                successorBefore == JsonConvert.SerializeObject(successor.GameState.CaptureSnapshot()),
                "A retained question callback continued its retired VM or changed its successor/shared child.", ref checks);
            var third = NewVm(NewState(), true, 0, textPresent: null);
            var untouched = LovePlusQuizCommands.Session(third);
            untouched.SetCategory(4);
            // No observed text singleton is different from a known NULL one.
            Need(Fails(() => Execute(third, Call(788, 2))) && untouched.Category == 4,
                "Unknown text ownership partially changed the weekday category.", ref checks);
        }

        private static void VerifyTextReplacement(ref int checks)
        {
            var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
            var resolver = new LovePlusDialogueTextResolver(LovePlusDialogueProfile.CreateDemo());
            var vm = NewVm(NewState(), true, 2);
            using var oldScope = new LovePlusLoverDateTextScope(resolver, catalog);
            LovePlusQuizCommands.BindText(vm, oldScope, catalog);
            Execute(vm, Call(788, 2));
            var token = catalog.Resolve(0x200, 33);
            Need(resolver.Resolve(token, false).Text == catalog.Resolve(0x209, 2),
                "The actual dialogue bank did not expose the exam subject at native slot33.", ref checks);
            oldScope.Dispose();
            using var currentBank = new LovePlusScriptTextBank();
            using var current = new LovePlusLoverDateTextScope(resolver, catalog, currentBank);
            LovePlusQuizCommands.BindText(vm, current, catalog);
            Execute(vm, Call(788, 4));
            Need(resolver.Resolve(token, false).Text == catalog.Resolve(0x209, 1),
                "Replacing the scene text scope retained its disposed predecessor.", ref checks);
            var quiz = LovePlusQuizCommands.Session(vm);
            quiz.SetCategory(9); Execute(vm, Call(788, 6));
            //Native6f1f08 skips replacement nodes with zero-length values.
            //The bank must still observe the empty write, shadowing old text.
            Need(currentBank.TryRead(33, out var empty) && empty == "" &&
                resolver.Resolve(token, false).IsFullyResolved && resolver.Resolve(token, false).Text == token && quiz.Category == 9,
                "The weekend/unsupported category retained a stale subject label.", ref checks);
        }

        private static void VerifyStartHistory(ref int checks)
        {
            foreach (var replay in new byte[] { 0, 1, 2, 255 })
            {
                var state = NewState();
                var vm = NewVm(state, true, replay);
                var history = new LovePlusLoverQuizHistory(state);
                LovePlusQuizCommands.Bind(vm, new LovePlusQuizCommands.Inputs { StartHistory = () => history });
                Execute(vm, Call(783, 2));
                Execute(vm, Call(783, 2));
                Need(history.KnownMask == (replay == 0 ? 3u : 0u),
                    "Quiz start did not preserve replay gates, duplicate-day entries or unknown old history.", ref checks);
                if (replay == 0)
                    Need(history.TryRead(0, out var latest) && history.TryRead(1, out var earlier) &&
                        latest.year == 2026 && latest.month == 11 && latest.day == 18 && latest.hour == 9 &&
                        earlier.year == latest.year && earlier.day == latest.day && earlier.hour == latest.hour,
                        "Quiz start did not append its captured Process clock.", ref checks);
            }
            var unknownState = new ScenarioGameState();
            var unknown = NewVm(unknownState, true, 0);
            var untouchedHistory = new LovePlusLoverQuizHistory(unknownState);
            LovePlusQuizCommands.Bind(unknown, new LovePlusQuizCommands.Inputs { StartHistory = () => untouchedHistory });
            var quiz = LovePlusQuizCommands.Session(unknown);
            Need(Fails(() => Execute(unknown, Call(783, 2))) && quiz.Girl == 0 && untouchedHistory.KnownMask == 0,
                "Unavailable question history partially reset Quiz or appended its start clock.", ref checks);
        }

        private static ScenarioGameState NewState()
        {
            var state = new ScenarioGameState();
            new LovePlusLoverStatisticsState(state).InitializeNewSave();
            new LovePlusPlayerAbilityState(state).Set(1, 0);
            return state;
        }

        private static ScenarioRuntime NewVm(ScenarioGameState state, bool present, byte replay,
            LovePlusLoverScriptProcessState process = null, bool? textPresent = false)
        {
            var vm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
            {
                RejectGenericPortableCommands = true,
                LoverScriptProcess = present ? process ?? new LovePlusLoverScriptProcessState(replay) : null
            };
            vm.BindScriptClock(new DateTime(2026, 11, 18, 9, 0, 0));
            LovePlusQuizCommands.Bind(vm, new LovePlusQuizCommands.Inputs
                { ProcessPresent = present, Replay = replay, TextManagerPresent = textPresent,
                    ReadText = (table, item) => "subject", StartHistory = () => null });
            return vm;
        }

        private static void Set(LovePlusLoverQuizSession session, string property, object value) =>
            typeof(LovePlusLoverQuizSession).GetProperty(property, BindingFlags.Public | BindingFlags.Instance).SetValue(session, value);
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2)
            .Select(index => Convert.ToByte(value.Substring(index * 2, 2), 16)).ToArray();
        private static uint U32(byte[] value, int offset) => BitConverter.ToUInt32(value, offset);
        private static bool Fails(Action action)
        { try { action(); return false; } catch (Exception error) when (error is InvalidOperationException or NotSupportedException) { return true; } }
        private static void Need(bool condition, string message, ref int checks)
        { if (!condition) throw new InvalidOperationException(message); checks++; }
    }
}
