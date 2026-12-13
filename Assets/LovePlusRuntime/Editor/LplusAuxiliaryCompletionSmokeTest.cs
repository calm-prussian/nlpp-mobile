using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Runtime-only checks; actual Unity views have their own Demo suite.</summary>
    public static class LplusAuxiliaryCompletionSmokeTest
    {
        private const string CodeHash = "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c";
        private const string ProofHash = "7918b395193ed6aad6fe94452d4e57e581c3e231056deaa7e9d90b7f8a755ca4";
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            Need(Hash(File.ReadAllBytes("extracted/partition0/exefs/code.bin")) == CodeHash, "Original code changed.");
            var bytes = File.ReadAllBytes("tools/data/lplus_auxiliary_native.json");
            Need(Hash(bytes) == ProofHash, "Frozen original auxiliary fixture changed.");
            var proof = JObject.Parse(System.Text.Encoding.UTF8.GetString(bytes));
            Need((string)proof["code_sha256"] == CodeHash && proof["rows"].Count() == 168, "Wrong original auxiliary matrix.");
            foreach (JObject row in proof["rows"]) Original(row);
            StatusSelectors(); PendingAndFaults(); Lifetime(); NativeCamera32(); AbsentKeywordMode();
            return "LOVEPLUS_LPLUS_AUXILIARY_PASS checks=" + checks +
                " original_opcode87=168 status/full-u32/arity/replay/table-owner/standalone-retirement/native1-real-pending/camera32; graphics=separate device=0";
        }

        private static void AbsentKeywordMode()
        {
            var state = new ScenarioGameState();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            foreach (var args in new[] { Array.Empty<uint>(), new[] { 4u }, new[] { 1u, uint.MaxValue } })
                Need(vm.Start(Program(Call(487, 10, args))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == args.Length,
                    "Absent global L+487 did not preserve original arity: " + vm.Error);
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Absent keyword query wrote portable state.");
        }

        private sealed class TableProbe : IDisposable
        {
            public readonly List<string> Events = new();
            public readonly LovePlusLplusTableTask Task;
            public uint Visible;
            public TableProbe(Func<uint, Task> loader = null)
            {
                Task = new LovePlusLplusTableTask(resource =>
                { Events.Add("load:" + resource); Visible = resource; return loader?.Invoke(resource) ?? System.Threading.Tasks.Task.CompletedTask; },
                    () => { Events.Add("clear"); Visible = 0; }, on => Events.Add(on ? "gate:1" : "gate:0"));
            }
            public void Dispose() => Task.Dispose();
        }
        private static void Original(JObject row)
        {
            var id = (int)row["native"]; var args = row["args"].Values<uint>().ToArray();
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var state = new ScenarioGameState();
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true,
                LoverScriptProcess = (bool)row["process"] ? new LovePlusLoverScriptProcessState((byte)row["replay"]) : null };
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            using var script = new LovePlusLplusScriptState(() => new DateTime(2026, 11, 16), () => null);
            script.Status.SetTextItem(50);
            if ((bool)row["owner"]) script.Configure(commands, vm, _ => { });
            using var lplus = new TableProbe(); lplus.Task.Replace(3); lplus.Events.Clear();
            using var standaloneProbe = new TableProbe();
            using var standalone = new LovePlusLplusStandaloneTable(() => standaloneProbe.Task);
            if ((bool)row["standalone"]) { standalone.GetOrCreate().Replace(3); standaloneProbe.Events.Clear(); }
            LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs
            { LplusPresent = (bool)row["owner"], Lplus = lplus.Task, Standalone = standalone });
            Need(vm.Start(Program(Call(id, 10, args))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == (uint)row["result"],
                "Original auxiliary result differs: " + row + " " + vm.Error);
            Need(vm.PendingTicket == null && vm.RegisteredAsyncCommands.Count == (int)row["registered"] &&
                (vm.RegisteredAsyncCommands.Count == 0 || vm.RegisteredAsyncCommands[0] == 485), "Original async registration differs: " + row);
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()) && vm.ProcessKvs.Count == 0,
                "Auxiliary command polluted save/KVS: " + row);
            if (id == 484)
            {
                var pointer = (uint)row["label"];
                var expected = pointer == 0x13572468 ? 50 : checked((int)((pointer - 0xd12000) / 4));
                Need(script.Status.TextItem == expected && lplus.Events.Count == 0 && standaloneProbe.Events.Count == 0,
                    "Actual InfoPlate sink differs from original: " + row);
                return;
            }
            var target = (bool)row["owner"] ? lplus : standaloneProbe;
            var other = (bool)row["owner"] ? standaloneProbe : lplus;
            Need(other.Events.Count == 0 && other.Visible == ((bool)row["owner"] && !(bool)row["standalone"] ? 0u : 0x09da0014u),
                "Command mutated the other table owner.");
            if (id == 485)
            {
                var originalLoad = row["events"].FirstOrDefault(e => (string)e[0] == "0x6d641c");
                var expected = originalLoad == null ? 0u : (uint)originalLoad[2];
                Need(target.Task.Resource == expected && target.Visible == expected && !target.Task.IsBusy,
                    "Original selector/full-u32 table resource differs: " + row);
                Need(target.Events.SequenceEqual(expected == 0 ? new[] { "gate:0", "clear", "gate:1" } :
                    new[] { "gate:0", "clear", "load:" + expected, "gate:1" }), "Original table release/load/gate order differs: " + row);
                Need(standalone.Current != null == (!(bool)row["owner"] || (bool)row["standalone"]), "Standalone creation differs.");
            }
            else if ((bool)row["owner"])
                Need(target.Events.SequenceEqual(new[] { "gate:0", "clear" }) && target.Visible == 0 && target.Task.Resource == 0,
                    "Actual L+ native486 failed to release immediately.");
            else
            {
                var present = (bool)row["standalone"];
                Need(target.Events.Count == 0 && (standalone.Current != null) == present &&
                    (!present || standalone.Current.RetirementRequested && target.Visible == 0x09da0014),
                    "Standalone486 destructed before its scheduled retirement.");
                standalone.Tick();
                Need(standalone.Current == null && (!present || target.Visible == 0 && target.Events.SequenceEqual(new[] { "gate:0", "clear" })),
                    "Scheduled standalone table retirement did not destroy on the next owner tick.");
            }
        }

        private static void StatusSelectors()
        {
            var expected = new Dictionary<uint, int>();
            void Put(int item, params uint[] selectors) { foreach (var selector in selectors) expected.Add(selector, item); }
            Put(1, 2, 3); Put(2, 5); Put(3, 6, 11, 12); Put(4, 19, 20); Put(5, 32); Put(6, 35); Put(7, 36);
            Put(8, 38); Put(9, 39); Put(10, 46); Put(11, 47); Put(12, 48, 49, 50, 51); Put(13, 52, 53);
            Put(14, 54); Put(15, 55); Put(16, 56); Put(17, 57, 60); Put(18, 58, 59); Put(19, 61); Put(20, 62);
            Put(21, 66); Put(22, 67, 68); Put(23, 69); Put(24, 71);
            foreach (var replay in new byte[] { 0, 1, 2 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true,
                    LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                using var script = new LovePlusLplusScriptState(() => DateTime.MinValue, () => null);
                script.Configure(commands, vm, _ => { });
                foreach (var selector in Enumerable.Range(0, 76).Select(x => (uint)x).Concat(new[] { 0x10002u, uint.MaxValue }))
                {
                    script.Status.SetTextItem(50);
                    Need(vm.Start(Program(Call(484, 10, 999, selector))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 2 &&
                        script.Status.TextItem == (expected.TryGetValue(selector, out var item) ? item : 50), "484 last/full word or selector mapping differs.");
                }
                script.Status.SetTextItem(50);
                Need(vm.Start(Program(Call(484, 10))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 0 && script.Status.TextItem == 50,
                    "Zero-arity484 changed existing text.");
            }
            var status = new LovePlusLplusStatusState();
            Need(!status.IsKnown, "Status invented an initial label.");
            status.RestoreActivity(48, 0); Need(status.TextItem == 48, "Base activity label was limited to command selectors.");
            status.SetScriptSelector(71); status.RestoreActivity(48, 2);
            Need(status.IsKnown && status.TextItem == null, "Mode2 boundary did not restore original empty status.");
            status.RestoreActivity(49, 1); Need(status.TextItem == 49, "Next activity boundary did not restore text.");
        }

        private static void PendingAndFaults()
        {
            foreach (var owner in new[] { false, true })
            {
                var done = new TaskCompletionSource<bool>(); using var probe = new TableProbe(_ => done.Task);
                using var standalone = new LovePlusLplusStandaloneTable(() => probe.Task);
                var barrier = new ScenarioAllPresentationBarrier(); ScenarioRuntime vm = null;
                var commands = LovePlusNativeCommands.CreateDefault(null, createAllWaitTicket: () =>
                    barrier.CreateScopedWaitTicket(vm, () => LovePlusLplusTableCommands.IsBusy(vm)));
                vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true };
                LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs
                { LplusPresent = owner, Lplus = probe.Task, Standalone = standalone });
                Need(vm.Start(Program(Call(485, 10, 3), Call(1, 20))) == ScenarioRuntimeStatus.Suspended,
                    "485 followed by actual native1 skipped pending model load: " + vm.Error);
                var ticket = vm.PendingTicket;
                Need(ticket != null && barrier.OwnsScopedWait(vm, ticket) && !barrier.IsComplete(ticket) &&
                    probe.Task.IsBusy && vm.RegisteredAsyncCommands.Count == 1, "Table wait is not driven by the real load task.");
                done.SetResult(true);
                Need(barrier.IsComplete(ticket) && vm.Resume(ticket) == ScenarioRuntimeStatus.Completed && vm.RegisteredAsyncCommands.Count == 0,
                    "Actual finished load failed to release native1.");
                probe.Task.Replace(0x10003); Need(!probe.Task.IsBusy && probe.Task.Resource == 0, "Invalid full-word selector manufactured pending work.");
            }
            var fault = new TaskCompletionSource<bool>(); using var failed = new TableProbe(_ => fault.Task);
            failed.Task.Replace(3); fault.SetException(new InvalidOperationException("Actual model failure"));
            Reject(() => { _ = failed.Task.IsBusy; }, "Faulted model was silently considered a successful load.");
        }

        private static void Lifetime()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands) { RejectGenericPortableCommands = true,
                LoverScriptProcess = new LovePlusLoverScriptProcessState() };
            using var table = new TableProbe(); using var standalone = new LovePlusLplusStandaloneTable(() => table.Task);
            var valid = true;
            LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs
            { Standalone = standalone, Validate = () => { if (!valid) throw new InvalidOperationException("Retired table owner"); } });
            valid = false;
            Need(vm.Start(Program(Call(485, 10, 3))) == ScenarioRuntimeStatus.Faulted && table.Events.Count == 0,
                "Retired table binding admitted an effect.");
            valid = true; vm.LoverScriptProcess = new LovePlusLoverScriptProcessState();
            Need(vm.Start(Program(Call(486, 10))) == ScenarioRuntimeStatus.Faulted && table.Events.Count == 0,
                "Replaced Process borrowed the old table binding.");
            using (var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(),
                LovePlusLoverDateEntryContext.FromArchive(0, 201, new DateTime(2026, 11, 16, 12, 0, 0), 12, 0)))
            {
                vm.LoverDateStageContext = stage;
                LovePlusLplusTableCommands.Bind(vm, new LovePlusLplusTableCommands.Inputs { Standalone = standalone });
                stage.Dispose();
                Need(vm.Start(Program(Call(485, 10, 3))) == ScenarioRuntimeStatus.Faulted && table.Events.Count == 0,
                    "Disposed Date stage borrowed its old table binding.");
                vm.LoverDateStageContext = null;
            }
            using var script = new LovePlusLplusScriptState(() => DateTime.MinValue, () => null);
            script.Status.SetTextItem(50); script.Configure(commands, vm, _ => { if (!valid) throw new InvalidOperationException("Retired L+"); });
            var other = new ScenarioRuntime(new ScenarioGameState(), commands);
            Need(other.Start(Program(Call(484, 10, 2))) == ScenarioRuntimeStatus.Faulted && script.Status.TextItem == 50,
                "Another VM mutated the bound InfoPlate.");
            valid = false;
            Need(vm.Start(Program(Call(484, 10, 2))) == ScenarioRuntimeStatus.Faulted && script.Status.TextItem == 50,
                "Retired L+ changed status.");
            valid = true; script.Dispose();
            Need(vm.Start(Program(Call(484, 10, 2))) == ScenarioRuntimeStatus.Faulted && script.Status.TextItem == 50,
                "Disposed L+ changed status.");
        }

        private sealed class Camera : IScenarioCameraSink, IScenarioCameraDirectPadState
        {
            public readonly List<bool> Direct = new();
            public void SetNativeDirectPadEnabled(bool value) => Direct.Add(value);
            public void SetCamera(uint selector) => throw new InvalidOperationException("Unexpected camera selector.");
            public void MoveCamera(uint selector, uint duration) => throw new InvalidOperationException("Unexpected camera move.");
            public void PanCamera(uint duration) => throw new InvalidOperationException("Unexpected camera pan.");
            public void ShakeCamera() => throw new InvalidOperationException("Unexpected camera shake.");
        }
        private static void NativeCamera32()
        {
            foreach (var replay in new byte[] { 0, 1, 2 })
            foreach (var present in new[] { false, true })
            foreach (var args in new[] { Array.Empty<uint>(), new uint[] { 0 }, new uint[] { 1 }, new uint[] { 0x10000 }, new uint[] { 1, 0 }, new uint[] { 0, uint.MaxValue } })
            {
                var camera = new Camera(); var keyword = new LovePlusLplusKeywordContext();
                var commands = LovePlusNativeCommands.CreateDefault(null, camera: camera);
                var state = new ScenarioGameState(); var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true, LoverScriptProcess = new LovePlusLoverScriptProcessState(replay) };
                LovePlusCameraPresentationCommands.Bind(vm, new LovePlusCameraPresentationCommands.Inputs
                { ProcessPresent = present, ProcessOwner = present ? vm.LoverScriptProcess : null });
                Need(vm.Start(Program(Call(32, 10, args))) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == args.Length,
                    "Native32 arity/replay differs: " + vm.Error);
                Need(camera.Direct.SequenceEqual(present && args.Length != 0 ? new[] { args.Last() != 0 } : Array.Empty<bool>()) &&
                    keyword.Channel == 0 && keyword.Allows(1) && !keyword.Allows(2) && vm.ProcessKvs.Count == 0 &&
                    JsonConvert.SerializeObject(state.CaptureSnapshot()) == before,
                    "Native32 did not write exclusively CameraManager+46; keyword Channel/save was changed.");
            }
        }
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { checks++; return; } throw new InvalidOperationException(message); }
        private static string Hash(byte[] bytes)
        { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(bytes).Select(x => x.ToString("x2"))); }
        private static void Need(bool value, string message)
        { checks++; if (!value) throw new InvalidOperationException(message); }
    }
}
