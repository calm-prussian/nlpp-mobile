using System;
using System.Threading.Tasks;
using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>
    /// Measures only actual glTFast/model preparation work accumulated within the
    /// current <see cref="Time.frameCount"/> (independent of earlier
    /// <c>MonoBehaviour.Update</c> duration) and adapts the per-frame work slice
    /// to whether the screen is covered by loading/fade, preparing the off-screen
    /// Title heroine, running normal gameplay, or warming background caches.
    /// </summary>
    internal sealed class LovePlusWorkBudgetDeferAgent : MonoBehaviour, GLTFast.IDeferAgent
    {
        private Func<double> budgetResolver;
        private int sliceFrame = -1;
        private double sliceStartTime;
        private double sliceBudgetSeconds = 0.0055;

        public void BindBudgetResolver(Func<double> resolver)
        {
            budgetResolver = resolver;
            sliceFrame = -1;
        }

        public bool ShouldDefer() => !FitsInCurrentFrame(0.0);

        public bool ShouldDefer(float duration) => !FitsInCurrentFrame(duration);

        private bool FitsInCurrentFrame(double duration)
        {
            if (!Application.isPlaying) return true;
            var frame = Time.frameCount;
            var now = Time.realtimeSinceStartupAsDouble;
            if (frame != sliceFrame)
            {
                sliceFrame = frame;
                sliceStartTime = now;
                sliceBudgetSeconds = budgetResolver != null ? budgetResolver() : 0.0055;
            }
            return duration <= sliceBudgetSeconds - (now - sliceStartTime);
        }

        public Task BreakPoint() => ShouldDefer() ? YieldOnceAsync() : Task.CompletedTask;

        public Task BreakPoint(float duration) => ShouldDefer(duration) ? YieldOnceAsync() : Task.CompletedTask;

        private static async Task YieldOnceAsync() => await Task.Yield();
    }

    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly LovePlusTitleSystemState titleSystemState = new LovePlusTitleSystemState();
        private bool titleLoverAppearanceLoading;
        private int titleAppearanceGeneration;
        private sealed class TitleAppearancePreparation
        {
            public LovePlusPersistentSession Session;
            public ScenarioGameState State;
            public LovePlusTitleGirlSelection Selection;
            public DateTime Clock;
            public LovePlusTitleLoverCoordinate.Prepared Prepared;
            public Exception Failure;
        }
        private TitleAppearancePreparation preparedTitleAppearance;
        private TitleAppearancePreparation pendingTitleAppearance;
        private LovePlusExternalModelCommandSession pendingTitleActor;
        private int pendingTitleActorLifetime;

        private LovePlusTitleGirlSelection PrepareTitleGirlSelection(int girl, DateTime clock)
        {
            var input = new TitleAppearancePreparation
            {
                Session = persistentSession,
                State = persistentSession.ScenarioState,
                Clock = clock
            };
            if (persistentSession.Progression.FriendMode.LoverGirlId >= 0 && scenarioFashionSession != null)
            {
                // 3c7930 state0 calls3c7518/Fashion419320 before state1
                // queries405cc8. Both consume the same process random stream.
                // Resource loading below must not roll the clothing a second time.
                fashionPresentation.ResetCharacter((uint)girl);
                try { input.Prepared = PrepareTitleOutfit(input, girl); }
                catch (Exception exception) { input.Failure = exception; }
            }
            input.Selection = new LovePlusTitleGirlSelection(persistentSession, girl, clock);
            preparedTitleAppearance = input;
            return input.Selection;
        }

        private LovePlusTitleLoverCoordinate.Prepared PrepareTitleOutfit(TitleAppearancePreparation input, int girl)
        {
            var lover = input.Session.Progression.LoverMode;
            return LovePlusTitleLoverCoordinate.Prepare((uint)girl, input.Clock,
                input.Session.StoryMode.Profile, input.Session.Progression.ProfileConfessionDate ?? lover.RelationshipStartedDate,
                lover, input.State, fashionPresentation.CaptureEquipment((uint)girl),
                unchecked((short)new LovePlusPlayerAbilityState(input.State).Get(3)), titleSystemState);
        }

        private bool IsCurrentTitleAppearance(TitleAppearancePreparation input, int generation) =>
            generation == titleAppearanceGeneration &&
            ReferenceEquals(persistentSession, input.Session) &&
            ReferenceEquals(persistentSession.ScenarioState, input.State) &&
            titleRoot != null && titleRoot.activeInHierarchy &&
            (titlePresentation.Phase == LovePlusTitlePhase.Intro ||
             titlePresentation.Phase == LovePlusTitlePhase.TouchStart);

        private void CancelPendingTitleLoverAppearance()
        {
            if (!titleLoverAppearanceLoading) return;
            ++titleAppearanceGeneration;
            titleLoverAppearanceLoading = false;
            var input = pendingTitleAppearance;
            var actor = pendingTitleActor;
            pendingTitleAppearance = null;
            pendingTitleActor = null;
            if (input != null && ReferenceEquals(persistentSession, input.Session) &&
                ReferenceEquals(persistentSession.ScenarioState, input.State) &&
                ReferenceEquals(scenarioFashionSession, actor) &&
                actor != null && actor.LifetimeGeneration == pendingTitleActorLifetime)
                actor.Deactivate();
            // The embedded actor was already prepared before the external load.
            // It still needs to finish the requested919 exit and open the menu.
            if (titleRoot != null && titleRoot.activeInHierarchy && titleGirlPlayback?.Active == true)
                titlePresentation.SetTitleGirlResourcesReady(true);
        }

        private static LovePlusFashionCoordinateEnvironment BuildFriendTitleCoordinateEnvironment(
            TitleAppearancePreparation input) =>
            new LovePlusFashionCoordinateEnvironment
            {
                CurrentDate = () => LovePlusOriginalCalendarDateSeed.ForDeviceLocalDate(input.Clock),
                CurrentState = () => input.State,
                CurrentLoverGirl = () => -1,
                CurrentCharacterType = girl => input.Session.Progression.Relationship(girl).CharacterType,
                CurrentBackground = () => -1,
                CurrentHour = () => input.Clock.Hour,
                FriendStoryStage = girl => LovePlusFriendContactMailResolver.QualificationKind(input.State, (int)girl)
            };

        private void BeginTitleLoverAppearance(LovePlusTitleGirlSelection selection, LovePlusLoadedScenario loaded)
        {
            titleLoverAppearanceLoading = false;
            var generation = ++titleAppearanceGeneration;
            var input = preparedTitleAppearance;
            preparedTitleAppearance = null;
            if (selection == null || scenarioFashionSession == null) return;
            if (input == null || !ReferenceEquals(input.Selection, selection) ||
                !ReferenceEquals(input.Session, persistentSession) ||
                !ReferenceEquals(input.State, persistentSession.ScenarioState))
            {
                // Explicit prepared-selection debug callers have no production
                // selection transaction. Retain their declared route while
                // preparing its actual wardrobe, without reselecting a token.
                input = new TitleAppearancePreparation
                {
                    Session = persistentSession,
                    State = persistentSession.ScenarioState,
                    Selection = selection,
                    Clock = LoverLocalNow
                };
            }
            titleLoverAppearanceLoading = true;
            pendingTitleAppearance = input;
            pendingTitleActor = scenarioFashionSession;
            pendingTitleActorLifetime = scenarioFashionSession.LifetimeGeneration;
            _ = PrepareTitleLoverAppearanceAsync(input, loaded, generation);
        }

        private async Task PrepareTitleLoverAppearanceAsync(TitleAppearancePreparation input,
            LovePlusLoadedScenario loaded, int generation)
        {
            // Yield until Show has established its loading phase; original Title
            // waits for the character archive independently of the logo animation.
            await Task.Yield();
            try
            {
                if (!IsCurrentTitleAppearance(input, generation)) return;
                var selection = input.Selection;
                var actor = pendingTitleActor;
                if (actor == null || actor.LifetimeGeneration != pendingTitleActorLifetime) return;
                actor.SetVisible(false);
                LovePlusTitleLoverCoordinate.Prepared prepared = null;
                LovePlusCommittedFashionState committed = null;
                LovePlusFashionAppearanceState appearance = null;
                void CaptureCloth(LovePlusCommittedFashionState value) => committed = value;
                void CaptureAppearance(LovePlusFashionAppearanceState value) => appearance = value;
                fashionPresentation.FashionCommitted += CaptureCloth;
                fashionPresentation.AppearanceChanged += CaptureAppearance;
                try
                {
                    if (selection.FriendMode)
                    {
                        fashionPresentation.ApplyFriendTitleOutfit((uint)selection.Girl,
                            BuildFriendTitleCoordinateEnvironment(input));
                    }
                    else
                    {
                        if (input.Failure != null)
                            throw new InvalidOperationException("Original Title wardrobe preparation failed.", input.Failure);
                        prepared = input.Prepared ?? PrepareTitleOutfit(input, selection.Girl);
                        fashionPresentation.ApplyTitleOutfit((uint)selection.Girl, prepared);
                    }
                }
                finally
                {
                    fashionPresentation.FashionCommitted -= CaptureCloth;
                    fashionPresentation.AppearanceChanged -= CaptureAppearance;
                }
                if (committed == null) throw new InvalidOperationException("Original Title outfit has no resolved body.");
                if (!IsCurrentTitleAppearance(input, generation) || actor.LifetimeGeneration != pendingTitleActorLifetime) return;
                // Skip redundant baseline-only ActivateAsync before ApplyFashionStateAsync:
                // ApplyFashionStateAsync activates the session, initializes libraries, and
                // assembles baseline + outfit + hair in one pass while keeping actor hidden.
                await actor.ApplyFashionStateAsync(committed);
                if (!IsCurrentTitleAppearance(input, generation) || actor.LifetimeGeneration != pendingTitleActorLifetime) return;
                if (committed.HairResolution == null && appearance != null)
                    await actor.ApplyAppearanceStateAsync(appearance);
                if (!IsCurrentTitleAppearance(input, generation) || actor.LifetimeGeneration != pendingTitleActorLifetime) return;
                if (!selection.FriendMode && prepared != null)
                {
                    input.Session.Progression.LoverMode.ApplyPreparedDateAppearance(
                        new LovePlusLoverDateCoordinate.PreparedOutfit
                        { Owner = prepared.Owner, Relationship = prepared.Relationship });
                }
                var visibleBody = prepared != null
                    ? (uint)prepared.Outfit.Visible.Cloth[0]
                    : committed.Resolution.Selector;
                actor.SetVisible(true);
                titleGirlPlayback.Prepare(input.Session, characterPresentation, selection, loaded,
                    scenarioPresentation.VoiceResolver, dialogueAudioSource, GetComponent<LovePlusVoiceLipSync>().StartVoice,
                    titlePresentation.VisitCount > 1, visibleBody, actor);
                titlePresentation.RegisterTitleGirlPlayback(titleGirlPlayback, worldCamera, cameraPresentation.OriginalFieldOfViewDegrees);
                titlePresentation.SetTitleGirlResourcesReady(true);
                LovePlusStartupTimingHistory.NoteTitleGirl3dReady(Time.realtimeSinceStartupAsDouble);
                if (selection.FriendMode)
                    Debug.Log($"LOVEPLUS_TITLE_FRIEND_OUTFIT: girl={selection.Girl}, month={input.Clock.Month}, body={visibleBody}");
                else
                    Debug.Log($"LOVEPLUS_TITLE_LOVER_OUTFIT: girl={selection.Girl}, branch={prepared.Branch}, body={visibleBody}");
            }
            catch (Exception exception)
            {
                // Keep the existing playable title if a legacy save has no
                // original wardrobe owner; never invent an owned garment.
                if (!IsCurrentTitleAppearance(input, generation)) return;
                Debug.LogError("LOVEPLUS_TITLE_LOVER_OUTFIT_FAILED: " + exception);
                if (ReferenceEquals(scenarioFashionSession, pendingTitleActor) &&
                    pendingTitleActor?.LifetimeGeneration == pendingTitleActorLifetime)
                    pendingTitleActor.Deactivate();
                titlePresentation.SetTitleGirlResourcesReady(true);
            }
            finally
            {
                if (generation == titleAppearanceGeneration)
                {
                    titleLoverAppearanceLoading = false;
                    pendingTitleAppearance = null;
                    pendingTitleActor = null;
                }
            }
        }
    }
}
