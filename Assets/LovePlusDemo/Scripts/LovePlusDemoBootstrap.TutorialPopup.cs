using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusTutorialPopupSession tutorialPopupSession;
        private ScenarioRuntime tutorialPopupRuntime;
        private LovePlusTutorialPopupPanel tutorialPopupPanel;
        private Action<Exception> tutorialPopupFailure;

        private void ConfigureTutorialPopup(NativeCommandRegistry commands)
        {
            RetireTutorialPopup();
            if (capsulePlayback != null || persistentSession == null ||
                persistentSession.StoryMode.Phase == LovePlusStoryModePhase.NewGameSetup) return;
            var runtime = scenarioDriver.Runtime;
            var slot = persistentSession;
            var guide = slot?.Guide;
            LovePlusTutorialPopupSession owner = null;
            owner = new LovePlusTutorialPopupSession(guide, runtime,
                () => ReferenceEquals(tutorialPopupSession, owner) &&
                      ReferenceEquals(scenarioDriver?.Runtime, runtime) &&
                      slot != null && ReferenceEquals(persistentSession, slot) && ReferenceEquals(slot.Guide, guide),
                request =>
                {
                    if (tutorialPopupPanel == null)
                    {
                        tutorialPopupPanel = gameObject.AddComponent<LovePlusTutorialPopupPanel>();
                        var texts = LovePlusFriendMailTextCatalog.LoadFromResources();
                        tutorialPopupPanel.Initialize(safeAreaRoot, uiFont, index => texts.Resolve(0x1900, index),
                            selector => audioPresentation?.PlayFrameSynchronizedEffect(selector));
                    }
                    tutorialPopupPanel.Show(request, result => owner.BeginClose(request, result),
                        () => owner.FinishClose(request), error => runtime.ReportExternalFailure(error));
                });
            tutorialPopupSession = owner;
            tutorialPopupRuntime = runtime;
            tutorialPopupFailure = _ =>
            {
                if (ReferenceEquals(tutorialPopupRuntime, runtime)) RetireTutorialPopup();
            };
            runtime.ExecutionFaulted += tutorialPopupFailure;
            owner.Configure(commands);
        }

        private void RetireTutorialPopup()
        {
            if (tutorialPopupRuntime != null && tutorialPopupFailure != null)
                tutorialPopupRuntime.ExecutionFaulted -= tutorialPopupFailure;
            tutorialPopupFailure = null;
            tutorialPopupSession?.Dispose();
            tutorialPopupSession = null;
            tutorialPopupRuntime = null;
            tutorialPopupPanel?.HideImmediately();
        }
    }
}
