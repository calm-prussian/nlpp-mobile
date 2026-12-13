using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        private static void CheckAtomic(string directory, string source)
        {
            Directory.CreateDirectory(directory);
            foreach (var name in new[] { "save01.json", "common-band-settings.json" })
                if (File.Exists(Path.Combine(source, name))) File.Copy(Path.Combine(source, name), Path.Combine(directory, name), true);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(persistent.TryLoad(), "Actual settled source did not load for atomic verification.");
            var now = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var date = now.AddDays(-1).Date;
            var selected = persistent.StoryMode.LoverDiary.FindArchivedDay(date);
            var day = LovePlusLoverDiaryDay.Restore(selected);
            day.TryGetArchiveOwners(out var summaries, out _, out var indices);
            var index = indices.First(i => LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(i)));
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision,
                storyMode: persistent.StoryMode);
            var sourceBytes = File.ReadAllBytes(Path.Combine(directory, "save01.json"));
            var revision = persistent.Revision;
            var band = persistent.CaptureCommonBandSettings()?.band;
            using (var cancelled = new LovePlusLoverDeferredEventSession(baseline, selected, index, now, 0, 5, -1))
            { cancelled.State.WriteNativeValue(0xdeadbeef, 123); }
            Need(Source(persistent) == Source(baseline), "Cancelled private state leaked.");
            CheckFailures(persistent, baseline, selected, index, now);
            using (var activity = new LovePlusLoverDeferredEventSession(baseline, selected, index, now, 0, 5, -1))
            {
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(activity.State, commands) { ScriptWeather = activity.State.NativeWeather.weather };
                var process = new LovePlusLoverScriptProcessState(0); process.Configure(commands); vm.LoverScriptProcess = process;
                activity.ConfigureLiveCommands(commands, vm);
                commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 5, "atomic-component-choice")));
                commands.Register(6001, c => { activity.State.SharedBandSettings.ObserveWrite(7); return ScenarioCommandResult.Completed(); });
                activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                persistent.BeginEvent("lover-deferred-event");
                Need(vm.Start(AtomicScript((uint)activity.Progression.LoverMode.GirlId)) == ScenarioRuntimeStatus.Suspended,
                    "Atomic VM did not actually wait.");
                Reject(() => persistent.SaveCompletedDeferredEvent(activity), "An unfinished VM published.");
                Need(File.ReadAllBytes(Path.Combine(directory, "save01.json")).SequenceEqual(sourceBytes), "Waiting VM changed its source file.");
                var resumed = vm.Resume(vm.PendingTicket, 2);
                Need(resumed == ScenarioRuntimeStatus.Completed, "Atomic component VM did not END: " + resumed + ": " + vm.Error);
                activity.Complete(vm);
                var expectedState = JsonConvert.SerializeObject(activity.State.CaptureSnapshot());
                var blocked = Path.Combine(directory, "save01.tmp"); Directory.CreateDirectory(blocked);
                try { persistent.SaveCompletedDeferredEvent(activity); throw new Exception("Blocked storage did not fail."); }
                catch (IOException) { }
                Need(!activity.IsPublished && persistent.Revision == revision &&
                    persistent.Progression.ActiveEventId == "lover-deferred-event" &&
                    persistent.CaptureCommonBandSettings()?.band == band &&
                    File.ReadAllBytes(Path.Combine(directory, "save01.json")).SequenceEqual(sourceBytes),
                    "Failed durable write leaked source/current/common publication.");
                Need(expectedState == JsonConvert.SerializeObject(activity.State.CaptureSnapshot()), "Save failure discarded the completed private result.");
                Directory.Delete(blocked);
                persistent.SaveCompletedDeferredEvent(activity);
                Need(activity.IsPublished && persistent.Revision == revision + 1 && persistent.CanSave &&
                    persistent.CaptureCommonBandSettings().band == 7 &&
                    !persistent.ScenarioState.SharedBandSettings.Capture().pending_write,
                    "Retry did not publish one durable result and its common settings.");
                var savedDay = persistent.StoryMode.LoverDiary.FindArchivedDay(date);
                Need(savedDay.archive_summary_indices.SequenceEqual(selected.archive_summary_indices) &&
                    savedDay.archive_summaries.entries[index].flags == 0x02000000,
                    "Atomic publication appended a duplicate or retained pending bit0.");
                var after = Source(persistent); Reject(() => persistent.SaveCompletedDeferredEvent(activity), "Completed activity saved twice.");
                Need(persistent.TryLoad() && Source(persistent) == after, "Completed source did not survive normal disk reload.");
            }
            UnityEngine.Debug.Log("LOVEPLUS_DEFERRED_ATOMIC_OK actual-save/common/blocked-write/retry/duplicate/reload/VM-fault/external-fault/stale-handler " + directory);
        }

        private static void CheckFailures(LovePlusPersistentSession persistent, LovePlusSaveDocument baseline,
            LovePlusLoverDiaryDaySnapshot selected, ushort index, DateTime now)
        {
            var before = Source(persistent);
            for (var mode = 0; mode < 3; mode++)
            {
                using (var activity = new LovePlusLoverDeferredEventSession(baseline, selected, index, now, 0, 5, -1))
                {
                    var commands = LovePlusNativeCommands.CreateDefault(null);
                    var vm = new ScenarioRuntime(activity.State, commands) { ScriptWeather = activity.State.NativeWeather.weather };
                    var process = new LovePlusLoverScriptProcessState(0); process.Configure(commands); vm.LoverScriptProcess = process;
                    activity.ConfigureLiveCommands(commands, vm);
                    commands.Register(6000, _ => ScenarioCommandResult.Suspended(new ScenarioAsyncTicket(ScenarioTicketKind.Choice, 5)));
                    var fault = new IOException("Explicit deferred component output fault");
                    commands.Register(6001, _ => throw fault);
                    activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                    Need(vm.Start(AtomicScript((uint)activity.Progression.LoverMode.GirlId)) == ScenarioRuntimeStatus.Suspended,
                        "Failure component did not reach its real waiting ticket.");
                    var ticket = vm.PendingTicket;
                    if (mode == 0) Need(vm.Resume(ticket, 1) == ScenarioRuntimeStatus.Faulted && ReferenceEquals(vm.Error, fault),
                        "VM failure was hidden or replaced.");
                    else if (mode == 1) Need(vm.ReportExternalFailure(fault) == ScenarioRuntimeStatus.Faulted &&
                        vm.PendingTicket == null && ReferenceEquals(vm.Error, fault), "External failure retained a resumable ticket.");
                    else
                    {
                        commands.Register(6001, c => { commands.TryGetHandler(89, out var stale); return stale(c); }, replace: true);
                        activity.Dispose();
                        Need(vm.Resume(ticket, 1) == ScenarioRuntimeStatus.Faulted && vm.Error is ObjectDisposedException,
                            "Disposed deferred handler accepted a late write.");
                    }
                    try { activity.Complete(vm); throw new Exception("Failed or cancelled root published."); }
                    catch (Exception e) when (e is InvalidOperationException || e is ObjectDisposedException) { }
                    Need(Source(persistent) == before, "Faulted or cancelled VM leaked private roots.");
                }
            }
        }
        private static string Source(LovePlusPersistentSession persistent) => Source(LovePlusSaveCodec.Capture(
            persistent.Progression, persistent.ScenarioState, 0, DateTimeOffset.UnixEpoch, persistent.StoryMode));
        private static string Source(LovePlusSaveDocument document)
        {
            return JsonConvert.SerializeObject(new { document.progression, document.scenario_state, document.story_mode });
        }
        private static void Reject(Action action, string message)
        { try { action(); } catch (InvalidOperationException) { return; } throw new Exception(message); }
        //Explicit contract VM, separate from the actual root executed by UI QA.
        private static ScenarioObjectIr AtomicScript(uint girl) => new ScenarioObjectIr {
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = new[] {
                new ScenarioOperation { op = "call_native", function_id = 89, argument_count = 2,
                    arguments = new[] { Arg(0, 1), Arg(1, girl) }, source_offsets = new[] { 0 } },
                new ScenarioOperation { op = "call_native", function_id = 6000, argument_count = 0,
                    arguments = Array.Empty<ScenarioArgument>(), source_offsets = new[] { 1 } },
                new ScenarioOperation { op = "call_native", function_id = 6001, argument_count = 0,
                    arguments = Array.Empty<ScenarioArgument>(), source_offsets = new[] { 2 } } },
                state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } } };
        private static ScenarioArgument Arg(int i, uint value) => new ScenarioArgument {
            push_index = i, value = new ScenarioExpression { kind = "constant", value = value } };
    }
}
