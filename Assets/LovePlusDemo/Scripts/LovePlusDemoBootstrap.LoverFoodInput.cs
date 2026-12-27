using LovePlus.Scenario;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusFoodPointerSurface loverFoodPointer;
        private readonly LovePlusFoodInputReadinessPhase loverFoodReadinessPhase = new LovePlusFoodInputReadinessPhase();

        private void UpdateLoverFoodInput()
        {
            UpdateLoverQuizCostume();
            var input = activePlayMode == DemoPlayMode.LplusHome ? lplusPendingScript?.FoodInput :
                activePlayMode == DemoPlayMode.LoverArchiveReplay ? loverArchiveEvent?.FoodInput :
                activePlayMode == DemoPlayMode.LoverDate ? loverDateSession?.FoodInput :
                activePlayMode == DemoPlayMode.DokodemoDate ? dokodemoDateFoodInput :
                loverQuizActivity?.FoodInput ?? scheduledInteraction?.FoodInput;
            if (input?.OwnsRuntime(scenarioDriver?.Runtime) != true)
            {
                if (loverFoodPointer != null)
                {
                    loverFoodPointer.BindInput(null);
                    loverFoodPointer.gameObject.SetActive(false);
                }
                return;
            }
            var touching = input.AcceptsPointer;
            var drag = input.Drag;
            if ((touching || input.HasOwner) && loverFoodPointer == null)
            {
                var surface = new GameObject("Food Interaction Surface", typeof(RectTransform), typeof(Image), typeof(LovePlusFoodPointerSurface));
                surface.transform.SetParent(safeAreaRoot, false);
                var rect = (RectTransform)surface.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                surface.GetComponent<Image>().color = Color.clear;
                LovePlusUiOverlayLayer.Apply(surface, canvas);
                loverFoodPointer = surface.GetComponent<LovePlusFoodPointerSurface>();
                if (touching) { loverFoodPointer.ForkLoadRequested = true; LoadLoverFoodPointer(loverFoodPointer); }
            }
            if (loverFoodPointer != null)
            {
                if (touching && !loverFoodPointer.ForkLoadRequested)
                { loverFoodPointer.ForkLoadRequested = true; LoadLoverFoodPointer(loverFoodPointer); }
                loverFoodPointer.BindInput(input);
                var visible = touching || drag?.DragEnabled == true || drag?.ActiveReturn == true || drag?.Selected == true || loverFoodPointer.HasActiveFeedback;
                loverFoodPointer.gameObject.SetActive(visible);
                loverFoodPointer.GetComponent<Image>().raycastTarget = touching;
                if (visible)
                {
                    loverFoodPointer.transform.SetAsLastSibling();
                    if (activePlayMode == DemoPlayMode.LoverArchiveReplay) loverArchiveExit?.transform.SetAsLastSibling();
                    else if (activePlayMode == DemoPlayMode.LoverDate) loverDateExit?.transform.SetAsLastSibling();
                    else if (activePlayMode == DemoPlayMode.DokodemoDate && dokodemoPushWaitHud != null && dokodemoPushWaitHud.activeSelf)
                        dokodemoPushWaitHud.transform.SetAsLastSibling();
                }
                loverFoodPointer.PresentTool(drag != null && drag.DragEnabled,
                    drag?.X ?? 0, drag?.Y ?? 0, drag?.Width ?? 0, drag?.Height ?? 0);
            }
            var ticket = input.PendingTicket;
            var pressed = touching && loverFoodPointer.ConsumePress();
            var point = loverFoodPointer != null ? loverFoodPointer.NativePoint : Vector2.zero;
            var held = (touching || drag?.Selected == true) && loverFoodPointer?.Held == true;
            if (input.AdvanceTouch(held, pressed, (int)point.x, (int)point.y) && ticket != null &&
                ReferenceEquals(scenarioDriver?.Runtime.PendingTicket, ticket)) scenarioDriver.ResumePending(input.ResumeValue);
        }

        private async void LoadLoverFoodPointer(LovePlusFoodPointerSurface surface)
        {
            var session = ActiveLoverFoodOwner;
            var runtime = scenarioDriver?.Runtime;
            Texture2D texture = null;
            try
            {
                var presenter = activePlayMode == DemoPlayMode.LoverArchiveReplay ? archiveFoodPresenter :
                    scheduledInteraction?.FoodInput != null && loverQuizActivity == null ? scheduledFoodPresenter : loverDateFoodPresenter;
                if (presenter == null) throw new InvalidOperationException("Food pointer needs the initialized original resource owner.");
                texture = await presenter.LoadPointerTextureAsync(0x0e3a0007);
                if (surface == null || !ReferenceEquals(surface, loverFoodPointer) || !ReferenceEquals(session, ActiveLoverFoodOwner) ||
                    !ReferenceEquals(runtime, scenarioDriver?.Runtime)) { Destroy(texture); return; }
                surface.SetTexture(texture); texture = null;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (surface != null && ReferenceEquals(surface, loverFoodPointer) &&
                    ReferenceEquals(session, ActiveLoverFoodOwner) && ReferenceEquals(runtime, scenarioDriver?.Runtime))
                {
                    if (activePlayMode == DemoPlayMode.LoverArchiveReplay || ReferenceEquals(session, scheduledInteraction)) runtime.ReportExternalFailure(error);
                    else AbortActiveLoverFood(error.ToString());
                }
            }
            finally { if (texture != null) Destroy(texture); }
        }
    }
}
