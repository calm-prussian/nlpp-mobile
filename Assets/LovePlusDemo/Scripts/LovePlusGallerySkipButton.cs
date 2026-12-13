using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusGallerySkipButton : Button
    {
        private LovePlusRoundedRectGraphic face;
        private Vector2 restPosition;

        public void Initialize(LovePlusRoundedRectGraphic buttonFace)
        {
            face = buttonFace;
            restPosition = face.rectTransform.anchoredPosition;
            transition = Transition.None;
            RefreshFace(false);
        }

        protected override void DoStateTransition(SelectionState state, bool instant) =>
            RefreshFace(state == SelectionState.Pressed);

        protected override void OnDisable()
        {
            base.OnDisable();
            RefreshFace(false);
        }

        private void RefreshFace(bool pressed)
        {
            if (face == null) return;
            face.rectTransform.anchoredPosition = restPosition + (pressed ? LovePlusIconMenuItem.PressOffset : Vector2.zero);
            face.ConfigureBorder(3f, pressed ? 1.8f : 1f, pressed
                ? new Color32(75, 222, 245, 255)
                : new Color32(190, 211, 215, 255), .75f);
        }
    }
}
