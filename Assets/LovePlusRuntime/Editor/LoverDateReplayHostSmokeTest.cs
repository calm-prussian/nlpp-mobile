using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original archive heads and event records, actual replay host,
    /// controlled nested bodies to verify wait/choice/Fashion/return ownership.</summary>
    public static partial class LoverDateReplayHostSmokeTest
    {
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            VerifyModeAndAbsentArchiveQueries();
            VerifyNativeReturnContracts();
            VerifyLiveCafeChoiceGate();
            JObject original;
            using (var input = new StringReader(File.ReadAllText("tools/data/lover_date_archive_replay_native.json")))
            using (var json = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None })
                original = JObject.Load(json);
            var checks = 0;
            foreach (var girl in Enumerable.Range(0, 3))
            {
                var row = original["rows"].First(r => (int)r["girl"] == girl && (int)r["count"] == 1);
                var archiveImage = LoverArchiveReplayDataSmokeTest.CreateArchive(row).CaptureSnapshot();
                //The body is a controlled fixture, so use a valid recorded
                //choice2 for its real three-candidate scene-data wait.
                archiveImage.words[44].value = 2;
                var source = LovePlusLoverDateArchive.FromSnapshot(archiveImage);
                var originalArchive = JsonConvert.SerializeObject(source.CaptureSnapshot());
                var state = new ScenarioGameState();
                var abilities = row["raw_abilities"].Select(v => (short)v).ToArray();
                for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(state).Set(axis, abilities[axis]);
                var progression = new LovePlusProgressionState();
                progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                    new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
                VerifyReplayOwnerBoundaries(girl, row, source, state, progression);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var beforeLover = JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot());
                using (var reader = new LovePlusLoverDateArchiveReader(source))
                {
                    Need(reader.Select(0, 0), "Actual archive head is unavailable.");
                    var profile = new LovePlusPlayerProfile("姓", "名", "せい", "めい", 1, 1);
                    var data = LovePlusLoverDateArchiveReplayData.Decode(source, reader,
                        new LovePlusLoverDateArchiveReplayData.Context(girl, DateTime.Parse((string)row["seed_clock"]), abilities, profile));
                    using (var session = new LovePlusLoverDateReplaySession(state, progression, data,
                        LovePlusFriendConditionDatabase.Parse(File.ReadAllBytes(
                            "unity-assets/content/LovePlusDemo/Runtime/FriendMode/condition_database.bytes")), 1, 2))
                    {
                        Need(data.Date.Stage == 1 && session.ResolveNextToken() != 0 &&
                            !ReferenceEquals(session.State, state) && !ReferenceEquals(session.Progression, progression),
                            "Replay did not use the original stage1 or isolated owners.");
                        var appearances = new List<LovePlusCoordinateAppearance>();
                        var appearanceGirls = new List<uint>();
                        var lights = new List<uint>();
                        var prepared = 0;
                        session.RecordPrepared += item => { prepared++; Need(item.Token == data.RecordedEvents[0].Token,
                            "Replay selected a different event."); };
                        var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                        var shownGirl = (uint)((girl + 1) % 3);
                        var child = Child(data.RecordedEvents[0].Token, new[] {
                            Call(158, 5), Call(159, 6), Call(65500, 10), Call(33, 20, shownGirl), Call(133, 30, 39) }, Constant(7));
                        var commands = LovePlusNativeCommands.CreateDefault(null);
                        commands.Register(65500, c => ScenarioCommandResult.Suspended(ticket));
                        var vm = new ScenarioRuntime(session.State, commands, scriptResolver: new ScenarioScriptCatalog().Add(child));
                        session.BindStage(commands, vm, (id, value) => { appearanceGirls.Add(id); appearances.Add(value); }, value => lights.Add(value));
                        commands.Register(65510, context =>
                        {
                            foreach (var native in new uint[] { 76, 78, 97, 99, 103, 901 })
                            {
                                Need(commands.TryGetHandler(native, out var handler), "Original replay guard is missing.");
                                var beforeGuard = JsonConvert.SerializeObject(session.State.CaptureSnapshot());
                                Need(InvokeReplayProbe(native, handler, context).ReturnValue == 2 &&
                                    beforeGuard == JsonConvert.SerializeObject(session.State.CaptureSnapshot()),
                                    "Original replay guard wrote temporary state or lost arity: " + native);
                            }
                            return ScenarioCommandResult.Completed();
                        });
                        commands.Register(65511, context =>
                        {
                            Need(commands.TryGetHandler(1025, out var handler) &&
                                InvokeReplayProbe(1025, handler, context).ReturnValue == unchecked((uint)data.RecordedEvents[0].Background),
                                "No-argument1025 did not read original default index0.");
                            return ScenarioCommandResult.Completed();
                        });
                        Need(session.CurrentStage.Process.Replay == 1 && vm.LoverScriptProcess == session.CurrentStage.Process,
                            "Replay did not bind its actual process.");
                        var arguments = girl == 0 ? Array.Empty<uint>() : girl == 1 ? new uint[] { 0 } : new uint[] { 17, 0 };
                        var caller = Caller(Call(1026, 0, arguments));
                        caller.blocks[0].operations = new[] { Call(65510, 40, 55, 55), Call(65511, 42), Call(1026, 0, arguments) };
                        Need(vm.Start(caller) == ScenarioRuntimeStatus.Suspended &&
                            vm.TokenCallDepth == 1 && prepared == 1 && appearances.Count == 1,
                            "Recorded1026 did not enter the real nested wait before displaying its Fashion: " + vm.Error);
                        Reject(() => session.CompleteStage(vm));
                        Need(session.TryReadChoice(ticket, out var selected) && selected == 2 &&
                            session.TryReadChoice(ticket, out var repeated) && repeated == selected &&
                            data.Date.CaptureSnapshot().choice_replay.cursor == 1,
                            "Recorded choice was not consumed once for the actual pending ticket.");
                        Need(vm.Resume(ticket, selected) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)arguments.Length &&
                            vm.CaptureDebugSnapshot().arguments.Single(v => v.slot == 1).value == 7 && appearances.Count == 2 &&
                            appearances.Last().ToNativeDescriptor().SequenceEqual(data.RecordedEvents[0].FashionDescriptor),
                            "Replay lost the native arity, callee argument1, or recorded visible Fashion.");
                        Need(appearanceGirls.SequenceEqual(new[] { (uint)girl, shownGirl }),
                            "The archived head girl replaced the actual later33 girl argument.");
                        Need(vm.ScriptWeather == data.RecordedEvents[0].Weather && lights.Last() == data.RecordedEvents[0].Lighting,
                            "Recorded process weather/lighting were not restored.");
                        session.CompleteStage(vm);
                        Need(session.AtReturnBoundary && session.CompletedStages == 1 && session.ResolveNextToken() == 0,
                            "Replay returned before the original stage39 plus actual VM END.");
                        Reject(() => session.CompleteStage(vm));
                        Need(commands.TryGetHandler(1024, out var stale), "Replay command is missing.");
                        Reject(() => { if (vm.Start(Caller(Call(1024, 0))) == ScenarioRuntimeStatus.Faulted)
                            throw vm.Error; });
                        checks++;
                    }
                }
                Need(originalArchive == JsonConvert.SerializeObject(source.CaptureSnapshot()) &&
                    before == JsonConvert.SerializeObject(state.CaptureSnapshot()) &&
                    beforeLover == JsonConvert.SerializeObject(progression.LoverMode.CaptureSnapshot()),
                    "Read-only archive replay changed its saved source/player/relationship.");
            }
            return "LOVEPLUS_DATE_REPLAY_HOST_OK girls=" + checks + " nested/choice/Fashion/lighting/native-arity/isolation/lifecycle";
        }

        private static void VerifyModeAndAbsentArchiveQueries()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            state.WriteNativeValue(0x5245504c, 1);
            state.WriteNativeValue(0x534b4950, 0);
            var original = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            uint Invoke(int native, params uint[] args)
            {
                Need(vm.Start(Caller(Call(native, 0, args))) == ScenarioRuntimeStatus.Completed,
                    "The actual dispatcher failed for " + native + ": " + vm.Error);
                return vm.ReturnValue;
            }

            var modes = JObject.Parse(File.ReadAllText("tools/data/home_script_replay_mode_native.json"))["getters"];
            foreach (var row in modes)
            {
                vm.LoverScriptProcess = (bool)row["process"]
                    ? new LovePlusLoverScriptProcessState((byte)row["replay"], contextClockMode: (byte)row["clock_mode_raw"])
                    : null;
                Need(Invoke((int)row["native"], row["arguments"].ToObject<uint[]>()) == (uint)row["result"],
                    "Default mode query disagrees with the captured dispatcher: " + row);
            }
            vm.LoverScriptProcess = null;
            var observations = new LovePlusReviewedStateQueryCommands.Inputs { Replay = 2, CalendarMode = 1 };
            LovePlusReviewedStateQueryCommands.Bind(vm, observations);
            Need(Invoke(3) == 1 && Invoke(4) == 0, "A host without a typed Process lost its observed modes.");
            observations.ProcessPresent = false;
            Need(Invoke(3) == 0 && Invoke(4) == 1, "An absent Process leaked the previous host's modes.");
            Need(Invoke(1024) == 0 && Invoke(1025) == 489 &&
                Invoke(1026, 3) == 1 && Invoke(1027, 1, 15) == 2 &&
                Invoke(1028, 15) == 0 && Invoke(1030, 0x1ffff, 7) == 2 && Invoke(1029, 7) == 0 &&
                original == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                "Archive commands without a Date must use the absent path and cannot write save keys.");
        }

        private static void VerifyNativeReturnContracts()
        {
            const ulong token = 0x1403840000010000;
            foreach (var mode in new[] { 0, 1, 2, 3 })
            {
                var commands = new NativeCommandRegistry();
                commands.Register(65000, _ => mode == 0 ? ScenarioCommandResult.CallingScript(0, 3)
                    : mode == 1 ? ScenarioCommandResult.CallingScript(token, 3) : ScenarioCommandResult.CallingScript(token));
                var child = Child(token, Array.Empty<ScenarioOperation>(), Constant(7));
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands,
                    scriptResolver: new ScenarioScriptCatalog().Add(child));
                var operation = mode == 3 ? new ScenarioOperation { op = "dispatch_token64", source_offsets = new[] { 0 },
                    target_route_high = (uint)(token >> 32), target_route_low = (uint)(token & 0xffff0000), entry_selector = 0,
                    token_hex = "0x" + token.ToString("x16") } : Call(65000, 0);
                Need(vm.Start(Caller(operation)) == ScenarioRuntimeStatus.Completed &&
                    vm.ReturnValue == (mode <= 1 ? 3u : 7u),
                    "Native immediate-return overload changed the direct/legacy call contract: " + mode);
                if (mode != 0) Need(vm.CaptureDebugSnapshot().arguments.Single(v => v.slot == 1).value == 7, "Callee RETURN did not write argument1.");
            }
        }

        private static void VerifyLiveCafeChoiceGate()
        {
            const ulong cafe = 0x1403840000010000, nested = 0x1403840000020000;
            var date = new LovePlusLoverDateScriptState();
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var tickets = new List<ScenarioAsyncTicket>();
            commands.Register(65001, c => { var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                tickets.Add(ticket); return ScenarioCommandResult.Suspended(ticket); });
            commands.Register(204, c => { date.RecordEvent(cafe); return ScenarioCommandResult.CallingScript(cafe); }, replace: true);
            commands.Register(65002, c => ScenarioCommandResult.CallingScript(nested));
            var cafeBody = Child(cafe, new[] { Call(33, 10, 0), Call(1165, 12, 0), Call(65001, 14),
                Call(1165, 16, 1), Call(65001, 18), Call(65002, 20) }, Constant(7));
            var nestedBody = Child(nested, new[] { Call(65001, 30) }, Constant(4)); nestedBody.index = 2;
            var vm = new ScenarioRuntime(state, commands, scriptResolver: new ScenarioScriptCatalog().Add(cafeBody).Add(nestedBody));
            vm.ScriptWeather = 0;
            var main = Caller(Call(204, 0));
            main.blocks[0].operations = new[] { Call(65001, 0), Call(204, 2), Call(65001, 4) };
            main.blocks[0].state_out = Output(Constant(0)); main.blocks[0].terminator.value = Constant(0);
            using (var recording = new LovePlusLoverDatePresentationRecording(vm, date,
                _ => new LovePlusCoordinateAppearance(), () => 0, commands, () => cafe))
            {
                Need(vm.Start(main) == ScenarioRuntimeStatus.Suspended && !recording.IsCafeCallActive,
                    "Preparation choice incorrectly entered the cafe record gate.");
                Need(vm.Resume(vm.PendingTicket, 2) == ScenarioRuntimeStatus.Suspended && !recording.IsCafeCallActive,
                    "1165 did not disable cafe logging.");
                Need(date.CaptureSnapshot().choice_replay.cursor == 0, "Preparation choice entered the Date stream.");
                Need(vm.Resume(vm.PendingTicket, 2) == ScenarioRuntimeStatus.Suspended && recording.IsCafeCallActive,
                    "1165 did not re-enable actual cafe logging.");
                Need(vm.Resume(vm.PendingTicket, 3) == ScenarioRuntimeStatus.Suspended && recording.IsCafeCallActive &&
                    vm.TokenCallDepth == 2, "Nested cafe child lost the parent's record gate.");
                Need(vm.Resume(vm.PendingTicket, 2) == ScenarioRuntimeStatus.Suspended && !recording.IsCafeCallActive,
                    "Returning from the cafe frame did not clear its record gate.");
                Need(vm.Resume(vm.PendingTicket, 3) == ScenarioRuntimeStatus.Completed,
                    "The post-cafe preparation choice did not complete.");
                var choices = date.CaptureSnapshot().choice_replay;
                Need(choices.cursor == 2 && choices.choices[0] == 3 && choices.choices[1] == 2,
                    "Cafe log recorded disabled/preparation choices or dropped the nested non-default choices.");
            }
        }

        private static ScenarioOperation Call(int id, int offset, params uint[] arguments)
            => new ScenarioOperation { op = "call_native", function_id = id, argument_count = arguments.Length,
                source_offsets = new[] { offset }, arguments = arguments.Select((value, index) => new ScenarioArgument
                    { push_index = index, value = Constant(value) }).ToArray() };
        private static ScenarioExpression Constant(uint value) => new ScenarioExpression { kind = "constant", value = value };
        private static ScenarioBlockState Output(ScenarioExpression value) => new ScenarioBlockState
            { accumulator = value, condition_flag = Constant(0) };
        private static ScenarioObjectIr Caller(ScenarioOperation op)
        {
            var result = new ScenarioExpression { kind = "operation_result", operation = op.op, source_offset = op.source_offsets[0] };
            return new ScenarioObjectIr { entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] { op }, state_out = Output(result),
                    terminator = new ScenarioTerminator { op = "return", value = result } } } };
        }
        private static ScenarioObjectIr Child(ulong token, ScenarioOperation[] operations, ScenarioExpression result) => new ScenarioObjectIr
            { index = 1, route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32),
                dispatch_route_low = (uint)(token & 0xffff0000) },
                entry_points = new[] { new ScenarioEntryPoint { selector = (int)(token & 0xffff), target = "child" } },
                blocks = new[] { new ScenarioBasicBlock { label = "child", operations = operations,
                    state_out = Output(result), terminator = new ScenarioTerminator { op = "return", value = result } } } };
        private static void Reject(Action action)
        {
            try { action(); }
            catch (Exception e) when (e is InvalidOperationException || e is ObjectDisposedException) { return; }
            throw new Exception("An expired or unfinished replay stage was accepted.");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
