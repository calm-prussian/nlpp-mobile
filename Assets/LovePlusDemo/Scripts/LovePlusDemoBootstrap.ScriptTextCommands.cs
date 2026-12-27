using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverDateTextScope sceneScriptText;
        private ScenarioGameState sceneScriptTextState;
        private LovePlusLoverDateTextScope openingScriptText;
        private LovePlusLoverScriptTextCommands sceneScriptTextCommands;
        private LovePlusScriptCallingNameVoice sceneCallingNameVoice;
        private Func<uint, uint?> sceneCallingVoiceResolver;

        private void RetireSceneScriptTextCommands()
        {
            RetireReviewedQuizOwners();
            RetireFriendStateCommands();
            RetireQuestCommandOwners();
            RetireQuestDestinationMap();
            RetireVisitCommandOwners();
            RetireFashionFeedbackCommands();
            RetireCallingNameCommands();
            LovePlusProcessRichTextCommands.Retire(nativeRichTextRuntime);
            nativeRichTextRuntime = null;
            RetirePresentationControls();
            if (scenarioPresentation != null && ReferenceEquals(scenarioPresentation.SpecialVoiceResolver, sceneCallingVoiceResolver))
                scenarioPresentation.SpecialVoiceResolver = null;
            sceneCallingNameVoice?.Dispose(); sceneCallingNameVoice = null;
            sceneCallingVoiceResolver = null;
            sceneScriptTextCommands?.Dispose(); sceneScriptTextCommands = null;
            sceneScriptText = null; sceneScriptTextState = null;
            skipText?.Dispose(); skipText = null;
            loverTravelText?.Dispose(); loverTravelText = null;
            openingScriptText?.Dispose(); openingScriptText = null;
        }

        private void ConfigureSceneScriptTextCommands(NativeCommandRegistry commands, bool borrowedHome = false)
        {
            var runtime = scenarioDriver.Runtime;
            if (eventGalleryReplay)
            {
                openingScriptText = new LovePlusLoverDateTextScope(dialogueTextResolver,
                    LovePlusFriendMailTextCatalog.LoadFromResources());
                LovePlusEventGalleryReplayContext.InitializeText(runtime.GameState, currentGalleryEntry,
                    openingScriptText, LovePlusFriendMailTextCatalog.LoadFromResources(),
                    runtime.ScriptInputClock ?? throw new InvalidOperationException("Gallery process clock is unavailable."),
                    eventGalleryContext.Profile);
                sceneScriptText = openingScriptText; sceneScriptTextState = runtime.GameState;
            }
            else if (sceneScriptText == null && (activePlayMode == DemoPlayMode.StoryOpening ||
                IsScheduledLoverScene || selectedScene?.Key == "p000"))
            {
                openingScriptText = new LovePlusLoverDateTextScope(dialogueTextResolver,
                    LovePlusFriendMailTextCatalog.LoadFromResources());
                BindLoverCallingNameText(openingScriptText, runtime.GameState, ScheduledLoverProgression.LoverMode,
                    ScheduledLoverStory.Profile);
                if (runtime.ScriptInputClock.HasValue)
                    openingScriptText.SetStageClock(LovePlusLoverDateStageRules.Clock.FromDateTime(runtime.ScriptInputClock.Value));
            }
            if (sceneScriptText == null) return;
            if (!ReferenceEquals(sceneScriptTextState, runtime.GameState))
                throw new InvalidOperationException("Script text commands must use their actual VM state.");
            sceneScriptTextCommands?.Dispose();
            var sharedHome = eventGalleryReplay || borrowedHome || IsScheduledLoverScene &&
                ScheduledLoverProgression.LoverMode.IsActive || activePlayMode == DemoPlayMode.LoverDate ||
                activePlayMode == DemoPlayMode.Skip || activePlayMode == DemoPlayMode.LoverTravel ||
                activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null;
            var replay = runtime.LoverScriptProcess?.Replay ?? runtime.LoverDateStageContext?.Process?.Replay;
            if (eventGalleryReplay) replay = 2;
            if (!replay.HasValue && (borrowedHome || activePlayMode == DemoPlayMode.StoryOpening ||
                IsScheduledLoverScene)) replay = 0;
            sceneScriptTextCommands = new LovePlusLoverScriptTextCommands(runtime, sceneScriptText,
                LovePlusFriendMailTextCatalog.LoadFromResources(), processPresent: true, playerPresent: true,
                replay: replay, flagOwnerPresent: sharedHome ? true : (bool?)null,
                settingsPresent: sharedHome ? true : (bool?)null,
                readOnlyReplay: activePlayMode == DemoPlayMode.SceneReplay);
            runtime.ScriptTextCommands = sceneScriptTextCommands;
            //762/763 use the global TRB reader and current replacement bank,
            //independently of any FoodDraw/FoodComu task. Bind only; keep the
            //ordinary replay and Scheduled handlers' existing outer guards.
            var foodTextScope = sceneScriptText;
            var foodTextOwner = sceneScriptTextCommands;
            LovePlusQuizCommands.BindText(runtime, foodTextScope,
                LovePlusFriendMailTextCatalog.LoadFromResources(), () =>
                {
                    if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                        !ReferenceEquals(sceneScriptText, foodTextScope) ||
                        !ReferenceEquals(sceneScriptTextCommands, foodTextOwner))
                        throw new InvalidOperationException("Quiz subject text belongs to a retired scene text scope.");
                });
            BindItemNameText(runtime, foodTextScope, foodTextOwner, LovePlusFriendMailTextCatalog.LoadFromResources());
            LovePlusLoverFoodTextCommands.Bind(runtime, foodTextScope,
                LovePlusFriendMailTextCatalog.LoadFromResources(), () =>
                {
                    if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) ||
                        !ReferenceEquals(sceneScriptText, foodTextScope) ||
                        !ReferenceEquals(sceneScriptTextCommands, foodTextOwner))
                        throw new InvalidOperationException("Food text belongs to a retired scene text scope.");
                });
            sceneCallingNameVoice?.Dispose();
            var friend = activePlayMode == DemoPlayMode.ScheduledEvent && !ScheduledLoverProgression.LoverMode.IsActive;
            var namesText = LovePlusFriendMailTextCatalog.LoadFromResources();
            LovePlusPlayerProfile namesProfile = null;
            uint? namesGirl = null;
            if (eventGalleryReplay)
            {
                namesProfile = new LovePlusPlayerProfile(namesText.Resolve(0x718a, 2), namesText.Resolve(0x718a, 3),
                    namesText.Resolve(0x718a, 4), namesText.Resolve(0x718a, 5), 1, 1);
                namesGirl = currentGalleryEntry.ReplayFriendMode ? uint.MaxValue : (uint)currentGalleryEntry.Girl;
            }
            else if (friend) { namesProfile = ScheduledLoverStory.Profile; namesGirl = ScheduledLoverProgression.ProfileGirl; }
            var namesScope = sceneScriptText;
            sceneCallingNameVoice = new LovePlusScriptCallingNameVoice(runtime, namesProfile, namesGirl,
                eventGalleryReplay ? currentGalleryEntry.ReplayFriendMode : friend,
                replay, namesText, namesScope.SetNativeSlot,
                () => ReferenceEquals(scenarioDriver?.Runtime, runtime) && ReferenceEquals(sceneScriptText, namesScope));
            if (eventGalleryReplay || friend)
            {
                sceneCallingVoiceResolver = sceneCallingNameVoice.Resolve;
                scenarioPresentation.SpecialVoiceResolver = sceneCallingVoiceResolver;
            }
            sceneScriptTextCommands.InitializeBandText();
            if (IsScheduledLoverScene && scheduledInteraction != null)
                scheduledInteraction.GuardSceneCommands(commands, 102, 762, 763, 764, 765);
            RefreshPresentationControlTextBinding();
            RefreshCallingNameVoiceBinding();
        }

        private ScenarioCommandResult SetOpeningFirstPerson(NativeCommandContext command)
        {
            var result = LovePlusLoverScriptTextCommands.ExecuteBound(command);
            if (command.Arguments.Count != 0 && command.Runtime.ScriptTextCommands?.CanWriteFirstPerson == true)
            {
                var value = unchecked((byte)command.RequireLastArgument());
                if (value <= 1) activeOpeningProfile.SetFirstPersonStyle(value);
            }
            return result;
        }
    }
}
