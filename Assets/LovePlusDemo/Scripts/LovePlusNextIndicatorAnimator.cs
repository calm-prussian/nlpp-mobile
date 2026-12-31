using UnityEngine;

namespace LovePlus.Demo
{
    public sealed class LovePlusNextIndicatorAnimator : MonoBehaviour
    {
        public const float VerticalTravel = 0.75f;
        public const float CyclesPerSecond = 4f;

        private RectTransform rectTransform;
        private Vector2 restingPosition;
        private float lastAppliedOffset = float.NaN;

        private void Awake()
        {
            rectTransform = (RectTransform)transform;
            restingPosition = rectTransform.anchoredPosition;
            EnsureSubCanvasIsolation();
        }

        private void EnsureSubCanvasIsolation()
        {
            // Isolate per-frame cursor bobbing into its own 1-quad nested Canvas
            // (without overrideSorting, preserving exact sibling draw order) so
            // waiting on dialogue never forces a full root "LovePlus UI" Canvas rebuild.
            if (GetComponent<Canvas>() == null)
                gameObject.AddComponent<Canvas>();
        }

        private void OnEnable()
        {
            if (rectTransform == null)
            {
                rectTransform = (RectTransform)transform;
                restingPosition = rectTransform.anchoredPosition;
            }
            EnsureSubCanvasIsolation();
            lastAppliedOffset = float.NaN;
        }

        private void OnDisable()
        {
            if (rectTransform != null)
            {
                rectTransform.anchoredPosition = restingPosition;
            }
            lastAppliedOffset = float.NaN;
        }

        private void Update()
        {
            var quantized = Mathf.Round(VerticalOffset * 16f) / 16f;
            if (Mathf.Approximately(quantized, lastAppliedOffset))
                return;
            lastAppliedOffset = quantized;
            rectTransform.anchoredPosition = restingPosition + Vector2.up * quantized;
        }

        internal static float VerticalOffset =>
            -Mathf.PingPong(Time.unscaledTime * CyclesPerSecond * 2f, 1f) * VerticalTravel;
    }
}
