using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void BeginLoverPhotographyZoom(LovePlusPhotographySession owner)
        {
            cameraPresentation.BeginPhotographyZoom(owner.FeedbackSettings);
        }
        private void RefreshLoverPhotographyZoomLabel() => RefreshStoryPhotographyHud();
        private void EndLoverPhotographyZoom()
        {
            cameraPresentation?.EndPhotographyZoom();
        }
    }
}
