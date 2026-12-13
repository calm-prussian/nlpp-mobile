using System;

namespace LovePlus.Scenario
{
    /// <summary>Memory and post-dream replays use private 43dbdc/43e050 scene
    /// owners with an optional read-only player profile.</summary>
    public sealed class LovePlusEventGalleryPlaybackContext : IDisposable
    {
        private readonly LovePlusRelationshipState[] friends = new LovePlusRelationshipState[3];
        private readonly object fashionManagerOwner = new object();
        private ScenarioRuntime runtime;
        private bool retired;
        public LovePlusEventGalleryEntry Entry { get; }
        public ScenarioGameState State { get; }
        public LovePlusLoverModeState Lover { get; }
        //43dd44 creates a separate48e9c4/48c090 Master for Process+84.
        //The private Fashion manager+18 and Lover.Inventory remain absent.
        public LovePlusLoverItemInventory ItemInventory { get; }
        public LovePlusPlayerProfile Profile { get; }
        public DateTime Clock { get; }
        public DateTime ProfileDate { get; }
        public uint ProfileGirl { get; }
        public bool IsFriendMode { get; }
        public bool UsesSharedProcessRandom { get; }
        public bool IsRetired => retired;
        public LovePlusLoverScriptProcessState Process { get; }
        public object FashionManagerOwner { get { RequireOpen(); return fashionManagerOwner; } }
        public uint CurrentGirl { get { RequireOpen(); return IsFriendMode ? uint.MaxValue : (uint)Lover.GirlId; } }

        public LovePlusEventGalleryPlaybackContext(LovePlusEventGalleryEntry entry, DateTime clock,
            LovePlusSharedBandSettingsSnapshot commonBand, LovePlusFriendMailTextCatalog text,
            ScenarioRandomStream processRandom = null, LovePlusPlayerProfile playerProfile = null)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            if (text == null || entry.Girl < 0 || entry.Girl >= 3) throw new ArgumentException();
            IsFriendMode = entry.Kind == LovePlusEventGalleryKind.Memory || entry.Index == 0;
            if (entry.ReplayFriendMode != IsFriendMode)
                throw new FormatException("Gallery entry disagrees with original43e050 Friend/Lover selection.");
            Clock = LovePlusEventGalleryReplayContext.CaptureClock(clock);
            State = LovePlusEventGalleryReplayContext.CreateState(entry, commonBand);
            ItemInventory = LovePlusGiftItemMasterState.InitializeNewOwner(State);
            //6ebc5c reads global DAT008a8348. The Gallery player is private,
            //while its actual draws continue the application's process stream.
            if (processRandom != null) State.BindRandomStream(processRandom);
            UsesSharedProcessRandom = processRandom != null;
            LovePlusLoverHerNameSession.InitializeNewPlayer(State);
            //43dbdc's actual Player+18 constructor gives all four axes128;
            //43e050 retains them. This is a new private owner, not old-save repair.
            var abilities = new LovePlusPlayerAbilityState(State);
            abilities.InitializeOriginalDefaults();
            Profile = playerProfile ?? new LovePlusPlayerProfile(text.Resolve(0x718a, 2), text.Resolve(0x718a, 3),
                text.Resolve(0x718a, 4), text.Resolve(0x718a, 5), 1, 1);
            //750290 initializes the constructor's DAT8aabf8 to1900-01-01.
            //43e050 overwrites+38 with2011 only on the non-Friend branch.
            ProfileDate = new DateTime(IsFriendMode ? 1900 : 2011, 1, 1);
            ProfileGirl = IsFriendMode ? uint.MaxValue : (uint)entry.Girl;
            for (uint girl = 0; girl < 3; girl++)
            {
                var personality = LovePlusNativePersonalityState.CreateFriend(girl);
                var type = girl == entry.Girl && entry.ReplayPersonality >= 0
                    ? entry.ReplayPersonality : LovePlusFriendModeNativeRules.NaturalCharacterType(girl);
                //Memory's token table writes only record+30. Its constructor
                //axes/pending survive; the non-Friend path calls the setters.
                if (IsFriendMode) personality.kind = type;
                else { personality.SetAxesForType(type); personality.ConfirmPending(); }
                friends[girl] = new LovePlusRelationshipState(girl, characterType: personality.kind,
                    nativePersonality: personality);
                if (!IsFriendMode && girl != entry.Girl) friends[girl].AddFeeling(-friends[girl].Feeling);
            }
            Lover = LovePlusLoverModeState.CreateEventGalleryProjection(entry.Girl,
                friends[entry.Girl].NativePersonality, IsFriendMode);
            Process = new LovePlusLoverScriptProcessState(2, contextClockMode: 0, launchResourceSelector: 2);
        }

        public uint CharacterType(uint girl)
        {
            RequireOpen();
            return girl >= 3 ? 0u : (uint)(!IsFriendMode && girl == Lover.GirlId
                ? Lover.CharacterType.Value : friends[girl].CharacterType);
        }
        public uint RawFeeling(uint girl)
        {
            RequireOpen();
            return girl >= 3 ? 0u : unchecked((uint)(short)(!IsFriendMode && girl == Lover.GirlId
                ? Lover.Feeling.Value : friends[girl].Feeling));
        }
        public LovePlusRelationshipState OrdinaryRecord(uint girl)
        {
            RequireOpen();
            return girl < 3 ? friends[girl] : throw new ArgumentOutOfRangeException(nameof(girl));
        }
        public LovePlusLoverAppearanceState AcquireAppearance(uint girl)
        {
            RequireOpen();
            if (IsFriendMode || girl != Lover.GirlId) return null;
            Lover.Appearance.EnsureInitializedForFashion(girl, (uint)Lover.CharacterType.Value);
            return Lover.Appearance;
        }

