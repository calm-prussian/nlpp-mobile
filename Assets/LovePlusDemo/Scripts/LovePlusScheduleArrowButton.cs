using System;
using LovePlus.Content;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>
    /// The candidate-carousel arrow from Package_05246/Schedule. Act00 and
    /// Act01 of Pts_InputArrow_L/R are the original idle and pressed poses
    /// (uniform 1.0 → 0.752 shrink), replayed here as press feedback.
    /// </summary>
    public sealed class LovePlusScheduleArrowButton : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        private const string EditorPackagePath = "Package_05246/Schedule/anim";
        private const string ExternalRelativeRoot = "ui/schedule/animations";

        private readonly LovePlusBclanPanePlayer player =
            new LovePlusBclanPanePlayer { UseAuthoredPaneChannels = true };
        private string animationBaseName;
        private Image arrowImage;
        private RectTransform pose;
        private Sprite idleSprite;
        private Sprite pressedSprite;
        private Action activated;
        private Action pressed;
        private bool interactable = true;

        public void Initialize(bool pointsLeft, Image arrow, string artworkRoot, Action onActivated, Action onPressed = null)
        {
            if (arrow == null)
            {
                throw new ArgumentNullException(nameof(arrow));
            }
            var paneName = pointsLeft ? "Pic_I_Arrow_L" : "Pic_I_Arrow_R";
            animationBaseName = pointsLeft ? "Pts_InputArrow_L_Tag" : "Pts_InputArrow_R_Tag";
            arrow.raycastTarget = false;
            arrowImage = arrow;
            activated = onActivated;
            pressed = onPressed;
            pose = (RectTransform)new GameObject(paneName, typeof(RectTransform)).transform;
            pose.SetParent(transform, false);
            pose.sizeDelta = arrow.rectTransform.sizeDelta;
            arrow.transform.SetParent(pose, false);
            // The authored absolute scale channels only write the unmirrored
            // pose parent. The pressed sprite already carries the CLMC colour.
            player.RegisterPane(paneName, pose, null);

            idleSprite = RegisterArtwork(arrow.sprite, artworkRoot + "ItemArrow01_L");
            pressedSprite = RegisterArtwork(
                LovePlusResources.Load<Sprite>(artworkRoot + "ItemArrow01_L_OriginalPressed"),
                artworkRoot + "ItemArrow01_L_Pressed");
            arrowImage.sprite = idleSprite;
        }

        private static Sprite RegisterArtwork(Sprite original, string redrawPath)
        {
            var redrawn = LovePlusResources.Load<Sprite>(redrawPath);
            if (original != null && redrawn != null)
                LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(original.texture, redrawn.texture);
            return original ?? redrawn;
        }

        public bool Interactable
        {
            get => interactable;
            set
            {
                interactable = value;
                gameObject.SetActive(value);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (Interactable && IsActivePointer(eventData))
            {
                var played = player.Play(
                    LovePlusBclanPanePlayer.LoadAct(EditorPackagePath, ExternalRelativeRoot,
                        animationBaseName + "_Act01.bclan.json"), holdLast: true);
                if (!played)
                    pose.localScale = Vector3.one * .75234f;
                arrowImage.sprite = pressedSprite ?? idleSprite;
                pressed?.Invoke();
            }
        }

        public void OnPointerUp(PointerEventData eventData) => ResetPress();

        public void OnPointerExit(PointerEventData eventData) => ResetPress();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!Interactable || !IsActivePointer(eventData))
            {
                return;
            }
            ResetPress();
            activated?.Invoke();
        }

        /// <summary>Fires the arrow as if tapped; used by the smoke drivers.</summary>
        public void ActivateForAutomation() => OnPointerClick(null);

        private static bool IsActivePointer(PointerEventData data) =>
            data == null || data.button == PointerEventData.InputButton.Left;

        private void ResetPress()
        {
            player.ResetToRest();
            if (arrowImage != null)
                arrowImage.sprite = idleSprite;
        }

        private void OnDisable() => ResetPress();

        private void Update()
        {
            player.Advance(Time.unscaledDeltaTime);
        }
    }
}
