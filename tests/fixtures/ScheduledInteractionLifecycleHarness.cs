using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

// Uses the complete current production assembly. Only resource loading and
// presentation are fixtures; native command dispatch and scene lifetime are real.
public static class ScheduledInteractionLifecycleHarness
{
    private static readonly DateTime Clock = new DateTime(2012, 4, 9, 18, 30, 0);

    public static void Main(string[] args)
    {
        LovePlusTitleNativeDocument.PrepareResourceData(File.ReadAllText(Path.Combine(args[0], "TitleNative.json")));
        var field = typeof(LovePlusLoverCalendar).GetField("supplement", BindingFlags.Static | BindingFlags.NonPublic);
        field.SetValue(null, JsonConvert.DeserializeObject(File.ReadAllText(Path.Combine(args[0], "LoverCalendarNative.json")), field.FieldType));
        for (var girl = 0; girl < 3; girl++)
            foreach (var kind in new uint[] { 0, 3, 20, 23 }) VerifyTeardown(girl, kind);
        VerifyRebinding();
        VerifyResourceCancellation();
        VerifyReplacementOwnership();
        VerifySharedDateCommands(args.Length > 1 ? args[1] : Directory.GetCurrentDirectory());
        Console.WriteLine("LOVEPLUS_SCHEDULED_LIFECYCLE_OK: 3 girls x 4 event kinds, rebind, resource cancellation, ownership");
    }

