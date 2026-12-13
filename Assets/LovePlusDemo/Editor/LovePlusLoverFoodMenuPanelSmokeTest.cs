using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusLoverFoodMenuPanelSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var parent = new GameObject("Food menu input test", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            LovePlusLoverFoodMenuPanel panel = null;
            try
            {
                ((RectTransform)parent.transform).sizeDelta = new Vector2(240, 510);
                var allowed = true; var commits = 0; var accept = false; var selected = -1;
                panel = new LovePlusLoverFoodMenuPanel(parent.transform,
                    Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), Enumerable.Range(10, 7).ToArray(),
                    id => "餐点" + id, _ => 10, id => allowed && id != 10,
                    id => { selected = id; commits++; return accept; }, () => 100, id => "真实描述" + id);
                Button Find(string name) => panel.Root.GetComponentsInChildren<Button>().Single(b => b.name == name);
                var disabled = Find("Food Menu Item 10"); disabled.onClick.Invoke();
                if (Find("Food Confirm").interactable || commits != 0) throw new InvalidOperationException("Unavailable meal became selected.");
                if (panel.Root.GetComponentsInChildren<ScrollRect>().Length == 0 ||
                    panel.Root.GetComponentsInChildren<LovePlusOptionMenuItem>().Length != 7)
                    throw new InvalidOperationException("Meal list did not use shared scrolling and option rows.");
                var list = (RectTransform)panel.Root.transform.Find("Food Menu Window");
                if (list == null) throw new InvalidOperationException("Could not measure the meal list.");
                var before = list.anchoredPosition;
                var height = list.rect.height;
                Find("Food Menu Item 14").onClick.Invoke();
                if (list.anchoredPosition != before || !Mathf.Approximately(list.rect.height, height))
                    throw new InvalidOperationException("Selecting a meal moved or resized the list.");
                if (panel.Root.GetComponentsInChildren<Text>().Single(t => t.name == "Food Detail Description").text != "真实描述14" || commits != 0)
                    throw new InvalidOperationException("Read-only meal preview omitted the actual description or charged early.");
                Action stale = Find("Food Menu Item 11").onClick.Invoke;
                allowed = false;
                Find("Food Confirm").onClick.Invoke();
                if (commits != 0) throw new InvalidOperationException("Meal availability was not rechecked at confirmation.");
                allowed = true;
                Find("Food Confirm").onClick.Invoke();
                if (commits != 1 || selected != 14 || panel.Root == null || !panel.Root.activeSelf)
                    throw new InvalidOperationException("Rejected meal completion closed the input panel.");
                accept = true;
                Find("Food Confirm").onClick.Invoke();
                if (commits != 2 || panel.Root != null && panel.Root.activeSelf)
                    throw new InvalidOperationException("Accepted meal did not close exactly once.");
                stale();
                if (commits != 2) throw new InvalidOperationException("Retired meal input charged again.");
                panel.Dispose();
                Debug.Log("LOVEPLUS_FOOD_MENU_PANEL_OK: original candidate input, scrolling/read-only description/stale callbacks, live availability and failed/accepted completion; graphical route tested separately.");
            }
            finally
            {
                panel?.Dispose();
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }
    }
}
