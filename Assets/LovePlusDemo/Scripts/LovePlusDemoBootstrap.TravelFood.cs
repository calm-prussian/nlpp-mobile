using System;
using System.Linq;
using System.Threading.Tasks;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusLoverFoodMenuPanel travelFoodMenuPanel;
        private LovePlusLoverFoodPresenter travelFoodPresenter;
        private LovePlusLoverFoodManagerState subscribedTravelFoodManager;

        private async void PresentTravelFood(LovePlusLoverFoodManagerState value, bool initialize)
        {
            var owner = loverTravelSession;
            var runtime = scenarioDriver.Runtime;
            var ticket = value.PendingTicket;
            try
            {
                if (!ReferenceEquals(subscribedTravelFoodManager, value))
                {
                    subscribedTravelFoodManager = value;
                    value.TemporaryRequested += () => PresentTravelTemporaryFood(value);
                }
                if (travelFoodPresenter == null)
                {
                    travelFoodPresenter = new LovePlusLoverFoodPresenter(originalCharacterCoordinateRoot,
                        startupContentScan?.Status == TaskStatus.RanToCompletion ? startupContentScan.Result : null, importBudget,
                        () => cameraPresentation.AcquireFullActivityFraming(
                            LovePlusCameraPresentationController.FullActivityFramingSource.LunchBoxPresentation),
                        collector => scenarioFashionSession?.RegisterCharacterFoodSource(collector));
                    travelFoodPresenter.BindCharacter(() => scenarioFashionSession?.ActiveVisual);
                }
                if (initialize) await travelFoodPresenter.InitializeAsync(value, ticket);
                else await travelFoodPresenter.ShowFoodsetAsync(value, ticket);
                if (ReferenceEquals(owner, loverTravelSession) && ReferenceEquals(runtime, scenarioDriver?.Runtime) &&
                    ReferenceEquals(runtime.PendingTicket, ticket)) scenarioDriver.ResumePending(value.ResumeValue);
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (ReferenceEquals(owner, loverTravelSession) && ReferenceEquals(runtime, scenarioDriver?.Runtime))
                    AbortTravel(error.ToString());
            }
        }

        private async void PresentTravelTemporaryFood(LovePlusLoverFoodManagerState value)
        {
            var owner = loverTravelSession;
            var runtime = scenarioDriver.Runtime;
            var ticket = value.PendingTicket;
            try
            {
                if (travelFoodPresenter == null) throw new InvalidOperationException("Original food resources have not initialized.");
                await travelFoodPresenter.ShowTemporaryAsync(value, ticket, () => scenarioFashionSession?.ActiveVisual);
                if (ReferenceEquals(owner, loverTravelSession) && ReferenceEquals(runtime, scenarioDriver?.Runtime) &&
                    ReferenceEquals(runtime.PendingTicket, ticket)) scenarioDriver.ResumePending();
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (ReferenceEquals(owner, loverTravelSession) && ReferenceEquals(runtime, scenarioDriver?.Runtime)) AbortTravel(error.ToString());
            }
        }

        private void ShowTravelFoodMenu(LovePlusLoverFoodMenuSession menu)
        {
            travelFoodMenuPanel?.Dispose();
            var owner = loverTravelSession;
            travelFoodMenuPanel = CreateLoverFoodMenuPanel(menu, () => ReferenceEquals(loverTravelSession, owner),
                panel => { if (ReferenceEquals(travelFoodMenuPanel, panel)) travelFoodMenuPanel = null; });
            loverTravelExit?.transform.SetAsLastSibling();
        }
        private void DisposeTravelFood()
        {
            travelFoodMenuPanel?.Dispose(); travelFoodMenuPanel = null;
            travelFoodPresenter?.Dispose(); travelFoodPresenter = null;
            subscribedTravelFoodManager = null;
            if (travelFoodPointer != null) { travelFoodPointer.gameObject.SetActive(false); Destroy(travelFoodPointer.gameObject); }
            travelFoodPointer = null;
        }
    }
}
