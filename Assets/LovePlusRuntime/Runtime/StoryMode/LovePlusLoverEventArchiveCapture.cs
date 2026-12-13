using System;

namespace LovePlus.Scenario
{
    /// <summary>One ordinary RTM VM's unpublished daily capture. The existing
    /// scheduled checkpoint owns gameplay rollback and the final save boundary.</summary>
    public sealed class LovePlusLoverEventArchiveCapture : IDisposable
    {
        private readonly ScenarioRuntime runtime;
        private readonly NativeCommandRegistry commands;
        private readonly LovePlusLoverDiaryArchive diary;
        private readonly LovePlusLoverDiaryDay day;
        private readonly LovePlusLoverDateArchive archive;
        private readonly LovePlusLoverArchiveSummaryState.Entry summary;
        private readonly LovePlusLoverEventArchiveWriter writer;
        private readonly LovePlusLoverSchedulePlanSnapshot plan;
        private readonly DateTime clock;
        private readonly ulong token;
        private readonly byte subtype;
        private readonly LovePlusLoverDiaryContextSnapshot context;
        private readonly bool homeEvent, recordingSkipped;
        private readonly LovePlusLoverArchiveSummaryState.DeferredCapture deferredCapture;
        private readonly Func<uint, LovePlusCoordinateAppearance> appearance;
        private readonly Func<uint> lighting;
        private bool started, ended, disposed, published;
        private ScenarioAsyncTicket recordedQueryTicket;
        public string UnavailableReason { get; private set; }

        public LovePlusLoverEventArchiveCapture(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, DateTime clock, ulong token, byte subtype,
            LovePlusLoverDiaryContextSnapshot context, LovePlusLoverSchedulePlanSnapshot plan, int slot,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting, DateTime? recordingObservation = null)
            : this(runtime, commands, source, clock, token, subtype, context, plan, slot, appearance, lighting, false, recordingObservation ?? clock)
        { }

        //4b6658 type5 records all supported summary kinds except0/21/27;
        //4b60e4 commits it without touching any of the four action slots.
        public static bool CanRecordHomeEvent(LovePlusEventState selected) =>
            selected?.Type == 5 && selected.Token != 0 && selected.Subtype < 0x31 &&
            selected.Subtype != 0 && selected.Subtype != 21 && selected.Subtype != 27;

        public static LovePlusLoverEventArchiveCapture BeginHomeEvent(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, DateTime entryClock, DateTime recordingObservation, LovePlusEventState selected,
            LovePlusLoverDiaryContextSnapshot context, Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting)
        {
            if (!CanRecordHomeEvent(selected)) throw new ArgumentException("This Home event has no supported original record branch.");
            return new LovePlusLoverEventArchiveCapture(runtime, commands, source, entryClock, selected.Token,
                selected.Subtype, context, null, -1, appearance, lighting, true, recordingObservation);
        }

        /// <summary>Controller7 records the selected existing daily summary.
        /// Its caller still owns historical context/merge and gameplay rollback.</summary>
        public static LovePlusLoverEventArchiveCapture BeginSelectedDeferredEvent(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, LovePlusLoverArchiveSummaryState.Entry selected, ushort summaryIndex, ulong processToken,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting)
        {
            var selection = LovePlusLoverDeferredDiarySelection.Resolve(selected,
                source?.CaptureCurrentSnapshot()?.archive_summaries, summaryIndex);
            var day = LovePlusLoverDiaryDay.Restore(selection.SelectDay(source));
            return BeginDeferredEvent(runtime, commands, source, selection.Historical, day.Date,
                summaryIndex, processToken, appearance, lighting);
        }

        public static LovePlusLoverEventArchiveCapture BeginDeferredEvent(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, bool historical, DateTime ownerDate, ushort summaryIndex, ulong processToken,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting) =>
            new LovePlusLoverEventArchiveCapture(runtime, commands, source, historical, ownerDate, summaryIndex, processToken, appearance, lighting);

