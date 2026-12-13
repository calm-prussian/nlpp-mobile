using UnityEngine;

namespace LovePlus.Demo
{
    public sealed class LovePlusAutoPlayIconAnimator : MonoBehaviour
    {
        // dat_talkwin_autoplay_icon occupies a 16x16 source cell. The original
        // TalkWindow animation moves that cell horizontally inside the on-state
        // disc without scaling it.
        private const float HorizontalTravel = 1.5f;
        private const float CyclesPerSecond = 2f;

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
            var phase = Mathf.PingPong(
                Time.unscaledTime * CyclesPerSecond * 2f,
                1f);
            rectTransform.anchoredPosition = restingPosition +
                Vector2.right * (phase * HorizontalTravel);
        }
    }
}
