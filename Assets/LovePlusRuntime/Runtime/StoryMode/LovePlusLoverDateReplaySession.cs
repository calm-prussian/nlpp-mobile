using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Read-only DateHost replay: real archived owners and recorded
    /// event calls, isolated from the player's current progression. The caller
    /// retains the archive reader; Date stage processes never receive it.</summary>
    public sealed class LovePlusLoverDateReplaySession : IDisposable
    {
        private readonly LovePlusLoverDateStageResolver stages;
        private readonly ScenarioGameStateSnapshot baseline;
        private ScenarioRuntime activeRuntime;
        private bool ended, disposed, initialFashionPresented;
        private LovePlusCoordinateAppearance recordedAppearance;
        private long choiceTicket;
        private uint choiceValue;
        private uint environment;
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public LovePlusLoverDateArchiveReplayData Data { get; }
        public LovePlusLoverDateScriptState Date => Data.Date;
        public LovePlusLoverDateEvaluationState Evaluation => Data.Evaluation;
        public LovePlusLoverDateEntryContext Entry => Data.Entry;
        public LovePlusLoverCalendar Calendar { get; }
        public LovePlusLoverDateStageContext CurrentStage { get; private set; }
        public byte ContextReplay { get; }
        public byte ScriptOrigin { get; }
        public uint Lighting { get; private set; }
        public int CompletedStages { get; private set; }
        public bool AtReturnBoundary { get; private set; }
        public bool UsesSharedProcessRandom { get; }
        public event Action<LovePlusLoverDateArchiveReplayData.RecordedEvent> RecordPrepared;

        public LovePlusLoverDateReplaySession(ScenarioGameState archivedState,
            LovePlusProgressionState archivedProgression, LovePlusLoverDateArchiveReplayData data,
            LovePlusFriendConditionDatabase database, byte contextReplay, byte scriptOrigin,
            ScenarioRandomStream processRandom = null)
        {
            if (archivedState == null || archivedProgression == null || data == null || database == null)
                throw new ArgumentNullException();
            if (contextReplay != 1 || !data.Date.IsReplay || !data.Evaluation.IsReplay || data.Date.Stage != 0)
                throw new InvalidOperationException("An unused restored Date and its actual replay mode are required.");
            var lover = archivedProgression.LoverMode;
            if (lover == null || !lover.IsActive || lover.GirlId != data.GirlId || !lover.CharacterType.HasValue ||
                lover.Inventory == null || archivedProgression.FriendMode == null)
                throw new NotSupportedException("The archived relationship and script owners are unavailable.");
            //Do not substitute the current player's abilities for a missing
            //recorded context. Validate before creating any temporary writes.
            for (var axis = 0; axis < 4; axis++)
                if (!archivedState.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility((uint)axis), out var raw) ||
                    raw != unchecked((uint)data.ArchivedContext.OriginalAbilityValues[axis]))
                    throw new NotSupportedException("Archived player abilities do not match the recorded Date context.");
            baseline = archivedState.CaptureSnapshot();
            State = ScenarioGameState.FromSnapshot(baseline);
            //40f044 and other real replay queries still consume8a8348.
            //3ae698 restores abilities/flags, never the process RNG words.
            UsesSharedProcessRandom = processRandom != null;
            if (UsesSharedProcessRandom) State.BindRandomStream(processRandom);
            Progression = LovePlusLoverDiaryReplayContext.CopyProgressionForArchiveReplay(archivedProgression);
            Data = data; ContextReplay = contextReplay; ScriptOrigin = scriptOrigin;
            stages = new LovePlusLoverDateStageResolver(database);
            Calendar = new LovePlusLoverCalendar(data.ArchivedContext.ReplayProfile,
                Progression.ProfileConfessionDate, data.GirlId);
            for (var axis = 0; axis < 4; axis++)
                new LovePlusPlayerAbilityState(State).Set(axis, data.ReplayAbilityValues[axis]);
            //Original3b0078 restores these three flags from the recorded bytes
            //at Date+437 plus6/9/13, not from the current player.
            State.WriteBitFlag(0x04000026, unchecked((uint)Date.GetArchiveFlag(6)));
            State.WriteBitFlag(0x0400063a, unchecked((uint)Date.GetArchiveFlag(9)));
            State.WriteBitFlag(0x04000027, unchecked((uint)Date.GetArchiveFlag(13)));
            State.NativeWeather.date = new LovePlusNativeDateWeatherState
                { baseline = data.ReplayBaselineWeather, selected = data.InitialWeather, special = true };
            environment = data.RecordedEnvironment460;
            Date.SetPart(1); //3b157c after3b0078, shared by actual live/replay DateHost.
        }

        public ulong ResolveNextToken()
        {
            RequireOpen();
            if (activeRuntime != null) throw new InvalidOperationException("The active replay stage has not ended.");
            if (AtReturnBoundary) return 0;
            if (Date.Stage == 12) Date.SetPart(13);
            else if (Date.Stage == 21) Date.SetPart(22);
            var token = stages.Resolve(Data.GirlId, Progression.LoverMode.CharacterType.Value, Date.Stage);
            if (token == 0) throw new InvalidOperationException("No original script exists for this replay stage.");
            return token;
        }

        public void BindStage(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Action<uint, LovePlusCoordinateAppearance> presentAppearance, Action<uint> presentLighting,
            LovePlusLoverScriptProcessState process = null, Action<IReadOnlyList<short>> setSpotLabels = null,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance = null,
            Action<int, int> setGiftName = null, LovePlusScriptGlobalInputs globalInputs = null,
            Action<uint, LovePlusCoordinateAppearance> initializeFashion = null,
            Func<uint, LovePlusCoordinateAppearance> accessoryAppearance = null,
            Func<ScenarioAsyncTicket> createAccessoryWait = null,
            Func<int?> umbrellaBackground = null)
        {
            RequireOpen();
            if (commands == null || runtime == null || presentAppearance == null || presentLighting == null)
                throw new ArgumentNullException();
            if (AtReturnBoundary || activeRuntime != null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("Replay stage does not belong to this idle session.");
            if (process != null && process.Replay != 1)
                throw new InvalidOperationException("DateHost replay starts ScriptProcess with replay byte1.");
            //3b1a94 clears the actual Process+4c before DateHost playback.
            //Do not clear/dispose a caller's ordinary archive reader to fit it.
            if ((process ?? Date.LiveProcess)?.HasArchiveReader == true)
                throw new InvalidOperationException("DateHost replay process must not carry an ordinary archive reader.");
            activeRuntime = runtime; ended = false; choiceTicket = 0;
            try
            {
                CurrentStage = LovePlusLoverDateStageCommands.Configure(commands, runtime, Date, Evaluation,
                    Entry, Progression.LoverMode, Calendar, Progression.FriendMode.MailCallbacks,
                    Progression.Relationship, scriptReplay: 1,
                    process: process ?? Date.LiveProcess ??
                        new LovePlusLoverScriptProcessState(1, contextClockMode: Data.ContextClockMode),
                    setSpotLabels: setSpotLabels,
                    visibleAppearance: visibleAppearance);
                runtime.LoverScriptProcess = CurrentStage.Process;
                CurrentStage.Process.SetSceneWind(Data.InitialWind ?? 0u);
                var replayStage = CurrentStage;
                LovePlusLoverDateUmbrellaQuery.Configure(commands, runtime, Date,
                    accessoryAppearance ?? visibleAppearance, () => false, observedBackground: umbrellaBackground,
                    bindWeatherQuery: false);
                replayStage.Process.AccessoryConversation.Configure(commands, Progression.LoverMode,
                    accessoryAppearance ?? visibleAppearance, show: null, replay: replayStage.Process.Replay,
                    createRegisteredWait: createAccessoryWait);
                LovePlusReplaySelectSkipCommands.Bind(runtime, new LovePlusReplaySelectSkipCommands.Inputs
                {
                    Replay = replayStage.Process.Replay, ArchivePresent = false,
                    Validate = () =>
                    {
                        RequireOpen();
                        if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, replayStage) ||
                            replayStage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, replayStage) ||
                            !ReferenceEquals(runtime.LoverScriptProcess, replayStage.Process))
                            throw new InvalidOperationException("Replay selection skip belongs to its actual DateHost stage.");
                    }
                });
                Register(commands, runtime, 1082, LovePlusReplaySelectSkipCommands.Execute);
                runtime.BindScriptInputs(StageTime(), Data.ArchivedContext.ReplayProfile);
                LovePlusRelationshipStateWriteCommands.Bind(runtime,
                    LovePlusRelationshipStateWriteCommands.ForProcess(runtime, Progression, replayStage.Process.Replay,
                        () => { RequireOpen(); if (!ReferenceEquals(activeRuntime, runtime) || replayStage.IsDisposed)
                            throw new InvalidOperationException("Date replay writers have retired."); }));
                LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
                {
                    Replay = replayStage.Process.Replay, Inventory = LovePlusLoverItemSession.BoundInventory(runtime) ?? Progression.LoverMode.Inventory,
                    Clock = () => runtime.ScriptInputClock,
                    Validate = () => { RequireOpen(); if (!ReferenceEquals(activeRuntime, runtime) || replayStage.IsDisposed)
                        throw new InvalidOperationException("Date replay reward owner has retired."); }
                });
                LovePlusGiftInventoryCommands.Configure(commands, runtime,
                    LovePlusGiftInventoryCommands.ForProcess(runtime, Progression, replayStage.Process.Replay, 0, Data.ContextClockMode,
                        () => { RequireOpen(); if (!ReferenceEquals(activeRuntime, runtime) || replayStage.IsDisposed)
                            throw new InvalidOperationException("Date replay gift owner has retired."); }));
                Data.ConfigureCommands(commands);
                Register(commands, runtime, 859, LovePlusSpotMoodCommands.Execute);
                //3f1aa4/3f2b7c cannot produce a token in replay1 without+4c.
                //Unrelated global weather history is not this process owner.
                foreach (var native in new uint[] { 802, 803 })
                    Register(commands, runtime, native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count));
                // Date diary replay has no restored FoodComu task host.
                foreach (var native in new uint[] { 533, 534, 535 })
                    Register(commands, runtime, native, _ => throw new NotSupportedException(
                        "Date diary replay has no restored FoodComu input host: " + native));
                Register(commands, runtime, 3, LovePlusScriptProcessCommands.ExecuteModeQuery);
                Register(commands, runtime, 4, _ => ScenarioCommandResult.Completed(
                    (replayStage.Process.ContextClockMode ?? Data.ContextClockMode) == 0 ? 1u : 0u));
                //Replay3e9af0 consumes recorded choices regardless of315;
                //only the live record branch tests this byte.
                Register(commands, runtime, 1165, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count));
                Register(commands, runtime, 819, _ => ScenarioCommandResult.Completed(
                    LovePlusLoverDateAvailability.FamilyAtHome(Entry.RequirementClock,
                        Data.ArchivedContext.ReplayProfile, Progression.ProfileConfessionDate, (DayOfWeek)Data.NativeWeekday)));
                Register(commands, runtime, 1120, LovePlusLoverDateAvailability.ExecuteSwimming);
                Register(commands, runtime, 399, LovePlusGiftInventoryCommands.Execute);
                LovePlusLoverDateClockQueries.Configure(commands, Data.ArchivedContext.ReplayProfile,
                    Progression.ProfileConfessionDate, () => StageTime(), Calendar, Data.ContextClockMode);
                //Original3f55cc mode gates execute before the live state
                //writers. Isolation alone cannot replace those gates: a write
                //could change a later branch inside this same replay. In
                //particular, 886 must not reapply the book's cooking effect.
                foreach (var native in new uint[] { 75, 76, 78, 80, 81, 84, 87, 89,
                    94, 95, 97, 99, 100, 101, 102, 103, 119, 120, 124, 822, 886, 901, 1081 })
                    Register(commands, runtime, native, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count));
                //The actual ItemMaster/category6 owner is present.1004 only
                //classifies signed16 IDs; unknown ownership is not a blocker.
                Register(commands, runtime, 1004, LovePlusGiftInventoryCommands.Execute);
                //Queries still compute against this private Date Process;
                //the eight writers keep their exact replay1 arity gate.
                foreach (var native in LovePlusFoodProgressionCommands.Ids)
                    Register(commands, runtime, native, LovePlusFoodProgressionCommands.Execute);
                LovePlusFoodProgressionCommands.BindProcess(runtime, () =>
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, replayStage) || replayStage.IsDisposed)
                        throw new InvalidOperationException("Date replay cooking commands have retired.");
                });
                LovePlusFoodSelectionCommands.Bind(runtime, globalInputs, () =>
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, replayStage) || replayStage.IsDisposed)
                        throw new InvalidOperationException("Date replay food queries have retired.");
                });
                foreach (var native in LovePlusFoodSelectionCommands.Ids)
                    Register(commands, runtime, native, LovePlusFoodSelectionCommands.Execute);
                if (globalInputs != null)
                    LovePlusLoverObentoCommands.Bind(runtime, globalInputs, () =>
                    {
                        RequireOpen();
                        if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, replayStage) || replayStage.IsDisposed)
                            throw new InvalidOperationException("Date replay obento queries have retired.");
                    });
                Register(commands, runtime, 660, LovePlusLoverObentoCommands.Execute);
                foreach (var native in new uint[] { 570, 571, 661 })
                    Register(commands, runtime, native, LovePlusFoodDrawCommands.Execute);
                foreach (var native in new uint[] { 762, 763 })
                    Register(commands, runtime, native, LovePlusLoverFoodTextCommands.Execute);
                Register(commands, runtime, 967, c =>
                {
                    if (LovePlusItemNameTextCommands.TryGetBoundInputs(c.Runtime, out _))
                        return LovePlusItemNameTextCommands.Execute(c);
                    var count = c.Arguments.Count;
                    if (count < 3) return ScenarioCommandResult.Completed((uint)count);
                    var category = unchecked((byte)c.RequireArgument(count - 2));
                    if (category >= 7) return ScenarioCommandResult.Completed((uint)count);
                    if (category != 6)
                        throw new NotSupportedException("Date diary replay has no item name owner for category " + category);
                    //4018d4 validates the full item ID before reading category6's TRB0404 row.
                    //This presentation write is also performed in replay1, without consuming the gift.
                    var item = c.RequireArgument(count - 3);
                    if (item < 513)
                    {
                        if (setGiftName == null) throw new NotSupportedException("Date diary replay has no gift text scope.");
                        setGiftName(unchecked((byte)c.RequireLastArgument()), (int)item);
                    }
                    return ScenarioCommandResult.Completed((uint)count);
                });
                //822 is gated by replay1;823 reads this Date's original
                //ushort parameter4, never the current saved room counter.
                Register(commands, runtime, 823, _ => ScenarioCommandResult.Completed(Data.ReadParameter(4)));
                LovePlusLoverReplayCommandRules.ConfigureMovie(commands, c =>
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(c.Runtime, runtime))
                        throw new InvalidOperationException("Replay command belongs to an expired stage.");
                });
                Register(commands, runtime, 1024, _ => ScenarioCommandResult.Completed(Date.ReadLoadedRecordCount()));
                Register(commands, runtime, 1025, c => ScenarioCommandResult.Completed(
                    RecordedBackground(c.Arguments.Count == 0 ? 0u : c.RequireLastArgument())));
                Register(commands, runtime, 1026, c =>
                {
                    var index = c.Arguments.Count == 0 ? 0u : c.RequireLastArgument();
                    if (index >= 8) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                    //Unused original records are constructed zero-token slots.
                    if (index >= Data.RecordedEvents.Count) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                    var item = Data.RecordedEvents[(int)index];
                    if (item.Token == 0) return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
                    if (item.Weather <= 3) runtime.ScriptWeather = item.Weather;
                    LovePlusScriptProcessCommands.GetProcess(runtime)?.SetSceneWind(item.Wind ?? 0u);
                    Lighting = item.Lighting;
                    recordedAppearance = DecodeFashion(item.FashionDescriptor);
                    Date.SeekRecordedChoice(item.ChoiceCursor);
                    presentLighting(Lighting);
                    RequireActivePlaybackStage();
                    RecordPrepared?.Invoke(item);
                    RequireActivePlaybackStage();
                    return ScenarioCommandResult.CallingScript(item.Token, (uint)c.Arguments.Count);
                });
                void RequireActivePlaybackStage()
                {
                    RequireOpen();
                    if (ended || replayStage.IsDisposed || runtime.Status == ScenarioRuntimeStatus.Faulted ||
                        !ReferenceEquals(CurrentStage, replayStage) || !ReferenceEquals(activeRuntime, runtime))
                        throw new InvalidOperationException("Replay presentation retired the active stage.");
                }
                //3f0764 replay without +4c returns token0. DateHost deliberately
                //clears +4c before each stage; never reselect a live event here.
                Register(commands, runtime, 144, LovePlusLoverDateEventCommands.ExecuteWithoutDateResolver);
                void ValidateTalk(NativeCommandContext c)
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(c.Runtime, runtime) ||
                        !ReferenceEquals(c.GameState, State) || !ReferenceEquals(CurrentStage, replayStage) ||
                        !ReferenceEquals(runtime.LoverDateStageContext, replayStage) || replayStage.IsDisposed ||
                        !ReferenceEquals(runtime.LoverScriptProcess, replayStage.Process) || replayStage.Process.Kvs.IsDisposed)
                        throw new InvalidOperationException("The archived Date conversations belong to a retired stage.");
                }
                LovePlusStoryTalkCommands.ConfigureEmptyCafeAndMove(commands, ValidateTalk);
                commands.Register(205, c =>
                {
                    ValidateTalk(c);
                    return ScenarioCommandResult.Completed(0);
                }, replace: true);
                if (!commands.TryGetHandler(33, out var show))
                    throw new InvalidOperationException("The replay has no character presentation command.");
                Register(commands, runtime, 33, c =>
                {
                    if (c.Arguments.Count > 0 && c.RequireLastArgument() < 3 && recordedAppearance != null)
                        presentAppearance(c.RequireLastArgument(), recordedAppearance.Copy());
                    return show(c);
                });
                if (!initialFashionPresented)
                {
                    if (Date.GetArchiveFlag(5) != 0) (initializeFashion ?? presentAppearance)((uint)Data.GirlId, DecodeFashion(Data.InitialFashionDescriptor));
                    initialFashionPresented = true;
                }
                //3adb80 only mutates the Date environment when evening2 meets
                //rain2/3; recorded1026 overrides only this process's lighting.
                if (environment == 2 && State.NativeWeather.date.Weather >= 2 && State.NativeWeather.date.Weather <= 3)
                    environment = 1;
                Lighting = environment;
                presentLighting(Lighting);
                LovePlusLoverDateFlowCommands.Seal(commands, runtime, CurrentStage, Date, () =>
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, replayStage))
                        throw new InvalidOperationException("Date replay flow belongs to its active stage.");
                }, retireOnRootEnd: true);
                runtime.ExecutionCompleted += OnEnded;
            }
            catch { Dispose(); throw; }
        }

        public uint RecordedBackground(uint index) => Date.ReadRecordedBackground(index);

        //The original Date branch reads choices for scene-data lists only.
        //Native menus have separate owner-specific replay contracts.
        public bool TryReadChoice(ScenarioAsyncTicket ticket, out uint value)
        {
            RequireOpen(); value = 0;
            if (activeRuntime == null || activeRuntime.Status != ScenarioRuntimeStatus.Suspended ||
                !ReferenceEquals(ticket, activeRuntime.PendingTicket))
                throw new InvalidOperationException("Only the active replay wait can consume a choice.");
            if (ticket.Kind != ScenarioTicketKind.Choice || ticket.ChoiceListKind != ScenarioChoiceListKind.SceneData)
                return false;
            if (choiceTicket == ticket.Id) { value = choiceValue; return true; }
            var saved = Date.ReadRecordedChoice(ContextReplay);
            value = saved == 0 ? 1u : saved; //3e9af0 normalizes the saved zero to1.
            if (!ticket.HasValidChoiceCount || ticket.ChoiceResultEncoding != ScenarioChoiceResultEncoding.OneBased || value > ticket.Payload)
                throw new FormatException("Recorded choice is outside the actual replay candidate list.");
            choiceTicket = ticket.Id; choiceValue = value;
            return true;
        }

        public void CompleteStage(ScenarioRuntime runtime)
        {
            RequireOpen();
            if (!ReferenceEquals(activeRuntime, runtime) || !ended || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only the completed top-level replay VM can finish its stage.");
            runtime.ExecutionCompleted -= OnEnded;
            CurrentStage.Dispose(); CurrentStage = null; activeRuntime = null;
            recordedAppearance = null; choiceTicket = 0; CompletedStages++;
            AtReturnBoundary = !LovePlusLoverDateStageResolver.HasNextStage(Date.Stage);
        }

        private DateTime StageTime()
        {
            var c = CurrentStage.Clock;
            return new DateTime((int)c.year, c.month, c.day, c.hour, c.minute, c.second, c.millisecond);
        }
        private void OnEnded(uint value, int steps) => ended = true;
        private void Register(NativeCommandRegistry commands, ScenarioRuntime runtime, uint id, NativeCommandHandler handler)
            => commands.Register(id, c => { RequireOpen();
                if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(c.Runtime, runtime))
                    throw new InvalidOperationException("Replay command belongs to an expired stage.");
                return handler(c); }, replace: true);
        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateReplaySession)); }

        public static LovePlusCoordinateAppearance DecodeFashion(byte[] descriptor)
        {
            if (descriptor?.Length != 0x3c) throw new FormatException("A complete archived Fashion descriptor is required.");
            short Short(int offset) => unchecked((short)(descriptor[offset] | descriptor[offset + 1] << 8));
            var result = new LovePlusCoordinateAppearance();
            for (var slot = 0; slot < 4; slot++)
            { result.Cloth[slot] = Short(12 + slot * 4); result.Variants[slot] = descriptor[14 + slot * 4]; }
            for (var slot = 0; slot < 3; slot++) result.GeneratedItems[slot] = Short(0x1c + slot * 2);
            for (var slot = 0; slot < 7; slot++) result.Items[slot] = Short(0x22 + slot * 2);
            result.Hair = Short(0x30); result.HairVariant = unchecked((ushort)Short(0x32));
            for (var i = 0; i < 3; i++) result.Color[i] = descriptor[0x34 + i];
            result.SuntanMode = descriptor[0x37]; result.SuntanStrength = descriptor[0x38]; result.ColorKind = descriptor[0x39];
            return result;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (activeRuntime != null)
            {
                activeRuntime.ExecutionCompleted -= OnEnded;
                if (activeRuntime.Status != ScenarioRuntimeStatus.Completed && activeRuntime.Status != ScenarioRuntimeStatus.Faulted)
                    activeRuntime.ReportExternalFailure(new OperationCanceledException("Date diary replay was retired."));
            }
            CurrentStage?.Dispose(); CurrentStage = null;
            LovePlusProcessKvsCommands.RetireProcess(Date.LiveProcess);
            Date.LiveProcess = null;
            activeRuntime = null; recordedAppearance = null; RecordPrepared = null;
            //Original3ae698 restores the temporary ability/flags. This private
            //copy can additionally discard every script write at replay exit.
            State.RestoreSnapshot(baseline, restoreRandomState: !UsesSharedProcessRandom);
        }
    }
}