        private LovePlusLoverEventArchiveCapture(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, bool historical, DateTime date, ushort summaryIndex, ulong processToken,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.commands = commands ?? throw new ArgumentNullException(nameof(commands));
            this.appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));
            this.lighting = lighting ?? throw new ArgumentNullException(nameof(lighting));
            if (source == null || processToken == 0 || runtime.Status != ScenarioRuntimeStatus.Idle || runtime.LoverDateStageContext != null ||
                runtime.LoverScriptProcess?.Replay == 1)
                throw new ArgumentException("Deferred capture requires an unused live ordinary VM and actual Diary.");
            diary = source.Copy();
            day = !historical ? diary.RequireCurrent(date) :
                LovePlusLoverDiaryDay.Restore(diary.FindArchivedDay(date));
            if (day == null || !day.TryGetArchiveOwners(out var summaries, out _, out _))
                throw new NotSupportedException("The selected historical daily archive owners are unavailable.");
            var entry = summaries.Get(summaryIndex) ?? throw new ArgumentOutOfRangeException(nameof(summaryIndex));
            //The selected process token/clock can differ from this same-index
            //daily summary. Never infer the process input from the pending copy.
            token = processToken; subtype = entry.subtype.Value;
            context = LovePlusLoverDiaryDay.Copy(entry.context);
            deferredCapture = day.BeginDeferredCapture(summaryIndex);
            archive = deferredCapture.Archive;
            summary = deferredCapture.Summary;
            writer = new LovePlusLoverEventArchiveWriter(archive, () => LovePlusProcessSelectionLogCommands.IsEnabled(runtime));
            Attach();
        }

        private LovePlusLoverEventArchiveCapture(ScenarioRuntime runtime, NativeCommandRegistry commands,
            LovePlusLoverDiaryArchive source, DateTime clock, ulong token, byte subtype,
            LovePlusLoverDiaryContextSnapshot context, LovePlusLoverSchedulePlanSnapshot plan, int slot,
            Func<uint, LovePlusCoordinateAppearance> appearance, Func<uint> lighting, bool homeEvent, DateTime recordingObservation)
        {
            this.runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
            this.commands = commands;
            this.appearance = appearance ?? throw new ArgumentNullException(nameof(appearance));
            this.lighting = lighting ?? throw new ArgumentNullException(nameof(lighting));
            if (commands == null || context == null || source?.Current == null ||
                source.Current.Date != clock.Date || token == 0 ||
                (!homeEvent && (plan == null || slot < 0 || slot >= 4 || subtype == 1 || LovePlusLoverDiaryDay.DiaryGroup(subtype) == 0)) ||
                runtime.LoverDateStageContext != null || runtime.LoverScriptProcess?.Replay == 1 ||
                runtime.Status != ScenarioRuntimeStatus.Idle)
                throw new ArgumentException("An unused live ordinary RTM VM and actual same-day owners are required.");
            if (!homeEvent)
            {
                var selected = plan.slots?[slot]?.event_state;
                if (plan.active_slot != slot || selected == null || selected.type != 3 || selected.subtype != subtype ||
                    selected.token != token || selected.date != clock.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
                    throw new ArgumentException("Archive input does not belong to the selected RTM plan record.");
            }
            this.homeEvent = homeEvent;
            diary = source.Copy(); day = diary.RequireCurrent(clock);
            day.MarkEventRecording(LovePlusLoverArchiveSummaryState.EncodeClock(
                LovePlusLoverArchiveSummaryState.NormalizeObservedHour(recordingObservation)));
            if (!day.TryGetArchiveOwners(out _, out var pools, out var indices))
                throw new NotSupportedException("This old Diary has no original archive owners.");
            archive = pools;
            var root = indices.Length >= 18 ? ushort.MaxValue : archive.BeginRecord();
            //3aa040 catches its own capacity exceptions; Home ignores false
            //and continues with Day+c=1, without a pending summary.
            recordingSkipped = root == ushort.MaxValue;
            this.clock = clock; this.token = token; this.subtype = subtype;
            this.context = LovePlusLoverDiaryDay.Copy(context);
            this.plan = plan == null ? null : LovePlusLoverSchedulePlanState.Restore(plan).CaptureSnapshot();
            //The visible current-slot descriptor retains the selected Home clock
            //before loading. The observed Clock is normalized through732bec(8).
            if (!recordingSkipped) summary = LovePlusLoverArchiveSummaryState.CreateCaptured(
                LovePlusLoverArchiveSummaryState.EncodeClock(clock),
                LovePlusLoverArchiveSummaryState.EncodeClock(LovePlusLoverArchiveSummaryState.NormalizeObservedHour(recordingObservation)),
                subtype, root, 0, context);
            //Home binds Context+0 before3aa040. A declined new record retains
            //the actual old pool mode/cursor, including any enabled writer.
            writer = new LovePlusLoverEventArchiveWriter(archive, () => LovePlusProcessSelectionLogCommands.IsEnabled(runtime));
            Attach();
        }

        private void Attach()
        {
            //3f4180 sets30f for the present ordinary archive even in live
            //mode. Read the same owner/cursor: a writing pool keeps default1.
            LovePlusProcessSelectionLogCommands.BindArchiveReader(runtime, 1, null, initial =>
            {
                RequireBinding(runtime);
                archive.ReadCurrentWord(ref initial);
                return initial;
            }, () => RequireBinding(runtime));
            commands.Register(1165, c =>
            {
                RequireBinding(c.Runtime);
                return LovePlusProcessSelectionLogCommands.ExecuteToggle(c);
            }, replace: true);
            commands.CompatibilityFallbackApplied += OnFallback;
            runtime.ExecutionStarted += OnStart;
            runtime.NativeCommandExecuted += OnCommand;
            runtime.ExecutionResumed += OnResume;
            runtime.ExecutionCompleted += OnEnd;
        }

        private void RequireBinding(ScenarioRuntime value)
        {
            if (disposed || !ReferenceEquals(runtime, value))
                throw new InvalidOperationException("Ordinary archive callback belongs to a retired VM.");
        }

        private void OnStart(ScenarioObjectIr _, int selector, System.Collections.Generic.IReadOnlyList<uint> arguments)
        {
            RequireBinding(runtime);
            if (started || !runtime.ScriptWeather.HasValue)
                throw new InvalidOperationException("Ordinary capture needs one actual process start and weather.");
            started = true;
            writer.Start(token, runtime.ScriptWeather.Value, lighting(), LovePlusScriptProcessCommands.GetProcess(runtime)?.SceneWind);
        }

        private void OnCommand(NativeCommandContext c, ScenarioCommandResult result)
        {
            RequireBinding(c.Runtime);
            if (UnavailableReason != null) return;
            if (c.Operation.function_id == 43 && c.Arguments.Count >= 2)
                writer.Coordinate(c.RequireArgument(c.Arguments.Count - 2));
            else if ((c.Operation.function_id == 802 || c.Operation.function_id == 803) && c.Arguments.Count > 0)
                writer.AppendSelectedToken(result.ScriptCallToken);
            else if (c.Operation.function_id == 304)
                writer.AppendSelectedToken(runtime.CommandTalkScriptToken);
            else if (c.Operation.function_id == 181 && c.Arguments.Count > 0)
                writer.ChangeWeather(c.GameState.NativeWeather.DateWeather, lighting(), LovePlusScriptProcessCommands.GetProcess(runtime)?.SceneWind);
            else if (c.Arguments.Count > 0 && (c.Operation.function_id == 144 || c.Operation.function_id == 145 ||
                c.Operation.function_id == 203 || c.Operation.function_id == 206 || c.Operation.function_id == 315))
            {
                if (runtime.LoverOrdinaryEvents != null &&
                    runtime.LoverOrdinaryEvents.TryReadSelectedToken(checked((uint)c.Operation.function_id), out var selected))
                    writer.AppendSelectedToken(selected);
                else UnavailableReason = "Ordinary selected-token owner is not restored for command " + c.Operation.function_id + ".";
            }
            else if (c.Operation.function_id == 33 && c.Arguments.Count > 0 && c.RequireLastArgument() < 3)
            {
                var value = appearance(c.RequireLastArgument());
                if (value == null) throw new InvalidOperationException("The shown ordinary appearance was not prepared.");
                writer.Show(value.ToNativeDescriptor());
            }
            var native = checked((uint)c.Operation.function_id);
            if (LovePlusLoverEventArchiveQueries.Records(native))
            {
                //404a9c invokes404964 immediately after the native dispatcher,
                //before the ScriptProcess wait loop. Archive the native result,
                //never an unrelated menu argument or later host response.
                if (!result.IsSuspended || result.PreserveNativeReturnValue ||
                    result.Ticket.ResumeValueBinding == ScenarioResumeValueBinding.ArgumentSlot0)
                {
                    writer.RecordQuery(native, result.ReturnValue);
                    if (result.IsSuspended) recordedQueryTicket = result.Ticket;
                }
                else UnavailableReason = "A portable suspended archive query has no known original native result: " + native + ".";
            }
        }

        private void OnResume(ScenarioAsyncTicket ticket, uint value)
        {
            RequireBinding(runtime);
            //A suspended native's input is not a SceneData choice producer,
            //even when a portable adapter used a default choice ticket.
            if (ReferenceEquals(ticket, recordedQueryTicket)) { recordedQueryTicket = null; return; }
            if (ticket.Kind == ScenarioTicketKind.Choice &&
                (ticket.ChoiceListKind == ScenarioChoiceListKind.SceneData || LovePlusElectronicsOutingMenu.IsChoice(ticket)))
                writer.RecordChoice(value);
        }

        private void OnEnd(uint _, int steps) { ended = true; }

        private void OnFallback(NativeCommandContext context, NativeCommandCompatibilityFallback fallback)
        {
            RequireBinding(context.Runtime);
            UnavailableReason = "Ordinary capture encountered compatibility command " + fallback.FunctionId + ".";
        }

        public LovePlusLoverDiaryArchive Complete(ScenarioRuntime owner)
        {
            RequireBinding(owner);
            if (!started || !ended || published || owner.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only one actual ordinary root END can publish its archive.");
            if (UnavailableReason != null) { published = true; return null; }
            if (deferredCapture != null)
            {
                day.CommitDeferredCapture(deferredCapture);
                if (!ReferenceEquals(day, diary.Current)) diary.ReplaceArchivedDay(day);
                published = true;
                return diary.Copy();
            }
            if (recordingSkipped)
            {
                if (homeEvent) day.PublishUnindexedEventArchive(archive);
                else day.CommitExecutedEvent(clock, token, subtype, context, null, archive, plan);
                published = true; return diary.Copy();
            }
            summary.flags |= 0x02000000u;
            if (homeEvent)
            {
                if (!day.TryCommitCapturedSummary(summary, archive, out _))
                {
                    //3aa170 discards an unpublishable pending Summary but
                    //retains the actual typed-pool writes, with no daily index.
                    day.PublishUnindexedEventArchive(archive);
                }
            }
            else day.CommitExecutedEvent(clock, token, subtype, context, summary, archive, plan);
            published = true;
            return diary.Copy();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            deferredCapture?.Dispose();
            recordedQueryTicket = null;
            runtime.ExecutionStarted -= OnStart; runtime.NativeCommandExecuted -= OnCommand;
            runtime.ExecutionResumed -= OnResume; runtime.ExecutionCompleted -= OnEnd;
            commands.CompatibilityFallbackApplied -= OnFallback;
        }
    }
}
