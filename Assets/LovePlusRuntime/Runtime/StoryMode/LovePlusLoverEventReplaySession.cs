using System;
using System.Collections.Generic;

namespace LovePlus.Scenario
{
    /// <summary>Home controller6 / ExecEventReplay. One ordinary ScriptProcess
    /// consumes its private linked archive directly; there is no DatePlay.</summary>
    public sealed class LovePlusLoverEventReplaySession : IDisposable
    {
        private readonly LovePlusLoverDiaryReplayContext context;
        private readonly LovePlusLoverDateArchiveReader reader;
        private readonly ScenarioGameStateSnapshot baseline;
        private readonly byte? homeActionGrade;
        private readonly short? homeActionMap;
        private readonly object fashionManagerOwner;
        private readonly HashSet<ushort> events = new HashSet<ushort>();
        private ScenarioRuntime runtime;
        private LovePlusFoodInputSession foodInputQueries;
        private bool foodInputConsumer;
        private Action<uint> presentLighting;
        private bool started, ended, completed, disposed, shown;
        private int wordCount;
        private uint choiceIndex;
        private long choiceTicket;
        private uint choiceValue;
        public ScenarioGameState State => context.State;
        public LovePlusProgressionState Progression => context.Progression;
        public LovePlusPlayerProfile Profile => context.ReplayProfile;
        public DateTime Clock => context.SceneClock;
        public ulong RootToken { get; }
        public byte ScriptOrigin { get; }
        public LovePlusLoverScriptProcessState Process { get; private set; }
        public LovePlusLoverFoodManagerState FoodManager { get; private set; }
        public LovePlusFoodInputSession FoodInput => foodInputConsumer ? foodInputQueries : null;
        public LovePlusProcessKvsWait FoodKvs { get; private set; }
        public uint Lighting { get; private set; }
        public ulong CafeToken { get; private set; }
        public ulong MoveToken { get; private set; }
        public ulong WalkingToken { get; private set; }
        public bool IsComplete => completed;
        public bool UsesSharedProcessRandom { get; }
        //4b99b4 writes Context+98=0 even for controller6, then3f46d8
        //copies it to Process+e4. Replay+298 is an independent byte.
        public byte FashionDisplayContextGirlMode => 0;
        public object FashionDisplayManagerOwner
        {
            get
            {
                RequireOpen();
                return fashionManagerOwner ?? throw new NotSupportedException(
                    "Ordinary replay has no borrowed Home Fashion manager lifetime.");
            }
        }

        public void RequireFashionDisplayBinding(ScenarioRuntime owner)
        {
            RequireBinding(owner);
            if (runtime == null || Process == null || !ReferenceEquals(owner.LoverScriptProcess, Process))
                throw new InvalidOperationException("Ordinary replay Fashion belongs to its actual bound Process.");
            _ = FashionDisplayManagerOwner;
        }

        public uint ResolveFashionDisplayGirl()
        {
            RequireFashionDisplayBinding(runtime);
            var relationship = Progression.LoverMode;
            if (relationship.NativeMode != 2) return uint.MaxValue;
            if (!relationship.HasNativeRecord)
                throw new NotSupportedException("Ordinary replay current Lover record is unknown.");
            return unchecked((uint)relationship.GirlId);
        }

