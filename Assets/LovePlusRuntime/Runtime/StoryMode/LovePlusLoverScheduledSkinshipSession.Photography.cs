using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverScheduledSkinshipSession
    {
        public LovePlusPhotographySession Photography { get; private set; }
        private Action closePhotography;

        public void ConfigurePhotography(NativeCommandRegistry commands, LovePlusLoverItemInventory inventory, LovePlusScriptGlobalInputs globals,
            Action<uint> setCamera, Action<LovePlusPhotographySession> prepare,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForCompletion, Action close,
            Func<LovePlusPhotographySession, ScenarioCommandResult> waitForReadiness,
            Action resetBackground, Action<LovePlusPhotographyStudio> applyStudio, Action<byte[]> presentEventPhotograph = null)
        {
            if (disposed) throw new ObjectDisposedException(nameof(LovePlusLoverScheduledSkinshipSession));
            if (runtime == null || runtime.Status != ScenarioRuntimeStatus.Idle || commands == null || inventory == null || globals == null ||
                setCamera == null || prepare == null || waitForCompletion == null || close == null || waitForReadiness == null ||
                resetBackground == null || applyStudio == null || Photography != null)
                throw new InvalidOperationException("Scheduled photography requires its idle scene and actual owners/output consumers.");
            var script = runtime;
            var generation = bindingGeneration;
            void RequireOrdinaryGlobals()
            {
                if (globals.DatePresent != false || globals.StandbyPhotography != 0)
                    throw new NotSupportedException("Ordinary photography requires the actual absent Date/Standby observations.");
            }
            var relationship = new LovePlusLoverRelationshipReadContext(lover, friends);
            var photography = new LovePlusPhotographySession(state, new LovePlusLoverSharedStock(state, inventory));
            photography.BindPoseOwners(girl => (uint)LovePlusGirlFeelingRules.Level(
                    (int)relationship.CharacterType(girl), unchecked((short)relationship.RawFeeling(girl))), background, null, false);
            photography.BindFeedbackPersonality(girl => LovePlusFriendModeNativeRules.ScriptNumberForCharacterType(
                (uint)girl, (int)relationship.CharacterType((uint)girl)) - 1);
            //Ordinary Home has no active Date/Standby task. Do not borrow a
            //previous Date's effects or its loaded photography record count.
            photography.BindFeedbackDate(() => { RequireOrdinaryGlobals(); return 0; });
            photography.Configure(commands, setCamera, prepare, waitForCompletion, close,
                waitForReadiness, resetBackground, applyStudio, context =>
                {
                    ValidateBinding(context, generation);
                    if (!ReferenceEquals(runtime, script) || !ReferenceEquals(Photography, photography))
                        throw new InvalidOperationException("Photography command belongs to a retired scheduled scene.");
                    var native = context.Operation.function_id;
                    if (!photography.HasSceneFilm && (native == 1112 || native == 1037 || context.Arguments.Count > 0 &&
                        (native == 902 || native == 903 || native == 947 || native == 954 || native == 1110)))
                    {
                        RequireOrdinaryGlobals();
                        //Home4b7ffc->173d28 supplies the film before scripts,
                        //including903 without947. Materialize only on camera
                        //use so unrelated old-save events need no missing Work.
                        photography.InitializeSceneFilm();
                    }
                });
            Photography = photography;
            photography.ConfigureStoryCameraCommands(commands, context => ValidateBinding(context, generation), runtime: script);
            if (presentEventPhotograph != null)
                photography.ConfigureEventPhotographCommands(commands, context => ValidateBinding(context, generation), presentEventPhotograph);
            closePhotography = close;
            GuardSceneCommands(commands, 1061);
        }

        private void DisposePhotography()
        {
            if (Photography == null) return;
            if (runtime != null && ReferenceEquals(runtime.LoverScriptProcess, Process) &&
                ReferenceEquals(runtime.LoverSkinshipHost, Host) && runtime.Status != ScenarioRuntimeStatus.Completed &&
                runtime.Status != ScenarioRuntimeStatus.Faulted)
                runtime.ReportExternalFailure(new OperationCanceledException("Scheduled photography scene was retired."));
            var close = closePhotography;
            var owner=Photography;
            closePhotography = null;
            try { close?.Invoke(); }
            finally { owner.RetireNativeGyroOwner();if(ReferenceEquals(Photography,owner))Photography = null; }
        }
    }
}
