using System;
using System.Linq;
using System.Reflection;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Assertions for the real native947/903/949/950 Task88 route.</summary>
    public static class LovePlusScriptedPhotographyUiSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void Verify(LovePlusDemoBootstrap host)
        {
            T Get<T>(string field) => (T)typeof(LovePlusDemoBootstrap).GetField(field, Private).GetValue(host);
            void Need(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException("Scripted photography HUD: " + message);
            }

            var owner = Get<LovePlusPhotographySession>("loverPhotography");
            var root = Get<GameObject>("loverPhotographyRoot");
            Need(owner != null && !owner.IsStoryView && owner.IsReady && !owner.IsEnded &&
                root?.activeInHierarchy == true, "the native task must retain its own ready owner.");
            Need(Get<object>("storyPhotographyDriver") == null && Get<object>("storyPhotographyDialogue") == null &&
                Get<object>("storyPhotographyOwner") == null, "the task borrowed a suspended story dialogue owner.");

            var buttons = root.GetComponentsInChildren<Button>();
            foreach (var name in new[] { "Photography Shutter", "Photography Finish", "Photography Zoom In", "Photography Zoom Out" })
            {
                var button = buttons.Single(b => b.name == name);
                Need(button.targetGraphic is Image image && image.sprite != null,
                    name + " is missing shared HD artwork.");
                Need(button.spriteState.pressedSprite != null, name + " has no pressed artwork.");
            }
            Need(root.transform.Find("Focus ring") != null && root.transform.Find("Focus frame") != null &&
                root.transform.Find("Camera zoom track touch") != null, "the common viewfinder is incomplete.");
            Need(root.transform.Find("Shutter Flash") != null && Get<Image>("storyPhotographyFlash") != null,
                "the scripted photography HUD is missing its shutter flash overlay.");
            var text = root.GetComponentsInChildren<Text>();
            Need(text.Single(t => t.name == "Camera Film").text == owner.Remaining.ToString() &&
                text.Single(t => t.name == "Camera Film Capacity").text == owner.Capacity.ToString(),
                "film labels do not read the existing task's counters.");
            Need(!root.transform.Find("Photography Feedback").gameObject.activeSelf &&
                root.transform.Find("Photography Header") == null &&
                root.transform.Find("Photography Zoom Backing") == null &&
                buttons.All(b => b.name != "Photography Lens Near" && b.name != "Photography Lens Far"),
                "the old white control panels survived.");
            Need(!buttons.Any(b => b.name == "Camera Filter Previous" || b.name == "Camera Filter Next"),
                "the native task was given the story-only filter selector.");
            if (Get<object>("loverPhotographyFeedback") != null)
                Need(buttons.Count(b => b.name == "Photography Speech Open") == 1,
                    "the real speech input adapter is unavailable from its HD sound indicator.");
        }
    }
}
