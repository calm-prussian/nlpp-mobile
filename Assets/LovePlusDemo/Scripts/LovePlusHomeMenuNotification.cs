using System;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Original Home act03 icon rotation on the shared menu's icon.
    /// Geometry/input/press visuals stay owned by LovePlusIconMenuItem.</summary>
    public sealed class LovePlusHomeMenuNotification : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public const float ShakeSpeed = 10f / 9f;
        public const float BlinkPeriod = .87f;
        private const float MinimumBadgeAlpha = .58f;
        private LovePlusIconMenuItem item;
        private LovePlusBclanChannel rotation;
        private LovePlusUiAnimationClock clock;
        private Image marker;
        private float blinkElapsed;
        private Action<uint> sound;
        private Func<bool> available;
        private bool attention, pressed, wasPlaying;
        public bool IsPlaying => attention && item != null && item.IsActive() && item.IsInteractable() &&
            !pressed && (available?.Invoke() ?? true) && clock != null;
        public bool Attention
        {
            get => attention;
            set
            {
                if (attention == value) return;
                attention = value;
                if (marker != null) marker.gameObject.SetActive(value);
                ResetBlink();
                ResetPose();
            }
        }

        public void Initialize(LovePlusIconMenuItem target, string animationBase, Action<uint> playSound, Func<bool> canAnimate = null)
        {
            item = target; sound = playSound; available = canAnimate;
            if (animationBase == null) return;
            var act = LovePlusBclanPanePlayer.LoadAct("Package_05360/Myroom/anim", "ui/myroom/animations",
                animationBase + "_act03.bclan.json");
            // Only the icon's authored rotation belongs on the shared component;
            // original absolute pane positions and texture labels do not.
            var iconPane = animationBase.Contains("btn01") ? "main_pic_btn01_2" : "main_pic_btn02_5";
            rotation = act?.sections?.pai1?.entries?.FirstOrDefault(entry => entry.name == iconPane)?.tags?
                .Where(tag => tag.tag == "CLPA").SelectMany(tag => tag.entries)
                .FirstOrDefault(channel => channel.target_name == "RotateZ");
            if (rotation != null) clock = new LovePlusUiAnimationClock(act.sections.pai1.frame_size, act.sections.pai1.loop);
            var badge = new GameObject("NEW", typeof(RectTransform));
            var rect = (RectTransform)badge.transform;
            rect.SetParent(item.IconTransform.parent, false);
            rect.anchorMin = item.IconTransform.anchorMin; rect.anchorMax = item.IconTransform.anchorMax;
            rect.anchoredPosition = item.IconTransform.anchoredPosition + new Vector2(0, 21);
            rect.sizeDelta = new Vector2(25, 12);
            marker = badge.AddComponent<LovePlusHighDefinitionUiImage>();
            marker.sprite = LovePlusResources.Load<Sprite>("LovePlusDemo/UI/Myroom/common_icon_new_RGBA4");
            marker.raycastTarget = false;
            badge.SetActive(attention);
        }

        public void Advance(float seconds)
        {
            if (marker != null && attention && item.IsActive() && (available?.Invoke() ?? true))
            {
                blinkElapsed = (blinkElapsed + seconds) % BlinkPeriod;
                var strength = .5f + .5f * Mathf.Cos(2f * Mathf.PI * blinkElapsed / BlinkPeriod);
                marker.color = new Color(1, 1, 1, Mathf.Lerp(MinimumBadgeAlpha, 1, strength));
            }
            var playing = IsPlaying;
            if (!playing) { if (wasPlaying) ResetPose(); return; }
            if (!wasPlaying) clock.Restart();
            wasPlaying = true;
            clock.Advance(seconds * ShakeSpeed);
            item.IconTransform.localRotation = Quaternion.Euler(0, 0,
                LovePlusUiAnimationEvaluator.Evaluate(rotation, clock.Frame));
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (item == null || !item.IsActive() || !item.IsInteractable() || !(available?.Invoke() ?? true) ||
                eventData != null && eventData.button != PointerEventData.InputButton.Left) return;
            pressed = true; ResetPose(); sound?.Invoke(0x01000319);
        }
        public void OnPointerUp(PointerEventData eventData) => pressed = false;
        public void OnPointerExit(PointerEventData eventData) => pressed = false;
        private void ResetPose()
        {
            wasPlaying = false;
            clock?.Restart();
            if (item != null) item.IconTransform.localRotation = Quaternion.identity;
        }
        private void ResetBlink()
        {
            blinkElapsed = 0;
            if (marker != null) marker.color = Color.white;
        }
        private void Update() => Advance(Time.unscaledDeltaTime);
        private void OnEnable() { pressed = false; ResetPose(); ResetBlink(); }
        private void OnDisable() { pressed = false; ResetPose(); }
    }
}
