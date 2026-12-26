using System;
using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverFoodPresenter archiveFoodPresenter;
        private LovePlusLoverFoodManagerState archiveFoodSubscribed;
        private Action archiveTemporaryFood;

        private async void PresentArchiveFood(LovePlusLoverFoodManagerState manager, bool initialize, bool temporary = false)
        {
            var owner = loverArchiveEvent;
            var runtime = scenarioDriver?.Runtime;
            var ticket = manager.PendingTicket;
            if (owner == null || runtime == null || !ReferenceEquals(owner.FoodManager, manager)) return;
            try
            {
                if (!ReferenceEquals(archiveFoodSubscribed, manager))
                {
                    archiveFoodSubscribed = manager;
                    archiveTemporaryFood = () => PresentArchiveFood(manager, false, true);
                    manager.TemporaryRequested += archiveTemporaryFood;
                }
                if (archiveFoodPresenter == null)
                {
                    archiveFoodPresenter = new LovePlusLoverFoodPresenter(originalCharacterCoordinateRoot,
                        startupContentScan?.Status == TaskStatus.RanToCompletion ? startupContentScan.Result : null, importBudget,
                        () => cameraPresentation.AcquireFullActivityFraming(
                            LovePlusCameraPresentationController.FullActivityFramingSource.LunchBoxPresentation),
                        collector => scenarioFashionSession?.RegisterCharacterFoodSource(collector));
                    archiveFoodPresenter.BindCharacter(() => scenarioFashionSession?.ActiveVisual);
                }
                if (temporary) await archiveFoodPresenter.ShowTemporaryAsync(manager, ticket, () => scenarioFashionSession?.ActiveVisual);
                else if (initialize) await archiveFoodPresenter.InitializeAsync(manager, ticket);
                else await archiveFoodPresenter.ShowFoodsetAsync(manager, ticket);
                if (ReferenceEquals(owner, loverArchiveEvent) && ReferenceEquals(runtime, scenarioDriver?.Runtime) &&
                    ReferenceEquals(runtime.PendingTicket, ticket)) scenarioDriver.ResumePending(manager.ResumeValue);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (ReferenceEquals(owner, loverArchiveEvent) && ReferenceEquals(runtime, scenarioDriver?.Runtime))
                    runtime.ReportExternalFailure(error);
            }
        }

        private void UpdateArchiveFoodKvs()
        {
            var owner = loverArchiveEvent;
            var runtime = scenarioDriver?.Runtime;
            var ticket = owner?.FoodKvs?.Ticket;
            if (ticket != null && ReferenceEquals(runtime?.PendingTicket, ticket) && owner.FoodKvs.Advance())
                scenarioDriver.ResumePending(owner.FoodKvs.ResumeValue);
        }

        private void DisposeArchiveFoodPresentation()
        {
            if (archiveFoodSubscribed != null && archiveTemporaryFood != null)
                archiveFoodSubscribed.TemporaryRequested -= archiveTemporaryFood;
            archiveFoodSubscribed = null; archiveTemporaryFood = null;
            archiveFoodPresenter?.Dispose(); archiveFoodPresenter = null;
        }
    }
}
