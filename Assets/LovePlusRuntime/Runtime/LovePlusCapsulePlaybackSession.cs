using System;

namespace LovePlus.Scenario
{
    /// <summary>Mode3's private child root and replay2 Process. The page host
    /// owns presentation stopping and the two distinct common-storage commits.</summary>
    public sealed class LovePlusCapsulePlaybackSession : IDisposable
    {
        public enum ExitKind { End, StartStop, PreparationFailure }

        private readonly bool commonRootPresent, settingsPresent;
        private readonly bool allowUnobservedBand;
        private readonly ScenarioRandomStream processRandom;
        private readonly LovePlusSharedBandSettingsSnapshot initialBand;
        private LovePlusSharedBandSettingsSnapshot exitBand;
        private LovePlusCapsuleAssociatedSave associated;
        private LovePlusCapsulePlaybackInputs.Result inputs;
        private LovePlusLoverScriptTextCommands textCommands;
        private bool flagOwnerPresent, stopped, presentationStopped, stopping, saving, saved, disposed;
        private bool textInitialized;
        private byte? concertReplayBand;

        public LovePlusCapsuleGalleryCatalog.Entry Entry { get; }
        public LovePlusCapsulePrivateRelationship Context { get; private set; }
        public LovePlusLoverScriptProcessState Process { get; private set; }
        public ScenarioRuntime Runtime { get; private set; }
        public bool IsStopped => stopped;
        public bool PresentationStopped => presentationStopped;
        public bool UsesSharedProcessRandom => processRandom != null;
        public bool HasPendingCommonSave => stopped && RequiresCommonSave && !saved;
        public bool RequiresBandExit => Entry.Girl == 1 && Entry.Index == 11;
        public bool RequiresCommonSave => RequiresBandExit && commonRootPresent;
        public bool NeedsConcertBandChoice => Entry.Girl == 1 && Entry.Index == 39 &&
            allowUnobservedBand && settingsPresent && !initialBand.band.HasValue && !concertReplayBand.HasValue;

        public void SelectConcertReplayBand(byte band)
        {
            RequireActive();
            if (!NeedsConcertBandChoice || textInitialized)
                throw new InvalidOperationException("The concert Band choice is unavailable.");
            if (band > 3) throw new ArgumentOutOfRangeException(nameof(band));
            concertReplayBand = band;
        }

        //A present settings owner may carry an unknown legacy byte. Preserve
        //that fact until a real read/write requires it; absence is explicit.
        public LovePlusCapsulePlaybackSession(LovePlusCapsuleGalleryCatalog.Entry entry,
            bool commonRootPresent, bool settingsPresent, LovePlusSharedBandSettingsSnapshot commonBand,
            ScenarioRandomStream processRandom = null, bool allowUnobservedBand = false)
        {
            Entry = entry ?? throw new ArgumentNullException(nameof(entry));
            if (!settingsPresent && commonBand != null)
                throw new ArgumentException("Absent Capsule settings cannot have a snapshot.");
            if (!commonRootPresent && settingsPresent)
                throw new ArgumentException("Absent Capsule common root cannot have a settings child.");
            this.commonRootPresent = commonRootPresent;
            this.settingsPresent = settingsPresent;
            this.allowUnobservedBand = allowUnobservedBand;
            this.processRandom = processRandom;
            initialBand = settingsPresent ? Copy(commonBand ?? new LovePlusSharedBandSettingsSnapshot()) : null;
        }

        public void Prepare(LovePlusCapsuleAssociatedSave associated,
            LovePlusCapsulePlaybackInputs.Result inputs, bool flagOwnerPresent,
            LovePlusLoverScriptProcessState.IInteractionOwner interaction,
            Action<bool> refreshCamera = null)
        {
            RequireActive();
            if (Context != null) throw new InvalidOperationException("Capsule child root is already prepared.");
            if (associated == null || inputs == null) throw new ArgumentNullException();
            if (inputs.EntryId != Entry.Id) throw new ArgumentException("Capsule inputs belong to another original entry.");
            var context = associated.CreateRelationship(Entry.Girl, inputs.CaptureAppearance());
            //890/48f608 always consumes global8a8348, independently of the
            //associated slot's privately copied Player/Relationship state.
            if (processRandom != null) context.State.BindRandomStream(processRandom);
            context.State.RestoreSharedBandSettings(initialBand);
            //43dd44 writes this byte only when the actual private U8 owner exists.
            if (flagOwnerPresent && Entry.Girl == 2)
                context.State.WriteU8Flag(0x03000016, Entry.Index > 38 ? (byte)1 : (byte)0);
            this.associated = associated; this.inputs = inputs;
            this.flagOwnerPresent = flagOwnerPresent;
            Context = context;
            //43f20c/3e914c ->3f46d8, then state11's actual two arguments2,2.
            Process = new LovePlusLoverScriptProcessState(2, interaction, refreshCamera,
                contextClockMode: 0, launchResourceSelector: 2);
        }

