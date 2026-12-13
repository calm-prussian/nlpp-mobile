using System;
using LovePlus.Scenario;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private GameObject scheduledPhotographView;
        private Texture2D scheduledPhotographTexture;
        private LovePlusPhotographySession eventPhotographOwner;

        private void ConfigureScheduledPhotographyRuntime(NativeCommandRegistry commands)
        {
            var owner = scheduledInteraction;
            //The embedded Quiz already owns its photography and costume tasks.
            if (!IsScheduledLoverScene || owner == null || loverQuizActivity != null) return;
            owner.ConfigurePhotography(commands, loverItemSession?.Inventory ?? ScheduledLoverProgression.LoverMode.Inventory, scriptGlobalInputs,
                cameraPresentation.SetPhotographyCamera, PrepareLoverPhotography, WaitForLoverPhotography,
                () =>
                {
                    PresentEventPhotograph(owner.Photography, null);
                    if (ReferenceEquals(loverPhotography, owner.Photography)) StopLoverPhotography();
                },
                WaitForLoverPhotographyReady, backgroundPresentation.ResetPhotographyPositions, ApplyLoverPhotographyStudio,
                frame => PresentEventPhotograph(owner.Photography, frame));
        }

        private void PresentEventPhotograph(LovePlusPhotographySession owner, byte[] frame)
        {
            if (owner == null || frame == null && !ReferenceEquals(eventPhotographOwner, owner)) return;
            eventPhotographOwner = null;
            if (scheduledPhotographView != null)
            {
                scheduledPhotographView.SetActive(false);
                Destroy(scheduledPhotographView);
                scheduledPhotographView = null;
            }
            if (scheduledPhotographTexture != null)
            {
                Destroy(scheduledPhotographTexture);
                scheduledPhotographTexture = null;
            }
            if (frame == null) return;

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(frame, true))
            {
                Destroy(texture);
                throw new InvalidOperationException("剧情照片无法解码。");
            }
            scheduledPhotographTexture = texture;
            eventPhotographOwner = owner;
            var dialogue = dialogueRoot.transform;
            scheduledPhotographView = CreateRectObject("Scheduled Event Photograph", dialogue.parent);
            scheduledPhotographView.transform.SetSiblingIndex(dialogue.GetSiblingIndex());
            Stretch((RectTransform)scheduledPhotographView.transform);
            var border = scheduledPhotographView.AddComponent<Image>();
            border.color = Color.white;
            border.raycastTarget = false;
            var fit = scheduledPhotographView.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fit.aspectRatio = (float)texture.width / texture.height;
            var image = CreateRectObject("Photograph", scheduledPhotographView.transform);
            var rect = (RectTransform)image.transform;
            var inset = texture.width > texture.height ? new Vector2(2f / 320, 2f / 240) : new Vector2(2f / 240, 2f / 320);
            rect.anchorMin = inset;
            rect.anchorMax = Vector2.one - inset;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var photograph = image.AddComponent<RawImage>();
            photograph.texture = texture;
            photograph.raycastTarget = false;
        }
    }
}
