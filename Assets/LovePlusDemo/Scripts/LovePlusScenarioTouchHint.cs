using System;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    /// <summary>EventScreenInfo's two independent touch hints on the portrait HUD.</summary>
    public sealed class LovePlusScenarioTouchHint : MonoBehaviour
    {
        private Canvas canvas;
        private Func<Rect> viewport;
        private Image image;
        private Image foodImage;
        private Func<Rect?> personEyesBounds;
        private Func<bool> presentationAllowed;
        private Func<float> fallbackCenterY;
        private Func<double> clock;
        private double animationStartedAt;
        private bool handshakeRequested, skinshipRequested;
        private Func<bool> handshakeRequest,skinshipRequest;
        private const float IconSizeScale = .85f;

        // 05539/manr_pts_btn00_0_tag_act00.bclan, picture main_left_icon_s.
        // Its parent and picture both have alpha-propagation flags clear:
        // the parent's 255->0->255 channel is NOT multiplied into this one.
        private static readonly LovePlusBclanChannel SkinshipAlpha = new LovePlusBclanChannel
        {
            curve_name = "Hermite",
            keyframes = new[]
            {
                Key(0,255,0),Key(10,255,0),Key(10,255,-5.574999809265137f),
                Key(50,32,0),Key(100,255,4.460000038146973f),Key(100,255,0)
            }
        };
        private static LovePlusBclanKeyframe Key(float frame,float value,float slope) =>
            new LovePlusBclanKeyframe { frame=frame,value=value,slope=slope };

        public bool IsVisible => image != null && image.enabled;
        public bool IsSkinshipVisible => foodImage != null && foodImage.enabled;
        public Image HandshakeImage => image;
        public Image SkinshipImage => foodImage;

        public static float EvaluateSkinshipAlpha(float frame) => Mathf.Clamp01(
            LovePlusUiAnimationEvaluator.Evaluate(SkinshipAlpha, Mathf.Repeat(frame,130f))/255f);

        public void Initialize(Canvas target, Func<Rect> modelViewport,
            Func<Rect?> eyesBounds = null, Func<bool> allowed = null,
            Func<float> noEyesCenterY = null, Func<double> animationClock = null,
            Func<bool> currentHandshake = null,Func<bool> currentSkinship = null)
        {
            canvas = target != null ? target : throw new ArgumentNullException(nameof(target));
            viewport = modelViewport ?? throw new ArgumentNullException(nameof(modelViewport));
            personEyesBounds = eyesBounds;
            presentationAllowed = allowed;
            fallbackCenterY = noEyesCenterY;
            clock = animationClock ?? (() => Time.realtimeSinceStartupAsDouble);
            handshakeRequest=currentHandshake;skinshipRequest=currentSkinship;
            animationStartedAt = clock();
            image = CreateImage("Original handshake");
            foodImage = CreateImage("Feeding touch hint");
        }

        private Image CreateImage(string name)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(Image));
            child.transform.SetParent(transform, false);
            var result=child.GetComponent<Image>();
            result.raycastTarget=false;result.preserveAspect=true;result.enabled=false;
            return result;
        }

        public void SetVisible(bool visible)
        {
            handshakeRequested=visible;
            RefreshPresentation();
        }

        public void SetSkinshipVisible(bool visible)
        {
            skinshipRequested=visible;
            RefreshPresentation();
        }

        public void Present(bool handshake,bool skinship)
        {
            handshakeRequested=handshake;skinshipRequested=skinship;
            RefreshPresentation();
        }

        private void LateUpdate()
        {
            RefreshPresentation();
        }

        public void RefreshPresentation()
        {
            if (image==null || foodImage==null || canvas==null || !isActiveAndEnabled) return;
            if(handshakeRequest!=null) handshakeRequested=handshakeRequest();
            if(skinshipRequest!=null) skinshipRequested=skinshipRequest();
            var allowed=presentationAllowed?.Invoke()!=false;
            image.enabled=allowed && handshakeRequested;
            foodImage.enabled=allowed && skinshipRequested;
            if (!image.enabled && !foodImage.enabled) return;
            if (transform.GetSiblingIndex() + 1 != transform.parent.childCount)
                transform.SetAsLastSibling();
            if (image.enabled && image.sprite==null)
            {
                image.sprite = LovePlusStoryFooterArt.LoadSprite("main_left_icon_handshake");
                if (image.sprite == null) image.enabled = false;
            }
            if (foodImage.enabled && foodImage.sprite==null)
            {
                foodImage.sprite = LovePlusStoryFooterArt.LoadSprite("main_left_icon_skinship_00");
                if (foodImage.sprite == null) foodImage.enabled = false;
            }
            if (!image.enabled && !foodImage.enabled) return;
            // Native33609c starts act00 when EventScreenInfo is initialized,
            // independently of visibility. Hiding/reopening never restarts it.
            foodImage.color=new Color(1,1,1,EvaluateSkinshipAlpha(
                (float)((clock()-animationStartedAt)*60.0)));
            var bounds = viewport();
            var scale=bounds.width/240f;
            var eyes=personEyesBounds?.Invoke();
            var x=eyes.HasValue?eyes.Value.xMax+6f*scale:bounds.xMin+6f*scale;
            var y=eyes.HasValue?eyes.Value.center.y:fallbackCenterY?.Invoke() ??
                bounds.y+ bounds.height*(296f/320f);
            if (image.enabled) Position(image,ref x,y,new Vector2(28,26)*IconSizeScale,scale);
            if (foodImage.enabled) Position(foodImage,ref x,y,new Vector2(28,32)*IconSizeScale,scale);
        }

        private void Position(Image target,ref float left,float centerY,Vector2 size,float scale)
        {
            var pixel = new Vector2(left+size.x*scale*.5f,centerY);
            var uiCamera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, pixel,
                uiCamera, out var position);
            var rect = (RectTransform)target.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size*(scale/canvas.scaleFactor);
            left+=(size.x+4f)*scale;
        }

        private void OnDisable()
        {
            if (image!=null) image.enabled=false;
            if (foodImage!=null) foodImage.enabled=false;
        }
    }
}
