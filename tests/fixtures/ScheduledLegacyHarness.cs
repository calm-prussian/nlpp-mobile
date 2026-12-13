using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;

public static partial class LegacyInteractionLifecycleHarness
{
    private static readonly DateTime ScheduledClock = new DateTime(2012, 4, 9, 18, 30, 0);

    private static LovePlusLoverScheduledSkinshipSession ScheduledOwner(int girl, ScenarioGameState state,
        LovePlusProgressionState progression, LovePlusLegacySkinshipResources data, LovePlusPlayerActiveState scriptActive = null)
    {
        return new LovePlusLoverScheduledSkinshipSession(state, progression, scriptActive ?? progression.PlayerActive, ScheduledClock,
            new LovePlusLoverCalendar(new LovePlusPlayerProfile("A", "B", "a", "b", 4, 14), ScheduledClock.Date, girl),
            () => 56, () => 0, _ => data.Ready);
    }

    private static void VerifyScheduledLegacy(string content)
    {
        var scan = LovePlusExternalContentScanner.ScanFast(content);
        var catalog = LovePlusScenarioPlayerLoader.LoadCatalog(scan);
        var scripts = new[] { "t", "k", "a" };
        var checks = 0;
        for (var girl = 0; girl < 3; girl++)
        foreach (var entry in new[] { "913/13", "913/17", "913/43", "913/43-partial", "963/2", "912/8", "912/9", "912/10" })
        {
            var parts = entry.Split('/'); var partialOutcome = parts[1].EndsWith("-partial");
            var objectIndex = int.Parse(parts[1].Split('-')[0]); var script = scripts[girl] + parts[0];
            var loaded = LovePlusScenarioPlayerLoader.Load(scan, catalog,
                catalog.Search(script).First(e => e.id == "script/" + script), objectIndex, 0);
            var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(girl, progression.Relationship((uint)girl),
                new LovePlusOriginalCalendarDate(2012, 4, 9, LovePlusOriginalCalendarDateSeed.Id));
            progression.LoverMode.SetLegacyRelationship40(0);
            var state = new ScenarioGameState(); LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
            new LovePlusLoverDateArchiveHistory(state).InitializeNewSave();
            if (partialOutcome)
            {
                var snapshot = state.CaptureSnapshot();
                snapshot.native_values = snapshot.native_values.Where(value => value.id != LovePlusLoverKissOutcomeHistory.ValueKey).ToArray();
                state = ScenarioGameState.FromSnapshot(snapshot);
            }
            if (parts[0] == "912") state.WriteGlobal(60, 2); // Original legacy-route argument.
            var tables = new Tables(); var presenter = new Host { Ready = true };
            var scriptActive = new LovePlusPlayerActiveSession(progression);
            var activeBefore = JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot());
            using (var data = new LovePlusLegacySkinshipResources(tables))
            using (var owner = ScheduledOwner(girl, state, progression, data, scriptActive.State))
            {
                data.CommitCharacter(girl, (uint)progression.LoverMode.CharacterType.Value);
                owner.Control.BindResources(tables, () => 56);
                if (parts[0] == "913" && objectIndex != 43) owner.Control.AcquireResources(); // Nested entry's parent's resource precondition.
                var sink = new LegacySceneSink();
                var camera = new LegacySceneCamera { CurrentSelector = 7 };
                state.WriteNativeValue(unchecked(0xA5000000u + 815u * 65537u), 99);
                var commands = LovePlusNativeCommands.CreateDefault(sink, camera: camera, sceneDataCatalog: loaded.Presentations);
                var vm = new ScenarioRuntime(state, commands, new SceneDataPresentationDispatchHandler(loaded.Presentations, sink), loaded.Scripts)
                    { RejectGenericPortableCommands = true };
                scriptActive.Configure(commands);
                commands.Register(65501, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Dialogue)));
                owner.Bind(commands, vm);
                // Synchronous model readiness boundary only. Actual native33/34
                // resource observation, resource IDs and original tables remain.
                commands.Register(33, _ => ScenarioCommandResult.Completed(1), replace: true);
                data.Bind(vm, commands, id => id == girl ? (uint)progression.LoverMode.CharacterType.Value :
                    (uint)progression.Relationship((uint)id).CharacterType);
                var legacy = owner.BindLegacy(commands, data, presenter);
                owner.GuardSceneCommands(commands, 228);
                Need(ReferenceEquals(legacy.Points, owner.Control.LegacyPoints) &&
                    ReferenceEquals(legacy.State, owner.Control.OrdinaryReaction) && vm.LoverDateStageContext == null,
                    "Scheduled legacy task fabricated a Date or lost the shared child.");
                ScenarioAsyncTicket completed = null;
                legacy.ResultReady += (ticket, _) => completed = ticket;
                var clocks = 0; var queriedCamera = uint.MaxValue; var nestedKissEntry = false;
                var natives = new HashSet<uint>();
                vm.ScriptCallStarted += (operation, target) =>
                {
                    if (operation.entry_selector == 11 && target.index == 43) nestedKissEntry = true;
                };
                vm.NativeCommandExecuted += (context, result) =>
                {
                    natives.Add((uint)context.Operation.function_id);
                    if (context.Operation.function_id == 270) clocks++;
                    if (context.Operation.function_id == 1039) queriedCamera = result.ReturnValue;
                };
                if (objectIndex == 17)
                {
                    legacy.StartKiss(0); for (var i = 0; i < 4; i++) legacy.Tick(); completed = null;
                }
                var status = vm.Start(ScheduledLegacyParent());
                Need(status == ScenarioRuntimeStatus.Suspended, "Parent dialogue did not suspend.");
                status = vm.ResumeDialogueWithScriptCall(vm.PendingTicket, loaded.ScenarioObject.route.Key);
                var steps = 0; var taps = 0;
                while (status == ScenarioRuntimeStatus.Suspended && steps++ < 20000)
                {
                    var ticket = vm.PendingTicket;
                    if (ReferenceEquals(ticket, legacy.PendingTicket))
                    {
                        presenter.Milliseconds += 16; legacy.Tick();
                        if (ticket.Payload == 243 || ticket.Payload == 260)
                        {
                            var region = new[] { 5, 1, 2, 3, 4, 6, 10, 12 }[taps++ % 8];
                            presenter.Sample?.Invoke(true, true, region, 100, 100); presenter.Milliseconds += 40;
                            presenter.Sample?.Invoke(false, false, region, 100, 100); legacy.Tick();
                        }
                        if (!ReferenceEquals(ticket, completed)) continue;
                        completed = null; status = vm.Resume(ticket, 1);
                    }
                    else if (ReferenceEquals(ticket, owner.Process.PendingResourceTicket))
                    {
                        Need(owner.Process.TryCompleteResourceWait(ticket), "Original loaded resource did not complete its wait.");
                        status = vm.Resume(ticket, 1);
                    }
                    else
                    {
                        Need(ticket.Kind != ScenarioTicketKind.Platform && ticket.Kind != ScenarioTicketKind.Touch,
                            "Unbound domain wait: " + ticket.Payload);
                        presenter.Milliseconds += 16; legacy.Tick();
                        status = vm.Resume(ticket, ticket.Kind == ScenarioTicketKind.Choice ? ticket.EncodeChoiceIndex(0) : 0);
                    }
                }
                Need(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 83 && vm.TokenCallDepth == 0 &&
                    (parts[0] == "963" ? legacy.AcceptedPresses == 0 : legacy.AcceptedPresses > 0) && sink.Lines > 0,
                    "Scheduled " + script + "/" + objectIndex + " failed at " + vm.CurrentBlockLabel + " " + vm.Error + " steps=" + steps + " status=" + status + " result=" + vm.ReturnValue + " taps=" + legacy.AcceptedPresses + " lines=" + sink.Lines);
                if (objectIndex == 43)
                {
                    Need(nestedKissEntry && queriedCamera == 7 && legacy.KissAttempts > 0 &&
                        natives.IsSupersetOf(new uint[] { 875, 876, 239, 260 }) && owner.Control.Resources.ReferenceCount == 0,
                        "Special D6 wrapper lost its live camera, real :11 call/input or balanced resource ownership.");
                    var outcome = new LovePlusLoverKissOutcomeHistory(state);
                    Need(outcome.KnownCount == (partialOutcome ? 1 : 16) && outcome.TryRead(out _) != partialOutcome,
                        "Actual D6 result invented missing older outcomes.");
                }
                if (parts[0] == "963")
                    Need(natives.IsSupersetOf(new uint[] { 760, 761, 1073, 1074, 677, 1047 }) &&
                        !natives.Contains(239) && !natives.Contains(260) && legacy.KissAttempts == 0 &&
                        owner.Control.Resources.ReferenceCount == 0,
                        "Shipped DateEdit parent fabricated a kiss or required a nonexistent DateEdit owner.");
                if (clocks > 0) Need(new LovePlusLoverScriptDateHistory(state).TryRead(0, out var clock) && clock == ScheduledClock,
                    "Scheduled native270 wrote another scene's clock.");
                Need(JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot()) == activeBefore,
                    "Legacy input published Active before the script transaction completed.");
                if (LovePlusRenewalKissStatistics.TryReadTotal(state, out var attempts) && attempts > 0)
                    Need((scriptActive.State.DailyFlags & 1) != 0, "Accepted kiss did not mark the actual script Active owner.");
                scriptActive.Commit(vm);
                var before = JsonConvert.SerializeObject(state.CaptureSnapshot());
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Deserialize(LovePlusSaveCodec.Serialize(
                    LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch))));
                Need(before == JsonConvert.SerializeObject(restored.ScenarioState.CaptureSnapshot()) &&
                    JsonConvert.SerializeObject(restored.Progression.PlayerActive.CaptureSnapshot()) ==
                    JsonConvert.SerializeObject(progression.PlayerActive.CaptureSnapshot()), "Scheduled result lost history or Active in save.");
                owner.Dispose();
                Need(!legacy.Active && legacy.PendingTicket == null && presenter.Sample == null && vm.LoverScriptProcess == null,
                    "Scheduled teardown retained input or process.");
                Need(Call(vm, 270) == ScenarioRuntimeStatus.Faulted && before == JsonConvert.SerializeObject(state.CaptureSnapshot()),
                    "Scheduled late command changed saved history.");
                checks++;
                Console.WriteLine("SCHEDULED_LEGACY_SCRIPT " + script + "/" + objectIndex + " taps=" + legacy.AcceptedPresses + " clocks=" + clocks +
                    (partialOutcome ? " partial-outcome=1" : string.Empty));
            }
        }
        VerifyScheduledLegacyCancellation();
        VerifyScheduledLegacyRebinding();
        Need(checks == 24, "Missing original legacy routes.");
        Console.WriteLine("LOVEPLUS_SCHEDULED_LEGACY_OK: 24 original routes");
    }

    private static void VerifyScheduledLegacyCancellation()
    {
        for (var girl = 0; girl < 3; girl++)
        foreach (var kind in new uint[] { 0, 3, 20, 23 })
        using (var f = new Fixture(girl))
        using (var owner = ScheduledOwner(girl, f.Game, f.Progression, f.Data))
        {
            owner.Control.BindResources(f.Tables, () => 56);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(f.Game, commands);
            owner.Bind(commands, vm);
            var legacy = owner.BindLegacy(commands, f.Data, f.Host);
            Throws<InvalidOperationException>(() => owner.BindLegacy(commands, f.Data, f.Host));
            Need(Call(vm, 279, kind) == ScenarioRuntimeStatus.Completed && Call(vm, 266, 2, (uint)girl) == ScenarioRuntimeStatus.Completed &&
                owner.Control.OrdinaryReaction.ApproachType == legacy.State.ApproachType, "Scheduled legacy commands lost their control owner.");
            Need(Call(vm, 270) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 &&
                new LovePlusLoverScriptDateHistory(f.Game).TryRead(0, out var clock) && clock == ScheduledClock,
                "Scheduled history did not use this scene's clock.");
            Need(Call(vm, 239, 0) == ScenarioRuntimeStatus.Suspended, "Scheduled D6 startup skipped the real resource wait.");
            var ticket = legacy.PendingTicket;
            Throws<InvalidOperationException>(() => owner.Bind(commands, vm));
            Need(ReferenceEquals(ticket, legacy.PendingTicket), "Rejected rebind abandoned legacy wait.");
            var events = 0; legacy.ResultReady += (_, __) => events++;
            owner.Dispose();
            var before = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
            f.Host.Ready = true; legacy.Tick(); owner.Dispose();
            Need(events == 0 && legacy.PendingTicket == null && !legacy.Active &&
                ReferenceEquals(vm.PendingTicket, ticket), "Cancellation fabricated completion or restarted legacy input.");
            var stale = new ScenarioRuntime(f.Game, commands);
            foreach (var native in Commands)
                Need(Call(stale, native, 1, (uint)girl) == ScenarioRuntimeStatus.Faulted, "Disposed scheduled command remained callable: " + native);
            Need(before == JsonConvert.SerializeObject(f.Game.CaptureSnapshot()), "Disposed scheduled callbacks mutated its checkpoint.");
        }
    }

    private static void VerifyScheduledLegacyRebinding()
    {
        using (var f = new Fixture(0))
        using (var owner = ScheduledOwner(0, f.Game, f.Progression, f.Data))
        {
            owner.Control.BindResources(f.Tables, () => 56);
            var firstCommands = LovePlusNativeCommands.CreateDefault(null);
            var first = new ScenarioRuntime(f.Game, firstCommands);
            owner.Bind(firstCommands, first);
            var legacy = owner.BindLegacy(firstCommands, f.Data, f.Host);
            Need(Call(first, 266, 2, 0) == ScenarioRuntimeStatus.Completed && owner.Control.OrdinaryReaction.ApproachType == 2,
                "Legacy266 did not write the ordinary child's actual byte.");
            Need(Call(first, 267) == ScenarioRuntimeStatus.Completed, "Initial scheduled legacy command failed.");
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var next = new ScenarioRuntime(f.Game, commands);
            owner.Bind(commands, next);
            Need(ReferenceEquals(owner.Legacy, legacy) && legacy.State.ApproachType == 2 &&
                Call(first, 267) == ScenarioRuntimeStatus.Faulted && Call(next, 267) == ScenarioRuntimeStatus.Completed,
                "Rebinding lost the legacy child or retained old commands.");
            Need(LovePlusRenewalKissStatistics.TryReadChainTotals(f.Game, out var chains, out _) && chains == 2,
                "Rebinding counted a stale command.");
            next.LoverScriptProcess = null; // Another scene replaced the runtime owner.
            var before = JsonConvert.SerializeObject(f.Game.CaptureSnapshot());
            Need(Call(next, 270) == ScenarioRuntimeStatus.Faulted && before == JsonConvert.SerializeObject(f.Game.CaptureSnapshot()),
                "Replaced scene still accepts legacy callbacks.");
        }
    }

    // Explicit caller-frame fixture. Only the parent is synthetic; the loaded
    // t/k/a912 and913 calls use the original script bank and return normally.
    private static ScenarioObjectIr ScheduledLegacyParent()
    {
        var result = new ScenarioExpression { kind = "constant", value = 83 };
        return new ScenarioObjectIr
        {
            route = new ScenarioDispatchRoute { dispatch_route_high = 0x14003f00, dispatch_route_low = 0x00010000 },
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "entry" } },
            blocks = new[] { new ScenarioBasicBlock
            {
                label = "entry", operations = new[] { new ScenarioOperation
                {
                    op = "call_native", function_id = 65501, argument_count = 0,
                    source_offsets = new[] { 4 }, arguments = Array.Empty<ScenarioArgument>()
                } },
                state_out = new ScenarioBlockState { accumulator = result,
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = result }
            } }
        };
    }

    private sealed class LegacySceneSink : IScenarioPresentationSink, IScenarioMotionQueuePresentationSink, IScenarioFacePresentationSink
    {
        private readonly LovePlusMotionPlaybackQueue motions = new LovePlusMotionPlaybackQueue();
        private readonly LovePlusNativeFaceCommandState faces = new LovePlusNativeFaceCommandState();
        public int Lines;
        public void EnqueueMotionCommand(uint id, IReadOnlyList<uint> args) => motions.Request(id, args, true, true);
        public void SetFaceCommand(LovePlusFaceCommand command) => faces.Request(command, true, false);
        public void PlayVoice(uint id) { }
        public void PlayMotion(uint id, bool queued) => motions.Request(id, null, queued);
        public void SetFace(uint id, bool queued) => SetFaceCommand(new LovePlusFaceCommand(id, queued));
        public void SetBackground(uint id) { }
        public void ShowDialogue(SceneDialogueLine line) { Lines++; }
        public void ShowChoiceCandidates(IReadOnlyList<SceneChoiceCandidate> choices) { }
    }

    private sealed class LegacySceneCamera : IScenarioCameraSink, IScenarioCameraSelectorSource
    {
        public uint CurrentSelector { get; set; }
        public void SetCamera(uint selector) { CurrentSelector = selector; }
        public void MoveCamera(uint selector, uint durationMilliseconds) { CurrentSelector = selector; }
        public void PanCamera(uint delayMilliseconds) { }
        public void ShakeCamera() { }
    }
}
