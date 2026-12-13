using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusGalleryButtonVisual : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private readonly LovePlusBclanPanePlayer player = new LovePlusBclanPanePlayer();
        private Button button;
        private LovePlusBclanDocument press;
        private LovePlusBclanDocument hold;
        private int? pointer;
        private bool enteringPress;

        internal void Initialize(Button target, RectTransform visual, RectTransform line,
            LovePlusBclanDocument pressAct, LovePlusBclanDocument holdAct)
        {
            button = target;
            press = pressAct;
            hold = holdAct;
            player.RegisterPane(visual.name, visual, null);
            player.RegisterPane(line.name, line, null);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!isActiveAndEnabled || !button.IsInteractable() ||
                eventData.button != PointerEventData.InputButton.Left || pointer.HasValue) return;
            pointer = eventData.pointerId;
            enteringPress = true;
            player.Play(press, holdLast: true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && pointer == eventData.pointerId)
                ResetPress();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (pointer == eventData.pointerId) ResetPress();
        }

        private void Update() => Advance(Time.unscaledDeltaTime);

        public void Advance(float seconds)
        {
            if (!pointer.HasValue) return;
            if (!button.IsInteractable())
            {
                ResetPress();
                return;
            }
            if (!enteringPress || !player.Advance(seconds)) return;
            enteringPress = false;
            player.Play(hold, holdLast: true);
        }

        internal void PlayConfirmation(LovePlusBclanDocument releaseAct, LovePlusBclanDocument exitAct)
        {
            ResetPress();
            player.Play(releaseAct, holdLast: true);
            // The original operator replaces the release clip as the page exits.
            player.Play(exitAct, holdLast: true);
        }

        internal bool AdvanceConfirmation(float seconds)
        {
            if (!player.Finished) player.Advance(seconds);
            return player.Finished;
        }

        internal void PrepareMenuAct(LovePlusBclanDocument act)
        {
            ResetPress();
            player.Prepare(act);
        }

        internal void SampleMenuAct(float frame) => player.Sample(frame);

        internal void ResetPress()
        {
            pointer = null;
            enteringPress = false;
            player.ResetToRest();
        }

        private void OnDisable() => ResetPress();
    }
}
