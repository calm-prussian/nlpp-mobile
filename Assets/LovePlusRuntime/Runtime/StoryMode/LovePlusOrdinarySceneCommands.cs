using System;

namespace LovePlus.Scenario
{
    // StudioModelManager state survives replacement of its stage VM. Rendering
    // remains the host's responsibility. Opcode87 retains the arity accumulator.
    public static class LovePlusOrdinarySceneCommands
    {
        public static void Bind(NativeCommandRegistry commands, LovePlusOrdinaryScenePresentationState state,
            Action<uint, uint> restoreCamera, Action<uint> restoreMotion,
            LovePlusOrdinaryDialogueCache dialogueCache = null, IScenarioPresentationSink presentation = null,
            IScenarioSecondaryBackgroundSink background = null)
        {
            BindBackup(commands, state, restoreCamera, restoreMotion, dialogueCache, presentation, background: background);
            BindStudioSlots(commands, state, background);
        }

        internal static ScenarioCommandResult ExecuteDrawLowerLcd(NativeCommandContext context,
            LovePlusOrdinaryScenePresentationState state, IScenarioSecondaryBackgroundSink background)
        {
            if (state != null)
            {
                state.SetAll(2, 0);
                background?.SetBackgroundLowerLcdRequested(true);
            }
            return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
        }

        public static void BindStudioSlots(NativeCommandRegistry commands, LovePlusOrdinaryScenePresentationState state,
            IScenarioSecondaryBackgroundSink background = null)
        {
            commands.Register(518, context => ExecuteDrawLowerLcd(context,
                LovePlusCameraPresentationCommands.Read(context.Runtime)?.ProcessPresent != false ? state : null,
                background), replace: true);
            commands.Register(951, context =>
            {
                if (context.Arguments.Count != 0 &&
                    LovePlusCameraPresentationCommands.Read(context.Runtime)?.ProcessPresent != false)
                    state.Change3DMode(context.RequireLastArgument() != 0);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }

        //The same C1 owner is also present in TripHome. Bind only these three
        //commands there, without replacing that host's other scene rules.
        public static void BindBackup(NativeCommandRegistry commands, LovePlusOrdinaryScenePresentationState state,
            Action<uint, uint> restoreCamera, Action<uint> restoreMotion,
            LovePlusOrdinaryDialogueCache dialogueCache = null, IScenarioPresentationSink presentation = null,
            Action<NativeCommandContext> validate = null, IScenarioSecondaryBackgroundSink background = null)
        {
            if (commands == null || state == null || restoreCamera == null || restoreMotion == null)
                throw new ArgumentNullException();
            //231604 reads the camera snapshot made by516, not the current
            //camera selector.2309f4 clears its availability after restoration.
            commands.Register(815, context =>
            {
                validate?.Invoke(context);
                return ScenarioCommandResult.Completed(state.HasBackup
                    ? unchecked((uint)state.SavedCameraSelector) : uint.MaxValue);
            }, replace: true);
            commands.Register(516, context =>
            {
                validate?.Invoke(context);
                state.Backup();
                dialogueCache?.Disable();
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
            commands.Register(517, context =>
            {
                validate?.Invoke(context);
                if (state.Restore())
                {
                    restoreCamera(unchecked((uint)state.CameraSelector),
                        LovePlusOrdinaryScenePresentationState.RestoreDuration(context.Arguments));
                    restoreMotion(unchecked((uint)state.MotionSelector));
                }
                if (LovePlusCameraPresentationCommands.Read(context.Runtime)?.ProcessPresent != false)
                    background?.SetBackgroundLowerLcdRequested(false);
                dialogueCache?.Enable();
                if (dialogueCache != null && LovePlusOrdinaryDialogueCache.ShouldReplay(context.Arguments))
                    dialogueCache.Replay(presentation);
                return ScenarioCommandResult.Completed((uint)context.Arguments.Count);
            }, replace: true);
        }
    }
}
