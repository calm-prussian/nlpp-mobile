using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Original opcode87 differential. Reflection supplies the raw
    /// observed task bytes and explicit UI phase boundaries; it never claims
    /// to produce state1/2 through a natural player interaction.</summary>
    public static class FreeTimeAcknowledgementCommandSmokeTest
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly (string Name, int Offset, string Status)[] Fields =
        {
            ("State", 0x73, "script_state"), ("EndType", 0x74, "end_type"),
            ("ReadyByte", 0x89, "ready"), ("AcknowledgementByte", 0x8a, "acknowledgement"),
            ("AcknowledgementPolledByte", 0x8b, "acknowledgement_polled"), ("EndingByte", 0x8c, "ending")
        };
        private static int checks, originalCases, lazyCases, restartCases, handshakeCases;

        public static void RunFromCommandLine()
        {
            checks = originalCases = lazyCases = restartCases = handshakeCases = 0;
            var proofBytes = File.ReadAllBytes("tools/data/free_time_acknowledgement_native.json");
            using var sha = SHA256.Create();
            Need(string.Concat(sha.ComputeHash(proofBytes).Select(value => value.ToString("x2"))) ==
                "4c78cc7228ceee48e212d441472c9d119b7333750a3d62beede6baa86dfbc4ef", "The frozen native fixture changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(proofBytes));
            Need((string)proof["schema"] == "loveplus-free-time-acknowledgement-native-v1" &&
                (string)proof["code_sha256"] == "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c",
                "Original free-time acknowledgement evidence changed.");
            VerifyMatrix(proof);
            VerifyLazyOwners(proof);
            VerifyRestartAndArity(proof);
            VerifyHandshake(proof);
            VerifyRawGate();
            VerifyBindingAndRetirement();
            Need(originalCases == 320 && lazyCases == 8 && restartCases == 8 && handshakeCases == 10,
                "The original free-time differential scope changed.");
            Debug.Log("LOVEPLUS_FREE_TIME_ACKNOWLEDGEMENT_COMMAND_PASS checks=" + checks +
                " original=" + originalCases + " lazy_success=" + lazyCases + " restart=" + restartCases + " handshake=" + handshakeCases +
                " raw-mode-48/state-73/result-74/89-8c/u32-arity/no-Process/replay-independent/reuse/525-531-ABI/raw-equality/late-ACK/phase6-repeat/foreign-retired/no-KVS-RNG-UI;" +
                " state1_2=controlled_fixture native_allocation_failure_only=8 natural_state_producer=0 pixels=0 device=0");
        }

        private static void VerifyMatrix(JObject proof)
        {
            foreach (var row in proof["cases"])
            {
                var before = Hex((string)row["before"]); var after = Hex((string)row["after"]);
                Need(before.Length == 0xa0 && after.Length == 0xa0, "Original task fixture lost its0xa0 byte identity.");
                var game = Poison(); var baseline = Fingerprint(game);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                var task = NewTask((byte)row["mode"]);
                SetRaw(task, before);
                if ((bool)row["process_present"]) Invoke(process, "InstallFreeTimeTask", task);
                var runtime = new ScenarioRuntime(game, registry)
                { LoverScriptProcess = (bool)row["process_present"] ? process : null, RejectGenericPortableCommands = true };
                Need(Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Default native acknowledgement differs from the original full opcode87: " + row["native"]);
                CompareRaw(task, after);
                Need((bool)row["process_present"] ? ReferenceEquals(process.CurrentFreeTimeTask, task) : process.CurrentFreeTimeTask == null,
                    "Acknowledgement replaced an existing owner or created one without a Process.");
                Need(!task.IsRetired && Fingerprint(game) == baseline && runtime.PendingTicket == null && runtime.RegisteredAsyncCommands.Count == 0,
                    "Acknowledgement changed lifetime, KVS/shared RNG or requested UI/wait.");
                originalCases++;
            }
        }

        private static void VerifyLazyOwners(JObject proof)
        {
            foreach (var row in proof["lazy_creation"])
            {
                //Managed new has no injectable original heap-null result. The
                //eight original allocation failures remain native-only proof.
                if (!(bool)row["allocation_success"]) continue;
                var game = Poison(); var baseline = Fingerprint(game);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                var runtime = new ScenarioRuntime(game, commands) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Need(process.CurrentFreeTimeTask == null &&
                    Execute(runtime, Call((int)row["native"], row["arguments"].Values<uint>().ToArray())) == (uint)row["result"],
                    "Default ACK did not lazily acquire the actual private Process task.");
                var task = process.CurrentFreeTimeTask;
                Need(task != null && task.Request == null && task.Mode == 0, "Lazy ACK created a visible startup request.");
                CompareStatus(task, row["status"]);
                Need(Execute(runtime, Call((int)row["native"], uint.MaxValue)) == 1 && ReferenceEquals(process.CurrentFreeTimeTask, task),
                    "The next raw command failed to reuse its idle Process owner.");
                Need(Fingerprint(game) == baseline && runtime.PendingTicket == null && runtime.RegisteredAsyncCommands.Count == 0,
                    "Idle acknowledgement produced a persistent write, UI or wait.");
                lazyCases++;
            }
        }

        private static void VerifyRestartAndArity(JObject proof)
        {
            foreach (var row in proof["restart"])
            {
                var game = Poison(); var baseline = Fingerprint(game);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                var runtime = new ScenarioRuntime(game, registry) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                Execute(runtime, Call((int)row["acknowledgement_native"]));
                var old = process.CurrentFreeTimeTask;
                Set(old, "AcknowledgementPolledByte", 11); Set(old, "EndingByte", 13);
                var shown = 0;
                using (var session = new LovePlusLoverFreeTimeSession((_, __) => shown++, _ => { }))
                {
                    session.BindProcess(process); session.Configure(registry, new LovePlusLoverDateScriptState(), 0);
                    Need(Execute(runtime, Call(525, row["arguments"].Values<uint>().ToArray())) == (uint)row["result"], "525 lost original startup arity.");
                    var fresh = process.CurrentFreeTimeTask;
                    Need(old.IsRetired && old.EndingByte == 13 && fresh != null && !ReferenceEquals(old, fresh) && shown == 1 && fresh.Mode == 4,
                        "525 did not release the old128 owner and install a distinct visible task.");
                    CompareStatus(fresh, row["new_status"]);
                    Set(fresh, "EndingByte", 13);
                    Need(Execute(runtime, Call(531)) == 0 && fresh.IsRetired && fresh.EndingByte == 0 && process.CurrentFreeTimeTask == null,
                        "531 did not retire and clear the actual Process task.");
                    foreach (var arguments in new[] { Array.Empty<uint>(), new uint[] { 99 }, new uint[] { 99, 4, 0 }, new uint[] { 1, 2, 3, 260, 0 } })
                    {
                        Need(Execute(runtime, Call(525, arguments)) == arguments.Length, "525 changed arity or final-pair decoding.");
                        if (arguments.Length < 2) Need(process.CurrentFreeTimeTask == null, "Short525 arguments allocated a task.");
                        else Need(process.CurrentFreeTimeTask?.Mode == 4, "525 changed low-byte mode or final two parameter selection.");
                        Need(Execute(runtime, Call(531, 17, uint.MaxValue, 0x80000000)) == 3 && process.CurrentFreeTimeTask == null,
                            "531 changed arbitrary argument arity or retained its owner.");
                    }
                }
                Need(Fingerprint(game) == baseline, "Task restart/retirement wrote KVS or shared RNG.");
                restartCases++;
            }
        }

        private static void VerifyHandshake(JObject proof)
        {
            foreach (var row in proof["handshake"])
            {
                var game = Poison(); var baseline = Fingerprint(game);
                var registry = LovePlusNativeCommands.CreateDefault(null);
                var process = new LovePlusLoverScriptProcessState((byte)row["replay"]);
                var task = NewTask((byte)row["mode"]);
                Invoke(process, "InstallFreeTimeTask", task);
                var runtime = new ScenarioRuntime(game, registry) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
                foreach (var step in row["steps"])
                {
                    var operation = (string)step["operation"];
                    if (operation == "controlled_input") SetStatus(task, step["status"]);
                    else if (operation == "acknowledge" || operation == "acknowledge_after_ready")
                        Need(Execute(runtime, Call((int)row["native"])) == (uint)step["result"], "Original handshake ACK arity differs.");
                    else if (operation.StartsWith("poll_", StringComparison.Ordinal))
                        Need((bool)Invoke(task, "PollBusy") == ((uint)step["result"] == 0), "The pending/complete poll inverted the original89 sample.");
                    else if (operation == "update_before_poll")
                        Need(!Gate(task), "Closing passed before acknowledgement observation.");
                    else if (operation == "enter_closing")
                        Need(Gate(task), "Observed acknowledgement failed the original8c and raw8a==8b gate.");
                    else if (operation == "closing_step1_ui_terminal_boundary") Invoke(task, "BeginClose");
                    else if (operation == "closing_step6_sets_ready" || operation == "repeat_closing_step6_sets_ready") Invoke(task, "CompleteClose");
                    else Need(operation == "closing_step2", "Unexpected original UI phase seam: " + operation);
                    //Phase/step are original UI scheduler fields, not fields
                    //fabricated in this portable task. Compare only modeled
                    //bytes73/74/89..8c at their exact original boundaries.
                    CompareStatus(task, step["status"]);
                }
                Need(Fingerprint(game) == baseline && runtime.PendingTicket == null, "Controlled acknowledgement handshake wrote saved state or opened UI.");
                handshakeCases++;
            }
        }

        private static void VerifyRawGate()
        {
            foreach (var pair in new[] { (a: (byte)9, b: (byte)11), (a: (byte)9, b: (byte)1),
                (a: (byte)0, b: (byte)1), (a: (byte)9, b: (byte)9), (a: (byte)255, b: (byte)255), (a: (byte)0, b: (byte)0) })
            {
                var task = NewTask(4);
                Set(task, "State", 2); Set(task, "EndType", 7); Set(task, "ReadyByte", 7);
                Set(task, "AcknowledgementByte", pair.a); Set(task, "AcknowledgementPolledByte", pair.b); Set(task, "EndingByte", 13);
                Need(Gate(task) == (pair.a == pair.b), "Close compared boolean aliases instead of raw byte equality.");
                Need(!(bool)Invoke(task, "PollBusy") && task.AcknowledgementPolledByte == pair.b,
                    "A nonzero ready byte received acknowledgement during an already-complete poll.");
                Set(task, "ReadyByte", 0);
                Need((bool)Invoke(task, "PollBusy") && task.AcknowledgementPolledByte == (pair.a == 0 ? pair.b : (byte)1) &&
                    task.State == 2 && task.EndType == 7, "Busy poll lost raw acknowledgement semantics or fabricated state/result.");
            }
            var completed = NewTask(4);
            Invoke(completed, "RequestEnd", (byte)4); Invoke(completed, "BeginClose"); Invoke(completed, "CompleteClose");
            Invoke(completed, "Acknowledge");
            Need((bool)Invoke(completed, "PollBusy") && !completed.CompletionReady,
                "A late acknowledgement failed to restore the original one-poll busy state.");
            Invoke(completed, "CompleteClose");
            Need(!(bool)Invoke(completed, "PollBusy") && completed.ReadyByte == 1, "Phase6 repeated completion failed to republish89=1.");
        }

        private static void VerifyBindingAndRetirement()
        {
            var game = Poison(); var baseline = Fingerprint(game);
            var registry = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState();
            var runtime = new ScenarioRuntime(game, registry) { LoverScriptProcess = process, RejectGenericPortableCommands = true };
            var session = new LovePlusLoverFreeTimeSession((_, __) => { }, _ => { });
            session.BindProcess(process); session.Configure(registry, new LovePlusLoverDateScriptState(), 0);
            Execute(runtime, Call(525, 4, 0));
            var task = process.CurrentFreeTimeTask; var generation = session.Generation;
            var foreign = new ScenarioRuntime(game, registry) { LoverScriptProcess = process };
            foreach (var native in new[] { 528, 529 }) NeedRejected(() => Execute(foreign, Call(native)), "A foreign VM used the bound rendered task.");
            Need(ReferenceEquals(process.CurrentFreeTimeTask, task) && task.AcknowledgementByte == 0,
                "Rejected foreign callbacks changed the task.");
            session.Dispose();
            Need(task.IsRetired && process.CurrentFreeTimeTask == null && !session.CompleteClose(generation) &&
                !session.SubmitBackgroundFeedback(generation, false), "Dispose retained the task or accepted a stale UI callback.");
            foreach (var native in new[] { 528, 529 }) NeedRejected(() => Execute(runtime, Call(native)), "Disposed session accepted its old command binding.");
            NeedRejected(() => Invoke(task, "Acknowledge"), "A retired task accepted a direct late acknowledgement.");

            var dateRegistry = LovePlusNativeCommands.CreateDefault(null);
            var dateRuntime = new ScenarioRuntime(game, dateRegistry) { RejectGenericPortableCommands = true };
            var date = new LovePlusLoverDateScriptState();
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 13, 12, 0, 0), 12, 0);
            using (var stage = new LovePlusLoverDateStageContext(date, entry))
            {
                var stageProcess = new LovePlusLoverScriptProcessState(1);
                stage.Bind(dateRuntime); stage.BindProcess(dateRegistry, stageProcess);
                Need(Execute(dateRuntime, Call(528, 1, 2)) == 2 && stageProcess.CurrentFreeTimeTask != null &&
                    stageProcess.CurrentFreeTimeTask.Request == null, "Default ACK ignored the actual typed Date Process or imposed a replay gate.");
                dateRuntime.LoverScriptProcess = new LovePlusLoverScriptProcessState();
                NeedRejected(() => Execute(dateRuntime, Call(529)), "Date ACK borrowed a mismatched global Process.");
                dateRuntime.LoverScriptProcess = null; stage.Dispose();
                NeedRejected(() => Execute(dateRuntime, Call(529)), "Retired Date stage retained a default ACK owner.");
            }
            Need(Fingerprint(game) == baseline, "Owner guards changed KVS/shared RNG.");
        }

        private static LovePlusLoverFreeTimeTaskState NewTask(byte mode)
        {
            var date = new LovePlusLoverDateScriptState(); date.SetActionPlan(0);
            var request = mode == 3 ? LovePlusLoverFreeTimeRequest.ForSpecialDate(uint.MaxValue, date, 0, false) :
                mode == 4 ? LovePlusLoverFreeTimeRequest.ForDate(uint.MaxValue, date, 0) :
                mode == 7 ? LovePlusLoverFreeTimeRequest.ForPlayerRoom(uint.MaxValue, date, null) :
                mode == 8 ? LovePlusLoverFreeTimeRequest.ForGirlRoom(uint.MaxValue, date) :
                mode == 11 ? LovePlusLoverFreeTimeRequest.ForCallingDate(uint.MaxValue, 0) :
                throw new InvalidOperationException("Unsupported original fixture mode.");
            return (LovePlusLoverFreeTimeTaskState)Activator.CreateInstance(typeof(LovePlusLoverFreeTimeTaskState), Instance,
                null, new object[] { request }, null);
        }
        private static void SetRaw(LovePlusLoverFreeTimeTaskState task, byte[] bytes)
        { foreach (var field in Fields) Set(task, field.Name, bytes[field.Offset]); }
        private static void CompareRaw(LovePlusLoverFreeTimeTaskState task, byte[] bytes)
        {
            Need(task.Mode == bytes[0x48], "ACK changed the observed mode byte48.");
            foreach (var field in Fields) Need(Read(task, field.Name) == bytes[field.Offset], "ACK differs at original byte" + field.Offset.ToString("x") + "/" + field.Name);
        }
        private static void SetStatus(LovePlusLoverFreeTimeTaskState task, JToken status)
        { foreach (var field in Fields) Set(task, field.Name, (byte)status[field.Status]); }
        private static void CompareStatus(LovePlusLoverFreeTimeTaskState task, JToken status)
        { foreach (var field in Fields) Need(Read(task, field.Name) == (byte)status[field.Status], "Original task boundary differs: " + field.Name); }
        private static byte Read(LovePlusLoverFreeTimeTaskState task, string property) => (byte)task.GetType().GetProperty(property, Instance).GetValue(task);
        private static void Set(LovePlusLoverFreeTimeTaskState task, string property, byte value) => task.GetType().GetProperty(property, Instance).SetValue(task, value);
        private static bool Gate(LovePlusLoverFreeTimeTaskState task) => (bool)task.GetType().GetProperty("CanBeginClose", Instance).GetValue(task);
        private static object Invoke(object target, string name, params object[] arguments)
        {
            try { return target.GetType().GetMethod(name, Instance).Invoke(target, arguments); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static byte[] Hex(string value) => Enumerable.Range(0, value.Length / 2).Select(index => Convert.ToByte(value.Substring(index * 2, 2), 16)).ToArray();
        private static ScenarioGameState Poison()
        {
            var game = new ScenarioGameState();
            foreach (uint native in new uint[] { 525, 528, 529, 531 })
                foreach (uint selector in new uint[] { 0, 1, 65535 }) game.WriteNativeValue(LovePlusNativeStateKeys.NativeCommandValue(native, selector), 0xdeadbeef);
            return game;
        }
        private static string Fingerprint(ScenarioGameState game) => JsonConvert.SerializeObject(game.CaptureSnapshot());
        private static void NeedRejected(Action call, string message)
        {
            try { call(); }
            catch (InvalidOperationException) { checks++; return; }
            throw new InvalidOperationException(message);
        }
        private static void Need(bool condition, string message) { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
