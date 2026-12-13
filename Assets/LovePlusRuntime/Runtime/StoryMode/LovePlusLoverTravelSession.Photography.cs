using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        public LovePlusPhotographySession Photography { get; private set; }
        private Action<byte[]> presentTravelPhotograph;

        public void ConfigurePhotography(NativeCommandRegistry commands, ScenarioRuntime script,
            Action<uint> setCamera, Action<LovePlusPhotographySession> prepare,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForCompletion, Action close,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForReadiness,
            Action resetBackground, Action<LovePlusPhotographyStudio> applyStudio, Action<byte[]> presentPhotograph = null)
        {
            if (IsDisposed || script == null || !ReferenceEquals(script, runtime) || !ReferenceEquals(script.GameState, State))
                throw new InvalidOperationException("Travel photography requires the active transaction VM.");
            if (Photography != null) throw new InvalidOperationException("Travel photography is already bound.");
            var lover = Progression.LoverMode;
            Photography = new LovePlusPhotographySession(State, new LovePlusLoverSharedStock(State, lover.Inventory));
            Photography.BindPoseOwners(girl => girl == (uint)lover.GirlId
                ? (uint)LovePlusGirlFeelingRules.Level(lover.CharacterType.Value, lover.Feeling.Value)
                : (uint)LovePlusGirlFeelingRules.Level(Progression.Relationship(girl).CharacterType,
                    Progression.Relationship(girl).Feeling), () => script.ScriptBackground, null, false);
            Photography.BindFeedbackPersonality(girl => LovePlusFriendModeNativeRules.ScriptNumberForCharacterType((uint)girl,
                girl == lover.GirlId ? lover.CharacterType ?? throw new InvalidOperationException("Photography personality is unknown.")
                    : Progression.Relationship((uint)girl).CharacterType) - 1);
            //Fresh TripMode has no Date singleton. Do not borrow an earlier
            //Date's effects or its separately loaded record count.
            Photography.BindFeedbackDate(() => 0);
            // The TripMode live entry initializes its film. The gallery restores its
            // own replay Process and reports zero remaining through native 1112.
            if (!IsGalleryReplay) Photography.InitializeSceneFilm();
            var owner = Photography;
            void Validate(NativeCommandContext context)
            {
                if (IsDisposed || !ReferenceEquals(runtime, script) || !ReferenceEquals(context.Runtime, script) ||
                    !ReferenceEquals(context.GameState, State) || !ReferenceEquals(owner, Photography) ||
                    !ReferenceEquals(script.LoverScriptProcess, Process) || Process.Kvs.IsDisposed ||
                    script.Status is ScenarioRuntimeStatus.Completed or ScenarioRuntimeStatus.Faulted)
                    throw new InvalidOperationException("Photography command belongs to a retired Travel script.");
            }
            Photography.Configure(commands, setCamera, prepare, waitForCompletion, close,
                waitForReadiness, resetBackground, applyStudio, Validate);
            Photography.ConfigureStoryCameraCommands(commands, Validate, replay: IsGalleryReplay, runtime: script);
            if (presentPhotograph != null)
            {
                presentTravelPhotograph = presentPhotograph;
                Photography.ConfigureEventPhotographCommands(commands, Validate, presentPhotograph);
            }
        }
    }
}
