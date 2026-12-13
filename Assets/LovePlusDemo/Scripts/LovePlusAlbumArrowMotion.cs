using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Slow outward invitation; reset occurs while invisible, leaving the hit target still.</summary>
    public sealed class LovePlusAlbumArrowMotion : MonoBehaviour
    {
        private RectTransform rect;
        private UnityEngine.UI.RawImage image;
        private int direction;
        private float started;
        public void Initialize(int outward) { direction = outward; rect = (RectTransform)transform; image = GetComponent<UnityEngine.UI.RawImage>(); ResetMotion(); }
        private void OnEnable() { ResetMotion(); }
        private void ResetMotion() { started = Time.unscaledTime; if (rect != null) Apply(0); }
        private void Update() { if (rect != null) Apply(Time.unscaledTime - started); }
        internal void Apply(float elapsed)
        {
            const float period = 3.1f;
            var phase = Mathf.Repeat(elapsed, period);
            var travel = Mathf.SmoothStep(0, 1, Mathf.Clamp01((phase - .65f) / 1.5f));
            var alpha = 1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01((phase - 1.1f) / 1.05f));
            if (phase >= 2.15f)
            {
                travel = 0;
                alpha = Mathf.SmoothStep(0, 1, Mathf.Clamp01((phase - 2.55f) / .55f));
            }
            rect.anchoredPosition = new Vector2(direction * 10 * travel, 0);
            image.color = new Color(1, 1, 1, alpha);
        }
    }
}
