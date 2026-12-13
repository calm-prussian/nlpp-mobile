using System;
using LovePlus.Scenario;
using UnityEngine;
namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private LovePlusPhotographyZoom photographyZoom;
        private float photographyZoomAxis;
        public float PhotographyZoomScale=>photographyZoom?.Scale??1;
        public float PhotographyMagnification=>photographyZoom?.Magnification??1;
        public bool PhotographyZoomChanged=>photographyZoom?.Changed??false;
        public int PhotographyNoticeLevel=>photographyZoom?.DetectionLevel??0;
        public bool HasPhotographyZoomLens => photographyZoom?.Minimum < 1f;
        public float StoryPhotographyRailPosition => HasPhotographyZoomLens
            ? (1f - photographyZoom.Scale) / (1f - photographyZoom.Minimum)
            : photographyDistance == null ? 0f : (photographyDistance.Maximum - photographyDistance.Value) /
                (photographyDistance.Maximum - photographyDistance.Minimum);
        public uint PhotographyZoomFrame { get; private set; }
        public uint PhotographyZoomNoticeSequence { get; private set; }
        public void BeginPhotographyZoom(byte[] originalSettings)
        {
            if(originalSettings?.Length!=11)throw new ArgumentException("Original capture settings required.");
            photographyZoom=new LovePlusPhotographyZoom(originalSettings[4],originalSettings[8]);
            photographyZoomAxis=0;PhotographyZoomNoticeSequence=0;
        }
        public void PulsePhotographyZoom(float axis)
        {
            if(photographyZoom==null)throw new InvalidOperationException("Photography zoom is not active.");
            photographyZoomAxis+=axis;
        }
        public void DragStoryPhotographyRail(float travel)
        {
            if (HasPhotographyZoomLens) PulsePhotographyZoom(-travel * (1f - photographyZoom.Minimum) / .01f);
            else if (photographyDistance != null) PulsePhotographyDistance(-travel *
                (photographyDistance.Maximum - photographyDistance.Minimum) / photographyDistance.Step);
        }
        private void AdvancePhotographyZoom()
        {
            if(photographyZoom==null)return;
            photographyZoom.Advance(photographyZoomAxis,0,Time.unscaledDeltaTime);
            photographyZoomAxis=0;PhotographyZoomFrame=unchecked(PhotographyZoomFrame+1);
            if(photographyZoom.NoticeTransition==1)PhotographyZoomNoticeSequence=unchecked(PhotographyZoomNoticeSequence+1);
            if (photographyZoom.Changed && worldCamera != null && hasCurrentPose) RenderPose(currentPose);
        }
        public void EndPhotographyZoom()
        {
            photographyZoom=null;photographyZoomAxis=0;
            if(worldCamera!=null&&hasCurrentPose)RenderPose(currentPose);
        }
    }
}
