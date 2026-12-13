using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static class ProcessSelectionLogCommandSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            var proof = JObject.Parse(File.ReadAllText("tools/data/process_selection_log_native.json"));
            Need((string)proof["schema"] == "loveplus-process-selection-log-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Selection log original proof identity differs.");
            VerifyToggleMatrix(proof);
            VerifyPrimaryMatrix(proof);
            VerifyActualReader();
            VerifyChoiceAndQueryIndependence();
            VerifyNestedResumeAndRoot();
            VerifyRetiredRootBoundary();
            return "LOVEPLUS_PROCESS_SELECTION_LOG_COMMAND_PASS checks=" + checks +
                " original126-toggle/288-primary/315-versus30f-versus298/argc/last-word/EOF/live-pool/actual-reader/shared-choice-query/nested-resume/root-reset/retired-command-fault-boundary; new_UI=0 device=0";
        }

        private static NativeCommandRegistry Commands()
        {
            var commands = new NativeCommandRegistry();
            LovePlusProcessSelectionLogCommands.ConfigureDefault(commands);
            return commands;
        }

        private static void VerifyToggleMatrix(JObject proof)
        {
            foreach (var row in proof["toggles"].Where(row => (bool)row["process"]))
            {
                var commands = Commands();
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
                //Only0/1 are produced by the constructor/setter. A raw
                //nonzero7 has the same observable gate as1; do not save it.
                var before = (byte)row["before"] != 0;
                var arguments = row["arguments"].ToObject<uint[]>();
                Need(Run(runtime, Call(1165, before ? 1u : 0u), Call(1165, arguments)) == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == (uint)row["result"] && process.SelectionLoggingEnabled == ((byte)row["after"] != 0),
                    "1165 arity/exact-one gate or native return differs.");
            }
        }

        private static void VerifyPrimaryMatrix(JObject proof)
        {
            foreach (var row in proof["words"])
            {
                var commands = Commands();
                var process = (bool)row["process"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null;
                var runtime = new ScenarioRuntime(new ScenarioGameState(), commands) { LoverScriptProcess = process };
                var archive = Archive(7, 9);
                var snapshot = archive.CaptureSnapshot();
                snapshot.event_cursor.enabled = (byte)row["event_mode"];
                snapshot.word_cursor.enabled = (byte)row["word_mode"];
                snapshot.word_cursor.current = snapshot.events[snapshot.event_cursor.current].word;
                archive = LovePlusLoverDateArchive.FromSnapshot(snapshot);
                if (process != null && (bool)row["owner"])
                    LovePlusProcessSelectionLogCommands.BindArchiveReader(runtime, (byte)row["read_flag"], null,
                        initial => { archive.ReadCurrentWord(ref initial); return initial; });
                foreach (var expected in row["results"].Values<uint>())
                    Need(LoverDateScriptSmokeTest.Execute(runtime, Call(1054, row["arguments"].ToObject<uint[]>())) == expected,
                        "1054 original flags/pool modes/ignored arguments/terminal word differ.");
                Need(archive.CaptureSnapshot().word_cursor.current == (ushort)row["cursor"],
                    "1054 moved an unreadable current archive cursor or failed to keep EOF.");
            }
        }

        private static void VerifyActualReader()
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            {
                var archive = Archive(7, 9);
                var original = JsonConvert.SerializeObject(archive.CaptureSnapshot());
                using (var reader = new LovePlusLoverDateArchiveReader(archive))
                {
                    Need(reader.Select(0, 0), "Actual selection archive root could not be selected.");
                    var runtime = new ScenarioRuntime(new ScenarioGameState(), Commands())
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState(replay, archiveReplay: reader) };
                    foreach (var expected in new uint[] { 7, 9, 1 })
                        Need(LoverDateScriptSmokeTest.Execute(runtime, Call(1054)) == expected,
                            "Actual primary reader incorrectly depended on the replay byte or lost its last word.");
                }
                Need(JsonConvert.SerializeObject(archive.CaptureSnapshot()) == original,
                    "1054 mutated the source archive while reading a private actual replay cursor.");
            }

            var live = Archive(7, 9);
            var before = JsonConvert.SerializeObject(live.CaptureSnapshot());
            ushort value = 1;
            Need(!live.ReadCurrentWord(ref value) && value == 1 && JsonConvert.SerializeObject(live.CaptureSnapshot()) == before,
                "1054 manufactured a readable snapshot or changed a live writer's cursor.");
        }

        private static void VerifyChoiceAndQueryIndependence()
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
            var commands = Commands();
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            var writer = new LovePlusLoverEventArchiveWriter(archive, () => LovePlusProcessSelectionLogCommands.IsEnabled(runtime));
            writer.Start(0x1403840000100000UL, 0, 0);
            commands.Register(65000, c =>
            {
                writer.RecordChoice(c.RequireLastArgument());
                writer.RecordQuery(77, 0x1234abcdu);
                return ScenarioCommandResult.Completed();
            });
            Need(Run(runtime, Call(1165, 0), Call(65000, 3), Call(1165, 1), Call(65000, 4)) == ScenarioRuntimeStatus.Completed,
                "Actual Process selection producer fixture did not finish.");
            Need(archive.ReadWords(0).SequenceEqual(new ushort[] { 0xabcd, 0x1234, 4, 0xabcd, 0x1234 }),
                "1165 did not gate the shared completed-choice flag or changed independent query halfwords.");
        }

        private static void VerifyNestedResumeAndRoot()
        {
            var commands = Commands();
            var child = Object(0x1403840000110000UL, new[] { Call(1165, 2) });
            var catalog = new ScenarioScriptCatalog().Add(child);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands, scriptResolver: catalog)
            { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            ScenarioAsyncTicket ticket = null;
            commands.Register(65000, c =>
            {
                Need(!LovePlusProcessSelectionLogCommands.IsEnabled(c.Runtime), "Nested call reset the parent's315 byte.");
                ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 3);
                return ScenarioCommandResult.Suspended(ticket);
            });
            commands.Register(65001, c =>
            {
                Need(!LovePlusProcessSelectionLogCommands.IsEnabled(c.Runtime), "Async resume reset315.");
                return ScenarioCommandResult.Completed();
            });
            var nested = new ScenarioOperation { op = "dispatch_token64", target_route_high = 0x14038400,
                target_route_low = 0x00110000, token_hex = "0x1403840000110000", entry_selector = 0,
                source_offsets = new[] { 100, 101 } };
            var status = Run(runtime, Call(1165, 0), nested, Call(65000), Call(65001));
            Need(status == ScenarioRuntimeStatus.Suspended,
                "Nested selection protocol fixture did not suspend: " + status + "; " + runtime.Error);
            Need(runtime.Resume(ticket, 2) == ScenarioRuntimeStatus.Completed && !LovePlusProcessSelectionLogCommands.IsEnabled(runtime),
                "Resume or nested RETURN changed the disabled logging flag.");
            Need(LoverDateScriptSmokeTest.Execute(runtime, Call(1054)) == 1 && LovePlusProcessSelectionLogCommands.IsEnabled(runtime),
                "The next admitted root did not reinitialize315 to1.");
            var noLoverClass = new ScenarioRuntime(new ScenarioGameState(), Commands());
            Need(Run(noLoverClass, Call(1165, 0), Call(1165)) == ScenarioRuntimeStatus.Completed &&
                !LovePlusProcessSelectionLogCommands.IsEnabled(noLoverClass),
                "A portable non-Lover Process failed to retain its transient logging byte.");
            Need(LoverDateScriptSmokeTest.Execute(noLoverClass, Call(1054)) == 1 && LovePlusProcessSelectionLogCommands.IsEnabled(noLoverClass),
                "Portable Process root reset or absent archive default differs.");
        }

        private static void VerifyRetiredRootBoundary()
        {
            var commands = Commands();
            LovePlusLoverFoodTextCommands.ConfigureDefault(commands);
            var process = new LovePlusLoverScriptProcessState();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201,
                new DateTime(2026, 1, 1, 11, 0, 0), 11, 0);
            var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(), entry);
            stage.BindProcess(commands, process);
            var runtime = new ScenarioRuntime(new ScenarioGameState(), commands)
            { LoverScriptProcess = process, LoverDateStageContext = stage };
            var writes = 0;
            LovePlusLoverFoodTextCommands.Bind(runtime, new LovePlusLoverFoodTextCommands.Inputs
            {
                TextManagerPresent = true, OutputPresent = true,
                ReadText = (_, __) => "controlled-recipe", SetSlot = (_, __) => writes++
            });
            Need(Run(runtime, Call(1165, 0)) == ScenarioRuntimeStatus.Completed && !process.SelectionLoggingEnabled,
                "Retired stage fixture failed to create its disabled actual315.");
            stage.Dispose();
            //Use Start itself: an exception escaping here changes the existing
            //VM contract, even if the native would later reject this owner.
            var status = Run(runtime, Call(762, 1, 24));
            Need(status == ScenarioRuntimeStatus.Faulted && runtime.Error is InvalidOperationException &&
                writes == 0 && !process.SelectionLoggingEnabled,
                "Generic root reset threw early/revived315 instead of preserving the retired food command's VM fault.");
            foreach (var native in new[] { 1054, 1165 })
            {
                status = Run(runtime, native == 1165 ? Call(native, 1) : Call(native));
                Need(status == ScenarioRuntimeStatus.Faulted && runtime.Error is InvalidOperationException &&
                    !process.SelectionLoggingEnabled,
                    "Retired selection native escaped Start or wrote its retired Process.");
            }
            var rejected = false;
            try { LovePlusProcessSelectionLogCommands.IsEnabled(runtime); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "The selection query lost its actual retired-stage guard.");

            //A typed Process can retire without retaining a Date-stage wrapper
            //(for example a completed CallingDate/Travel parent).
            runtime.LoverDateStageContext = null;
            LovePlusProcessKvsCommands.RetireProcess(process);
            foreach (var native in new[] { 1054, 1165 })
            {
                status = Run(runtime, native == 1165 ? Call(native, 1) : Call(native));
                Need(status == ScenarioRuntimeStatus.Faulted && runtime.Error is InvalidOperationException &&
                    !process.SelectionLoggingEnabled,
                    "A retired typed Process was revived/read/written after its stage wrapper was absent.");
            }
            rejected = false;
            try { LovePlusProcessSelectionLogCommands.IsEnabled(runtime); }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "A selection producer read the disposed typed Process.");
            commands.Register(65002, _ => ScenarioCommandResult.Completed(9));
            Need(Run(runtime, Call(65002)) == ScenarioRuntimeStatus.Completed && runtime.ReturnValue == 9 &&
                !process.SelectionLoggingEnabled,
                "The root hook guarded an unrelated command or reset a disposed typed Process.");
        }

        private static LovePlusLoverDateArchive Archive(params ushort[] words)
        {
            var archive = LovePlusLoverDateArchive.CreateNew(); archive.BeginRecord();
            foreach (var word in words) archive.AppendWord(word);
            return archive;
        }

        private static ScenarioOperation Call(int id, params uint[] arguments) => LoverDateScriptSmokeTest.Call(id, arguments);
        private static ScenarioRuntimeStatus Run(ScenarioRuntime runtime, params ScenarioOperation[] operations) =>
            runtime.Start(Object(0x1403840000100000UL, operations));
        private static ScenarioObjectIr Object(ulong token, ScenarioOperation[] operations)
        {
            for (var index = 0; index < operations.Length; index++) operations[index].source_offsets = new[] { index * 2, index * 2 + 1 };
            var value = operations.Length == 0 ? new ScenarioExpression { kind = "constant", value = 0 } :
                new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = operations.Last().source_offsets[0] };
            return new ScenarioObjectIr
            {
                route = new ScenarioDispatchRoute { dispatch_route_low = unchecked((uint)(token & 0xffff0000)),
                    dispatch_route_high = unchecked((uint)(token >> 32)) },
                entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
                blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                    state_out = new ScenarioBlockState { accumulator = value, condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                    terminator = new ScenarioTerminator { op = "return", value = value } } }
            };
        }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