        public LovePlusLoverEventReplaySession(LovePlusLoverDiaryReplayContext context,
            LovePlusLoverDateArchiveReader reader, byte scriptOrigin, byte? homeActionGrade = null, short? homeActionMap = null,
            object fashionManagerOwner = null, ScenarioRandomStream processRandom = null)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));
            this.reader = reader ?? throw new ArgumentNullException(nameof(reader));
            var root = reader.ReadEvent();
            if (root == null || root.token == 0)
                throw new FormatException("An actual nonzero ordinary archive root is required.");
            if (context.Progression.LoverMode?.IsActive != true)
                throw new NotSupportedException("The applied ordinary replay relationship is unavailable.");
            RootToken = root.token; ScriptOrigin = scriptOrigin;
            this.homeActionGrade = homeActionGrade;
            this.homeActionMap = homeActionMap;
            this.fashionManagerOwner = fashionManagerOwner;
            //490/491 consume the original global8a8348 stream. Neither
            //4b3260's backup nor4b5740's restore includes its four words.
            UsesSharedProcessRandom = processRandom != null;
            if (UsesSharedProcessRandom) State.BindRandomStream(processRandom);
            baseline = State.CaptureSnapshot();
            events.Add(reader.CurrentEvent);
        }

        public void Bind(NativeCommandRegistry commands, ScenarioRuntime value,
            Action<uint, LovePlusCoordinateAppearance> presentAppearance, Action<uint> lighting,
            Action<LovePlusLoverFoodManagerState> loadFood = null, Action<LovePlusLoverFoodManagerState> showFood = null,
            Func<ulong> foodInputClock = null, Action<uint> foodInputSound = null,
            Func<NativeCommandContext, LovePlusLoverObentoInput> obentoInput = null,
            LovePlusLoverRecipeMenuBank recipeMenuBank = null, LovePlusScriptGlobalInputs globalInputs = null)
        {
            RequireOpen();
            if (commands == null || value == null || presentAppearance == null || lighting == null)
                throw new ArgumentNullException();
            if (runtime != null || value.Status != ScenarioRuntimeStatus.Idle ||
                !ReferenceEquals(value.GameState, State) || value.LoverDateStageContext != null ||
                value.LoverScriptProcess != null)
                throw new InvalidOperationException("Ordinary replay requires one unused VM and its private state.");
            runtime = value; presentLighting = lighting;
            // 0x4b99b4 initializes Home Context+0x98 = 0, Context+0x99 = 1 (copied to Process+0xe5 by 0x3f46d8).
            Process = new LovePlusLoverScriptProcessState(1, archiveReplay: reader, contextClockMode: 1);
            Process.CopyHomeActionMap(homeActionMap);
            Process.Configure(commands, c => RequireBinding(c.Runtime));
            runtime.LoverScriptProcess = Process;
            LovePlusProcessSelectionLogCommands.BindArchiveReader(runtime, 1, reader, ReadWord,
                () => RequireBinding(value));
            LovePlusReplaySelectSkipCommands.Bind(runtime, new LovePlusReplaySelectSkipCommands.Inputs
            {
                Replay = Process.Replay, ArchivePresent = true, ArchiveReader = reader,
                ReadPrimaryWord = ReadWord, Validate = () =>
                {
                    RequireBinding(value);
                    if (!ReferenceEquals(value.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Replay selection skip belongs to its bound ordinary Process.");
                }
            });
            Register(commands, 1082, LovePlusReplaySelectSkipCommands.Execute);
            runtime.BindScriptInputs(Clock, Profile);
            runtime.SpotVisitContext = new LovePlusFriendSpotVisitContext(
                new LovePlusOriginalCalendarDate(Clock.Year, Clock.Month, Clock.Day, LovePlusOriginalCalendarDateSeed.Id),
                mode: 1, lover: Progression.LoverMode, nativeDateContextPresent: false);
            new LovePlusLoverRelationshipReadContext(Progression.LoverMode, Progression.Relationship).Configure(commands);
            Register(commands, 90, _ => ScenarioCommandResult.Completed((uint)Progression.LoverMode.GirlId));
            Register(commands, 96, c => ScenarioCommandResult.Completed(c.Arguments.Count == 0 ? 0u :
                ReadAbility(c.RequireLastArgument())));
            Register(commands, 129, _ => ScenarioCommandResult.Completed((uint)LovePlusLoverTelephoneRules.TimeBandForHour(Clock.Hour)));
            Register(commands, 130, _ => ScenarioCommandResult.Completed(Clock.Hour < 5 || Clock.Hour >= 18 ? 1u : 0u));
            Register(commands, 746, c => LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, 746));
            Register(commands, 962, c => LovePlusLightweightQueryCommands.TryExecuteBound(c, 962, out var bound)
                ? bound : ScenarioCommandResult.Completed(LovePlusLightweightQueryCommands.AbilityPointTotal(
                    axis => LovePlusLightweightQueryCommands.ReadAbilityAxis(State, axis))));
            Register(commands, 972, LovePlusLoverGiftEffects.ExecuteScoreQuery);
            LovePlusLoverOrdinaryReadQueries.Configure(commands, State, Progression);
            LovePlusLoverFoodRecord.ConfigureRecipeCountQuery(commands);
            LovePlusLoverPledgeState.ConfigureSelectionQuery(commands);
            //Controller6 retains Home's common Map.355 executes this query
            //before the existing typed archive callback replaces its result;
            //372 is never a recorded query and reads the applied Lover style.
            LovePlusGirlsRoomQueryCommands.Configure(commands, runtime, new LovePlusGirlsRoomQueryCommands.Inputs
            {
                SharedMapPresent = true, SharedMapState = State, Lover = Progression.LoverMode,
                Validate = () =>
                {
                    RequireBinding(value);
                    if (!ReferenceEquals(value.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Replay room queries cannot borrow another Process.");
                }
            });
            //3ac40c reads only the independent Date singleton; controller6
            //does not own it, and Date destruction explicitly clears it.
            Register(commands, 141, _ => ScenarioCommandResult.Completed(0));
            // Home controller6 omits the transient camera. Execute the original
            // absent-owner query before the shared typed archive overrides it.
            foreach (var id in new uint[] { 522, 1103, 1104, 1105 })
                Register(commands, id, c => ScenarioCommandResult.Completed((uint)c.Arguments.Count));
            Register(commands, 1106, _ => ScenarioCommandResult.Completed(0));
            Register(commands, 1107, _ => ScenarioCommandResult.Completed(0));
            //4b99b4 constructs the actual Home context:98=0,99=1. The
            //summary overlay does not replace those mode bytes with Date data.
            Register(commands, 3, _ => ScenarioCommandResult.Completed(1));
            Register(commands, 4, _ => ScenarioCommandResult.Completed(0));
            //401a48 reads one word through3a3b38, including a terminal word.
            //It does not use the prefetched secondary list for SceneData choices.
            Register(commands, 1054, LovePlusProcessSelectionLogCommands.ExecuteRead);
            new LovePlusSkipLocationChoice().ConfigureLocation(commands, Clock, () => runtime.ScriptBackground);
            var calendar = new LovePlusLoverCalendar(Profile, Progression.ProfileConfessionDate,
                Progression.LoverMode.GirlId);
            LovePlusLoverDateClockQueries.Configure(commands, Profile, Progression.ProfileConfessionDate,
                () => Clock, calendar, 1);
            LovePlusSpotMoodCommands.BindHost(runtime, Clock, calendar, State, validate: () => RequireBinding(value));
            Register(commands, 859, LovePlusSpotMoodCommands.Execute);
            LovePlusTravelTicketValidity.Configure(commands, () => Clock, 1,
                validate: c => RequireBinding(c.Runtime));
            LovePlusLoverRtcEventCommands.BindHistory(runtime, () => RequireBinding(value));
            //Home's C0 owner is present in the original manager. A caller
            //without the output service must not silently write generic KVS.
            if (runtime.ItemSpriteProcess == null)
                foreach (var id in new uint[] { 348, 349, 351, 352 })
                    Register(commands, id, c => throw new NotSupportedException("Ordinary replay requires its ItemSpriteProcess output owner."));
            FoodManager = new LovePlusLoverFoodManagerState(Progression.LoverMode.Inventory, (uint)Progression.LoverMode.GirlId,
                loadFood ?? (_ => throw new NotSupportedException("Replay Food resources have no actual load consumer.")),
                showFood ?? (_ => throw new NotSupportedException("Replay Foodset has no actual output consumer.")),
                () => { }, includeMenuResultKey: true, recipeMenuBank: recipeMenuBank); //No ShopSequence is opened by this ordinary owner.
            FoodManager.Configure(commands, runtime);
            LovePlusFoodDrawCommands.BindProcessOwners(runtime, Progression.LoverMode, runtime.GameState);
            LovePlusLoverObentoCommands.Configure(commands, obentoInput, c => RequireBinding(c.Runtime));
            //3efbec constructs Process+188 as absent. Home's Context memcpy
            //does not populate it; only533 creates taskcb. Keep unsupported
            //production commands strict rather than creating a task on query.
            foodInputConsumer = foodInputClock != null;
            foodInputQueries = new LovePlusFoodInputSession(foodInputClock ??
                (() => throw new NotSupportedException("Ordinary result queries have no input clock.")), foodInputSound, replay: 1);
            foodInputQueries.BindProcessKvs(runtime.ProcessKvs);
            if (foodInputConsumer) foodInputQueries.Configure(commands, runtime);
            else foodInputQueries.ConfigureResultQueries(commands, runtime);
            //The old portable533 only writes a saved native cache; it cannot
            //create this process's real taskCB or provide its input consumer.
            if (!foodInputConsumer)
                Register(commands, 533, _ => throw new NotSupportedException(
                    "Ordinary replay FoodInput task creation has no bound presentation/input consumer."));
            FoodKvs = LovePlusProcessKvsCommands.WaitForProcess(runtime);
            FoodKvs.Configure(commands, runtime);
            LovePlusLoverFoodSession.ConfigureMenuQueries(commands, Clock.Month);
            LovePlusLoverHomeActionGrade.ConfigureQuery(commands, homeActionGrade);
            LovePlusFriendSpotVisitCommands.BindMapHost(runtime, State, Process.Replay,
                Clock, homeActionGrade, true, false, () => RequireBinding(value));
            Process.ConfigureHomeActionMapQuery(commands);
            //3f9790 reads Process+70/Context+24/shared+10 -> counter+38.
            //3a8804 does not overlay this owner: use the private current
            //Progression copy, not SceneClock/confession or Clock+24 days.
            Register(commands, 402, _ =>
            {
                var counter = Progression.LoginDayCounter;
                return ScenarioCommandResult.Completed(counter.IsAvailable ? counter.Value : 0u);
            });
            LovePlusLoverReplayCommandRules.Configure(commands, c => RequireBinding(c.Runtime));
            Register(commands, 1165, LovePlusProcessSelectionLogCommands.ExecuteToggle);
            foreach (var id in new uint[] { 144, 145, 304, 315, 802, 803 })
            {
                var native = id;
                Register(commands, native, c => Select(c, native));
            }

            void RegisterTalk(uint native, NativeCommandHandler handler) => Register(commands, native, c =>
            {
                if (!ReferenceEquals(c.GameState, State) || !ReferenceEquals(c.Runtime.LoverScriptProcess, Process) ||
                    c.Runtime.LoverDateStageContext != null || Process.Kvs.IsDisposed)
                    throw new InvalidOperationException("Archived conversations belong to the bound ordinary Process.");
                return handler(c);
            });
            RegisterTalk(203, c => Select(c, 203));
            RegisterTalk(204, c => Call(CafeToken, c));
            RegisterTalk(205, _ => ScenarioCommandResult.Completed(
                LovePlusLoverCallingTalkResolver.IsNameChange(CafeToken) ? 1u : 0u));
            RegisterTalk(206, c => Select(c, 206));
            RegisterTalk(207, c => Call(MoveToken, c));
            RegisterTalk(208, _ => ScenarioCommandResult.Completed(MoveToken == 0 ? 0u : 1u));
            Register(commands, 305, _ => ScenarioCommandResult.Completed(
                LovePlusFriendModeNativeRules.CommandTalkGirl(runtime.CommandTalkScriptToken)));
            Register(commands, 306, c => Call(runtime.CommandTalkScriptToken, c));
            Register(commands, 316, c => Call(WalkingToken, c));
            if (!commands.TryGetHandler(33, out var show))
                throw new InvalidOperationException("Ordinary replay has no character presenter.");
            Register(commands, 33, c =>
            {
                if (c.Arguments.Count > 0 && c.RequireLastArgument() < 3)
                {
                    //3ebb1c: first33 reads this node; subsequent33 advance.
                    if (!shown || NextEvent())
                    {
                        //7284f8:FFFF is an explicit no-override descriptor.
                        //Keep this invocation's normal coordinate preparation.
                        var semantic = reader.ReadDescriptor();
                        if (semantic != null) presentAppearance(c.RequireLastArgument(), DecodeAppearance(semantic));
                    }
                    shown = true;
                }
                return show(c);
            });
            if (!commands.TryGetHandler(181, out var weather))
                throw new InvalidOperationException("Ordinary replay has no weather command.");
            Register(commands, 181, c =>
            {
                var result = weather(c);
                if (c.Arguments.Count > 0 && Process.ArchiveSelectionReadEnabled &&
                    runtime.ScriptWeather <= 3 && NextEvent()) ApplyEnvironment();
                return result;
            });
            //404a9c runs the native dispatcher before404964 overwrites its
            //result. Retain actual side effects and original replay gates.
            LovePlusRelationshipStateWriteCommands.Bind(runtime,
                LovePlusRelationshipStateWriteCommands.ForProcess(runtime, Progression, Process.Replay,
                    () => RequireBinding(value), true, true));
            LovePlusRewardItemCommands.Configure(commands, runtime, new LovePlusRewardItemCommands.Inputs
            {
                Replay = Process.Replay, Inventory = LovePlusLoverItemSession.BoundInventory(runtime) ?? Progression.LoverMode.Inventory,
                Clock = () => runtime.ScriptInputClock, Validate = () => RequireBinding(value)
            });
            LovePlusSharedFlagProcessOwners.BindProgression(runtime, Progression, 0, Process.Replay, () => RequireBinding(value));
            LovePlusRelationshipParameterCommands.Configure(commands, runtime, new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = 0, Lover = Progression.LoverMode,
                Friends = Progression.Relationship, PlayerState = State, PlayerAxes = Progression.FriendMode.MailCallbacks,
                Validate = () => RequireBinding(value)
            });
            LovePlusGiftInventoryCommands.Configure(commands, runtime,
                LovePlusGiftInventoryCommands.ForProcess(runtime, Progression, Process.Replay, 0, 1,
                    () => RequireBinding(value)));
            //The real query and its RNG execute before the typed archive overwrites the result.
            LovePlusFoodProgressionCommands.ConfigureDefault(commands);
            LovePlusFoodProgressionCommands.BindProcess(runtime, () => RequireBinding(value));
            LovePlusFoodSelectionCommands.ConfigureDefault(commands);
            LovePlusLoverFoodTextCommands.ConfigureDefault(commands);
            LovePlusFoodSelectionCommands.Bind(runtime, globalInputs, () => RequireBinding(value));
            if (globalInputs != null)
                LovePlusLoverObentoCommands.Bind(runtime, globalInputs, () => RequireBinding(value));
            for (uint id = 0; id <= 1118; id++)
                if (LovePlusLoverEventArchiveQueries.Records(id) || id == 382)
                {
                    var native = id;
                    if (!commands.TryGetHandler(native, out var query))
                        query = _ => throw new NotSupportedException("The ordinary replay query has no dispatcher: " + native);
                    Register(commands, native, c =>
                    {
                        //382 owns its prefetch read inside3f55cc and is NOT
                        //in7295ec. It must not consume a second callback value.
                        if (reader.RecordEnabled != 0 && native == 382)
                            return ScenarioCommandResult.Completed(reader.ReadSecondary(choiceIndex++));
                        //1118 reads2f8 once before the ordinary query callback
                        //when argc>0, then404964 reads it once more. This
                        //original Home context has no legacy+dc query archive.
                        if (reader.RecordEnabled != 0 && native == 1118)
                        {
                            var nativeResult = query(c);
                            if (nativeResult.IsSuspended)
                                throw new NotSupportedException("Memorial present replay cannot replace an unfinished native query.");
                            return ScenarioCommandResult.Completed(Process.ReadArchivedPresent());
                        }
                        var result = query(c);
                        if (result.IsSuspended)
                            throw new NotSupportedException("Ordinary replay cannot replace an unfinished native query: " + native);
                        if (reader.RecordEnabled != 0)
                        {
                            if (native == 345)
                                return ScenarioCommandResult.Completed(reader.ReadSecondary(choiceIndex++));
                            if (native == 350 || native == 1009)
                                return ScenarioCommandResult.Completed(Process.ReadArchivedPresent());
                            return result;
                        }
                        return LovePlusLoverEventArchiveQueries.Records(native)
                            ? ScenarioCommandResult.Completed(ReadWord() | (uint)ReadWord() << 16) : result;
                    });
                }
            //Also retire the clock, resource and presentation adapters supplied
            //by the enclosing scene. Their original behavior is unchanged.
            for (uint id = 0; id <= 1181; id++)
                if (commands.TryGetHandler(id, out var handler))
                    commands.Register(id, c => { RequireBinding(c.Runtime); return handler(c); },
                        commands.GetImplementationStatus(id), replace: true);
            runtime.ExecutionStarted += OnStart;
            runtime.ExecutionCompleted += OnEnd;
        }

        private ScenarioCommandResult Select(NativeCommandContext c, uint native)
        {
            if (c.Arguments.Count == 0 && native != 304) return ScenarioCommandResult.Completed();
            if (native == 144 && !Process.ArchiveSelectionReadEnabled)
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            if ((native is 802 or 803) && reader.RecordEnabled == 0)
                return ScenarioCommandResult.Completed((uint)c.Arguments.Count);
            var next = NextEvent();
            var token = next ? reader.ReadEvent().token : 0;
            switch (native)
            {
                case 203:
                    CafeToken = LovePlusLoverDateEventRecording.IsExcluded(token) ? 0 : token;
                    break;
                case 206: if (next) MoveToken = token; break;
                case 304: if (next) runtime.CommandTalkScriptToken = token; break;
                case 315: if (next) WalkingToken = token; break;
            }
            return native == 144 || native == 145 || native == 802 || native == 803
                ? Call(token, c) : ScenarioCommandResult.Completed((uint)c.Arguments.Count);
        }

        private uint ReadAbility(uint axis)
        {
            //3e3444 falls back to axis0 for every selector outside0..3.
            if (axis >= 4) axis = 0;
            if (!State.TryReadNativeValue(LovePlusNativeStateKeys.PlayerAbility(axis), out var value))
                throw new NotSupportedException("The replay player ability field is unavailable.");
            return unchecked((uint)(short)value);
        }

        private static ScenarioCommandResult Call(ulong token, NativeCommandContext c) => token == 0
            ? ScenarioCommandResult.Completed((uint)c.Arguments.Count)
            : ScenarioCommandResult.CallingScript(token, (uint)c.Arguments.Count);

        private bool NextEvent()
        {
            if (!reader.NextEvent()) return false;
            if (!events.Add(reader.CurrentEvent)) throw new FormatException("Ordinary archive contains an event cycle.");
            wordCount = 0;
            return true;
        }

        private ushort ReadWord(ushort initialValue = 0)
        {
            //A complete pool's explicit EOF leaves the caller's local intact.
            //404964 initializes query halves to0;3e9af0 starts a choice at1.
            //Replay-only branches can legitimately query after the live node
            //has been exhausted. Missing owners/invalid links still fail.
            if (!reader.HasReadableWord) return initialValue;
            if (++wordCount > 1024) throw new FormatException("Ordinary archive word chain is cyclic.");
            ushort word = initialValue; reader.ReadWord(ref word); return word;
        }

        public bool TryReadChoice(ScenarioAsyncTicket ticket, out uint value)
        {
            RequireOpen(); value = 0;
            if (runtime == null || runtime.Status != ScenarioRuntimeStatus.Suspended ||
                !ReferenceEquals(ticket, runtime.PendingTicket))
                throw new InvalidOperationException("Only this replay VM's active wait may consume a choice.");
            if (ticket.Kind != ScenarioTicketKind.Choice || ticket.ChoiceListKind != ScenarioChoiceListKind.SceneData)
                return false;
            if (choiceTicket == ticket.Id) { value = choiceValue; return true; }
            value = reader.RecordEnabled == 0 ? ReadWord(1) : reader.ReadSecondary(choiceIndex++);
            //Unlike Date3aebe8, the ordinary branch does not replace zero by1.
            if (!ticket.HasValidChoiceCount || ticket.ChoiceResultEncoding != ScenarioChoiceResultEncoding.OneBased)
                throw new FormatException("The ordinary replay choice list has an unsupported shape.");
            //241624 rejects0/out-of-range without finishing the UI. A later
            //poll reads the next saved word (or the original EOF default1).
            //An exhausted nonzero-prefetch buffer keeps returning0 and waits.
            if (value == 0 || value > ticket.Payload) return false;
            choiceTicket = ticket.Id; choiceValue = value;
            return true;
        }

        private void OnStart(ScenarioObjectIr script, int selector, IReadOnlyList<uint> arguments)
        {
            RequireBinding(runtime);
            if (started) throw new InvalidOperationException("Ordinary replay belongs to a single root execution.");
            started = true;
            CafeToken = MoveToken = WalkingToken = runtime.CommandTalkScriptToken = 0;
            ApplyEnvironment();
        }
        private void ApplyEnvironment()
        {
            var item = reader.ReadEvent() ?? throw new FormatException("Ordinary replay environment has no event.");
            runtime.ScriptWeather = item.weather; Lighting = item.lighting; presentLighting(Lighting);
            Process.SetSceneWind(item.wind ?? 0u);
        }
        private void OnEnd(uint _, int steps) => ended = true;

        public void Complete(ScenarioRuntime owner)
        {
            RequireBinding(owner);
            if (!started || !ended || completed || owner.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Only one actual ordinary root END may complete replay.");
            FoodManager?.ReleaseProcessPresentation();
            completed = true;
        }

        private void Register(NativeCommandRegistry commands, uint native, NativeCommandHandler handler) =>
            commands.Register(native, c => { RequireBinding(c.Runtime); return handler(c); }, replace: true);
        private void RequireBinding(ScenarioRuntime owner)
        {
            RequireOpen();
            if (completed || !ReferenceEquals(owner, runtime))
                throw new InvalidOperationException("Ordinary replay command belongs to a retired VM.");
        }
        private void RequireOpen()
        { if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverEventReplaySession)); }

        private static LovePlusCoordinateAppearance DecodeAppearance(byte[] semantic)
        {
            if (semantic?.Length != 42) throw new NotSupportedException("Recorded ordinary Fashion descriptor is unavailable.");
            var descriptor = new byte[0x3c];
            for (var slot = 0; slot < 4; slot++) Array.Copy(semantic, slot * 3, descriptor, 12 + slot * 4, 3);
            Array.Copy(semantic, 12, descriptor, 0x1c, 30);
            return LovePlusLoverDateReplaySession.DecodeFashion(descriptor);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (runtime != null)
            {
                runtime.ExecutionStarted -= OnStart; runtime.ExecutionCompleted -= OnEnd;
                if (runtime.Status != ScenarioRuntimeStatus.Completed && runtime.Status != ScenarioRuntimeStatus.Faulted)
                    runtime.ReportExternalFailure(new OperationCanceledException("Ordinary diary replay was retired."));
                if (ReferenceEquals(runtime.LoverScriptProcess, Process)) runtime.LoverScriptProcess = null;
                foodInputQueries?.Dispose(); foodInputQueries = null;
                FoodManager?.Dispose();
            }
            LovePlusProcessKvsCommands.RetireProcess(Process);
            State.RestoreSnapshot(baseline, restoreRandomState: !UsesSharedProcessRandom);
            runtime = null; presentLighting = null;
        }
    }
}