        //Call after collecting the scene's actual handlers. No guessed ID
        //range and no development fallback may evade this lifetime boundary.
        public ScenarioRuntime CreateRuntime(NativeCommandRegistry sceneCommands,
            IScenarioScriptResolver resolver = null, IScenarioDispatchHandler dispatch = null,
            LovePlusScriptGlobalInputs globalInputs = null)
        {
            RequireActive();
            if (Context == null || Runtime != null) throw new InvalidOperationException("Capsule Process preparation/order is invalid.");
            if (sceneCommands == null) throw new ArgumentNullException(nameof(sceneCommands));
            if (sceneCommands.DevelopmentFallbacksEnabled)
                throw new NotSupportedException("Capsule playback requires explicit scene commands.");
            var commands = new NativeCommandRegistry();
            sceneCommands.CopyHandlersTo(commands, c => { });
            Process.Configure(commands);
            LovePlusEventGalleryReplayContext.ConfigureReplayStateGates(commands);
            var parameters = new LovePlusRelationshipParameterCommands.Inputs
            {
                Replay = Process.Replay, ContextMode = 0, Lover = Context.Lover, Friends = Context.OrdinaryRecord,
                PlayerState = Context.State, Validate = RequireActive
            };
            LovePlusRelationshipParameterCommands.Configure(commands, parameters);
            //Install bodies before the scene's final VM/Process/text guard.
            //The actual inputs are bound only after Runtime/Process exist.
            LovePlusGiftInventoryCommands.ConfigureDefault(commands);
            LovePlusFoodProgressionCommands.ConfigureDefault(commands);
            LovePlusFoodSelectionCommands.ConfigureDefault(commands);
            LovePlusLoverObentoCommands.ConfigureDefault(commands);
            LovePlusFoodDrawCommands.ConfigureDefault(commands);
            LovePlusLoverFoodTextCommands.ConfigureDefault(commands);
            commands.Register(671, LovePlusPlayerRhythmCommands.Execute, replace: true);
            foreach (var id in new uint[] { 102, 764, 765 })
                commands.Register(id, c =>
                {
                    if (!textInitialized) throw new InvalidOperationException("Capsule state11 text/Band restoration is incomplete.");
                    if (id == 765 && settingsPresent && !initialBand.band.HasValue &&
                        Context.State.SharedBandSettings?.TryRead(out _) != true)
                    {
                        if (concertReplayBand.HasValue) return ScenarioCommandResult.Completed(concertReplayBand.Value);
                        throw new NotSupportedException("Original Band query input is unavailable.");
                    }
                    return textCommands.Execute(c);
                }, replace: true);
            var guarded = new NativeCommandRegistry();
            commands.CopyHandlersTo(guarded, ValidateCommand);
            Runtime = new ScenarioRuntime(Context.State, guarded,
                dispatch == null ? null : new SceneDispatch(this, dispatch), resolver);
            Runtime.LoverScriptProcess = Process;
            associated.BindScriptInputs(Runtime, inputs.Clock);
            LovePlusRelationshipParameterCommands.Bind(Runtime, parameters);
            LovePlusGiftInventoryCommands.Bind(Runtime, new LovePlusGiftInventoryCommands.Inputs
            {
                Replay = Process.Replay, Inventory = Context.ItemInventory,
                Clock = () => Runtime.ScriptInputClock, Relationship = parameters,
                ContextMode = 0, ContextClockMode = 0, ConfessionDate = () => associated.ProfileDate,
                BirthdayRecordPresent = false, MapState = Context.State,
                Validate = () => ValidateRuntime(Runtime)
            });
            var flags = LovePlusSharedFlagProcessOwners.ForState(Runtime, 0, Process.Replay,
                RequireActive, counterPresent: false);
            flags.U8OwnerPresent = flagOwnerPresent;
            LovePlusSharedFlagProcessOwners.BindInputs(Runtime, flags);
            LovePlusFoodProgressionCommands.BindProcess(Runtime, () => ValidateRuntime(Runtime));
            LovePlusFoodSelectionCommands.Bind(Runtime, globalInputs, () => ValidateRuntime(Runtime));
            if (globalInputs != null)
                LovePlusLoverObentoCommands.Bind(Runtime, globalInputs, () => ValidateRuntime(Runtime));
            //43dd44 mode3 writes the playback Context weather to0 before
            //43e814 copies it into Process+5c, for either association path.
            Runtime.ScriptWeather = 0;
            return Runtime;
        }

