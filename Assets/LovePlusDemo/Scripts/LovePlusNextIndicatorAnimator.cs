using UnityEngine;

namespace LovePlus.Demo
{
    public sealed class LovePlusNextIndicatorAnimator : MonoBehaviour
    {
        public const float VerticalTravel = 0.75f;
        public const float CyclesPerSecond = 4f;

        private RectTransform rectTransform;
        private Vector2 restingPosition;
        private void Awake()
        {
            rectTransform = (RectTransform)transform;
            restingPosition = rectTransform.anchoredPosition;
        }

        private void OnEnable()
        {
            if (rectTransform == null)
            {
                rectTransform = (RectTransform)transform;
                restingPosition = rectTransform.anchoredPosition;
            }
        }

        private void OnDisable()
        {
            if (rectTransform != null)
            {
                rectTransform.anchoredPosition = restingPosition;
            }
        }

        private void Update()
        {
            rectTransform.anchoredPosition = restingPosition + Vector2.up * VerticalOffset;
        }

        internal static float VerticalOffset =>
            -Mathf.PingPong(Time.unscaledTime * CyclesPerSecond * 2f, 1f) * VerticalTravel;
    }
}
