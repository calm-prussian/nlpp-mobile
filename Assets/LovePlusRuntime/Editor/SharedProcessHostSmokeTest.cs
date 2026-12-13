using System;
using System.Linq;
using UnityEngine;
using static LovePlus.Scenario.Editor.ScriptRandomAndFoodOffsetCommandSmokeTest;

namespace LovePlus.Scenario.Editor
{
    /// <summary>Actual VM/Process/ordinary archive boundaries without rendering.</summary>
    public static class SharedProcessHostSmokeTest
    {
        private static int checks;
        public static void RunFromCommandLine() => Debug.Log(RunChecks());
        public static string RunChecks()
        {
            checks = 0;
            SharedAndLateProcess(); RegisteredKvsWait(); RetiredStage(); OrdinaryReplay();
            return "LOVEPLUS_SHARED_PROCESS_HOST_PASS checks=" + checks +
                " shared-bank/late-owner/retired-stage/registered-562/arity/full64/563-query-before-archive; graphics=0 device=0";
        }

        private static void SharedAndLateProcess()
        {
            var state = new ScenarioGameState(); var commands = LovePlusNativeCommands.CreateDefault(null);
            var process = new LovePlusLoverScriptProcessState();
            var first = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            var second = new ScenarioRuntime(state, commands) { LoverScriptProcess = process };
            Need(ReferenceEquals(first.ProcessKvs, second.ProcessKvs) &&
                ReferenceEquals(first.UniqueRandom, second.UniqueRandom), "Two VMs split their actual Process's transient owners.");
            Need(ReferenceEquals(LovePlusProcessKvsCommands.WaitForProcess(first),
                LovePlusProcessKvsCommands.WaitForProcess(second)), "One Process acquired two KVS wait owners.");
            first.ProcessKvs.Register(0x1234); first.ProcessKvs.Publish(0x1234, uint.MaxValue);
            Need(second.Start(Program(Call(563, 10, 0x1234))) == ScenarioRuntimeStatus.Completed &&
                second.ReturnValue == uint.MaxValue, "563 failed to read another VM's actual Process producer.");

            //A component can retain this table. Merely copying its slots after
            //late Process installation would leave its producer on the old bank.
            var late = new ScenarioRuntime(state, commands); var early = late.ProcessKvs;
            using var manager = new LovePlusLoverFoodManagerState(null, 0, _ => { }, _ => { }, () => { });
            manager.BindProcessKvs(early); manager.BeginInitialize();
            var newProcess = new LovePlusLoverScriptProcessState(); late.LoverScriptProcess = newProcess;
            var rejected = false;
            try { _ = late.ProcessKvs; } catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "Late Process installation silently split an already borrowed standalone KVS bank.");
            manager.Dispose(); LovePlusProcessKvsCommands.RetireStandalone(late);
            Need(ReferenceEquals(late.ProcessKvs, newProcess.Kvs) && early.IsDisposed,
                "Retiring the earlier standalone owner did not permit the actual new Process.");
        }

