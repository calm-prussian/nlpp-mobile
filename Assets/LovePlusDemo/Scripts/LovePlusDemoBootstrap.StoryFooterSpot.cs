using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private const float ScenarioStatusTypeX = -76f;
        private const float ScenarioStatusFeelingX = 8f;
        private const float ScenarioStatusSpotX = 91.25f;

        // Original footer control0 is independent of TYPE/FEEL's girl gate.
        // Share 729110 / native859's actual Process, clock, Map and Date skills.
        // This read neither executes an opcode nor changes its result register.
        private void RefreshScenarioSpotIndicator()
        {
            var visible = dialogueRoot != null && dialogueRoot.activeInHierarchy &&
                TryReadScenarioSpotMood(scenarioDriver?.Runtime);
            foreach (var widgets in scenarioHudInstances)
            {
                SetScenarioHudElementVisible(widgets.SpotIconImage, visible);
                CenterScenarioStatusIndicators(widgets);
            }
        }

        private static void CenterScenarioStatusIndicators(ScenarioHudWidgets widgets)
        {
            var left = float.PositiveInfinity;
            var right = float.NegativeInfinity;
            Include(widgets.TypePlateImage, ScenarioStatusTypeX);
            Include(widgets.FeelingPlateImage, ScenarioStatusFeelingX);
            Include(widgets.SpotIconImage, ScenarioStatusSpotX);
            var offset = float.IsPositiveInfinity(left) ? 0f : -(left + right) * .5f;
            // Always derive from the authored positions: repeated refreshes
            // cannot accumulate offsets. Icons move with their own frames.
            Move(widgets.TypePlateImage, ScenarioStatusTypeX);
            Move(widgets.TypeIconImage, -61.756756f);
            Move(widgets.FeelingPlateImage, ScenarioStatusFeelingX);
            Move(widgets.FeelingIconImage, 32.413265f);
            Move(widgets.SpotIconImage, ScenarioStatusSpotX);

            void Include(Image image, float authoredX)
            {
                if (image == null || !image.gameObject.activeSelf) return;
                var rect = image.rectTransform.rect;
                left = Mathf.Min(left, authoredX + rect.xMin);
                right = Mathf.Max(right, authoredX + rect.xMax);
            }
            void Move(Image image, float authoredX)
            {
                if (image == null) return;
                var position = image.rectTransform.anchoredPosition;
                var centeredX = authoredX + offset;
                if (position.x == centeredX) return;
                position.x = centeredX;
                image.rectTransform.anchoredPosition = position;
            }
        }

        internal static bool TryReadScenarioSpotMood(ScenarioRuntime runtime)
        {
            if (runtime == null) return false;
            try
            {
                return LovePlusSpotMoodCommands.Resolve(runtime);
            }
            // Unknown/retired inputs hide this cosmetic indicator and retry on
            // the next refresh. Gameplay queries retain their strict failures.
            catch (NotSupportedException) { return false; }
            catch (InvalidOperationException) { return false; }
        }
    }
}
