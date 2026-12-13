using System;
using System.Linq;
using LovePlus.Content;
using UnityEngine;
using static LovePlus.Scenario.Editor.LoverDateScriptSmokeTest;

namespace LovePlus.Scenario.Editor
{
    public static class RenewalPresentationLifecycleSmokeTest
    {
        public static void RunFromCommandLine() =>
            Debug.Log("LOVEPLUS_RENEWAL_PRESENTATION_LIFECYCLE_OK: " + Verify());

        public static int Verify()
        {
            var checks = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var state = new ScenarioGameState();
                var progress = new LovePlusProgressionState();
                progress.LoverMode.CompleteConfession(girl, progress.Relationship((uint)girl), progress.Calendar.OriginalDate);
                LovePlusRenewalKissStatistics.InitializeNewPlayer(state);
                var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 487, _ => throw new InvalidOperationException());
                var context = new LovePlusRenewalOrdinaryContext(0, false, false,
                    new DateTime(2012, 7, 15, 12, 0, 0), 0, 255, 0);
                var voices = new LovePlusRenewalVoiceCatalog(1);
                LovePlusRenewalOrdinaryKissSession kiss = null;
                string id = null;
                var presented = 0;
                var history = 0;
                var published = 0;
                var accepted = 0;
                host.KissCompletionHistoryRequested += () => history++;
                host.ResultReady += (_, result) => { Require(result == 2, "Unexpected completed result."); published++; };
                host.ConfigureRenewalPresentation(request =>
                {
                    id = request.Id;
                    presented++;
                    // A requested but not entered stage still owns its presenter.
                    Reject(() => host.ConfigureRenewalPresentation(_ => { }));
                    host.EnterProgress(id);
                    kiss = new LovePlusRenewalOrdinaryKissSession(girl, host.Hearts, 0, 0, 0, context, voices);
                    kiss.AcceptedInput += () => { accepted++; host.RecordAcceptedInput(id); };
                    kiss.SessionStarted += () => host.RecordKissStarted(id);
                    kiss.Finished += _ =>
                    {
                        host.RecordKissAttempts(id, kiss.AttemptCount);
                        host.RecordKissChainResult(id, kiss.ChainCount, kiss.HighestMode, kiss.AttemptCount);
                    };
                });
                var firstVm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { LoverSkinshipHost = host };
                Require(Execute(firstVm, Call(1138)) == 1, "Original direct kiss request failed.");
                host.ReadResult(LovePlusRenewalSkinshipStage.Kiss);
                var ticket = host.ResultTicket;
                Reject(() => host.ConfigureRenewalPresentation(_ => { }));
                Reject(() => host.Prepare());
                for (var step = 0; step < 400 && !kiss.Completed; step++) kiss.Step(.05, null, true, true, false);
                Require(kiss.Completed && kiss.Result == 2 && kiss.AttemptCount == 0 && accepted == 0,
                    "Fixture must reach real zero-budget lifecycle without manufactured input.");
                host.CompleteKissProgress(id, kiss);
                var before = Capture(progress, state);
                var nextPresented = 0;
                host.ConfigureRenewalPresentation(request => { nextPresented++; id = request.Id; });
                host.ConfigureOrdinaryContext(() => context);
                var nextVm = new ScenarioRuntime(state, LovePlusNativeCommands.CreateDefault(null)) { LoverSkinshipHost = host };
                Require(ReadNativeKissResult(nextVm) == 2 && host.ProgressRequested && host.ProgressEntered &&
                    ReferenceEquals(ticket, host.ResultTicket) && host.Stage == LovePlusRenewalSkinshipStage.Kiss,
                    "Stage rebind discarded the completed native result or ticket.");
                host.CompleteKissProgress(id, kiss);
                Require(published == 1 && history == 1 && presented == 1 && nextPresented == 0 && Capture(progress, state) == before,
                    "Stage rebind changed durable statistics/history or replayed completion/presentation.");
                Require(Execute(nextVm, Call(1138)) == 1 && nextPresented == 1 && host.NativeResult == 0 && !host.ProgressEntered,
                    "Next original request did not use its new stage presenter.");
                Reject(() => host.ConfigureRenewalPresentation(_ => { }));
                host.Close(id);
                host.ConfigureRenewalPresentation(_ => { });
                Require(Capture(progress, state) == before, "Cancelling unentered next stage mutated durable statistics.");
                checks += 12;
            }
            return checks + VerifyNativeDispatch() + VerifyTouchAndRomanticCarry();
        }

        internal static uint ReadNativeKissResult(ScenarioRuntime runtime, params uint[] args) =>
            ReadNativeStageResult(runtime, 1139, args);

        internal static uint ReadNativeStageResult(ScenarioRuntime runtime, int command, params uint[] args)
        {
            var operation = Call(command, args);
            var program = NativeAsyncRegistrationSmokeTest.Program(operation);
            program.blocks[0].terminator.value =
                new ScenarioExpression { kind = "operation_result", operation = "call_native", source_offset = 0 };
            Require(runtime.Start(program) == ScenarioRuntimeStatus.Suspended &&
                runtime.PendingTicket.Kind == ScenarioTicketKind.Timer &&
                runtime.RegisteredAsyncCommands.Contains((uint)command), "Renewal result must register and yield one update.");
            Require(runtime.Resume(runtime.PendingTicket, uint.MaxValue) == ScenarioRuntimeStatus.Completed,
                "Renewal result did not retain its sampled byte across the yield.");
            return runtime.ReturnValue;
        }

        private static int VerifyNativeDispatch()
        {
            var progress = new LovePlusProgressionState();
            progress.LoverMode.CompleteConfession(0, progress.Relationship(0), progress.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            using var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 487, _ => { });
            using var manager = new LovePlusLoverSkinshipControlOwner(progress.LoverMode, null, _ => { });
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { RejectGenericPortableCommands = true };
            var actions = new[] { 1134, 1136, 1138, 1143, 1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1159, 1177 };
            var results = new[] { 1135, 1137, 1139 };
            foreach (var command in actions)
                Require(Execute(vm, Call(command, 4, 5)) == 2, "Absent Process lost the incoming arity.");
            foreach (var command in results)
                Require(ReadNativeStageResult(vm, command, 4, 5) == 2, "Absent Process lost the result's incoming arity.");
            vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(interaction: manager);
            foreach (var command in actions)
                Require(Execute(vm, Call(command, 4, 5)) == 0, "Absent Renewal did not return zero.");
            foreach (var command in results)
                Require(ReadNativeStageResult(vm, command, 4, 5) == 0, "Absent Renewal leaked a result.");
            vm.LoverSkinshipHost = host;
            string active = null;
            uint interlude = 0;
            host.BindNativeKissPresentation(vm, request => active = request.Id, value => interlude = value);
            Require(Execute(vm, Call(1159)) == 1 && host.TotalResult == 3, "1159 lost the no-kiss choice.");
            Require(Execute(vm, Call(1138)) == 1 && ReadNativeKissResult(vm) == 0, "1138 did not reset the stage result.");
            var original = active;
            host.EnterProgress(original);
            host.PublishNativeStageResult(original, 2);
            foreach (var command in results)
                Require(ReadNativeStageResult(vm, command) == 2 && host.NativeResult == 0 && host.TotalResult == 3,
                    "A getter hid the shared result until cleanup or checked the wrong stage.");
            Require(Execute(vm, Call(1138)) == 1 && active != original && !host.OwnsProgress(original) &&
                ReadNativeKissResult(vm) == 0 && host.TotalResult == 3, "Duplicate 1138 reused the retired stage.");
            foreach (var command in new[] { 1151, 1152, 1153, 1154, 1155, 1156, 1157, 1158, 1177 })
            {
                Require(Execute(vm, Call(command)) == 1 && interlude == (uint)command && ReadNativeKissResult(vm) == 0,
                    "Kiss interlude did not reset and route to the current controller.");
                host.PublishNativeKissInterludeResult();
                Require(ReadNativeKissResult(vm) == 2 && Execute(vm, Call(1159)) == 1 && ReadNativeKissResult(vm) == 2,
                    "1159 changed the shared stage result.");
            }
            Require(Execute(vm, Call(1140, 91, 92)) == 2, "Unrouted 1140 must preserve arity.");
            Require(state.SnapshotNativeValues().Count == 0, "A transient command leaked a save key.");
            return 57;
        }

        private static int VerifyTouchAndRomanticCarry()
        {
            var progress = new LovePlusProgressionState();
            progress.LoverMode.CompleteConfession(0, progress.Relationship(0), progress.Calendar.OriginalDate);
            var state = new ScenarioGameState();
            LovePlusLoverActivityStatistics.InitializeNewRelationship(state);
            using var host = new LovePlusLoverSkinshipHost(state, progress.LoverMode, () => 487, _ => { });
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var vm = new ScenarioRuntime(state, commands) { LoverSkinshipHost = host };
            var globals = new LovePlusScriptGlobalInputs();
            var voices = new LovePlusRenewalVoiceCatalog(1);
            LovePlusRenewalSkinshipRequest request = default;
            host.BindNativeKissPresentation(vm, next => request = next, _ => host.PrepareNativeTouch(globals));
            var appointments = progress.LoverMode.Appointments;
            LovePlusTravelAppointmentCommands.Configure(commands, vm, appointments, 0, _ => { });
            var row = 4 - host.RelationshipStage;
            var baseScore = (int)LovePlusRenewalParameters.At(0x220 + row * 4);
            var budget = (int)LovePlusRenewalParameters.At(0x20c + row * 4);
            host.CaptureTouchScore(180);
            host.CaptureRomanticResult(3, 300.5f);
            using (globals.ObserveDateCreated(new object()))
            {
                Require(Execute(vm, Call(1151)) == 1 && host.Hearts == 3 && host.TouchScore == 180 &&
                    host.TouchLevel == LovePlusRenewalTouchState.LevelForScore(180), "Date Touch preparation lost carried values.");
                Require(Execute(vm, Call(1134)) == 1 && !host.ProgressEntered, "Touch should wait for its actual stage tick.");
                host.EnterProgress(request.Id);
                var touch = host.CreateTouchOwner(voices, 0);
                Require(touch.Score == 180 && touch.RemainingAttempts == budget && touch.Snapshot.Level == 0,
                    "Touch did not consume original score/budget and phase0 level reset.");
                host.Close(request.Id);
                globals.ObserveStandbyScriptPublished();
                Require(Execute(vm, Call(1151)) == 1 && host.Hearts == 0 && host.TouchScore == baseScore,
                    "Standby must suppress Date carry.");
                globals.ObserveStandbyReadyExit();
                host.CaptureTouchScore(180);
                host.CaptureRomanticResult(3, 300.5f);
                Require(Execute(vm, Call(1143)) == 1 && host.Hearts == 3 &&
                    Execute(vm, Call(1151)) == 1 && host.Hearts == 0 && host.TouchScore == baseScore,
                    "1143 did not defer and consume its reset.");
            }

            appointments.BeginDraft(2);
            host.CaptureTouchScore(180);
            host.CaptureRomanticResult(3, 300.5f);
            Require(Execute(vm, Call(1151)) == 1 && host.Hearts == 3 && host.TouchScore == 180,
                "Live Process Type 2 appointment must carry even without global Date.");
            host.CaptureTouchScore(180);
            host.CaptureRomanticResult(3, 300.5f);
            Require(Execute(vm, Call(1136)) == 1 && request.Stage == LovePlusRenewalSkinshipStage.Romantic, "1136 route missing.");
            host.EnterProgress(request.Id);
            var romantic = new LovePlusRenewalOrdinaryRomanticSession(0, host.TakeRomanticEntryHearts(), 3, voices);
            Require(host.TouchScore == 0 && romantic.Gauge == 300.5f, "Romantic phase0 did not initialize its carried gauge.");
            romantic.Step(0, false, 0, 0, true, false);
            romantic.Step(100, false, 0, 0, true, false);
            romantic.Step(0, false, 0, 0, true, false);
            Require(romantic.Completed && romantic.Result == 2, "Ordinary carried round must complete without touch input.");
            host.CaptureRomanticResult(romantic.Kisses, romantic.Gauge);
            host.CompleteRomanticProgress(request.Id, romantic);
            Require(ReadNativeStageResult(vm, 1137) == 2, "The proven no-input Romantic round did not publish success.");
            return 10;
        }

        private static string Capture(LovePlusProgressionState progression, ScenarioGameState state) =>
            LovePlusSaveCodec.Serialize(LovePlusSaveCodec.Capture(progression, state, 0, DateTimeOffset.UnixEpoch));

        private static void Require(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Reject(Action operation)
        {
            try { operation(); }
            catch (InvalidOperationException) { return; }
            throw new InvalidOperationException("An unfinished stage lost exclusive presenter ownership.");
        }
    }
}
