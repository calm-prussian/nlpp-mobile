using System;

namespace LovePlus.Scenario
{
    /// <summary>One selected controller7 activity. Owns both the unpublished
    /// recording and historical state; storage is a separate retryable boundary.</summary>
    public sealed class LovePlusLoverDeferredEventSession : IDisposable
    {
        private readonly LovePlusSaveDocument baseline;
        private readonly LovePlusLoverDiaryArchive sourceDiary;
        private readonly LovePlusLoverArchiveSummaryState.Entry entry;
        private readonly LovePlusLoverDeferredEventState activity;
        private LovePlusLoverEventArchiveCapture capture;
        private ScenarioRuntime runtime;
        private LovePlusLoverDiaryReplayContext completed;
        private bool disposed;
        public ScenarioGameState State => completed?.State ?? activity.State;
        public LovePlusProgressionState Progression => completed?.Progression ?? activity.Progression;
        public LovePlusStoryModeState Story { get; }
        public LovePlusPlayerProfile Profile => Story.Profile;
        public DateTime Clock { get; }
        public ulong RootToken { get; }
        public ushort SummaryIndex { get; }
        public byte Subtype => entry.subtype.Value;
        public byte? ActionCategory { get; }
        public byte? ActionGrade { get; }
        public short? ActionMap { get; }
        public bool Historical { get; }
        public bool IsComplete => completed != null && !disposed;
        public bool IsPublished { get; private set; }
        internal LovePlusSaveDocument Baseline => baseline;

        public static bool CanExecute(LovePlusLoverArchiveSummaryState.Entry value) => value?.used == 1 &&
            value.flags.HasValue && (value.flags.Value & 1u) != 0 && value.subtype.HasValue && value.subtype != 1 &&
            LovePlusLoverDiaryDay.DiaryGroup(value.subtype.Value) != 0 && value.root.HasValue && value.clock.HasValue &&
            value.prefetch == 0 && value.context != null;

        public LovePlusLoverDeferredEventSession(LovePlusSaveDocument baseline, LovePlusLoverDiaryDaySnapshot selectedDay,
            ushort index, DateTime homeClock, byte? retainedCategory, byte? retainedGrade, short? retainedMap)
        {
            if (baseline == null || selectedDay == null) throw new ArgumentNullException();
            this.baseline = LovePlusLoverDiaryDay.Copy(baseline);
            //Common settings are intentionally excluded from per-slot JSON.
            //Preserve their actual in-memory observation in the private roots.
            var common = baseline.scenario_state?.shared_band_settings;
            this.baseline.scenario_state.shared_band_settings = common == null ? null :
                new LovePlusSharedBandSettingsSnapshot { band = common.band, pending_write = common.pending_write };
            var roots = LovePlusSaveCodec.Restore(this.baseline);
            Story = roots.StoryMode;
            if (Story?.Phase != LovePlusStoryModePhase.LoverHome || !roots.Progression.LoverMode.IsActive ||
                Story.LoverDiary == null || Story.LoverCurrentDay?.HasClockOwner != true)
                throw new InvalidOperationException("Deferred activity requires its current Lover Home owners.");
            var selected = LovePlusLoverDiaryDay.Restore(selectedDay);
            if (selected == null || !selected.TryGetArchiveOwners(out var summaries, out var archive, out _))
                throw new NotSupportedException("The selected daily archive owners are unavailable.");
            entry = summaries.Get(index);
            if (!CanExecute(entry)) throw new NotSupportedException("The selected record is not an executable ordinary deferred event.");
            var chain = archive.ReadEvents(entry.root.Value);
            if (chain.Count == 0 || (RootToken = archive.CaptureSnapshot().events[chain[0]].token) == 0)
                throw new NotSupportedException("The selected deferred token is unavailable.");
            SummaryIndex = index;
            sourceDiary = Story.LoverDiary.Copy();
            var selection = LovePlusLoverDeferredDiarySelection.Resolve(entry, sourceDiary.CaptureCurrentSnapshot()?.archive_summaries, index);
            Historical = selection.Historical; Clock = selection.SceneClock;
            var ownerDay = LovePlusLoverDiaryDay.Restore(selection.SelectDay(sourceDiary));
            var slot = LovePlusLoverScheduleDirectory.SlotAt(Clock);
            ActionCategory = retainedCategory; ActionGrade = retainedGrade; ActionMap = retainedMap;
            if (slot < 4)
            {
                if (Historical)
                {
                    var record = ownerDay.Slot(slot);
                    ActionCategory = record.category; ActionGrade = record.grade;
                }
                else
                {
                    var plan = Story.LoverCurrentDay.Plan ?? throw new NotSupportedException("The actual current Action owner is unavailable.");
                    var record = plan.Record(slot);
                    ActionCategory = record.Category; ActionGrade = record.Grade;
                    try { ActionMap = LovePlusLoverActionLocation.Resolve(record.Action); }
                    catch (NotSupportedException) { ActionMap = null; }
                }
            }
            activity = new LovePlusLoverDeferredEventState(entry, roots.ScenarioState, roots.Progression, Profile, homeClock);
        }

