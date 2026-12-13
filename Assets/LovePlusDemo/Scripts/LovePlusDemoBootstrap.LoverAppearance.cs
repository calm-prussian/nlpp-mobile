using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverModeState CurrentFashionLover()
        {
            if (capsulePlayback?.Context != null) return capsulePlayback.Context.Lover;
            if (eventGalleryReplay)
                return (eventGalleryContext ?? throw new InvalidOperationException("Gallery private Relationship is unavailable.")).Lover;
            if (IsDeferredScene) return loverDeferred.Progression.LoverMode;
            if (activePlayMode == DemoPlayMode.LoverArchiveReplay && HasLoverArchiveReplay)
                return LoverArchiveProgression.LoverMode;
            if (loverQuizTransaction != null && ReferenceEquals(loverQuizTransaction.State, activeScenarioState))
                return loverQuizTransaction.Lover;
            if (callingDateSession != null && ReferenceEquals(callingDateSession.State, activeScenarioState))
                return callingDateSession.Progression.LoverMode;
            if (loverDateSession != null && ReferenceEquals(loverDateSession.State, activeScenarioState))
                return loverDateSession.Progression.LoverMode;
            if (renewalDateOwner != null && ReferenceEquals(renewalDateOwner.State, activeScenarioState))
                return renewalDateOwner.Progression.LoverMode;
            if (loverTravelSession != null && ReferenceEquals(loverTravelSession.State, activeScenarioState))
                return loverTravelSession.Progression.LoverMode;
            if (skipSession != null && ReferenceEquals(skipSession.State, activeScenarioState))
                return skipSession.Progression.LoverMode;
            var lover = persistentSession.Progression.LoverMode;
            return activePlayMode == DemoPlayMode.ScriptBankReplay || activePlayMode == DemoPlayMode.SceneReplay
                ? LovePlusLoverModeState.FromSnapshot(lover.CaptureSnapshot()) : lover;
        }

        private LovePlusLoverAppearanceState CurrentLoverAppearance(uint girl)
        {
            var lover = CurrentFashionLover();
            return lover.IsActive && lover.GirlId == girl ? lover.Appearance : null;
        }

        private LovePlusSavedAppearance ReadScriptFashionRelationshipAppearance(uint girl) =>
            LovePlusSavedAppearance.ForFashionRelationship(CurrentFashionLover(), girl);

        private LovePlusLoverAppearanceState AcquireDramaHairAppearance(uint girl)
        {
            var appearance = LovePlusDramaHair.AcquireLover(girl, CurrentFashionLover());
            if (appearance != null)
                (activeScenarioState ?? persistentSession.ScenarioState).WriteSavedAppearance(girl, appearance.ToSavedAppearance());
            return appearance;
        }

        // Invoked by actual unlocked419320 access, never environment setup.
        private void AcquireStoryLoverAppearance(uint girl)
        {
            var lover = CurrentFashionLover();
            if (!lover.IsActive || lover.GirlId != girl) return;
            //A standalone replay owns an isolated game state. Lazy Fashion
            //initialization must not mutate the live Lover simply because its
            //character is selected while previewing an original script.
            if (lover.Appearance == null || !lover.CharacterType.HasValue)
                throw new NotSupportedException("Original Lover appearance owner is unavailable in this save.");
            lover.Appearance.EnsureInitializedForFashion(girl, unchecked((uint)lover.CharacterType.Value));
            // Always synchronize the read projection: already initialized owners
            // can have changed through another real appearance command.
            (activeScenarioState ?? persistentSession.ScenarioState)
                .WriteSavedAppearance(girl, lover.Appearance.ToSavedAppearance());
        }
    }
}
