using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private bool loverPhotographyLensReady;
        private void BeginLoverPhotographyLens(LovePlusPhotographySession owner)
        {
            if(loverPhotographyLensReady)return;
            var current = CaptureLoverPhotographyValidity();
            cameraPresentation.BeginPhotographyDistance(owner.Girl,owner.Pose);
            BeginLoverPhotographyZoom(owner);
            if (owner.IsStoryView)
            {
                loverPhotographyLensReady = true;
                return;
            }
            if(owner.Pose<6)
            {
                var surface=new GameObject("Photography View Drag",typeof(RectTransform),typeof(UnityEngine.UI.Image),typeof(LovePlusPhotographyViewDrag));
                surface.transform.SetParent(loverPhotographyRoot.transform,false);
                surface.transform.SetAsFirstSibling();
                var rect=(RectTransform)surface.transform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                rect.offsetMin=new Vector2(0,160);rect.offsetMax=new Vector2(0,-150);
                surface.GetComponent<UnityEngine.UI.Image>().color=Color.clear;
                surface.GetComponent<LovePlusPhotographyViewDrag>().Drag=GuardLoverPhotographyCallback<Vector2>(delta=>
                {
                    if(!current()||!owner.IsReady||owner.IsFinished||
                       loverPhotographyFeedback!=null&&loverPhotographyFeedback.Suspended)return;
                    cameraPresentation.DragPhotographyView(delta);
                });
            }
            loverPhotographyLensReady=true;
        }
        private void EndLoverPhotographyLens()
        {
            EndLoverPhotographyZoom();
            cameraPresentation?.EndPhotographyDistance();
            loverPhotographyLensReady=false;
        }
    }
}
