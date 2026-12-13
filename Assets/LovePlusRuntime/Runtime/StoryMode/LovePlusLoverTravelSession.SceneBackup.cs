using System;

namespace LovePlus.Scenario
{
    public sealed partial class LovePlusLoverTravelSession
    {
        //4c227c ->54f77c/54ef14 constructs one manager.slot6 C1. Its+fc
        //binding and snapshot survive every script on this same TripHome.
        private LovePlusOrdinaryScenePresentationState scenePresentation = new LovePlusOrdinaryScenePresentationState();

        public LovePlusOrdinaryScenePresentationState ScenePresentation => scenePresentation;

        public void ConfigureSceneBackupCommands(NativeCommandRegistry commands,
            Action<uint, uint> restoreCamera, Action<uint> restoreMotion, IScenarioSecondaryBackgroundSink background = null,
            LovePlusOrdinaryDialogueCache dialogueCache = null, IScenarioPresentationSink presentation = null)
        {
            if (IsDisposed || !HomeOpened || runtime == null || scenePresentation == null)
                throw new InvalidOperationException("Travel backup commands require this TripHome's active script.");
            var owner = runtime;
            LovePlusOrdinarySceneCommands.BindBackup(commands, scenePresentation, restoreCamera, restoreMotion,
                dialogueCache: dialogueCache, presentation: presentation,
                validate: context =>
                {
                    if (IsDisposed || scenePresentation == null || !ReferenceEquals(runtime, owner) ||
                        !ReferenceEquals(context.Runtime, owner) || !ReferenceEquals(owner.LoverScriptProcess, Process))
                        throw new InvalidOperationException("Travel backup command belongs to a retired script or TripHome.");
                }, background: background);
        }

        private void RetireScenePresentation() => scenePresentation = null;
    }
}
