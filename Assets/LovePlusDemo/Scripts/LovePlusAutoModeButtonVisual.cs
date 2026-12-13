using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed class LovePlusAutoModeButtonVisual : MonoBehaviour,
        IPointerDownHandler,
        IPointerUpHandler,
        IPointerExitHandler
    {
        private Image targetImage;
        private Sprite offSprite;
        private Sprite offTouchedSprite;
        private Sprite onSprite;
        private Sprite onTouchedSprite;
        private bool autoModeEnabled;

        public void Initialize(Image image)
        {
            targetImage = image;
            offSprite = Load("dat_talkwin_autoplay_off");
            offTouchedSprite = Load("dat_talkwin_autoplay_off_t");
            onSprite = Load("dat_talkwin_autoplay_on");
            onTouchedSprite = Load("dat_talkwin_autoplay_on_t");
            targetImage.type = Image.Type.Sliced;
            Refresh(false);
        }

        public void SetAutoModeEnabled(bool enabled)
        {
            autoModeEnabled = enabled;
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

        private void Refresh(bool touched)
        {
            if (targetImage == null)
            {
                return;
            }

            targetImage.sprite = autoModeEnabled
                ? (touched ? onTouchedSprite : onSprite)
                : (touched ? offTouchedSprite : offSprite);
            targetImage.color = Color.white;
        }

        private static Sprite Load(string assetName)
        {
            var source = LovePlusStoryWindowArt.LoadSprite(
                $"LovePlusDemo/UI/ScenarioHud/TalkWindow/{assetName}");
            if (source == null)
            {
                return null;
            }

            // Preserve the original circle, AUTO glyphs, and slanted right cap.
            // Only the otherwise wide gap between the text and cap is allowed
            // to contract when the Image is rendered at 104x16.
            var sliced = Sprite.Create(
                source.texture,
                source.rect,
                source.pivot / source.rect.size,
                source.pixelsPerUnit,
                0u,
                SpriteMeshType.FullRect,
                new Vector4(64f, 0f, 16f, 0f));
            sliced.name = $"{source.name}_compact";
            sliced.hideFlags = HideFlags.HideAndDontSave;
            return sliced;
        }
    }
}
