using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

namespace LovePlus.Debugging.Editor
{
    public static class LovePlusDebugInteractionSmokeTest
    {
        [MenuItem("LovePlus/Debug Runner/Verify Preview Gestures")]
        public static void RunFromMenu()
        {
            Run();
            EditorUtility.DisplayDialog(
                "LovePlus",
                "Preview gesture smoke test passed.",
                "OK");
        }

        public static void RunFromCommandLine()
        {
            try
            {
                Run();
                Debug.Log("LOVEPLUS_DEBUG_INTERACTION_OK");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        private static void Run()
        {
            var eventSystemObject = new GameObject(
                "Debug Interaction Smoke EventSystem",
                typeof(EventSystem));
            var target = new GameObject(
                "Debug Interaction Smoke Target",
                typeof(RectTransform),
                typeof(LovePlusModelOrbitInput));
            try
            {
                var eventSystem = eventSystemObject.GetComponent<EventSystem>();
                var orbit = target.GetComponent<LovePlusModelOrbitInput>();
                var pinchDelta = 0f;
                var dragCount = 0;
                orbit.Pinched += value => pinchDelta += value;
                orbit.Dragged += _ => dragCount++;

                var first = Pointer(eventSystem, 0, new Vector2(100f, 100f));
                var second = Pointer(eventSystem, 1, new Vector2(200f, 100f));
                orbit.OnPointerDown(first);
                orbit.OnPointerDown(second);
                second.position = new Vector2(260f, 100f);
                second.delta = new Vector2(60f, 0f);
                orbit.OnDrag(second);

                Require(Mathf.Abs(pinchDelta - 60f) < 0.01f, "pinch distance delta");
                Require(dragCount == 0, "pinch does not rotate");

                orbit.OnPointerUp(second);
                first.position = new Vector2(108f, 104f);
                first.delta = new Vector2(8f, 4f);
                orbit.OnDrag(first);
                Require(dragCount == 1, "single pointer drag rotates");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(eventSystemObject);
            }
        }

        private static PointerEventData Pointer(
            EventSystem eventSystem,
            int pointerId,
            Vector2 position) =>
            new PointerEventData(eventSystem)
            {
                pointerId = pointerId,
                position = position
            };

        private static void Require(bool condition, string label)
        {
            if (!condition)
            {
                throw new InvalidOperationException(
                    "LovePlus debug interaction smoke failed: " + label);
            }
        }
    }
}
