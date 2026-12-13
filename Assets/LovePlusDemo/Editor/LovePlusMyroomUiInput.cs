using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    // Pointer proof for the shared native Myroom controls; no business callback
    // or ConfirmForAutomation shortcut. Callers wait for the authored exit.
    public static class LovePlusMyroomUiInput
    {
        internal static Button AppointmentCalendarControl(GameObject page, DateTime target)
        {
            var date = page.GetComponentInChildren<LovePlusOriginalCalendarUi>().SelectedDate;
            var month = new DateTime(date.Year, date.Month, 1);
            var targetMonth = new DateTime(target.Year, target.Month, 1);
            var name = targetMonth < month ? "Previous month" : targetMonth > month ? "Next month" :
                date.Date == target.Date ? "Confirm Date" : "Date " + target.ToString("yyyy-MM-dd");
            return page.GetComponentsInChildren<Button>().Single(button => button.name == name || button.transform.parent.name == name);
        }

        internal static TimeSpan ReadAppointmentTime(GameObject page) =>
            DateTime.ParseExact(page.GetComponentsInChildren<Text>().Single(text => text.name == "Selected Time").text,
                "tt hh:mm", CultureInfo.InvariantCulture).TimeOfDay;

        internal static Button AppointmentTimeControl(GameObject page, TimeSpan target)
        {
            var selected = ReadAppointmentTime(page);
            var name = selected < target ? "Later Time" : selected > target ? "Earlier Time" : "Confirm Time";
            return page.GetComponentsInChildren<Button>().Single(button => button.name == name);
        }

        internal static Button AppointmentMapControl(GameObject page, int area, int spot)
        {
            if (page?.activeInHierarchy != true) return null;
            var buttons = page.GetComponentsInChildren<Button>();
            return buttons.FirstOrDefault(button => button.name == "Information Confirm")
                ?? buttons.FirstOrDefault(button => button.name == "Telephone Place " + spot)
                ?? buttons.FirstOrDefault(button => button.name == "Town Map Area " + area)
                ?? (area == 5 ? buttons.FirstOrDefault(button => button.name == "Town Map Area 0") : null);
        }

        public static bool TryClick(Canvas canvas, string controlName, Action<Action> deferRelease = null)
        {
            var control = canvas.GetComponentsInChildren<LovePlusMyroomButtonAnimator>()
                .SingleOrDefault(value => value.name == controlName);
            if (control == null || !control.isActiveAndEnabled || !control.Interactable ||
                control.IsPlaying && !control.IsAttentionPlaying) return false;
            Canvas.ForceUpdateCanvases();
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            if (camera != null) camera.Render();
            var rect = (RectTransform)control.transform;
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            if (hits.Count == 0 || hits[0].gameObject.GetComponentInParent<LovePlusMyroomButtonAnimator>() != control) return false;
            var shared = control.GetComponentInChildren<LovePlusIconMenuItem>();
            if (shared != null && !shared.IsInteractable()) return false;
            var target = shared != null ? shared.gameObject : control.gameObject;
            pointer.pointerCurrentRaycast = hits[0];
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerDownHandler);
            void Release()
            {
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerUpHandler);
                ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
            }
            if (deferRelease == null) Release();
            else deferRelease(Release);
            return true;
        }
    }
}
