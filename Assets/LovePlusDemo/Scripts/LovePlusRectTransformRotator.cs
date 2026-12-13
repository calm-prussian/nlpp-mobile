using UnityEngine;

namespace LovePlus.Demo
{
    [DisallowMultipleComponent]
    public sealed class LovePlusRectTransformRotator : MonoBehaviour
    {
        [SerializeField] private float degreesPerSecond = -10f;
        [SerializeField] private bool unscaledTime = true;

        private RectTransform rectTransform;

        public void Initialize(float rotationSpeed)
        {
            degreesPerSecond = rotationSpeed;
            rectTransform = GetComponent<RectTransform>();
            enabled = rectTransform != null;
        }

        private void Awake()
        {
            if (rectTransform == null)
            {
                rectTransform = GetComponent<RectTransform>();
            }
        }

        private void Update()
        {
            if (rectTransform == null)
            {
                return;
            }

            var delta = (unscaledTime ? Time.unscaledDeltaTime : Time.deltaTime) *
                degreesPerSecond;
            rectTransform.localRotation *= Quaternion.Euler(0f, 0f, delta);
        }
    }
}
