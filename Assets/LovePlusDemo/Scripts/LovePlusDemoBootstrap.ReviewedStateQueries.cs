using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        //Called after the actual scene/transaction owners and script clock are
        //bound, before archive query wrappers are installed. Only attaches the
        //inputs; it does not replace a host's815/168/1093 or replay handlers.
        private void ConfigureReviewedStateQueryOwners(NativeCommandRegistry commands)
        {
            var runtime = scenarioDriver?.Runtime;
            if (runtime == null) return;
            var gallery = eventGalleryReplay ? eventGalleryContext ??
                throw new InvalidOperationException("The Gallery script has no private context.") : null;
            var progression = gallery != null ? null : activePlayMode == DemoPlayMode.Skip ? skipSession?.Progression :
                activePlayMode == DemoPlayMode.LoverTravel ? loverTravelSession?.Progression :
                activePlayMode == DemoPlayMode.LoverDate ? loverDateSession?.Progression :
                activePlayMode == DemoPlayMode.CallingDate ? callingDateSession?.Progression :
                activePlayMode == DemoPlayMode.DokodemoDate ? dokodemoDateSession?.Progression :
                activePlayMode == DemoPlayMode.LoverArchiveReplay ? loverArchiveEvent?.Progression ?? loverArchiveDate?.Progression :
                ScheduledLoverProgression;
            if (gallery == null && progression == null) throw new InvalidOperationException("The current script has no actual progression owner.");
            var lover = gallery?.Lover ?? progression.LoverMode;
            var profile = gallery?.Profile
                ?? (activePlayMode == DemoPlayMode.LoverTravel && loverTravelSession?.IsReplay == true
                    ? loverTravelSession.ReplayProfile : null)
                ?? (activePlayMode == DemoPlayMode.DokodemoDate && dokodemoDateSession != null
                    ? dokodemoDateSession.Profile : null)
                ?? (activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveEvent != null
                    ? loverArchiveEvent.Profile : ScheduledLoverStory.Profile);
            var calendar = gallery != null ? null : activePlayMode == DemoPlayMode.LoverDate ? loverDateSession.Calendar :
                activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null ? loverArchiveDate.Calendar :
                new LovePlusLoverCalendar(profile, progression.ProfileConfessionDate, progression.LoverMode.GirlId);
            var replay = runtime.LoverScriptProcess?.Replay ?? runtime.LoverDateStageContext?.Process?.Replay ??
                (eventGalleryReplay ? (byte)2 : (byte)0);
            //4b99b4 builds Home Context+10 with458510 at the captured Home
            //clock. Standalone telephone/Quiz adapters have no copied B5
            //context: rebuild that missing observation, without changing the
            //global weather or overwriting an explicit181/archive observation.
            if (!runtime.ScriptWeather.HasValue &&
                (activePlayMode == DemoPlayMode.LoverTelephone || activePlayMode == DemoPlayMode.LoverQuiz) &&
                !IsDeferredScene && replay == 0 && lover.IsActive &&
                runtime.ScriptInputClock.HasValue && calendar != null)
            {
                var clock = runtime.ScriptInputClock.Value;
                if (LovePlusLoverWeatherResolver.TryResolve(clock, calendar.ForcedSunny(clock), out var weather, out _))
                    runtime.ScriptWeather = weather.selected;
            }
            //3e914c initializes Context+94 to0; Gallery keeps that value.
            byte? category = 0;
            if (activePlayMode == DemoPlayMode.Skip && skipSession != null)
                category = skipSession.Plan.Action(skipSession.Plan.CurrentSlot).Category;
            else if (IsScheduledLoverScene && lover.IsActive)
                category = loverHomeActionCategory;
            Func<int> backgroundOverride = () => LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime);
            var boundProcess = runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process;
            var boundStage = runtime.LoverDateStageContext;
            Action validateOwner = () =>
            {
                if (!ReferenceEquals(scenarioDriver?.Runtime, runtime) || !ReferenceEquals(activeScenarioState, runtime.GameState))
                    throw new InvalidOperationException("The reviewed script-query owner has retired.");
                if (!ReferenceEquals(runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process, boundProcess) ||
                    !ReferenceEquals(runtime.LoverDateStageContext, boundStage) || boundStage?.IsDisposed == true)
                    throw new InvalidOperationException("The reviewed query cannot borrow a replacement Process.");
                gallery?.Validate(runtime);
            };
            // Friend/RTM/Skip Context+6c borrows its Home+d4 Fashion. DatePlay
            // retargets the same parent B5; TripHome owns a separate manager.
            var itemMaskManager = activePlayMode == DemoPlayMode.LoverDate ? LiveDateSpecialItemMaskManager() :
                activePlayMode == DemoPlayMode.LoverTravel ? (object)loverTravelSession :
                activePlayMode == DemoPlayMode.Skip || activePlayMode == DemoPlayMode.LoverTelephone && IsSkipTelephone ? skipSession :
                IsScheduledLoverScene || activePlayMode == DemoPlayMode.LplusHome || activePlayMode == DemoPlayMode.CallingDate
                    || activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null
                    ? EnsureHomeScenePresentation().FashionManagerOwner :
                ResolveScriptFashionManager(runtime, lover);
            var validateItemMaskManager = ScriptFashionManagerValidation(runtime, itemMaskManager);
            ConfigureProcessPersonEyes(runtime, validateOwner);
            // Same actual parent B5 lifetime as its scene/E9 and eyes. Home,
            // Skip, TripHome and Gallery retain independent keys even though
            // the portable background component is shared across them.
            backgroundPresentation?.BindImageVariantOwner(ProcessPersonEyesOwner(runtime));
            var reviewedQueries = new LovePlusReviewedStateQueryCommands.Inputs
            {
                Replay = replay,
                CalendarMode = runtime.LoverScriptProcess?.ContextClockMode ?? runtime.LoverDateStageContext?.Process?.ContextClockMode ??
                    (gallery != null ? (byte?)0 : activePlayMode == DemoPlayMode.LoverArchiveReplay && loverArchiveDate != null
                        ? loverArchiveDate.Data.ContextClockMode :
                        activePlayMode == DemoPlayMode.Skip || activePlayMode == DemoPlayMode.LoverDate && loverDateSession.Entry.IsSkip ||
                        !progression.LoverMode.IsActive ? (byte?)0 : (byte?)1),
                Clock = () => runtime.ScriptInputClock,
                Weather = () => runtime.ScriptWeather,
                CourtRtcDays = () => progression?.LoginDayCounter is { IsAvailable: true } days ? days.Value : null,
                Weekday = () => gallery != null ? (byte?)0 : runtime.LoverDateStageContext?.Clock.weekday ??
                    (activePlayMode == DemoPlayMode.Skip ? (byte?)skipSession.Plan.Weekday :
                        runtime.ScriptInputWeekday),
                Calendar = calendar,
                ActionCategory = () => category,
                RawBackground = () => LovePlusReviewedStateQueryCommands.RawBackground(runtime),
                EffectiveBackground = () => LovePlusReviewedStateQueryCommands.EffectiveBackground(runtime),
                BackgroundImageCategory = root =>
                {
                    try { return ReadAudioGlobalMapContext(root).SpotRootCategory; }
                    catch (IncompleteAudioMapSourceException) { return null; }
                },
                FavoriteFashion = (girl, preference) => LovePlusLoverFavoriteFashion.Apply(girl, preference, lover),
                Validate = validateOwner
            };
            LovePlusReviewedStateQueryCommands.Bind(runtime, reviewedQueries);
            LovePlusEventSpriteCommands.Bind(runtime, girl => fashionPresentation?.CaptureScriptQueryAppearance(girl,
                LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime)), validateOwner);
            var wind = gallery != null || replay == 1 ? 0u : runtime.GameState.NativeWeather.wind;
            if (replay == 0 && activePlayMode == DemoPlayMode.ScheduledEvent && lover.IsActive &&
                runtime.ScriptInputClock is DateTime sceneClock && calendar != null &&
                LovePlusLoverWeatherResolver.TryResolve(sceneClock, calendar.ForcedSunny(sceneClock), out _, out var sceneWind))
                wind = sceneWind;
            var process = LovePlusScriptProcessCommands.GetProcess(runtime);
            if (process != null)
            {
                process.BindBackgroundFadeAtRoot(targetState =>
                {
                    validateOwner();
                    backgroundPresentation?.FadeBackground(false, 2u, 1u, targetState);
                });
                process.BindSceneWind(value =>
                {
                    validateOwner();
                    backgroundPresentation?.SetWindStrength(value);
                });
                process.SetSceneWind(process.SceneWind ?? wind);
            }
            //Keep the actual hosts' guarded handlers. Defaults and the season
            //adapter already use the common query body; correct captured-clock
            //telephone/replay handlers must not be replaced at this boundary.
            //Use the actual Quiz/telephone relationship owner when installed,
            //rather than substituting the currently selected live Player.
            var audioRelationship = activePlayMode == DemoPlayMode.LoverQuiz ? loverQuizTransaction?.Lover ?? lover :
                runtime.SpotVisitContext?.Lover ?? lover;
            var audioMode = ScriptAudioContextMode();
            audioRelationship = ConfigureRelationshipParameterOwners(commands, runtime, progression, gallery,
                audioRelationship, replay, audioMode, validateOwner);
            ConfigureReviewedQuizOwners(runtime, audioRelationship, progression?.ProfileConfessionDate, validateOwner);
            //43f20c constructs a fresh3e914c Gallery Context. Its+3c Schedule
            //pointer stays NULL when the Context is copied into Process+88.
            if (gallery != null)
                LovePlusCallingDateCommands.Bind(runtime, new LovePlusCallingDateCommands.Inputs
                { Schedule = () => null, Validate = validateOwner });
            ConfigureTextQueryOwners(runtime, audioRelationship, reviewedQueries, validateOwner);
            //Context+24 is the independent statistics counter, not Today or
            //the ability Player. Gallery has a proved absent counter pointer.
            ConfigureSharedStateOwners(runtime, progression, gallery, audioMode, replay, validateOwner);
            ConfigureQuestCommandOwners(runtime, progression, gallery, calendar, replay, validateOwner);
            ConfigureQuestDestinationMap(commands, runtime, replay, validateOwner);
            ConfigureVisitCommandOwners(runtime, progression, gallery, reviewedQueries, replay, validateOwner);
            ConfigureFriendStateOwners(runtime, progression, gallery, profile, replay, validateOwner);
            LovePlusFoodProgressionCommands.BindProcess(runtime, validateOwner);
            LovePlusFoodSelectionCommands.Bind(runtime, scriptGlobalInputs, validateOwner);
            LovePlusLoverObentoCommands.Bind(runtime, scriptGlobalInputs, validateOwner);
            if (LovePlusFoodDrawCommands.TryGetBoundInputs(runtime, out _))
                LovePlusFoodDrawCommands.AppendValidate(runtime, validateOwner);
            ConfigureAudioProcessOwners(runtime, audioRelationship, audioMode, validateOwner,
                useGlobalMap: gallery != null || audioMode == 1);
            ConfigureExamCorrectCommands(runtime, replay, validateOwner);
            ConfigureReplaySelectSkipCommands(runtime, replay, validateOwner);
            ConfigurePresentationControlCommands(runtime, validateOwner);
            ConfigureFoodOffsetCommands(commands, runtime, lover, validateOwner);
            LovePlusScriptRandomCommands.Bind(runtime, new LovePlusScriptRandomCommands.Inputs
            { Validate = validateOwner });
            LovePlusUniqueRandomCommands.Bind(runtime, new LovePlusUniqueRandomCommands.Inputs
            { Validate = validateOwner });
            LovePlusProcessKvsCommands.Bind(runtime, new LovePlusProcessKvsCommands.Inputs
            { Validate = validateOwner });
            //The registered native1 poll observes the same bank as Food/Menu.
            //Do not replace563 here: ordinary replay has already wrapped it
            //to execute the query before consuming its archived word.
            LovePlusProcessKvsCommands.WaitForProcess(runtime).BindRegisteredWait(CreateRegisteredFoodKvsWait);
            ConfigureCameraCommandOwners(runtime, validateOwner);
            ConfigureLplusTableOwners(runtime, lover, validateOwner);
            var stateWrites = LovePlusRelationshipStateWriteCommands.ForProcess(runtime, progression, replay, validateOwner,
                lover.IsActive ? (bool?)true : false,
                lover.IsActive ? (bool?)(activePlayMode != DemoPlayMode.Skip &&
                    !(activePlayMode == DemoPlayMode.LoverDate && loverDateSession.Entry.IsSkip)) : false);
            stateWrites.StatisticsPresent = lover.IsActive;
            //Telephone transactions own only their state clone here; their
            //actual620 binding is installed by the transaction itself. Do not
            //borrow live Progression to execute an unrelated write command.
            if (activePlayMode == DemoPlayMode.LoverTelephone) stateWrites.Progression = null;
            LovePlusRelationshipStateWriteCommands.Bind(runtime, stateWrites);
            if (activePlayMode != DemoPlayMode.LoverArchiveReplay)
                ConfigureRewardItemCommands(commands, runtime, replay, lover, validateOwner);
            ConfigureGiftInventoryOwners(commands, runtime, progression, gallery, audioRelationship, replay, audioMode, validateOwner);
            ConfigureTravelSpriteContext(runtime, lover, replay, backgroundOverride);
            ConfigureShoppingSwimwearCommands(commands, runtime, lover, replay);
            ConfigureFashionDisplayCommands(runtime, lover, replay, itemMaskManager, validateItemMaskManager);
            if (runtime.LoverDateStageContext == null)
                LovePlusCinemaDateCommands.Bind(runtime, null, default,
                    () => runtime.ScriptInputClock, null, () =>
                    {
                        validateOwner();
                        // A missing Date stage is not evidence that the global
                        // singleton is absent in an unrelated Process.
                        if (scriptGlobalInputs.DatePresent != false)
                            throw new NotSupportedException("Cinema queries cannot borrow an existing or unknown global Date owner.");
                    });
            // Formal scene creation supplies this VM's actual Process and flag
            // bank, including Friend and replay scenes. Only1178 needs a clock.
            LovePlusFashionSeasonCommands.Bind(runtime, new LovePlusFashionSeasonCommands.Inputs
            {
                Month = () => runtime.ScriptInputClock.HasValue ? (sbyte?)runtime.ScriptInputClock.Value.Month : null,
                Validate = () =>
                {
                    validateOwner();
                    if (runtime.LoverDateStageContext?.IsDisposed == true)
                        throw new InvalidOperationException("The seasonal fashion owner has retired.");
                }
            });
            LovePlusTravelPreparationCommands.Bind(runtime, new LovePlusTravelPreparationCommands.Inputs
            {
                Replay = replay,
                Lover = lover,
                Validate = validateOwner
            });
            //Context+48/+58 are independent of the ability Player. Gallery's
            //actual constructors leave both null; ordinary diary replay keeps
            //the live Home roots instead of its private replay Player. Other
            //proved Home/Skip/Trip contexts use this activity's working Master.
            var nameRootsKnown = gallery != null || IsScheduledLoverScene ||
                activePlayMode == DemoPlayMode.LoverDate || activePlayMode == DemoPlayMode.CallingDate ||
                activePlayMode == DemoPlayMode.DokodemoDate ||
                activePlayMode == DemoPlayMode.Skip || activePlayMode == DemoPlayMode.LoverTravel ||
                activePlayMode == DemoPlayMode.LoverArchiveReplay;
            var nameRootsPresent = nameRootsKnown ? (bool?)(gallery == null) : null;
            var nameRecordState = gallery != null ? null :
                activePlayMode == DemoPlayMode.LoverArchiveReplay
                    ? persistentSession.ScenarioState : runtime.GameState;
            ConfigureCallingNameOwners(runtime, audioRelationship, profile, validateOwner,
                () => gallery != null ? gallery.Lover.Wallet?.balance : progression?.LoverMode.Wallet?.balance,
                nameRecordState, nameRootsPresent, nameRecordState, nameRootsPresent);
            RefreshCallingNameVoiceBinding();
            var feedbackHistoryKnown = nameRootsKnown || activePlayMode == DemoPlayMode.LplusHome;
            ConfigureFashionFeedbackOwners(runtime, audioRelationship, replay, validateOwner,
                feedbackHistoryKnown ? (bool?)(gallery == null) : null,
                gallery != null ? null : activePlayMode == DemoPlayMode.LoverArchiveReplay
                    ? persistentSession.ScenarioState : runtime.GameState);
        }
    }
}
