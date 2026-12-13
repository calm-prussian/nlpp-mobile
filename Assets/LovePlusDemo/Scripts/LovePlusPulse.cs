using UnityEngine;

namespace LovePlus.Demo
{
    public sealed class LovePlusPulse : MonoBehaviour
    {
        [SerializeField] private float speed = 2.4f;
        [SerializeField] private float minimumAlpha = 0.35f;

        private CanvasGroup canvasGroup;

        private void Awake()
        {
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        private void Update()
        {
            var wave = (Mathf.Sin(Time.unscaledTime * speed) + 1f) * 0.5f;
            canvasGroup.alpha = Mathf.Lerp(minimumAlpha, 1f, wave);
        }
    }
}
