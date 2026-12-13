using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusPressedSpriteVisual : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerExitHandler
    {
        private Image targetImage;
        private Sprite normalSprite;
        private Sprite pressedSprite;

        public void Initialize(Image image, string normalPath, string pressedPath)
        {
            targetImage = image;
            normalSprite = LovePlusStoryWindowArt.LoadSprite(normalPath);
            pressedSprite = LovePlusStoryWindowArt.LoadSprite(pressedPath);
            Refresh(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            Refresh(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Refresh(false);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            Refresh(false);
        }

        private void Refresh(bool pressed)
        {
            if (targetImage != null)
            {
                targetImage.sprite = pressed ? pressedSprite : normalSprite;
            }
        }
    }
}