        public void InitializeText(LovePlusLoverDateTextScope scope, LovePlusFriendMailTextCatalog text,
            LovePlusPlayerProfile nameProfile = null)
        {
            RequireActive();
            if (Runtime == null || textInitialized || textCommands != null)
                throw new InvalidOperationException("Capsule text initialization/order is invalid.");
            if (scope == null || text == null) throw new ArgumentNullException();
            if (!scope.UsesSharedNativeBank)
                throw new ArgumentException("Capsule playback requires the actual application text bank.");
            var bandUnavailable = settingsPresent && !initialBand.band.HasValue;
            if (bandUnavailable && !allowUnobservedBand)
                throw new NotSupportedException("Capsule common Band byte is unknown.");
            associated.InitializeText(Context, scope, text, inputs.Clock, nameProfile);
            textCommands = new LovePlusLoverScriptTextCommands(Runtime, scope, text, true, true,
                Process.Replay, flagOwnerPresent, settingsPresent);
            Runtime.ScriptTextCommands = textCommands;
            LovePlusLoverFoodTextCommands.Bind(Runtime, scope, text, () => ValidateRuntime(Runtime));
            if (concertReplayBand.HasValue)
                scope.SetNativeSlot(31, text.Resolve(0x208, concertReplayBand.Value));
            else if (bandUnavailable)
                scope.SetNativeSlotUnavailable(31);
            else
            {
                if (settingsPresent) textCommands.RestoreBand(initialBand.band.Value);
                //Actual3f46f8 state2 ->3f144c runs after the state11 restore.
                //It reads U8 first (descriptor only for known absent U8).
                textCommands.InitializeBandText();
            }
            textInitialized = true;
            LovePlusFriendStateCommands.Bind(Runtime, new LovePlusFriendStateCommands.Inputs
            {
                ProcessPresent = true, Replay = Process.Replay, RelationshipPresent = true,
                RelationshipMode = Context.Lover.NativeMode, ActiveLoverGirl = (uint)Context.Lover.GirlId,
                Friends = Context.OrdinaryRecord, FlagOwnerPresent = true, Flags = Context.State,
                PlayerPresent = true, History = Context.State, Validate = () => ValidateRuntime(Runtime)
            });
            //The original private Profile exists even for a known-empty slot.
            //Use its actual constructor TRB names and known1/1 birthday;
            //do not borrow the active player's Profile or date.
            var rhythmProfile = associated.Profile ?? new LovePlusPlayerProfile(
                text.Resolve(0x718a, 2), text.Resolve(0x718a, 3),
                text.Resolve(0x718a, 4), text.Resolve(0x718a, 5), 1, 1);
            LovePlusPlayerRhythmCommands.Bind(Runtime, new LovePlusPlayerRhythmCommands.Inputs
            {
                ProcessPresent = true, ProfilePresent = true, Profile = rhythmProfile,
                BaseDate = () => associated.ProfileDate, Clock = () => Runtime.ScriptInputClock,
                Validate = () => ValidateRuntime(Runtime)
            });
        }

        private void ValidateCommand(NativeCommandContext command)
        {
            ValidateRuntime(command.Runtime);
            if (!ReferenceEquals(command.GameState, Context.State))
                throw new InvalidOperationException("Capsule command belongs to another child root.");
        }

        private void ValidateRuntime(ScenarioRuntime runtime)
        {
            RequireActive();
            if (!textInitialized) throw new InvalidOperationException("Capsule state11 preparation is incomplete.");
            if (!ReferenceEquals(runtime, Runtime) ||
                !ReferenceEquals(Runtime.LoverScriptProcess, Process) || Process.HasArchiveReader)
                throw new InvalidOperationException("Capsule command belongs to another Process or child root.");
        }

