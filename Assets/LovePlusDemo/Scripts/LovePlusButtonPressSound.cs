using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    internal sealed class LovePlusButtonPressSound : MonoBehaviour, IPointerDownHandler
    {
        private Button button;
        private Action onPress;

        internal static void Bind(Button button, Action onPress)
        {
            var sound = button.gameObject.AddComponent<LovePlusButtonPressSound>();
            sound.button = button;
            sound.onPress = onPress;
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && button.IsActive() && button.IsInteractable())
                onPress();
        }
    }
}
