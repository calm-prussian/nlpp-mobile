using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusCameraEquipmentLifetimeSmokeTest
    {
        public static void RunFromCommandLine()
        {
            var errors = new List<string>();
            void OnLog(string message, string stack, LogType type)
            { if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(message); }
            Application.logMessageReceived += OnLog;
            var root = new GameObject("Camera component lifetime", typeof(RectTransform), typeof(Canvas));
            root.SetActive(false);
            try
            {
                foreach (var type in new[] { typeof(LovePlusRoundedRectGraphic), typeof(LovePlusCameraSectionGraphic),
                    typeof(LovePlusCameraChoiceGridGraphic), typeof(LovePlusCameraGaugeGraphic) })
                foreach (var existing in new[] { false, true })
                {
                    var item = new GameObject(type.Name, typeof(RectTransform)); item.SetActive(false);
                    try
                    {
                        if (existing) item.AddComponent<CanvasRenderer>();
                        item.AddComponent(type);
                        Need(item.GetComponents<CanvasRenderer>().Length == 1, "Graphic must own exactly one renderer before enable: " + type.Name);
                    }
                    finally { UnityEngine.Object.DestroyImmediate(item); }
                }
                var page = new GameObject("Camera page", typeof(RectTransform)); page.transform.SetParent(root.transform, false);
                ((RectTransform)page.transform).sizeDelta = new Vector2(240, 400);
                var ui = page.AddComponent<LovePlusCameraEquipmentUi>();
                var opens = 0; var confirmations = 0; var backs = 0; var selected = -1;
                ui.Build(Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"), new[] { "body", "lens", "filter", "card", "stabilizer" },
                    new[] { true, true, true, false, true }, new int[6], 0, 0, slot =>
                    {
                        opens++;
                        ui.ShowChoices(slot, new[] { "old", "new" }, 0, value => { confirmations++; selected = value; });
                    }, () => backs++);
                root.SetActive(true);
                Button B(string name) => page.GetComponentsInChildren<Button>().Single(button => button.name == name);
                var open = B("Camera Equipment 0").onClick;
                var back = B("Camera Equipment Back").onClick;
                open.Invoke();
                var oldChoice = B("Camera Choice 1").onClick;
                var oldClose = B("Camera Choice Overlay").onClick;
                oldClose.Invoke();
                oldChoice.Invoke();
                Need(opens == 1 && confirmations == 0, "Closed camera choice changed its owner.");
                open.Invoke();
                var overlay = B("Camera Choice Overlay").gameObject;
                oldChoice.Invoke(); oldClose.Invoke();
                Need(overlay.activeInHierarchy && opens == 2 && confirmations == 0, "Old dialog callback affected the new dialog.");
                B("Camera Choice 1").onClick.Invoke();
                Need(confirmations == 1 && selected == 1, "Current camera choice lost its selection.");
                page.SetActive(false); back.Invoke(); open.Invoke();
                Need(backs == 0 && opens == 2, "Hidden camera page accepted input.");
                page.SetActive(true); back.Invoke();
                Need(backs == 1, "Re-enabled same camera page lost its current callback.");
                UnityEngine.Object.DestroyImmediate(page);
                back.Invoke(); open.Invoke(); oldChoice.Invoke();
                Need(backs == 1 && opens == 2 && confirmations == 1, "Destroyed camera page accepted a retained callback.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                Application.logMessageReceived -= OnLog;
            }
            Need(errors.Count == 0, "Camera UI lifecycle logged an error: " + string.Join(" | ", errors.Take(3)));
            Debug.Log("LOVEPLUS_CAMERA_EQUIPMENT_LIFETIME_OK dependencies8/dialog-reuse/hidden/re-enable/destroyed/current-choice");
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
