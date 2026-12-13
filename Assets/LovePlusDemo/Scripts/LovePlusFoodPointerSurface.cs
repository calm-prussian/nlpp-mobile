using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using LovePlus.Scenario;

namespace LovePlus.Demo
{
    /// <summary>A press edge on the active food screen, never a result setter.</summary>
    public sealed class LovePlusFoodPointerSurface : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
    {
        private bool pressed;
        private Vector2 nativePoint;
        private RawImage tool;
        private Texture2D fork;
        private LovePlusFoodInputSession input;
        private LovePlusFoodDragState drag;
        private uint pointerVersion;
        private int pointerId;
        private Text heartFeedbackLabel;
        private float heartFeedbackRemaining;
        private int lastHeartFeedbackDelta;
        private const uint TaskHeartKey = 0xf680c5be;
        private const float HeartFeedbackDuration = 0.9f;
        public bool Held { get; private set; }
        public Vector2 NativePoint => nativePoint;
        public bool HasActiveFeedback => heartFeedbackRemaining > 0f;
        public int LastHeartFeedbackDelta => lastHeartFeedbackDelta;
        public bool ForkLoadRequested { get; set; }

        public void BindInput(LovePlusFoodInputSession value)
        {
            var version = value?.PointerVersion ?? 0;
            if (ReferenceEquals(input, value) && pointerVersion == version) return;
            var currentDrag = value?.Drag;
            var keepDrag = ReferenceEquals(input, value) && ReferenceEquals(drag, currentDrag) && currentDrag?.Selected == true;
            if (!ReferenceEquals(input, value))
            {
                if (input != null) input.Message -= HandleFoodMessage;
                if (value != null) value.Message += HandleFoodMessage;
            }
            input = value;
            drag = currentDrag;
            pointerVersion = version;
            // A window transition drops unconsumed edges. The same task's
            // already selected drag still observes its physical release.
            pressed = false;
            if (!keepDrag) ResetPointer();
        }

        private void HandleFoodMessage(uint type, uint hash, uint value)
        {
            if (type == 0x2b && hash == TaskHeartKey)
                PresentHeartFeedback(unchecked((int)value));
        }

        public void PresentHeartFeedback(int delta)
        {
            if (delta == 0) return;
            lastHeartFeedbackDelta = delta;
            heartFeedbackRemaining = HeartFeedbackDuration;
            if (heartFeedbackLabel == null)
            {
                var child = new GameObject("Food Heart Feedback", typeof(RectTransform), typeof(Text));
                child.transform.SetParent(transform, false);
                var rect = (RectTransform)child.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.62f);
                rect.sizeDelta = new Vector2(180f, 44f);
                heartFeedbackLabel = child.GetComponent<Text>();
                heartFeedbackLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
                heartFeedbackLabel.fontSize = 24;
                heartFeedbackLabel.fontStyle = FontStyle.Bold;
                heartFeedbackLabel.alignment = TextAnchor.MiddleCenter;
                heartFeedbackLabel.raycastTarget = false;
                var outline = child.AddComponent<Outline>();
                outline.effectColor = new Color(1f, 1f, 1f, 0.92f);
                outline.effectDistance = new Vector2(1.2f, -1.2f);
            }
            heartFeedbackLabel.text = delta > 0 ? $"♥ +{delta}" : $"♥ {delta}";
            heartFeedbackLabel.color = delta > 0
                ? new Color32(255, 92, 152, 255)
                : new Color32(102, 146, 206, 255);
            heartFeedbackLabel.rectTransform.anchoredPosition = Vector2.zero;
            heartFeedbackLabel.gameObject.SetActive(true);
        }

        private void Update()
        {
            if (heartFeedbackRemaining <= 0f || heartFeedbackLabel == null) return;
            heartFeedbackRemaining = Mathf.Max(0f, heartFeedbackRemaining - Time.unscaledDeltaTime);
            var progress = 1f - heartFeedbackRemaining / HeartFeedbackDuration;
            heartFeedbackLabel.rectTransform.anchoredPosition = new Vector2(0f, progress * 38f);
            var c = heartFeedbackLabel.color;
            c.a = heartFeedbackRemaining > 0.25f ? 1f : Mathf.Clamp01(heartFeedbackRemaining / 0.25f);
            heartFeedbackLabel.color = c;
            if (heartFeedbackRemaining <= 0f) heartFeedbackLabel.gameObject.SetActive(false);
        }

        public void OnPointerDown(PointerEventData data)
        {
            BindInput(input);
            if (data.button != PointerEventData.InputButton.Left || Held || input?.AcceptsPointer != true) return;
            pointerId = data.pointerId;
            pressed = true; Held = true; ReadPoint(data);
        }
        public void OnPointerUp(PointerEventData data)
        {
            BindInput(input);
            if (data.button != PointerEventData.InputButton.Left || !Held || data.pointerId != pointerId) return;
            ReadPoint(data); Held = false;
        }
        public void OnDrag(PointerEventData data) { if (Held && data.pointerId == pointerId) ReadPoint(data); }
        private void ReadPoint(PointerEventData data)
        {
            var rect = (RectTransform)transform;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, data.position, data.pressEventCamera, out var point)) return;
            nativePoint = PortraitToNative(new Vector2((point.x - rect.rect.xMin) / rect.rect.width,
                (point.y - rect.rect.yMin) / rect.rect.height));
        }
        //6a2f04 centers the320x240 HID surface;6bccd4 orientation0 maps
        //portrait=(-rawY,rawX). Food reads the unrotated+74/+76 values.
        public static Vector2 PortraitToNative(Vector2 point) =>
            new Vector2((point.y - .5f) * 320f, (.5f - point.x) * 240f);

        public void SetTexture(Texture2D fork)
        {
            this.fork = fork;
            if (tool != null) return;
            var child = new GameObject("Original food hand tool", typeof(RectTransform), typeof(RawImage));
            child.transform.SetParent(transform, false);
            tool = child.GetComponent<RawImage>(); tool.raycastTarget = false;
        }

        public void PresentTool(bool visible, int x, int y, int width, int height)
        {
            if (tool == null) return;
            tool.gameObject.SetActive(visible);
            if (!visible) return;
            tool.texture = fork;
            var rect = tool.rectTransform;
            var center = new Vector2(.5f - (y - height * .5f) / 240f, .5f + (x + width * .5f) / 320f);
            var size = new Vector2(height / 240f, width / 320f);
            rect.anchorMin = center - size * .5f; rect.anchorMax = center + size * .5f;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }
        public bool ConsumePress() { var value = pressed; pressed = false; return value; }
        private void OnDisable() => ResetPointer();
        private void ResetPointer() { pressed = false; Held = false; nativePoint = Vector2.zero; }
        private void OnDestroy()
        {
            if (input != null) input.Message -= HandleFoodMessage;
            if (fork != null) Destroy(fork);
        }
    }
}
