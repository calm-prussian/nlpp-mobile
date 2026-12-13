using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusTownMapView
    {
        private RawImage previousFilterArrow;
        private RawImage nextFilterArrow;
        private CanvasGroup filterVisual;
        private Coroutine filterChange;
        private float arrowTime;
        private const float ArrowLoopSeconds = 1.5f;

        private void ConfigureFilterMotion(int filter)
        {
            SetSpeechFilter(filter);
            filterVisual = filterIcon.gameObject.AddComponent<CanvasGroup>();
            previousFilterArrow = MapTexture(filterIcon.transform.parent, "Filter Previous Arrow", "Btn_Change_Arrow_L", Vector2.zero, new Vector2(8, 12));
            nextFilterArrow = MapTexture(filterIcon.transform.parent, "Filter Next Arrow", "Btn_Change_Arrow_R", Vector2.zero, new Vector2(8, 12));
            var visible = new Rect(4f / 16, 2f / 16, 8f / 16, 12f / 16);
            previousFilterArrow.uvRect = nextFilterArrow.uvRect = visible;
            arrowTime = 0;
            UpdateRegionControlMotion();
        }

        private void UpdateRegionControlMotion()
        {
            if (previousFilterArrow == null || nextFilterArrow == null) return;
            // Original Act01 Hermite shape, slowed and tightened for the requested phone layout.
            arrowTime = Mathf.Repeat(arrowTime + Time.unscaledDeltaTime, ArrowLoopSeconds);
            var t = arrowTime / ArrowLoopSeconds;
            var curve = t + t * t - t * t * t;
            var distance = 20 + 3 * curve;
            previousFilterArrow.rectTransform.anchoredPosition = new Vector2(-distance, 7);
            nextFilterArrow.rectTransform.anchoredPosition = new Vector2(distance, 7);
            previousFilterArrow.color = nextFilterArrow.color = new Color(1, 1, 1, 1 - curve);
        }

        private void AnimateFilterChange(Action applyNext)
        {
            if (filterChange != null || filterIcon == null) return;
            filterChange = StartCoroutine(ChangeFilter(applyNext));
        }

        private IEnumerator ChangeFilter(Action applyNext)
        {
            try
            {
                var elapsed = 0f;
                while (elapsed < .12f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    var t = Mathf.SmoothStep(0, 1, elapsed / .12f);
                    filterIcon.rectTransform.localScale = Vector3.one * Mathf.Lerp(1, .3f, t);
                    yield return null;
                }
                filterVisual.alpha = 0;
                yield return null;
                // Advance the host's existing ALL/NPC/OFF/AUTO state exactly once after the old icon hides.
                applyNext?.Invoke();
                elapsed = 0;
                while (elapsed < .1f)
                {
                    elapsed += Time.unscaledDeltaTime;
                    var t = Mathf.SmoothStep(0, 1, elapsed / .1f);
                    filterIcon.rectTransform.localScale = Vector3.one * Mathf.Lerp(.3f, 1, t);
                    filterVisual.alpha = t;
                    yield return null;
                }
            }
            finally
            {
                RestoreFilterVisual();
                filterChange = null;
            }
        }

        private void RestoreFilterVisual()
        {
            if (filterIcon != null) filterIcon.rectTransform.localScale = Vector3.one;
            if (filterVisual != null) filterVisual.alpha = 1;
        }

        private void StopRegionControlMotion()
        {
            if (filterChange != null) { StopCoroutine(filterChange); filterChange = null; }
            RestoreFilterVisual();
            arrowTime = 0;
        }
    }
}
