using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Owns live ordinary DatePlay across consecutive stage VMs. All
    /// supplied game/progression owners must be transaction copies. The session
    /// never publishes a partial date or uses a stage number as proof of VM END.</summary>
    public sealed class LovePlusLoverDateSession : IDisposable
    {
        private readonly LovePlusLoverDateStageResolver stages;
        private readonly LovePlusLoverDateEventResolver events;
        private readonly Func<int, DateTime, bool> specialSpot;
        private readonly LovePlusPlayerProfile profile;
        private readonly LovePlusLoverRecipeMenuBank recipeMenuBank;
        private ScenarioRuntime activeRuntime;
        private LovePlusLoverDatePresentationRecording presentationRecording;
        private uint activeStage;
        private bool stageEnded, disposed;
        private readonly byte[] entryQualifications;
        //3abf3c zeros Date+32e..33d even without an ordinary Diary owner.
        private readonly ushort[] transientDateParameters = new ushort[8];
        public LovePlusPlayerProfile Profile => profile;
        public ScenarioGameState State { get; }
        public LovePlusProgressionState Progression { get; }
        public LovePlusLoverDateEntryContext Entry { get; }
        public LovePlusLoverCalendar Calendar { get; }
        public LovePlusLoverDatePreparation Preparation { get; }
        public LovePlusLoverDateOutfit Outfit { get; }
        public LovePlusLoverDateScriptState Date => Preparation.ScriptState;
        public LovePlusLoverDateEvaluationState Evaluation { get; } = new LovePlusLoverDateEvaluationState();
        public LovePlusLoverDateMailRequests MailRequests { get; }
        public LovePlusLoverDateStageContext CurrentStage { get; private set; }
        public bool AtReturnBoundary { get; private set; }
        public int CompletedStages { get; private set; }
        public bool ReturnCompleted { get; private set; }
        public LovePlusLoverDateArchiveCapture Archive { get; private set; }
        public LovePlusLoverAccessoryConversation AccessoryConversation => Date.LiveProcess?.AccessoryConversation;
        public LovePlusPhotographySession Photography { get; private set; }
        public LovePlusPhotographySession StoryCamera => CurrentStage?.Process.Replay == 0 &&
            activeStage >= 2 && activeStage <= 38 ? Photography : null;
        public LovePlusLoverDateTalkSession Talk { get; private set; }
        public LovePlusLoverFoodMenuSession FoodMenu { get; private set; }
        public LovePlusLoverFoodManagerState FoodManager { get; private set; }
        public LovePlusFoodInputSession FoodInput { get; private set; }
        public LovePlusLoverHerNameSession HerNameConversation { get; private set; }
        public LovePlusLoverPlayerNameSession PlayerNameConversation { get; private set; }

        public void BeginArchive(byte[] initialFashionDescriptor)
            => BeginArchive(initialFashionDescriptor, null, null, null, null);

        public void BeginArchive(byte[] initialFashionDescriptor, LovePlusLoverDiaryArchive entryDiary,
            LovePlusLoverDiaryContextSnapshot entryContext, ulong? summaryClock, ulong? summaryObservedClock)
        {
            RequireOpen();
            if (Entry.IsSkip || Archive != null || activeRuntime != null || CompletedStages != 0)
                throw new InvalidOperationException("Archive capture must begin once before the first date VM.");
            //4b39f8/4b3e94 sets the main task's context+6c to1.
            Archive = new LovePlusLoverDateArchiveCapture(this, initialFashionDescriptor, 1, entryQualifications,
                entryDiary, entryContext, summaryClock, summaryObservedClock);
        }

        public sealed class ReturnResult
        {
            public ushort ArchiveEvent { get; internal set; }
            public bool HasReplayDiary { get; internal set; }
            public LovePlusLoverDateOutfitCompletion.Result Outfit { get; internal set; }
            public LovePlusLoverDateParentReturn.TelephoneManager Telephone { get; internal set; }
        }

        //3b07d4's ordinary live branch. These are still transaction copies:
        //the caller publishes only after every owner and final presentation
        //cleanup has succeeded. An incomplete return invalidates this session.
        public ReturnResult CompleteReturn(LovePlusLoverDateArchiveCapture archive,
            LovePlusLoverDateParentReturn.TelephoneManager telephone, byte equipment)
            => CompleteReturn(archive, telephone, equipment, null);

        internal ReturnResult CompleteSkipReturn(LovePlusLoverAppointmentState appointments,
            LovePlusLoverDateParentReturn.TelephoneManager telephone, byte equipment)
            => CompleteReturn(null, telephone, equipment, appointments);

        private ReturnResult CompleteReturn(LovePlusLoverDateArchiveCapture archive,
            LovePlusLoverDateParentReturn.TelephoneManager telephone, byte equipment,
            LovePlusLoverAppointmentState skipAppointments)
        {
            RequireOpen();
            var ownsReturn = Entry.IsSkip ? skipAppointments?.HasDate == true :
                archive != null && archive.BelongsTo(this);
            if (!AtReturnBoundary || ReturnCompleted || !ownsReturn || telephone == null)
                throw new InvalidOperationException("A completed ordinary date and its entry/archive/telephone owners are required.");
            try
            {
                State.WriteBitFlag(0x0400039a, 0);
                var archived = ushort.MaxValue;
                if (archive != null && !archive.TryStoreReturn(Preparation.SelectedGrades, Preparation.Biorhythm,
                    out archived, out var unavailable)) throw new InvalidOperationException(unavailable);
                Preparation.ApplyRemainingAbility();
                var statistics = new LovePlusLoverStatisticsState(State);
                //MainDateTask4b39f8→4b3e94 explicitly sets context+6c / host+b0.
                statistics.RecordDateResult(Evaluation.Grade, !Entry.IsSkip);
                var outfit = Outfit.CompleteOrdinaryWithDisplay(!Entry.IsSkip, equipment);
                var lover = Progression.LoverMode;
                statistics.ApplyReturnAppearance(lover.Appearance);
                var mail = new LovePlusLoverMailDateEffects(State);
                if (!mail.RecordDateVisits(Date.CaptureLocationVisits().CaptureSnapshot()))
                    throw new InvalidOperationException("Original mail visit counter is unavailable in this save.");
                mail.ClearDateReplyState(Progression.FriendMode.Communications.Mail);
                if (Entry.IsSkip) skipAppointments.MarkDateExecuted();
                else lover.Appointments.MarkDateExecuted(new LovePlusLoverSharedStock(State, lover.Inventory));
                var returnedTelephone = new LovePlusLoverDateParentReturn(State).CompleteDate(telephone, Date, Evaluation.Grade);
                new LovePlusQuestOutcomeHistory(State).RecordDateReturn(Date, Evaluation);
                new LovePlusLoverDateArchiveHistory(State).RecordDateReturn(Date);
                MailRequests.StoreInGameState(State);
                ReturnCompleted = true;
                return new ReturnResult { ArchiveEvent = archived, HasReplayDiary = archive?.HasPublishedDailySummary == true,
                    Outfit = outfit, Telephone = returnedTelephone };
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public LovePlusLoverDateSession(ScenarioGameState transactionState,
            LovePlusProgressionState transactionProgression, LovePlusPlayerProfile profile,
            LovePlusLoverDateEntryContext entry, LovePlusFriendConditionDatabase database,
            LovePlusLoverDateMailRequests mailRequests, Func<int, DateTime, bool> specialSpotQuery,
            LovePlusLoverRecipeMenuBank recipeMenuBank = null)
            : this(transactionState, transactionProgression, profile, entry, database, mailRequests,
                id => transactionProgression.LoverMode.Inventory.ReadDateAccessoryOwnership(id), specialSpotQuery, recipeMenuBank)
        {
        }

        public LovePlusLoverDateSession(ScenarioGameState transactionState,
            LovePlusProgressionState transactionProgression, LovePlusPlayerProfile profile,
            LovePlusLoverDateEntryContext entry, LovePlusFriendConditionDatabase database,
            LovePlusLoverDateMailRequests mailRequests, Func<int, bool> ownsSpecialItem,
            Func<int, DateTime, bool> specialSpotQuery, LovePlusLoverRecipeMenuBank recipeMenuBank = null)
        {
            State = transactionState ?? throw new ArgumentNullException(nameof(transactionState));
            Progression = transactionProgression ?? throw new ArgumentNullException(nameof(transactionProgression));
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            if (entry.DateType < 0 || entry.DateType > 3) throw new ArgumentOutOfRangeException(nameof(entry));
            if (profile == null || database == null || ownsSpecialItem == null || specialSpotQuery == null)
                throw new ArgumentNullException();
            this.profile = profile;
            this.recipeMenuBank = recipeMenuBank;
            var lover = Progression.LoverMode;
            if (!lover.IsActive || !lover.CharacterType.HasValue || lover.Inventory == null)
                throw new InvalidOperationException("Date session requires its actual Lover owners.");
            MailRequests = mailRequests ?? throw new InvalidOperationException("The normal mail request bank is unavailable.");
            var archiveHistory = new LovePlusLoverDateArchiveHistory(State);
            archiveHistory.TryQualifications(entry.ExecutedAt, out entryQualifications);
            specialSpot = specialSpotQuery;
            Calendar = new LovePlusLoverCalendar(profile, Progression.ProfileConfessionDate, lover.GirlId);
            if (!LovePlusLoverWeatherResolver.TryResolveDateEntry(entry.ExecutedAt, entry.ScheduledAt,
                Calendar.ForcedSunny(entry.ExecutedAt), out var weather, out var wind))
                throw new InvalidOperationException("Original date weather is unavailable.");
            State.NativeWeather.date = weather;
            State.NativeWeather.ChangeWeather(weather.Weather);
            State.NativeWeather.ChangeWind(wind);
            //Must capture charm before the preparation selector consumes ability.
            Outfit = LovePlusLoverDateOutfit.PrepareOrdinary(State, lover, entry, ownsSpecialItem);
            Preparation = LovePlusLoverDatePreparation.CreateOrdinary(State, lover.Inventory, profile,
                Progression.ProfileConfessionDate, entry, Calendar);
            archiveHistory.Append(3, LovePlusLoverDateStageRules.Clock.FromDateTime(entry.ExecutedAt), true);
            stages = new LovePlusLoverDateStageResolver(database);
            events = new LovePlusLoverDateEventResolver(database, State.ReadBitFlag);
        }

        public ulong ResolveNextToken()
        {
            RequireOpen();
            if (activeRuntime != null) throw new InvalidOperationException("Complete the active stage before selecting another script.");
            if (AtReturnBoundary) return 0;
            // Minigames are excluded from this release; follow original 0x3b20f4 / 0x3b0c58
            // post-minigame transitions (stage 12 -> 13, stage 21 -> 22) without aborting.
            if (Date.Stage == 12) Date.SetPart(13);
            else if (Date.Stage == 21) Date.SetPart(22);
            var token = stages.Resolve(Progression.LoverMode.GirlId,
                Progression.LoverMode.CharacterType.Value, Date.Stage);
            if (token == 0) throw new InvalidOperationException("No original script exists for this date stage.");
            return token;
        }

        public void BindStage(NativeCommandRegistry commands, ScenarioRuntime runtime,
            Func<uint, ScenarioCommandResult> preparationSelector,
            Action<LovePlusLoverDateRainyMapSelection> showMap,
            Action<IReadOnlyList<short>> setSpotLabels, LovePlusLoverFreeTimeSession freeTime,
            LovePlusLoverScriptProcessState process = null,
            Action<LovePlusLoverDateCoordinate.PreparedOutfit> presentOutfit = null,
            Func<uint, LovePlusCoordinateAppearance> visibleAppearance = null,
            Func<uint> lighting = null,
            Action<LovePlusLoverAccessoryConversation> showAccessoryMenu = null,
            Func<LovePlusLoverHerNameSession, ScenarioCommandResult> showHerNameMenu = null,
            Action<int, string> setConversationText = null,
            Func<LovePlusLoverPlayerNameSession, ScenarioCommandResult> showPlayerNameMenu = null,
            LovePlusLoverDayState currentDay = null,
            Action<LovePlusLoverFoodMenuSession> showFoodMenu = null,
            Action<LovePlusLoverFoodManagerState> loadFoodResources = null,
            Action<LovePlusLoverFoodManagerState> showFoodset = null,
            Func<ulong> foodInputClock = null, Action<uint> foodInputSound = null,
            Action<uint> photographyCamera = null, Action<LovePlusPhotographySession> preparePhotography = null,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitPhotography = null, Action closePhotography = null,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitPhotographyReady = null, Action resetPhotographyBackground = null, Action<LovePlusPhotographyStudio> photographyStudio = null,
            Func<bool, IReadOnlyList<int>, ScenarioCommandResult> showMediaSelection = null, Action<uint> playMediaMusic = null,
            Func<LovePlusLoverFoodMenuSession, ScenarioAsyncTicket> createFoodMenuWait = null,
            Func<ScenarioCommandResult> registeredGiftSelector = null,
            Func<ScenarioCommandResult> registeredAbilitySelector = null,
            Func<uint, LovePlusCoordinateAppearance> accessoryAppearance = null,
            Func<ScenarioAsyncTicket> createAccessoryWait = null,
            Func<int?> umbrellaBackground = null,
            Func<uint, bool> fashionLocked = null)
        {
            RequireOpen();
            if (AtReturnBoundary || activeRuntime != null || runtime == null || !ReferenceEquals(runtime.GameState, State))
                throw new InvalidOperationException("Date stage binding does not belong to this idle transaction.");
            if ((visibleAppearance == null) != (lighting == null))
                throw new ArgumentException("Date recording needs both visible appearance and actual lighting.");
            activeRuntime = runtime;
            try
            {
                var lover = Progression.LoverMode;
                activeStage = Date.Stage;
                var visits = Date.CaptureLocationVisits();
                LovePlusLoverDateLocationVisitHost.BeforeStageScript(activeStage, (short)Date.Destination,
                    Entry, new LovePlusLoverStatisticsState(State), visits,
                    activeStage == 11 && Date.Destination == 305 ?
                        LovePlusLoverBeachArrival.Prepare(State, Date, Entry, Outfit) : null);
                Date.StoreLocationVisits(visits);
                CurrentStage = LovePlusLoverDateStageCommands.Configure(commands, runtime, Date,
                    Evaluation, Entry, lover, Calendar, Progression.FriendMode.MailCallbacks,
                    Progression.Relationship, outfit: Outfit, showRainyMap: showMap,
                    setSpotLabels: setSpotLabels, freeTime: freeTime, process: process, mailRequests: MailRequests,
                    presentOutfit: presentOutfit, visibleAppearance: visibleAppearance, fashionLocked: fashionLocked);
                if (Entry.IsSkip)
                {
                    commands.Register(140, c =>
                    {
                        var selected = Preparation.AbilitySelected ? Preparation.SelectedGrades : null;
                        var girl = c.Arguments.Count == 0 ? 0u : c.RequireLastArgument();
                        return ScenarioCommandResult.Completed(LovePlusLoverDateArrivalRules.Skip(
                            selected?[0] ?? 0, selected?[1] ?? 0, girl));
                    }, replace: true);
                }
                commands.Register(859, c =>
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(c.Runtime, runtime))
                        throw new InvalidOperationException("Spot mood query belongs to an expired Date stage.");
                    return LovePlusSpotMoodCommands.Execute(c);
                }, replace: true);
                Date.ConfigureMediaCommands(commands, Progression.LoverMode.Inventory);
                var mediaRelationships = new LovePlusLoverRelationshipReadContext(lover, Progression.Relationship);
                LovePlusLoverDateMediaCommands.Configure(commands, Date, lover.Inventory, mediaRelationships.CharacterType,
                    CurrentStage.Process.Replay, showMediaSelection, playMediaMusic);
                LovePlusVisibleFashionQueries.Configure(commands, visibleAppearance);
                //RTM Date owns no task6c; entering Date releases the separate L+ host.
                LovePlusLoverDateUmbrellaQuery.Configure(commands, runtime, Date,
                    accessoryAppearance ?? visibleAppearance, () => false, observedBackground: umbrellaBackground);
                LovePlusLoverDateClockQueries.Configure(commands,profile,Progression.ProfileConfessionDate,
                    () => new DateTime((int)CurrentStage.Clock.year,CurrentStage.Clock.month,
                        CurrentStage.Clock.day,CurrentStage.Clock.hour,CurrentStage.Clock.minute,CurrentStage.Clock.second),
                    Calendar, Entry.IsSkip ? (byte)0 : (byte)1);
                Photography ??= new LovePlusPhotographySession(State, new LovePlusLoverSharedStock(State, Progression.LoverMode.Inventory));
                //Active Date begins after original Standby state12 clears app+c0.
                //This binding is not suitable for the independent Standby task.
                Photography.BindPoseOwners(girl => girl == (uint)lover.GirlId
                        ? (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value,lover.Feeling.Value)
                        : (uint)LovePlusGirlFeelingRules.Level(Progression.Relationship(girl).CharacterType,Progression.Relationship(girl).Feeling),
                    () => runtime.ScriptBackground,id => Date.CheckDateEffect(unchecked((int)id)) ? 1 : 0,false);
                Photography.BindFeedbackPersonality(girl => LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl,
                    girl == lover.GirlId
                    ? lover.CharacterType ?? throw new InvalidOperationException("Photography personality is unknown.")
                    : Progression.Relationship((uint)girl).CharacterType) - 1);
                Photography.BindFeedbackDate(Date.ReadPhotographyLoadedRecordCount);
                var photographyStage = CurrentStage;
                var storyCamera = StoryCamera;
                if (storyCamera?.HasCameraWork == true && !storyCamera.HasSceneFilm)
                    storyCamera.InitializeDateFilm();
                void ValidatePhotography(NativeCommandContext c)
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(c.Runtime, runtime) ||
                        !ReferenceEquals(c.GameState, State) || !ReferenceEquals(CurrentStage, photographyStage) ||
                        !ReferenceEquals(runtime.LoverDateStageContext, photographyStage) || photographyStage.IsDisposed ||
                        photographyStage.IsCommandExecutionRetired || photographyStage.Process.Kvs.IsDisposed ||
                        runtime.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted)
                        throw new InvalidOperationException("Photography command belongs to a retired Date stage.");
                }
                Photography.Configure(commands,
                    photographyCamera ?? (_ => throw new NotSupportedException("Photography has no actual camera presentation.")),
                    preparePhotography ?? (_ => throw new NotSupportedException("Photography has no actual task presentation.")),
                    waitPhotography ?? (_ => throw new NotSupportedException("Photography has no actual input host.")),
                    closePhotography ?? (() => { }), waitPhotographyReady, resetPhotographyBackground, photographyStudio,
                    ValidatePhotography);
                Photography.ConfigureStoryCameraCommands(commands, ValidatePhotography, storyCamera != null,
                    photographyStage.Process.Replay != 0, runtime);
                if (FoodMenu == null)
                    FoodMenu = new LovePlusLoverFoodMenuSession(State, lover.Wallet, CurrentStage.Clock,
                        skill => Date.CheckDateEffect(unchecked((int)skill)) ? 1 : 0,
                        showFoodMenu ?? (_ => throw new NotSupportedException("Food selection has no presentation host.")));
                else FoodMenu.SetProcessClock(CurrentStage.Clock);
                FoodMenu.BindProcessKvs(runtime.ProcessKvs);
                FoodMenu.Configure(commands, createFoodMenuWait);
                if (FoodManager == null)
                    FoodManager = new LovePlusLoverFoodManagerState(lover.Inventory, (uint)lover.GirlId,
                        loadFoodResources ?? (_ => throw new NotSupportedException("Food resources have no load host.")),
                        showFoodset ?? (_ => throw new NotSupportedException("Food models have no presentation host.")),
                        () => FoodMenu.ClearProcessResult(), recipeMenuBank: recipeMenuBank);
                FoodManager.Configure(commands, runtime);
                LovePlusFoodDrawCommands.BindProcessOwners(runtime, lover, runtime.GameState);
                LovePlusLoverFoodTextCommands.Configure(commands, setConversationText, runtime: runtime);
                FoodManager.BindRecipeMenuTextSlots(setConversationText);
                FoodInput = new LovePlusFoodInputSession(foodInputClock ?? (() => unchecked((ulong)(
                    System.Diagnostics.Stopwatch.GetTimestamp() * (1000000000.0 / System.Diagnostics.Stopwatch.Frequency)))),
                    foodInputSound);
                FoodInput.BindProcessKvs(runtime.ProcessKvs);
                FoodInput.Configure(commands, runtime);
                LovePlusProcessKvsCommands.ConfigureDefault(commands);
                LovePlusLoverFoodSession.Register(commands);
                if (currentDay != null)
                {
                    var foodSession = new LovePlusLoverFoodSession(LovePlusRenewalDateContext.Clock(this),
                        currentDay.ElapsedDays, () => runtime.ScriptBackground, () => Date.Hunger);
                    foodSession.BindCookingOwners(() => (uint)lover.GirlId, lover.Inventory);
                    LovePlusLoverFoodSession.Attach(runtime, foodSession);
                }
                LovePlusLoverEventGiftSelection.ConfigureDate(commands, lover.Inventory, profile,
                    () => LovePlusRenewalDateContext.Clock(this), Date.IsReplay);
                // DateHost copies its real-time flag to ScriptProcess+e5; +e4 is zero.
                commands.Register(399, _ => ScenarioCommandResult.Completed(
                    LovePlusLoverMonthlyAnniversary.Evaluate(LovePlusRenewalDateContext.Clock(this),
                        Progression.ProfileConfessionDate ?? throw new NotSupportedException("Monthly anniversary requires the saved confession date."),
                        realTime: !Entry.IsSkip, friendMode: false)), replace: true);
                LovePlusLoverDateAvailability.Configure(commands,
                    () => LovePlusLoverDateAvailability.FamilyAtHome(Entry.RequirementClock, profile,
                        Progression.ProfileConfessionDate, (DayOfWeek?)Entry.SkipWeekday));
                LovePlusLoverDatePreferences.Configure(commands, Outfit, lover, visibleAppearance, CurrentStage.Process.Replay);
                AccessoryConversation.Configure(commands, lover, accessoryAppearance ?? visibleAppearance, showAccessoryMenu,
                    CurrentStage.Process.Replay, Outfit.SynchronizeAppearanceChanges, createAccessoryWait);
                if (HerNameConversation == null)
                    HerNameConversation = new LovePlusLoverHerNameSession(State, lover,
                        LovePlusFriendMailTextCatalog.LoadFromResources(), setConversationText);
                HerNameConversation.Configure(commands, showHerNameMenu ?? (_ =>
                    throw new NotSupportedException("Calling-name conversation has no selection presentation host.")));
                if (PlayerNameConversation == null)
                    PlayerNameConversation = new LovePlusLoverPlayerNameSession(State, lover, profile,
                        LovePlusFriendMailTextCatalog.LoadFromResources(), setConversationText);
                PlayerNameConversation.Configure(commands, showPlayerNameMenu ?? (_ =>
                    throw new NotSupportedException("Player-name conversation has no selection presentation host.")));
                if (activeStage == 1)
                    Preparation.Configure(commands, runtime, Entry.ExecutedAt, preparationSelector,
                        registeredGiftSelector, registeredAbilitySelector);
                var conditions = new LovePlusLoverDateConditionContext(runtime, CurrentStage, Date,
                    lover, Calendar, Progression.Relationship, specialSpot);
                LovePlusLoverDateEventCommands.Configure(commands, runtime, Date, conditions, events);
                if (Talk == null) Talk = new LovePlusLoverDateTalkSession(State, lover, Date);
                //203 uses the complete3f1d9c snapshot, as task74 does. The four
                //location-event queries above only cover a narrower predicate set.
                var talkInput = new LovePlusLoverDreamProgressionInput(Progression, conditions.ConditionDate,
                    bitFlagsAvailable: true, byteFlagsAvailable: true, spotCountsAvailable: true,
                    scenarioState: State, playerProfile: profile, weatherAvailable: true, currentDay: currentDay)
                    { NativeClockTime = Entry.ExecutedAt, IsFriendContext = false };
                Talk.Configure(commands, new LovePlusLoverCallingConditionContext(State, talkInput,
                    () => runtime.ScriptBackground, conditions.ConditionDate, profile, lover), runtime);
                ushort ReadTransientParameter(uint index) => index < 8 ? transientDateParameters[index] : (ushort)0;
                void WriteTransientParameter(uint index, ushort value)
                {
                    if (index < 8) transientDateParameters[index] = value;
                }
                if (Archive != null)
                    Archive.Configure(commands);
                else
                    LovePlusLoverDateArchiveCapture.ConfigureTransientDateCommands(commands, Date,
                        new LovePlusLoverStatisticsState(State),
                        ReadTransientParameter, WriteTransientParameter);
                new LovePlusLoverGiftSession(State, lover, () => CurrentStage.Clock, lover.Inventory).Configure(commands);
                var writerStage = CurrentStage;
                runtime.BindScriptInputs(new DateTime((int)writerStage.Clock.year, writerStage.Clock.month,
                    writerStage.Clock.day, writerStage.Clock.hour, writerStage.Clock.minute,
                    writerStage.Clock.second, writerStage.Clock.millisecond), profile);
                void ValidateStateWriters()
                {
                    RequireOpen();
                    if (!ReferenceEquals(activeRuntime, runtime) || !ReferenceEquals(CurrentStage, writerStage) ||
                        writerStage.IsDisposed || !ReferenceEquals(runtime.LoverDateStageContext, writerStage))
                        throw new InvalidOperationException("Date state writer belongs to a retired stage.");
                }
                LovePlusFoodProgressionCommands.BindProcess(runtime, ValidateStateWriters);
                //The RTM Date Context inherits Home C3 and its private record.
                //Skip inherits its own C3, whose +90 is explicitly absent.
                //No1046 call is added here: stage11 has its separate original
                //location producer, and each script invocation remains real.
                LovePlusRelationshipStateWriteCommands.Configure(commands, runtime,
                    LovePlusRelationshipStateWriteCommands.ForProcess(runtime, Progression,
                        writerStage.Process.Replay, ValidateStateWriters, true, !Entry.IsSkip));
                LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
                {
                    Replay = writerStage.Process.Replay,
                    Inventory = LovePlusLoverItemSession.BoundInventory(runtime) ?? lover.Inventory,
                    Clock = () => runtime.ScriptInputClock, Validate = ValidateStateWriters
                });
                LovePlusGiftInventoryCommands.Configure(commands, runtime,
                    LovePlusGiftInventoryCommands.ForProcess(runtime, Progression, writerStage.Process.Replay,
                        0, Entry.IsSkip ? (byte)0 : (byte)1, ValidateStateWriters));
                if (visibleAppearance != null)
                    presentationRecording = new LovePlusLoverDatePresentationRecording(runtime, Date, visibleAppearance, lighting,
                        commands, () => Talk.CafeToken);
                //Preparation replaces133/134 and Skip replaces140 after the
                //shared stage binding. Seal these final production handlers.
                LovePlusLoverDateFlowCommands.Seal(commands, runtime, CurrentStage, Date, ValidateStateWriters,
                    retireOnRootEnd: true);
                stageEnded = false;
                runtime.ExecutionCompleted += OnStageEnded;
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private void OnStageEnded(uint returnValue, int steps) => stageEnded = true;

        public void CompleteStage(ScenarioRuntime runtime)
        {
            RequireOpen();
            if (!ReferenceEquals(runtime, activeRuntime) || !stageEnded || runtime.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("A suspended, failed, or unrelated VM cannot complete a date stage.");
            if (activeStage == 1) Preparation.CompletePreparation(Progression.LoverMode);
            //3f46f8 end-process ->3f3f1c ->440120 sends Food message2a,
            //even when the script did not explicitly issue565. A nested
            //callee return is not a process boundary. Retain the reusable
            //manager/recipe cache and eight Food KVS keys;3f0e90 separately
            //removes FoodInput's six keys. Only565 unregisters Food's eight.
            FoodManager?.ReleaseProcessPresentation();
            AccessoryConversation?.RetireMenu();
            runtime.ExecutionCompleted -= OnStageEnded;
            presentationRecording?.Dispose();
            presentationRecording = null;
            CurrentStage.Dispose();
            FoodInput?.Dispose(); FoodInput = null;
            CurrentStage = null;
            activeRuntime = null;
            CompletedStages++;
            AtReturnBoundary = !LovePlusLoverDateStageResolver.HasNextStage(Date.Stage);
        }

        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverDateSession)); }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var process = Date.LiveProcess ?? CurrentStage?.Process ?? activeRuntime?.LoverScriptProcess;
            Photography?.RetireNativeGyroOwner();
            FoodMenu?.Dispose();
            FoodManager?.Dispose();
            FoodInput?.Dispose();
            HerNameConversation?.Destroy();
            PlayerNameConversation?.Destroy();
            if (activeRuntime != null) activeRuntime.ExecutionCompleted -= OnStageEnded;
            presentationRecording?.Dispose();
            presentationRecording = null;
            CurrentStage?.Dispose();
            CurrentStage = null;
            LovePlusProcessKvsCommands.RetireProcess(process);
            Date.LiveProcess = null;
            activeRuntime = null;
        }
    }
}
