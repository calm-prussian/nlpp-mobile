using LovePlus.Scenario;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private readonly Vector3[] scenarioHintCorners=new Vector3[4];

        private bool CanPresentScenarioInteractionHints() => scenarioSessionActive &&
            scenarioDriver?.Runtime != null &&
            scenarioDriver.Runtime.Status is ScenarioRuntimeStatus.Running or ScenarioRuntimeStatus.Suspended &&
            !scenarioDriver.IsPaused && !IsScenarioTouchBlocked() && storyPhotographyDriver==null &&
            startupSequence?.IsLoading != true && ordinaryTouchEntryTicket == null &&
            (screenPresentation==null || !screenPresentation.IsFading &&
                screenPresentation.SubMenuDepth==0 && screenPresentation.OverlayAlpha<=.001f);

        internal static bool ShouldShowScenarioFoodTouchHint(ScenarioRuntime runtime)
        {
            var input=runtime?.FoodInput;
            var process=runtime?.LoverScriptProcess??runtime?.LoverDateStageContext?.Process;
            //539/550 admit exactly replay!=1, an actual TaskCB and one
            //argument. The original23943c UI request is independent from
            //FromHer/FromMe mode resets and Choosing/face/tool state.
            return process!=null && process.Replay!=1 && input?.OwnsRuntime(runtime)==true &&
                input.HasOwner && input.TouchHintRequested;
        }

        private bool ShowScenarioSkinshipHint() =>
            OrdinaryDialogueEligible || ShouldShowScenarioFoodTouchHint(scenarioDriver?.Runtime);

        private void RefreshScenarioInteractionHints()
        {
            if (scenarioTouchHint==null) return;
            scenarioTouchHint.Present(touchPresentation?.IsHandshakeVisibleFor(scenarioDriver?.Runtime)==true,
                ShowScenarioSkinshipHint());
        }

        private Rect ScenarioInteractionHintViewport()
        {
            var area=safeAreaRoot!=null?safeAreaRoot:(RectTransform)canvas.transform;
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            area.GetWorldCorners(scenarioHintCorners);
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            foreach(var corner in scenarioHintCorners)
            {
                var screen=RectTransformUtility.WorldToScreenPoint(camera,corner);
                min=Vector2.Min(min,screen);max=Vector2.Max(max,screen);
            }
            return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }

        private Rect? ScenarioInteractionHintEyesBounds()
        {
            if(ordinaryDialogueEyesRoot==null || !ordinaryDialogueEyesRoot.activeInHierarchy) return null;
            var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            var min=new Vector2(float.PositiveInfinity,float.PositiveInfinity);
            var max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);
            foreach(var graphic in ordinaryEyesAlignmentGraphics)
            {
                if(graphic==null || !graphic.isActiveAndEnabled || graphic.color.a<=.001f) continue;
                graphic.rectTransform.GetWorldCorners(scenarioHintCorners);
                foreach(var corner in scenarioHintCorners)
                {
                    var screen=RectTransformUtility.WorldToScreenPoint(camera,corner);
                    min=Vector2.Min(min,screen);max=Vector2.Max(max,screen);
                }
            }
            return float.IsPositiveInfinity(min.x)?null:Rect.MinMaxRect(min.x,min.y,max.x,max.y);
        }

        private float ScenarioInteractionHintFallbackY()
        {
            var target=storyPhotographyButton?.targetGraphic;
            if(target!=null && target.isActiveAndEnabled)
            {
                var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
                return RectTransformUtility.WorldToScreenPoint(camera,
                    target.rectTransform.TransformPoint(target.rectTransform.rect.center)).y;
            }
            var bounds=ScenarioInteractionHintViewport();
            return bounds.yMax-(ScenarioTopBarHeight+36f)*(bounds.width/240f);
        }
    }
}
