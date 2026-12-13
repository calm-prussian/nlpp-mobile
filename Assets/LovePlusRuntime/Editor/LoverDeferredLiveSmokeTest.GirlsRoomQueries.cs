using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LovePlus.Scenario.Editor
{
    public static partial class LoverDeferredLiveSmokeTest
    {
        /// <summary>Actual offline-selected deferred owner, capture, merge and
        /// durable publication. The small command body is a component fixture,
        /// not the naturally selected937 script or costume/skinship UI.</summary>
        public static void RunGirlsRoomQueriesFromCommandLine()
        {
            var root = Path.GetFullPath("build/girls-room-deferred-20261113");
            var cases = 0;
            for (var girl = 0; girl < 3; girl++)
            {
                var source = Path.Combine(root, "source-" + girl);
                //Generate uses the original directory/refine selection, plan,
                //offline settlement and real save reload. Only prior visits
                //are controlled here, through the existing production writer.
                Generate(source, girl, prepareState: state =>
                {
                    Need(LovePlusFriendSpotCounts.ReadAggregate(state, 0, girl + 3) == 0, "Fresh source Map did not start at zero.");
                    for (var count = 0; count < 7; count++)
                        LovePlusFriendSpotCounts.RecordSpecialBackgroundVisit(state, 6, girl + 3, false, false);
                });
                foreach (var style in new sbyte[] { -1, 3 })
                foreach (var complete in new[] { false, true })
                {
                    CheckDeferredRoomQueries(Path.Combine(root, "girl-" + girl + "-style-" + style + "-" + complete),
                        source, girl, style, complete);
                    cases++;
                }
            }
            Debug.Log("LOVEPLUS_DEFERRED_GIRLSROOM_QUERY_OK cases=" + cases +
                " three-girl/actual-offline-summary/ConfigureLiveCommands/355-map7/native75-map8/372-style-minus1-and3/no-372-archive/capture/merge/commit-disk-reload/cancel/foreign/replaced/disposed/source-isolation;" +
                " controlled-body-history-style=1 natural937-entry=0 UI=0 device=0");
        }

        private static void CheckDeferredRoomQueries(string directory, string sourceDirectory, int girl, sbyte style, bool complete)
        {
            Directory.CreateDirectory(directory);
            foreach (var name in new[] { "save01.json", "common-band-settings.json" })
                if (File.Exists(Path.Combine(sourceDirectory, name))) File.Copy(Path.Combine(sourceDirectory, name), Path.Combine(directory, name), true);
            var persistent = new LovePlusPersistentSession(new LovePlusJsonSaveStore(directory), "save01");
            Need(persistent.TryLoad(), "Actual deferred room source did not load.");
            var now = persistent.StoryMode.LoverCurrentDay.ObservedAt.Value;
            var date = now.AddDays(-1).Date;
            var selected = persistent.StoryMode.LoverDiary.FindArchivedDay(date);
            var day = LovePlusLoverDiaryDay.Restore(selected);
            Need(day != null, "Actual deferred daily snapshot disappeared.");
            Need(day.TryGetArchiveOwners(out var summaries, out _, out var indices), "Actual deferred daily owners disappeared.");
            var index = indices.First(value => LovePlusLoverDeferredEventSession.CanExecute(summaries.Get(value)));
            var baseline = LovePlusSaveCodec.Capture(persistent.Progression, persistent.ScenarioState, persistent.Revision,
                storyMode: persistent.StoryMode);
            var before = Source(persistent);
            var disk = File.ReadAllBytes(Path.Combine(directory, "save01.json"));
            Need(LovePlusFriendSpotCounts.ReadAggregate(persistent.ScenarioState, 0, girl + 3) == 7, "Saved current Map lost its seven prior visits.");
            using (var activity = new LovePlusLoverDeferredEventSession(baseline, selected, index, now, 0, 5, -1))
            {
                var lover = activity.Progression.LoverMode;
                Need(lover.GirlId == girl, "Actual historical source applied another relationship.");
                lover.Appearance.style_263 = style;
                var commands = LovePlusNativeCommands.CreateDefault(null);
                var vm = new ScenarioRuntime(activity.State, commands)
                { RejectGenericPortableCommands = true, ScriptWeather = activity.State.NativeWeather.weather };
                var process = new LovePlusLoverScriptProcessState(0); process.Configure(commands); vm.LoverScriptProcess = process;
                activity.ConfigureLiveCommands(commands, vm);
                vm.SpotVisitContext = new LovePlusFriendSpotVisitContext(new LovePlusOriginalCalendarDate(
                    activity.Clock.Year, activity.Clock.Month, activity.Clock.Day, LovePlusOriginalCalendarDateSeed.Id),
                    lover: lover, nativeDateContextPresent: false);
                var foreign = new ScenarioRuntime(activity.State, commands) { LoverScriptProcess = process };
                Need(foreign.Start(DeferredRoomScript(activity.RootToken, new[] { DeferredRoomCall(355, 0, (uint)girl) })) ==
                    ScenarioRuntimeStatus.Faulted && foreign.Error is InvalidOperationException,
                    "Actual deferred room query accepted another VM with its Process.");
                var values = new List<(int Native, uint Result)>();
                vm.NativeCommandExecuted += (context, result) =>
                {
                    if (context.Operation.function_id == 355 || context.Operation.function_id == 372)
                        values.Add(((int)context.Operation.function_id, result.ReturnValue));
                };
                var waiting = new ScenarioAsyncTicket(ScenarioTicketKind.Platform, label: "controlled-deferred-room-owner-boundary");
                commands.Register(65000, _ => ScenarioCommandResult.Suspended(waiting));
                activity.BindCapture(commands, vm, _ => new LovePlusCoordinateAppearance(), () => 0);
                var background = girl == 0 ? 37u : girl == 1 ? 41u : 44u;
                var script = DeferredRoomScript(activity.RootToken, new[] { DeferredRoomCall(355, 0, (uint)girl),
                    DeferredRoomCall(372, 1, (uint)girl), DeferredRoomCall(75, 2, 0u, background),
                    DeferredRoomCall(355, 3, (uint)girl), DeferredRoomCall(65000, 4), DeferredRoomCall(372, 5, (uint)girl) });
                Need(vm.Start(script) == ScenarioRuntimeStatus.Suspended && ReferenceEquals(vm.PendingTicket, waiting) &&
                    values.SequenceEqual(new[] { (355, 7u), (372, 1u), (355, 8u) }),
                    "Deferred actual Map/Style query or real native75 production differs: " + vm.Error);
                Need(Source(persistent) == before && File.ReadAllBytes(Path.Combine(directory, "save01.json")).SequenceEqual(disk) &&
                    LovePlusFriendSpotCounts.ReadAggregate(activity.State, 0, girl + 3) == 8,
                    "Waiting deferred queries/visit leaked their private Map or archive.");
                if (!complete)
                {
                    if (style == -1) activity.Dispose();
                    else vm.LoverScriptProcess = new LovePlusLoverScriptProcessState(0);
                    Need(vm.Resume(waiting) == ScenarioRuntimeStatus.Faulted && vm.Error is InvalidOperationException,
                        "A retired/replaced deferred query accepted its late372 callback.");
                    Need(Source(persistent) == before && File.ReadAllBytes(Path.Combine(directory, "save01.json")).SequenceEqual(disk),
                        "Cancelled deferred room activity changed current or disk roots.");
                }
                else
                {
                    Need(vm.Resume(waiting) == ScenarioRuntimeStatus.Completed &&
                        values.SequenceEqual(new[] { (355, 7u), (372, 1u), (355, 8u), (372, 1u) }),
                        "Actual deferred room component did not reach its original VM END.");
                    activity.Complete(vm);
                    Need(LovePlusFriendSpotCounts.ReadAggregate(activity.State, 0, girl + 3) == 8 && Source(persistent) == before,
                        "Deferred restoration lost the actual Map increment or published before durable save.");
                    VerifyDeferredRoomArchive(activity.Story.LoverDiary.FindArchivedDay(date), index);
                    persistent.BeginEvent("lover-deferred-event");
                    persistent.SaveCompletedDeferredEvent(activity);
                    Need(activity.IsPublished && LovePlusFriendSpotCounts.ReadAggregate(persistent.ScenarioState, 0, girl + 3) == 8,
                        "Durable deferred publication did not include its real Map writes.");
                    Need(persistent.TryLoad() && LovePlusFriendSpotCounts.ReadAggregate(persistent.ScenarioState, 0, girl + 3) == 8,
                        "Published room counter did not survive the actual save reload.");
                    VerifyDeferredRoomArchive(persistent.StoryMode.LoverDiary.FindArchivedDay(date), index);
                }
            }
            if (!complete) Need(persistent.TryLoad() && LovePlusFriendSpotCounts.ReadAggregate(persistent.ScenarioState, 0, girl + 3) == 7,
                "Cancelled private visit survived a disk reload.");
        }

        private static void VerifyDeferredRoomArchive(LovePlusLoverDiaryDaySnapshot snapshot, ushort index)
        {
            var day = LovePlusLoverDiaryDay.Restore(snapshot);
            Need(day != null, "Completed deferred diary lost its daily snapshot.");
            Need(day.TryGetArchiveOwners(out var summaries, out var archive, out _), "Completed deferred diary lost its archive owners.");
            var entry = summaries.Get(index);
            Need(entry.root.HasValue, "Actual completed summary lost its recorded root.");
            using var reader = new LovePlusLoverDateArchiveReader(archive);
            Need(reader.Select(entry.root.Value, 0), "Actual recorded room query root could not be selected.");
            var words = new List<ushort>();
            while (reader.HasReadableWord) { ushort word = 0; reader.ReadWord(ref word); words.Add(word); }
            Need(words.SequenceEqual(new ushort[] { 7, 0, 8, 0 }), "Actual capture did not record exactly the two355 values, or incorrectly recorded372.");
        }

        private static ScenarioOperation DeferredRoomCall(int native, int offset, params uint[] args) => new ScenarioOperation
        {
            op = "call_native", function_id = native, source_offsets = new[] { offset }, argument_count = args.Length,
            arguments = args.Select((value, index) => Arg(index, value)).ToArray()
        };
        private static ScenarioObjectIr DeferredRoomScript(ulong token, ScenarioOperation[] operations) => new ScenarioObjectIr
        {
            route = new ScenarioDispatchRoute { dispatch_route_high = (uint)(token >> 32), dispatch_route_low = (uint)(token & 0xffff0000u) },
            entry_points = new[] { new ScenarioEntryPoint { selector = 0, target = "main" } },
            blocks = new[] { new ScenarioBasicBlock { label = "main", operations = operations,
                state_out = new ScenarioBlockState { accumulator = new ScenarioExpression { kind = "constant", value = 0 },
                    condition_flag = new ScenarioExpression { kind = "constant", value = 0 } },
                terminator = new ScenarioTerminator { op = "return", value = new ScenarioExpression { kind = "constant", value = 0 } } } }
        };
    }
}
