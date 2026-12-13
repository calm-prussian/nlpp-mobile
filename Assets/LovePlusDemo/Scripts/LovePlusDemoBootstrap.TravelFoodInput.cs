using LovePlus.Scenario;
using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private LovePlusFoodPointerSurface travelFoodPointer;

        private void UpdateTravelFoodInput()
        {
            var input = activePlayMode == DemoPlayMode.LoverTravel ? loverTravelSession?.FoodInput : null;
            if (input?.OwnsRuntime(scenarioDriver?.Runtime) != true)
            {
                if (travelFoodPointer != null)
                {
                    travelFoodPointer.BindInput(null);
                    travelFoodPointer.gameObject.SetActive(false);
                }
                return;
            }
            var touching = input.AcceptsPointer;
            var drag = input.Drag;
            if ((touching || input.HasOwner) && travelFoodPointer == null)
            {
                var surface = new GameObject("Food Interaction Surface", typeof(RectTransform), typeof(Image), typeof(LovePlusFoodPointerSurface));
                surface.transform.SetParent(safeAreaRoot, false);
                var rect = (RectTransform)surface.transform;
                rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                surface.GetComponent<Image>().color = Color.clear;
                LovePlusUiOverlayLayer.Apply(surface, canvas);
                travelFoodPointer = surface.GetComponent<LovePlusFoodPointerSurface>();
                if (touching) { travelFoodPointer.ForkLoadRequested = true; LoadTravelFoodPointer(travelFoodPointer); }
            }
            if (travelFoodPointer != null)
            {
                if (touching && !travelFoodPointer.ForkLoadRequested)
                { travelFoodPointer.ForkLoadRequested = true; LoadTravelFoodPointer(travelFoodPointer); }
                travelFoodPointer.BindInput(input);
                var visible = touching || drag?.DragEnabled == true || drag?.ActiveReturn == true || drag?.Selected == true || travelFoodPointer.HasActiveFeedback;
                travelFoodPointer.gameObject.SetActive(visible);
                travelFoodPointer.GetComponent<Image>().raycastTarget = touching;
                if (visible) { travelFoodPointer.transform.SetAsLastSibling(); loverTravelExit?.transform.SetAsLastSibling(); }
                travelFoodPointer.PresentTool(drag != null && drag.DragEnabled,
                    drag?.X ?? 0, drag?.Y ?? 0, drag?.Width ?? 0, drag?.Height ?? 0);
            }
            var ticket = input.PendingTicket;
            var pressed = touching && travelFoodPointer.ConsumePress();
            var point = travelFoodPointer != null ? travelFoodPointer.NativePoint : Vector2.zero;
            var held = (touching || drag?.Selected == true) && travelFoodPointer?.Held == true;
            if (input.AdvanceTouch(held, pressed, (int)point.x, (int)point.y) && ticket != null &&
                ReferenceEquals(scenarioDriver?.Runtime.PendingTicket, ticket)) scenarioDriver.ResumePending(input.ResumeValue);
        }

        private async void LoadTravelFoodPointer(LovePlusFoodPointerSurface surface)
        {
            var session = loverTravelSession;
            var runtime = scenarioDriver?.Runtime;
            var input = session?.FoodInput;
            bool IsCurrent() => surface != null && ReferenceEquals(surface, travelFoodPointer) &&
                ReferenceEquals(session, loverTravelSession) && ReferenceEquals(input, session?.FoodInput) &&
                ReferenceEquals(runtime, scenarioDriver?.Runtime) && input?.OwnsRuntime(runtime) == true;
            Texture2D texture = null;
            try
            {
                if (travelFoodPresenter == null) throw new InvalidOperationException("Food pointer needs the initialized original resource owner.");
                texture = await travelFoodPresenter.LoadPointerTextureAsync(0x0e3a0007);
                if (!IsCurrent()) return;
                surface.SetTexture(texture); texture = null;
            }
            catch (OperationCanceledException) { }
            catch (Exception error)
            {
                if (IsCurrent()) AbortTravel(error.ToString());
            }
            finally { if (texture != null) Destroy(texture); }
        }
    }
}