    private static LovePlusLoverScheduledSkinshipSession Create(int girl, ScenarioGameState state,
        out LovePlusProgressionState progression)
    {
        progression = new LovePlusProgressionState();
        progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
            new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
        return new LovePlusLoverScheduledSkinshipSession(state, progression, progression.PlayerActive, Clock,
            new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14), Clock.Date, girl),
            () => 56, () => 0, _ => true);
    }

    private static void VerifyTeardown(int girl, uint kind)
    {
        var state = new ScenarioGameState();
        using (var owner = Create(girl, state, out var progression))
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { ScriptClockHour = 7, ScriptWeather = 3, RejectGenericPortableCommands = true };
            string id = null;
            owner.Host.ConfigureRenewalPresentation(request => id = request.Id);
            owner.Bind(commands, vm);
            Need(vm.ScriptClockHour == 18 && owner.Control.ReadKissBootMode() == 1 && vm.LoverDateStageContext == null,
                "Scheduled owner changed its original non-Date context.");
            Need(Call(vm, 279, kind) == ScenarioRuntimeStatus.Completed &&
                Call(vm, 280) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == kind, "Event kind changed.");
            Need(Call(vm, 266, 257, (uint)girl) == ScenarioRuntimeStatus.Completed &&
                owner.Control.OrdinaryReaction.ApproachType == 1, "Approach byte conversion changed.");
            Need(Call(vm, 269) == ScenarioRuntimeStatus.Completed && LovePlusKissDontCount.ReadKnownAdditional(state) == 1,
                "Live command did not update its checkpoint.");
            Need(Call(vm, 1134) == ScenarioRuntimeStatus.Completed && id != null, "Touch request did not reach presenter.");
            owner.Host.EnterProgress(id);
            Need(Call(vm, 1135) == ScenarioRuntimeStatus.Suspended, "Result query must wait.");
            var pending = vm.PendingTicket;
            var resultEvents = 0;
            owner.Host.ResultReady += (_, result) => resultEvents++;
            owner.Dispose();
            Need(vm.LoverScriptProcess == null && vm.LoverSkinshipHost == null &&
                vm.ScriptClockHour == 7 && vm.ScriptWeather == 3, "Teardown retained a scene binding or its clock.");
            Need(owner.Host.ResultTicket == null && !owner.Host.ProgressRequested && resultEvents == 0 &&
                ReferenceEquals(vm.PendingTicket, pending), "Teardown fabricated a completed input result.");
            Throws<InvalidOperationException>(() => owner.Host.EnterProgress(id));
            Throws<InvalidOperationException>(() => owner.Host.RecordAcceptedInput(id));
            Throws<InvalidOperationException>(() => owner.Host.CompleteProgress(id, 2));
            Throws<ObjectDisposedException>(() => owner.Host.RequestProgress());
            Throws<ObjectDisposedException>(() => owner.Host.SetShortKiss(true, (byte)kind, girl, 56));
            // Voice sub-VMs may still hold the old host until Unity destroys them.
            var staleVoice = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null))
                { LoverSkinshipHost = owner.Host };
            Need(Call(staleVoice, 1134) == ScenarioRuntimeStatus.Faulted && staleVoice.Error is ObjectDisposedException,
                "A retained voice VM reopened the disposed interaction.");
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            var staleRegistryVm = new ScenarioRuntime(state, commands);
            foreach (var native in new uint[] { 263, 269, 279, 266, 1090, 228, 875, 963 })
                Need(Call(staleRegistryVm, native, 1, (uint)girl) == ScenarioRuntimeStatus.Faulted && staleRegistryVm.Error is ObjectDisposedException,
                    "Disposed native callback remained executable: " + native);
            Need(before == JsonConvert.SerializeObject(state.CaptureSnapshot()) &&
                LovePlusLoverActivityStatistics.ReadKnownAdditionalSkinshipStarts(state) == 1,
                "Late callback mutated persisted state or teardown rolled back an entered interaction.");
            Throws<ObjectDisposedException>(() => owner.Bind(commands, vm));
            owner.Dispose();
        }
    }

    private static void VerifyRebinding()
    {
        var state = new ScenarioGameState();
        using (var owner = Create(0, state, out _))
        {
            var firstCommands = LovePlusNativeCommands.CreateDefault(null);
            var first = new ScenarioRuntime(state, firstCommands) { ScriptClockHour = 4, ScriptWeather = 2 };
            var nextCommands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(state, nextCommands) { ScriptClockHour = 8, ScriptWeather = 1 };
            owner.Bind(firstCommands, first);
            owner.Bind(nextCommands, next);
            Need(first.LoverSkinshipHost == null && first.LoverScriptProcess == null &&
                first.ScriptClockHour == 4 && first.ScriptWeather == 2, "Rebinding did not detach the previous VM.");
            Need(Call(first, 269) == ScenarioRuntimeStatus.Faulted &&
                Call(next, 269) == ScenarioRuntimeStatus.Completed && LovePlusKissDontCount.ReadKnownAdditional(state) == 1,
                "Old VM callback survived rebinding.");
            var foreign = new ScenarioRuntime(new ScenarioGameState(), nextCommands);
            Throws<InvalidOperationException>(() => owner.Bind(nextCommands, foreign));
            Need(ReferenceEquals(next.LoverSkinshipHost, owner.Host) && Call(foreign, 269) == ScenarioRuntimeStatus.Faulted &&
                !foreign.GameState.SnapshotNativeValues().Any(), "Failed bind or shared registry crossed transaction boundaries.");
            var requests = 0;
            owner.Host.ConfigureRenewalPresentation(request => requests++);
            var id = owner.Host.RequestProgress();
            Throws<InvalidOperationException>(() => owner.Bind(firstCommands, first));
            Need(owner.Host.ProgressRequested && ReferenceEquals(next.LoverSkinshipHost, owner.Host), "Rejected active rebind canceled the live input.");
            owner.Host.Close(id);
            owner.Bind(nextCommands, next);
            id = owner.Host.RequestProgress();
            Need(requests == 2, "Repeated binding lost or duplicated its presenter.");
            owner.Host.Close(id);
            owner.Dispose();
            Need(Call(next, 269) == ScenarioRuntimeStatus.Faulted && next.Error is ObjectDisposedException,
                "Disposed owner still accepts a new execution on its original VM.");
        }
    }

    private static void VerifyResourceCancellation()
    {
        var state = new ScenarioGameState();
        using (var owner = Create(1, state, out _))
        {
            var assets = new Assets();
            owner.Control.BindResources(assets, () => 56);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands);
            owner.Bind(commands, vm);
            Need(Call(vm, 875) == ScenarioRuntimeStatus.Suspended && assets.Complete != null, "Original resource acquire did not wait.");
            var ticket = owner.Process.PendingResourceTicket;
            var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
            Throws<InvalidOperationException>(() => owner.Bind(commands, vm));
            Need(ReferenceEquals(ticket, owner.Process.PendingResourceTicket), "Rejected bind abandoned its resource ticket.");
            owner.Dispose();
            assets.Complete(Array.Empty<byte>()); // Stale completion must be rejected before parsing.
            Need(owner.Process.PendingResourceTicket == null && !owner.Process.TryCompleteResourceWait(ticket) &&
                assets.ReleasedGroups == 3 && assets.ReleasedSsb == 1,
                "Canceled resources retained their wait or released more than once.");
            owner.Dispose();
            Need(assets.ReleasedGroups == 3 && assets.ReleasedSsb == 1 &&
                before == JsonConvert.SerializeObject(state.CaptureSnapshot()), "Repeated cleanup changed resources or player state.");
        }
    }

    private static void VerifyReplacementOwnership()
    {
        var state = new ScenarioGameState();
        using (var first = Create(0, state, out _))
        using (var next = Create(0, state, out _))
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands);
            first.Bind(commands, vm);
            Throws<InvalidOperationException>(() => next.Bind(commands, vm));
            Need(ReferenceEquals(vm.LoverSkinshipHost, first.Host), "Rejected replacement stole a live runtime.");
            // A separate scene publishes its fields before the prior cleanup arrives.
            vm.LoverSkinshipHost = next.Host; vm.LoverScriptProcess = next.Process;
            vm.ScriptClockHour = 23; vm.ScriptWeather = 9;
            Need(Call(vm, 269) == ScenarioRuntimeStatus.Faulted, "Replaced scene's old callbacks still run.");
            first.Dispose();
            Need(ReferenceEquals(vm.LoverSkinshipHost, next.Host) && ReferenceEquals(vm.LoverScriptProcess, next.Process) &&
                vm.ScriptClockHour == 23 && vm.ScriptWeather == 9, "Old cleanup erased the replacement scene.");
            next.Bind(commands, vm);
            Need(Call(vm, 269) == ScenarioRuntimeStatus.Completed && LovePlusKissDontCount.ReadKnownAdditional(state) == 1,
                "Replacement scene cannot use its own registered commands.");
        }
    }

    private static void VerifySharedDateCommands(string root)
    {
        var proof = JObject.Parse(File.ReadAllText(Path.Combine(root, "tools/data/skinship_mode_point_command_native.json")));
        foreach (var row in proof["rows"].Concat(proof["vm_rows"]))
        {
            var vmRow = row["presence"] == null;
            var present = vmRow ? (bool)row["present"] : (int)row["presence"] == 3;
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            var date = new LovePlusLoverDateScriptState();
            date.SetSelectedSkills(new[] { 28, 28, 28 });
            using (var control = new LovePlusLoverSkinshipControlOwner(progression.LoverMode, date, _ => { }))
            {
                var points = control.LegacyPoints;
                typeof(LovePlusLegacySkinshipPoints).GetProperty("First").SetValue(points, (short)50);
                typeof(LovePlusLegacySkinshipPoints).GetProperty("Second").SetValue(points, (short)70);
                typeof(LovePlusLegacySkinshipPoints).GetProperty("Signed").SetValue(points, vmRow ? (sbyte)-60 : (sbyte)row["signed"]);
                typeof(LovePlusLegacySkinshipPoints).GetProperty("Reserve").SetValue(points, (short)20);
                var commands = LovePlusNativeCommands.CreateDefault(null);
                if (vmRow || (int)row["presence"] != 0)
                    new LovePlusLoverScriptProcessState(interaction: present ? control : null).Configure(commands);
                var state = new ScenarioGameState();
                var runtime = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
                Need(Call(runtime, (uint)row["native"], row["arguments"].ToObject<uint[]>()) == ScenarioRuntimeStatus.Completed &&
                    runtime.ReturnValue == (uint)row["result"] && points.First == (short)row["points"][0] &&
                    points.Second == (short)row["points"][1] && points.Signed == (sbyte)row["points"][2] &&
                    !state.SnapshotNativeValues().Any(), "Shared DatePlay command semantics changed: " + row);
                if (row["reserve"] != null)
                    Need(points.Reserve == (short)row["reserve"] && points.FirstGrade == (byte)row["grades"][0] &&
                        points.SecondGrade == (byte)row["grades"][1] && points.PreviousFirstGrade == (byte)row["grades"][2] &&
                        points.PreviousSecondGrade == (byte)row["grades"][3], "Shared command changed unrelated grades.");
            }
        }
    }

    private sealed class Assets : LovePlusRenewalResourceSession.IHost
    {
        private readonly HashSet<int> loaded = new HashSet<int>();
        public Action<byte[]> Complete;
        public int ReleasedGroups, ReleasedSsb;
        public bool IsEffectGroupLoaded(int group) => loaded.Contains(group);
        public void LoadEffectGroup(int group) => loaded.Add(group);
        public void ReleaseEffectGroup(int group) { loaded.Remove(group); ReleasedGroups++; }
        public void ReleaseEffectHandle(short handle) { }
        public void RequestSsb(uint resource, Action<byte[]> completed) => Complete = completed;
        public void ReleaseSsb(uint resource) => ReleasedSsb++;
    }

    private static ScenarioRuntimeStatus Call(ScenarioRuntime vm, uint command, params uint[] args)
    {
        return vm.Start(new ScenarioObjectIr
        {
            index = 0, entry_points = new[] { new ScenarioEntryPoint { index = 0, selector = 0, target = "entry" } },
            blocks = new[] { new ScenarioBasicBlock
            {
                label = "entry", offset = 0,
                operations = new[] { new ScenarioOperation
                {
                    op = "call_native", function_id = command, function = "lifecycle", argument_count = args.Length,
                    source_offsets = new[] { 4 }, arguments = args.Select((arg, i) => new ScenarioArgument
                    { push_index = i, value = new ScenarioExpression { kind = "constant", value = new JValue((long)arg) } }).ToArray()
                } },
                state_out = new ScenarioBlockState
                {
                    accumulator = new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 4 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = new JValue(0L) }
                },
                terminator = new ScenarioTerminator { op = "end_stream" }
            } }
        });
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
    private static void Need(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