        public void BindCapture(NativeCommandRegistry commands, ScenarioRuntime vm,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting)
        {
            RequireOpen();
            if (runtime != null || vm == null || !ReferenceEquals(vm.GameState, State))
                throw new InvalidOperationException("Deferred activity must own one actual scene VM.");
            capture = LovePlusLoverEventArchiveCapture.BeginSelectedDeferredEvent(vm, commands, sourceDiary,
                entry, SummaryIndex, RootToken, appearance, lighting);
            runtime = vm;
            vm.BindScriptInputs(Clock, Profile);
            vm.RejectGenericPortableCommands = true;
        }

        public void ConfigureLiveCommands(NativeCommandRegistry commands, ScenarioRuntime vm)
        {
            RequireOpen();
            if (vm?.LoverScriptProcess?.Replay != 0 || !ReferenceEquals(vm.GameState, State))
                throw new InvalidOperationException("Deferred commands require the actual live ordinary process.");
            var process = vm.LoverScriptProcess;
            void Register(uint id, NativeCommandHandler handler) => commands.Register(id, c =>
            {
                RequireOpen();
                if (IsComplete || !ReferenceEquals(c.Runtime, vm) || !ReferenceEquals(vm.LoverScriptProcess, process))
                    throw new InvalidOperationException("Deferred commands belong to another VM.");
                return handler(c);
            }, replace: true);
            var lover = Progression.LoverMode;
            new LovePlusLoverRelationshipReadContext(lover, Progression.Relationship).Configure(commands);
            //4bc4c0 passes replay0 for controller7; only controller6 gets1.
            Register(3, _ => ScenarioCommandResult.Completed(0));
            Register(4, _ => ScenarioCommandResult.Completed(0));
            Register(129, _ => ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.TimeBandForHour(Clock.Hour)));
            Register(130, _ => ScenarioCommandResult.Completed(Clock.Hour < 5 || Clock.Hour >= 18 ? 1u : 0u));
            Register(141, _ => ScenarioCommandResult.Completed(0));
            LovePlusGirlsRoomQueryCommands.Configure(commands, vm, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                SharedMapPresent = true, SharedMapState = State, Lover = lover,
                Validate = () =>
                {
                    RequireOpen();
                    if (IsComplete || !ReferenceEquals(vm.LoverScriptProcess, process))
                        throw new InvalidOperationException("Deferred room queries belong to a retired Process.");
                }
            });
            LovePlusLoverOrdinaryReadQueries.Configure(commands, State, Progression);
            var calendar = new LovePlusLoverCalendar(Profile, Progression.ProfileConfessionDate, lover.GirlId);
            LovePlusLoverDateClockQueries.Configure(commands, Profile, Progression.ProfileConfessionDate, () => Clock,
                calendar, 1);
            LovePlusLoverFoodRecord.ConfigureRecipeCountQuery(commands);
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, ActionGrade);
            vm.LoverScriptProcess.CopyHomeActionMap(ActionMap);
            vm.LoverScriptProcess.ConfigureHomeActionMapQuery(commands);
            void ValidateWriters()
            {
                RequireOpen();
                if (IsComplete || !ReferenceEquals(vm.LoverScriptProcess, process))
                    throw new InvalidOperationException("Deferred state writer belongs to a retired Process.");
            }
            LovePlusFriendSpotVisitCommands.BindMapHost(vm, State, process.Replay,
                Clock, ActionGrade, true, false, ValidateWriters);
            LovePlusSpotMoodCommands.BindHost(vm, Clock, calendar, State, validate: ValidateWriters);
            LovePlusRelationshipStateWriteCommands.Configure(commands, vm,
                LovePlusRelationshipStateWriteCommands.ForProcess(vm, Progression, process.Replay, ValidateWriters, true, true));
            LovePlusRewardItemCommands.Configure(commands, vm, new LovePlusRewardItemCommands.Inputs
            {
                Replay = process.Replay, Inventory = LovePlusLoverItemSession.BoundInventory(vm) ?? lover.Inventory,
                Clock = () => vm.ScriptInputClock, Validate = ValidateWriters
            });
            LovePlusLoverRtcEventCommands.BindHistory(vm, ValidateWriters);
            LovePlusSharedFlagProcessOwners.BindProgression(vm, Progression, 0, process.Replay, ValidateWriters);
            LovePlusRelationshipParameterCommands.Configure(commands, vm, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = process.Replay, ContextMode = 0, Lover = lover, Friends = Progression.Relationship,
                PlayerState = State, PlayerAxes = Progression.FriendMode.MailCallbacks, Validate = ValidateWriters
            });
            LovePlusGiftInventoryCommands.Configure(commands, vm,
                LovePlusGiftInventoryCommands.ForProcess(vm, Progression, process.Replay, 0, 1, ValidateWriters));
        }

        public void Complete(ScenarioRuntime vm)
        {
            RequireOpen();
            if (completed != null || runtime == null || !ReferenceEquals(vm, runtime) || vm.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only this deferred root's actual END may complete it.");
            var diary = capture.Complete(vm) ?? throw new NotSupportedException(capture.UnavailableReason);
            var restored = activity.Complete();
            //Both outputs remain private until the durable publication boundary.
            Story.CommitLoverDiary(diary);
            completed = restored;
        }

        internal void MarkPublished() { RequireOpen(); if (!IsComplete || IsPublished) throw new InvalidOperationException(); IsPublished = true; }
        private void RequireOpen() { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDeferredEventSession)); }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; capture?.Dispose(); activity?.Dispose(); completed?.Dispose();
        }
    }
}
