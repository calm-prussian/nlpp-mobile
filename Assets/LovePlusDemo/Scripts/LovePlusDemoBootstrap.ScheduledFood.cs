using System;
using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverFoodPresenter scheduledFoodPresenter;
        private LovePlusLoverFoodManagerState scheduledFoodSubscribed;
        private Action scheduledFoodTemporary;

        private void ConfigureScheduledFoodRuntime(NativeCommandRegistry commands)
        {
            var owner = scheduledInteraction;
            //The scheduled Quiz already owns a separate TaskCB/FoodDraw pair.
            //Its adapters run before this final checkpoint binding.
            if (!IsScheduledLoverScene || owner == null || loverQuizActivity != null) return;
            var text = IsSkipActionScene ? skipText : scheduledItemText;
            if (text == null) throw new InvalidOperationException("Scheduled food text scope is unavailable.");
            owner.ConfigureFood(commands, ScheduledLoverStory.LoverCurrentDay,
                loverItemSession?.Inventory ?? ScheduledLoverProgression.LoverMode.Inventory,
                () => unchecked((ulong)(System.Diagnostics.Stopwatch.GetTimestamp() *
                    (1000000000.0 / System.Diagnostics.Stopwatch.Frequency))),
                loverFoodReadinessPhase, m => PresentScheduledFood(m, true), m => PresentScheduledFood(m, false),
                text.SetNativeSlot, selector => audioPresentation?.PlayFrameSynchronizedEffect(selector),
                recipeMenuBank: EnsureLoverHomeRecipeMenu(), globalInputs: scriptGlobalInputs);
            owner.FoodInput.BindRegisteredWait(CreateRegisteredFoodInputWait);
            owner.BindRegisteredFoodKvsWait(CreateRegisteredFoodKvsWait);
            owner.FoodManager.BindRegisteredLoadWait(CreateRegisteredFoodLoadWait);
        }

        private async void PresentScheduledFood(LovePlusLoverFoodManagerState manager, bool initialize, bool temporary = false)
        {
            var owner = scheduledInteraction; var runtime = scenarioDriver?.Runtime;
            var ticket = manager.PendingTicket;
            if (owner == null || runtime == null || !ReferenceEquals(owner.FoodManager, manager)) return;
            try
            {
                if (!ReferenceEquals(scheduledFoodSubscribed, manager))
                {
                    if (scheduledFoodSubscribed != null && scheduledFoodTemporary != null)
                        scheduledFoodSubscribed.TemporaryRequested -= scheduledFoodTemporary;
                    scheduledFoodSubscribed = manager;
                    scheduledFoodTemporary = () => PresentScheduledFood(manager, false, true);
                    manager.TemporaryRequested += scheduledFoodTemporary;
                }
                if (scheduledFoodPresenter == null)
                {
                    scheduledFoodPresenter = new LovePlusLoverFoodPresenter(originalCharacterCoordinateRoot,
                        startupContentScan?.Status == TaskStatus.RanToCompletion ? startupContentScan.Result : null, importBudget,
                        () => cameraPresentation.AcquireFullActivityFraming(
                            LovePlusCameraPresentationController.FullActivityFramingSource.LunchBoxPresentation),
                        collector => scenarioFashionSession?.RegisterCharacterFoodSource(collector));
                    scheduledFoodPresenter.BindCharacter(() => scenarioFashionSession?.ActiveVisual);
                }
                if (temporary) await scheduledFoodPresenter.ShowTemporaryAsync(manager, ticket, () => scenarioFashionSession?.ActiveVisual);
                else if (initialize) await scheduledFoodPresenter.InitializeAsync(manager, ticket);
                else await scheduledFoodPresenter.ShowFoodsetAsync(manager, ticket);
                if (ReferenceEquals(owner, scheduledInteraction) && ReferenceEquals(owner.FoodManager, manager) &&
                    ReferenceEquals(runtime, scenarioDriver?.Runtime) && ReferenceEquals(runtime.PendingTicket, ticket))
                    scenarioDriver.ResumePending(manager.ResumeValue);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (ReferenceEquals(owner, scheduledInteraction) && ReferenceEquals(runtime, scenarioDriver?.Runtime))
                    runtime.ReportExternalFailure(error);
            }
        }

        private void UpdateScheduledFoodKvs()
        {
            var owner = scheduledInteraction; var runtime = scenarioDriver?.Runtime;
            var ticket = owner?.FoodKvsTicket;
            if (ticket != null && ReferenceEquals(runtime?.PendingTicket, ticket) && owner.AdvanceFoodKvs())
                scenarioDriver.ResumePending(owner.FoodKvsResumeValue);
        }

        private void DisposeScheduledFoodPresentation()
        {
            if (scheduledFoodSubscribed != null && scheduledFoodTemporary != null)
                scheduledFoodSubscribed.TemporaryRequested -= scheduledFoodTemporary;
            scheduledFoodSubscribed = null; scheduledFoodTemporary = null;
            scheduledFoodPresenter?.Dispose(); scheduledFoodPresenter = null;
            if (loverFoodPointer != null) loverFoodPointer.gameObject.SetActive(false);
        }
    }
}
