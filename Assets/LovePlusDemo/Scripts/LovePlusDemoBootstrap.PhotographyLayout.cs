using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        // Task88 borrows the common HD viewfinder, not the story dialogue's
        // owner, ticket or photo publication path.
        private void ConfigureScriptedPhotographyHud(LovePlus.Scenario.LovePlusPhotographySession owner)
        {
            if (storyFocusRing != null) return;
            ConfigureStoryPhotographyHud(owner);
            var countdown = loverPhotographyCountdown.rectTransform;
            countdown.anchorMin = countdown.anchorMax = new Vector2(.5f, 1);
            countdown.pivot = new Vector2(.5f, 1);
            countdown.anchoredPosition = new Vector2(0, -9);
            countdown.sizeDelta = new Vector2(132, 26);
            loverPhotographyCountdown.color = Color.white;
            loverPhotographyCountdown.fontSize = 11;
            loverPhotographyCountdown.raycastTarget = false;
            var shadow = loverPhotographyCountdown.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0, 0, 0, .72f);
            shadow.effectDistance = new Vector2(.55f, -.65f);

            if (loverPhotographyFeedback != null)
            {
                // Keep the actual recognized-text input adapter reachable via
                // the HD sound indicator instead of another white control row.
                var speech = CreateRectObject("Photography Speech Open", storyZoomSound.transform);
                Stretch((RectTransform)speech.transform);
                var hit = speech.AddComponent<Image>(); hit.color = Color.clear;
                var button = speech.AddComponent<Button>(); button.targetGraphic = hit;
                button.transition = Selectable.Transition.None;
                var open = GuardLoverPhotographyAction(() =>
                {
                    if (CanUsePhotographyControls()) ShowLoverPhotographySpeechPanel();
                });
                button.onClick.AddListener(() => open());
            }
            var drag = loverPhotographyRoot.transform.Find("Photography View Drag") as RectTransform;
            if (drag != null) { drag.offsetMin = new Vector2(32, 48); drag.offsetMax = new Vector2(0, -52); }
        }
    }
}