        public void BindRuntime(ScenarioRuntime value, NativeCommandRegistry commands,
            LovePlusScriptGlobalInputs globalInputs = null)
        {
            RequireOpen();
            if (value == null || commands == null) throw new ArgumentNullException();
            if (runtime != null || !ReferenceEquals(value.GameState, State) || value.Status != ScenarioRuntimeStatus.Idle ||
                value.LoverDateStageContext != null || value.LoverScriptProcess != null)
                throw new InvalidOperationException("Gallery requires one unused VM and its own state.");
            runtime = value;
            runtime.LoverScriptProcess = Process;
            runtime.BindScriptInputs(Clock, Profile);
            LovePlusPlayerRhythmCommands.Bind(value, new LovePlusPlayerRhythmCommands.Inputs
            {
                ProcessPresent = true, ProfilePresent = true, Profile = Profile,
                BaseDate = () => ProfileDate, Clock = () => value.ScriptInputClock,
                Validate = () => Validate(value)
            });
            Register(commands, 671, LovePlusPlayerRhythmCommands.Execute);
            //43dbdc creates Bit/U8/TIME but leaves Context+24 statistics null.
            LovePlusSharedFlagProcessOwners.BindState(value, IsFriendMode ? 1 : 0, Process.Replay,
                () => Validate(value), counterPresent: false);
            //43dd44 modes0/1 write Context+10=0;43e814 copies that value
            //into this private Process. Do not borrow mutable global weather.
            runtime.ScriptWeather = 0;
            Process.Configure(commands, c => Validate(c.Runtime));
            foreach (var id in new uint[] { 56, 128, 129, 130, 1018 })
            {
                var native = id;
                Register(commands, native, c => LovePlusReviewedStateQueryCommands.ExecuteEnvironmentQuery(c, native));
            }
            Register(commands, 3, _ => ScenarioCommandResult.Completed(1));
            Register(commands, 4, _ => ScenarioCommandResult.Completed(1));
            var parameters = new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = IsFriendMode ? 1 : 0, Lover = Lover,
                Friends = OrdinaryRecord, PlayerState = State, Validate = () => Validate(value)
            };
            LovePlusRelationshipParameterCommands.Configure(commands, value, parameters);
            LovePlusFriendStateCommands.Bind(value, new LovePlusFriendStateCommands.Inputs
            {
                ProcessPresent = true, Replay = Process.Replay, RelationshipPresent = true,
                RelationshipMode = IsFriendMode ? 1 : 2, ActiveLoverGirl = CurrentGirl,
                Friends = OrdinaryRecord, FlagOwnerPresent = true, Flags = State,
                PlayerPresent = true, History = State, Validate = () => Validate(value)
            });
            //The manager constructed this private Master. Cooking queries do
            //not need FoodInput/UI or the associated live player's inventory.
            LovePlusGiftInventoryCommands.Bind(value, new LovePlusGiftInventoryCommands.Inputs
            {
                Replay = Process.Replay, Inventory = ItemInventory,
                Clock = () => value.ScriptInputClock, Relationship = parameters,
                ContextMode = IsFriendMode ? 1 : 0, ContextClockMode = 0,
                ConfessionDate = () => ProfileDate, BirthdayRecordPresent = false,
                MapState = State, Validate = () => Validate(value)
            });
            LovePlusFoodProgressionCommands.ConfigureDefault(commands);
            LovePlusFoodProgressionCommands.BindProcess(value, () => Validate(value));
            LovePlusFoodSelectionCommands.Bind(value, globalInputs, () => Validate(value));
            foreach (var native in LovePlusFoodSelectionCommands.Ids)
                Register(commands, native, LovePlusFoodSelectionCommands.Execute);
            if (globalInputs != null) LovePlusLoverObentoCommands.Bind(value, globalInputs, () => Validate(value));
            Register(commands, 660, LovePlusLoverObentoCommands.Execute);
            foreach (var native in new uint[] { 570, 571, 661 })
                Register(commands, native, LovePlusFoodDrawCommands.Execute);
            foreach (var native in new uint[] { 762, 763 })
                Register(commands, native, LovePlusLoverFoodTextCommands.Execute);
        }

        private void Register(NativeCommandRegistry commands, uint native, NativeCommandHandler handler) =>
            commands.Register(native, c => { Validate(c.Runtime); return handler(c); }, replace: true);

        public void RequireOpen()
        {
            if (retired) throw new ObjectDisposedException(nameof(LovePlusEventGalleryPlaybackContext));
        }
        public void Validate(ScenarioRuntime value)
        {
            RequireOpen();
            if (runtime == null || !ReferenceEquals(runtime, value) || !ReferenceEquals(value.GameState, State) ||
                !ReferenceEquals(value.LoverScriptProcess, Process))
                throw new InvalidOperationException("Gallery command belongs to another private Process.");
        }
        public void Retire()
        {
            if (retired) return;
            LovePlusFriendStateCommands.Retire(runtime);
            retired = true;
            LovePlusProcessKvsCommands.RetireProcess(Process);
            LovePlusPlayerRhythmCommands.Retire(runtime);
            if (runtime != null && ReferenceEquals(runtime.LoverScriptProcess, Process)) runtime.LoverScriptProcess = null;
        }
        public void Dispose() => Retire();
    }
}
