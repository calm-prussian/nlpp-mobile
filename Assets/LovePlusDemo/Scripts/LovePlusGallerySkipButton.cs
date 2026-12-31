using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusGallerySkipButton : Button
    {
        private static readonly List<LovePlusGallerySkipButton> ActiveButtons =
            new List<LovePlusGallerySkipButton>(4);

        public static IReadOnlyList<LovePlusGallerySkipButton> EnabledInstances => ActiveButtons;

        private LovePlusRoundedRectGraphic face;
        private Vector2 restPosition;

        public void Initialize(LovePlusRoundedRectGraphic buttonFace)
        {
            face = buttonFace;
            restPosition = face.rectTransform.anchoredPosition;
            transition = Transition.None;
            RefreshFace(false);
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            if (!ActiveButtons.Contains(this))
                ActiveButtons.Add(this);
        }

        protected override void DoStateTransition(SelectionState state, bool instant) =>
            RefreshFace(state == SelectionState.Pressed);

        protected override void OnDisable()
        {
            ActiveButtons.Remove(this);
            base.OnDisable();
            RefreshFace(false);
        }

        protected override void OnDestroy()
        {
            ActiveButtons.Remove(this);
            base.OnDestroy();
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
