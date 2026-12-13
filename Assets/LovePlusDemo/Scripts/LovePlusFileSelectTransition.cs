using System;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Portrait page choreography. Slot paging and the Title background keep their own clocks.</summary>
    public sealed class LovePlusFileSelectTransition : MonoBehaviour
    {
        private enum Phase { Closed, Opening, Open, Closing }
        private const float OpenSeconds = .86f;
        private const float CloseSeconds = .32f;
        private Phase phase;
        private float elapsed;
        private Action afterClose;
        private RectTransform informationClip;
        private float informationWidth;
        private RectTransform modeCircle;
        private CanvasGroup foreground;

        public bool IsOpen => phase == Phase.Open;
        public float Spread { get; private set; }
        public float CardWidth { get; private set; }

        public void Initialize(RectTransform clip, RectTransform circle)
        {
            informationClip = clip;
            informationWidth = clip.rect.width;
            modeCircle = circle;
            foreground = gameObject.AddComponent<CanvasGroup>();
        }

        public void Open()
        {
            afterClose = null;
            phase = Phase.Opening;
            elapsed = 0;
            SetInput(false);
            Sample();
        }

        public void Close(Action finished)
        {
            if (!IsOpen) return;
            phase = Phase.Closing;
            elapsed = 0;
            afterClose = finished;
            SetInput(false);
            Sample();
        }

        // The host applies the sampled pose before processing the next input.
        public bool Advance(float seconds)
        {
            if (phase != Phase.Opening && phase != Phase.Closing) return false;
            elapsed += seconds;
            Sample();
            if (phase == Phase.Opening && elapsed >= OpenSeconds)
            {
                phase = Phase.Open;
                SetInput(true);
            }
            else if (phase == Phase.Closing && elapsed >= CloseSeconds)
            {
                phase = Phase.Closed;
                var finished = afterClose;
                afterClose = null;
                finished?.Invoke();
            }
            return true;
        }

        private void Sample()
        {
            bool opening = phase == Phase.Opening;
            // Open the stacked faces first. On Back each face folds where it stands.
            Spread = opening ? Ease(.34f, OpenSeconds) : 1f;
            CardWidth = opening ? Ease(.035f, .23f) : 1f - Ease(.035f, .26f);
            float paper = opening ? Ease(0, .24f) : 1f - Ease(0, .20f);
            informationClip.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, informationWidth * paper);
            modeCircle.localScale = new Vector3(CardWidth, 1f, 1f);
            foreground.alpha = opening ? Ease(0, .09f) : 1f - Ease(.19f, CloseSeconds);
        }

        private float Ease(float start, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, elapsed));

        private void SetInput(bool enabled)
        {
            foreground.interactable = enabled;
            foreground.blocksRaycasts = enabled;
        }

        private void OnDisable()
        {
            phase = Phase.Closed;
            afterClose = null;
        }
    }
}