        private sealed class SceneDispatch : IScenarioDispatchHandler
        {
            private readonly LovePlusCapsulePlaybackSession owner;
            private readonly IScenarioDispatchHandler target;
            public SceneDispatch(LovePlusCapsulePlaybackSession owner, IScenarioDispatchHandler target)
            { this.owner = owner; this.target = target; }
            public ScenarioCommandResult Execute(ScenarioRuntime runtime, ScenarioOperation operation)
            {
                owner.ValidateRuntime(runtime);
                return target.Execute(runtime, operation);
            }
        }

        //The host must stop its real driver/resources here, including START
        //and preparation-failure paths. Revoke VM handlers before invoking it.
        //If stopping throws, the same frozen exit remains pending for retry.
        public void Stop(ExitKind kind, Action stopPresentation)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusCapsulePlaybackSession));
            if (!Enum.IsDefined(typeof(ExitKind), kind)) throw new ArgumentOutOfRangeException(nameof(kind));
            if (presentationStopped || stopping) throw new InvalidOperationException("Capsule child is already stopped/stopping.");
            if (stopPresentation == null) throw new ArgumentNullException(nameof(stopPresentation));
            if (!stopped && kind == ExitKind.End && Runtime?.Status != ScenarioRuntimeStatus.Completed)
                throw new InvalidOperationException("Capsule END requires the actual root VM completion.");
            stopping = true;
            if (!stopped && RequiresBandExit && settingsPresent)
                exitBand = Context == null ? Copy(initialBand) :
                    Copy(Context.State.SharedBandSettings?.Capture() ?? new LovePlusSharedBandSettingsSnapshot());
            try { stopPresentation(); presentationStopped = true; }
            finally
            {
                stopped = true; stopping = false;
                textCommands?.Dispose();
                LovePlusPlayerRhythmCommands.Retire(Runtime);
                LovePlusFriendStateCommands.Retire(Runtime);
                if (Runtime != null && ReferenceEquals(Runtime.LoverScriptProcess, Process)) Runtime.LoverScriptProcess = null;
            }
        }

        //Portable synchronous save/retry is explicit. Original state16 only
        //waits for busy; it does not prove the storage operation succeeded.
        public bool SaveExitCommon(bool saveManagerPresent, Action<LovePlusSharedBandSettingsSnapshot> save)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusCapsulePlaybackSession));
            if (!presentationStopped || saving) throw new InvalidOperationException("Capsule exit is not available for saving.");
            if (!RequiresCommonSave || saved) return false;
            //Actual state15 does not require Capsule child+18. A null callback
            //snapshot means that known-absent child, never a fabricated Band0.
            if (!saveManagerPresent) { saved = true; return false; }
            if (save == null) throw new ArgumentNullException(nameof(save));
            if (settingsPresent && !exitBand.band.HasValue)
            {
                if (!allowUnobservedBand) throw new NotSupportedException("Capsule child Band byte is unknown.");
                saved = true;
                return false;
            }
            saving = true;
            try { save(Copy(exitBand)); saved = true; return true; }
            finally { saving = false; }
        }

        private void RequireActive()
        {
            if (disposed || stopped || stopping) throw new ObjectDisposedException(nameof(LovePlusCapsulePlaybackSession));
        }

        private static LovePlusSharedBandSettingsSnapshot Copy(LovePlusSharedBandSettingsSnapshot source) =>
            source == null ? null : new LovePlusSharedBandSettingsSnapshot { band = source.band, pending_write = source.pending_write };

        public void Dispose()
        {
            if (saving || stopping || HasPendingCommonSave || !presentationStopped)
                throw new InvalidOperationException("Complete/retry the Capsule exit before releasing its child root.");
            disposed = true;
            textCommands?.Dispose();
            LovePlusProcessKvsCommands.RetireProcess(Process);
            LovePlusPlayerRhythmCommands.Retire(Runtime);
            LovePlusFriendStateCommands.Retire(Runtime);
            if (Runtime != null && ReferenceEquals(Runtime.LoverScriptProcess, Process)) Runtime.LoverScriptProcess = null;
        }
    }
}
