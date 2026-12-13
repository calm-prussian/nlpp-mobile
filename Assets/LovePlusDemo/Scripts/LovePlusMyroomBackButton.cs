using System;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>Room-page action facade; geometry and interaction belong to the common arced component.</summary>
    internal static class LovePlusMyroomBackButton
    {
        internal const float Height = LovePlusArcButtonGraphic.ReferenceHeight;
        internal static Button Create(Transform parent, Font font, Action onClick,
            string name = "Back Button", string label = "返回", bool alignRight = false)
        {
            var button = LovePlusTexturedButton.CreateArced(parent, font, name, label, Vector2.zero,
                arcOnRight: !alignRight, onClick: onClick, height: Height);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(alignRight ? 1 : 0, 0);
            rect.anchoredPosition = Vector2.zero;
            return button;
        }
    }
}