        private static void RegisteredKvsWait()
        {
            foreach (var retained in new[] { 0, 63, 64 })
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                commands.Register(5, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
                var vm = new ScenarioRuntime(new ScenarioGameState(), commands)
                    { LoverScriptProcess = new LovePlusLoverScriptProcessState() };
                var bank = vm.ProcessKvs; bank.Register(0x1234);
                var wait = LovePlusProcessKvsCommands.WaitForProcess(vm);
                var ticket = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "host-kvs-poll");
                var polls = 0;
                wait.BindRegisteredWait(owner =>
                {
                    polls++;
                    Need(ReferenceEquals(owner, wait) && owner.IsPending &&
                        vm.RegisteredAsyncCommands.Count == Math.Min(64, retained + 1),
                        "562 polled before native registration or against another bank.");
                    return vm.RegisteredAsyncCommands.Contains(562u) ? ticket : null;
                });
                var ops = Enumerable.Range(0, retained).Select(i => Call(5, i + 1)).Append(Call(562, 100, 0x1234)).ToArray();
                var status = vm.Start(Program(ops));
                Need(polls == 1 && bank.Read(LovePlusProcessKvs.WaitSelectorHash) == 0x1234,
                    "562 lost its selected hash or repeated registration-time completion.");
                if (retained < 64)
                {
                    Need(status == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, ticket),
                        "Registered562 did not retain its actual asynchronous ticket.");
                    bank.Publish(0x1234, 0);
                    Need(!wait.IsPending && vm.Resume(ticket, 99) == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1,
                        "Publishing zero failed to complete562 or replaced its preserved native arity.");
                }
                else
                    Need(status == ScenarioRuntimeStatus.Completed && vm.ReturnValue == 1 && bank.IsSelectedRequestPending,
                        "Full native registration queue invented a562 wait or consumed the pending request.");
            }
        }

        private static void RetiredStage()
        {
            var commands = LovePlusNativeCommands.CreateDefault(null);
            var entry = LovePlusLoverDateEntryContext.FromArchive(0, 5, new DateTime(2026, 11, 14, 15, 0, 0), 15, 0);
            var stage = new LovePlusLoverDateStageContext(new LovePlusLoverDateScriptState(), entry);
            var process = new LovePlusLoverScriptProcessState(); stage.BindProcess(commands, process);
            var vm = new ScenarioRuntime(new ScenarioGameState(), commands)
                { LoverScriptProcess = process, LoverDateStageContext = stage };
            LovePlusProcessKvsCommands.Bind(vm, new LovePlusProcessKvsCommands.Inputs());
            process.Kvs.Register(0x1234); process.Kvs.Publish(0x1234, 17);
            stage.Dispose();
            Need(vm.Start(Program(Call(563, 10, 0x1234))) == ScenarioRuntimeStatus.Faulted,
                "A disposed stage still exposed its Process KVS through the default command.");
            Need(process.Kvs.Read(0x1234) == 17, "Rejecting an old stage consumed the still independent Process's value.");
        }

        private static void OrdinaryReplay()
        {
            var source = new ScenarioGameState(); var progression = new LovePlusProgressionState();
            progression.LoverMode.CompleteConfession(0, progression.Relationship(0), progression.Calendar.OriginalDate);
            progression.OpeningProfile.SetRoomStyle(0);
            for (var axis = 0; axis < 4; axis++) new LovePlusPlayerAbilityState(source).Set(axis, 20 + axis);
            var profile = LovePlusPlayerProfile.CreateDefault(); var clock = new DateTime(2026, 11, 14, 12, 0, 0);
            var archive = LovePlusLoverDateArchive.CreateNew(); var root = archive.BeginRecord();
            var writer = new LovePlusLoverEventArchiveWriter(archive);
            writer.Start(0x1403840000100000UL, 2, 17); writer.RecordQuery(563, 0x9876beef);
            var entry = LovePlusLoverArchiveSummaryState.CreateCaptured(LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                LovePlusLoverArchiveSummaryState.EncodeClock(clock), 10, root, 0x02000000,
                LovePlusLoverDiaryContextSnapshot.Capture(profile, progression, source));
            using var context = LovePlusLoverDiaryReplayContext.Apply(entry, source, progression, profile);
            using var reader = new LovePlusLoverDateArchiveReader(archive);
            Need(reader.Select(root, 0), "563 ordinary archive root selection failed.");
            using var session = new LovePlusLoverEventReplaySession(context, reader, 2);
            var commands = LovePlusNativeCommands.CreateDefault(null);
            commands.Register(33, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            commands.Register(181, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count), replace: true);
            var vm = new ScenarioRuntime(session.State, commands);
            session.Bind(commands, vm, (_, __) => { }, _ => { });
            var validations = 0;
            LovePlusProcessKvsCommands.Bind(vm, new LovePlusProcessKvsCommands.Inputs { Validate = () => validations++ });
            //The final bootstrap step binds this poll callback after archive
            //wrapping; it must not install a new563 handler at this point.
            LovePlusProcessKvsCommands.WaitForProcess(vm).BindRegisteredWait(_ => null);
            var bank = vm.ProcessKvs; bank.Register(0x1234); bank.Publish(0x1234, 17);
            validations = 0;
            Need(vm.Start(Program(Call(563, 10, 0x1234))) == ScenarioRuntimeStatus.Completed &&
                vm.ReturnValue == 0x9876beef && !reader.HasReadableWord && validations > 0,
                "Ordinary563 skipped its real query or lost the final archive replacement.");
            Need(bank.Read(0x1234) == 17, "Ordinary563 changed or replaced its actual transient producer value.");
            session.Complete(vm);
            var rejected = false;
            try { rejected = vm.Start(Program(Call(563, 10, 0x1234))) == ScenarioRuntimeStatus.Faulted; }
            catch (InvalidOperationException) { rejected = true; }
            Need(rejected, "Completed ordinary replay revived its KVS query or stale archive reader.");
        }

        private static void Need(bool condition, string message)
        { checks++; if (!condition) throw new InvalidOperationException(message); }
    }
}
