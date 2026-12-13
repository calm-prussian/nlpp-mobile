using System;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private ScenarioRuntime fashionFeedbackRuntime;

        private void ConfigureFashionFeedbackOwners(ScenarioRuntime runtime, LovePlusLoverModeState lover,
            byte replay, Action validateOwner, bool? historyPresent, ScenarioGameState historyState)
        {
            RetireFashionFeedbackCommands();
            fashionFeedbackRuntime = runtime;
            var manager = ResolveScriptFashionManager(runtime, lover);
            var validateManager = ScriptFashionManagerValidation(runtime, manager);
            if (!LovePlusRelationshipParameterCommands.TryGetBoundInputs(runtime, out var parameters))
                throw new NotSupportedException("Fashion feedback requires the actual Player and Relationship roots.");
            var player = parameters.PlayerState;
            var model = scenarioFashionSession;
            void Validate()
            {
                validateOwner(); validateManager(); parameters.Validate?.Invoke();
                if (!ReferenceEquals(fashionFeedbackRuntime, runtime))
                    throw new InvalidOperationException("The Fashion feedback scene has retired.");
            }
            LovePlusFashionPresentationController.RawView Raw(uint girl)
            {
                Validate();
                //423c28 constructs a missing child in an existing manager;
                //an uninstantiated rendering actor is not a missing Fashion.
                return fashionPresentation.EnsureFashionFeedbackRaw(girl);
            }
            LovePlusLoverDateCoordinate.Result Coordinate(uint girl)
            {
                if (activePlayMode == DemoPlayMode.LoverDate && loverDateSession?.Outfit?.Girl == girl)
                    return loverDateSession.Outfit.Prepared.Coordinate;
                if (activePlayMode == DemoPlayMode.LoverTravel && loverTravelSession?.Progression.LoverMode.GirlId == girl)
                    return loverTravelSession.HomeOutfit?.Coordinate ??
                        throw new NotSupportedException("The actual TripHome Fashion record is unavailable.");
                return null;
            }
            LovePlusLoverFashionCheckAppearance Capture(uint girl)
            {
                Validate();
                if (girl >= 3) return null;
                var coordinate = Coordinate(girl);
                if (coordinate != null)
                {
                    //Capture the record's identity. The same Fashion's fields
                    //stay live when43 replaces its prepared coordinate.
                    return new LovePlusLoverFashionCheckAppearance(
                        () => unchecked((short)(Coordinate(girl) ?? throw new InvalidOperationException("Fashion record retired.")).AccessoryToCheck),
                        () => (Coordinate(girl) ?? throw new InvalidOperationException("Fashion record retired.")).ChangeFlags);
                }
                var raw = Raw(girl) ?? throw new NotSupportedException("The actual Fashion child is unavailable.");
                return new LovePlusLoverFashionCheckAppearance(
                    () => raw.Field58 ?? throw new NotSupportedException("Original Fashion+58 is unknown."),
                    () => raw.Flags70 ?? throw new NotSupportedException("Original Fashion+70 is unknown."));
            }
            var sources = new LovePlusLoverFashionCheckContext.Sources
            {
                PlayerPresent = parameters.PlayerPresent,
                CaptureAppearance = Capture,
                ReadAbilityAxis = axis => player == null ? null : LovePlusLightweightQueryCommands.ReadAbilityAxis(player, axis),
                ReadReplay = () => replay,
                HistoryPresent = historyPresent,
                History = historyState == null ? null : new LovePlusLoverFashionHistory(historyState),
                ReadClock = () => runtime.LoverDateStageContext?.Clock ??
                    (runtime.ScriptInputClock.HasValue ? (LovePlusLoverDateStageRules.Clock?)
                        LovePlusLoverDateStageRules.Clock.FromDateTime(runtime.ScriptInputClock.Value) : null),
                ResetCharacterPhysics = () =>
                {
                    Validate();
                    if (!ReferenceEquals(scenarioFashionSession, model))
                        throw new InvalidOperationException("Fashion feedback cannot reset a replacement Studio actor.");
                    //The actual current Studio session is B2's actor owner.
                    //Before its model/group allocation there is nothing to reset.
                    model?.ResetFashionFeedbackPhysics();
                },
                Validate = Validate
            };
            var context = runtime.LoverDateStageContext?.FashionCheck ??
                (activePlayMode == DemoPlayMode.LoverTravel ? loverTravelSession?.FashionCheck : null);
            context?.RebindSources(sources);
            LovePlusFashionFeedbackCheckCommands.Bind(runtime, new LovePlusFashionFeedbackCheckCommands.Inputs
            {
                ProcessPresent = true,
                ProcessOwner = (object)runtime.LoverScriptProcess ?? runtime.LoverDateStageContext?.Process ?? (object)runtime,
                Context = context, CreateContext = () => new LovePlusLoverFashionCheckContext(sources), Validate = Validate
            });
            LovePlusFashionFeedbackPreferenceCommands.Bind(runtime, new LovePlusFashionFeedbackPreferenceCommands.Inputs
            {
                ProcessPresent = true, Replay = replay, Validate = Validate,
                ReadEffectiveAppearance = girl =>
                {
                    Validate();
                    return fashionPresentation.CaptureScriptQueryAppearance(girl,
                        LovePlusReviewedStateQueryCommands.BackgroundOverride(runtime));
                },
                ReadFashion = girl =>
                {
                    Validate();
                    if (girl >= 3) return null;
                    var raw = Raw(girl);
                    if (raw == null) throw new NotSupportedException("The actual Fashion record is unavailable.");
                    var prepared = activePlayMode == DemoPlayMode.LoverDate && loverDateSession?.Outfit?.Girl == girl
                        ? loverDateSession.Outfit.Prepared : null;
                    var trip = activePlayMode == DemoPlayMode.LoverTravel && loverTravelSession?.Progression.LoverMode.GirlId == girl
                        ? loverTravelSession.HomeOutfit : null;
                    var targetRelation = lover.NativeMode == 2 && lover.HasNativeRecord && lover.GirlId == girl
                        ? lover.FashionRelationship : null;
                    LovePlusLoverAppearanceState acquiredAppearance = null;
                    return new LovePlusFashionFeedbackPreferenceCommands.FashionRecord
                    {
                        Context = prepared != null ? unchecked((byte)prepared.Context) : trip != null ? unchecked((byte)trip.Context) :
                            raw.Context ?? throw new NotSupportedException("Original Fashion+a8 context is unknown."),
                        //Context27 evaluates Fashion+4 itself, independently
                        //of the effective C2 projection and the +40 proposal.
                        Current = raw.Descriptor,
                        Temporary = prepared != null ? prepared.Coordinate.Temporary : trip != null ? trip.Coordinate.Temporary : raw.Temporary,
                        Relationship = targetRelation,
                        AcquireAppearance = () =>
                        {
                            Validate();
                            var appearance = prepared != null ? loverDateSession.Outfit.AcquireFashionAppearance(girl) :
                                LovePlusDramaHair.AcquireLover(girl, lover);
                            acquiredAppearance = appearance;
                            if (appearance != null) runtime.GameState.WriteSavedAppearance(girl, appearance.ToSavedAppearance());
                            return appearance;
                        },
                        ReadPersonality = () => lover.CharacterType ?? throw new NotSupportedException("The actual Fashion personality is unknown."),
                        PreferredStyleSatisfied = prepared?.Clothing.PreferredStyleSatisfied ?? raw.PreferredStyleSatisfied ??
                            throw new NotSupportedException("Original Fashion+87 is unknown."),
                        SetPreferredStyleSatisfied = value =>
                        {
                            Validate();
                            if (prepared != null) prepared.Clothing.PreferredStyleSatisfied = value;
                            raw.SetPreferredStyleSatisfied(value);
                        },
                        Synchronize = () =>
                        {
                            Validate();
                            //192 can change hair_212 after acquisition. Keep
                            //native40/default appearance consumers on the same
                            //record, without acquiring again or consuming RNG.
                            if (acquiredAppearance != null)
                                runtime.GameState.WriteSavedAppearance(girl, acquiredAppearance.ToSavedAppearance());
                            if (prepared != null)
                            {
                                loverDateSession.Outfit.SynchronizeAppearanceChanges();
                                prepared.Relationship = lover.FashionRelationship.Copy();
                            }
                        }
                    };
                }
            });
        }

        private void RetireFashionFeedbackCommands()
        {
            var runtime = fashionFeedbackRuntime;
            LovePlusFashionFeedbackCheckCommands.Retire(runtime);
            LovePlusFashionFeedbackPreferenceCommands.Retire(runtime);
            fashionFeedbackRuntime = null;
        }
    }
}
