using System;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusCameraPresentationController
    {
        private int nativeManagerGeneration;
        private Camera nativeManagerCamera;
        private Transform nativeManagerRoot;
        private LovePlusCharacterClipContext nativeClipContext;
        public bool NativeTableClipHorizontal => nativeClipContext != null && nativeClipContext.UseHorizontalReference;

        private void InitializeNativeManagerClipState(LovePlusCharacterClipContext context)
        {
            if (!ReferenceEquals(nativeManagerCamera, worldCamera) || !ReferenceEquals(nativeManagerRoot, originalCharacterRoot) ||
                !ReferenceEquals(nativeClipContext, context))
            {
                nativeManagerGeneration++;
                if (nativeClipContext != null)
                {
                    nativeClipContext.SetNativeHorizontalReference(false);
                    nativeClipContext.SetSpecialPhotographyProjection(false);
                }
                nativeManagerCamera = worldCamera; nativeManagerRoot = originalCharacterRoot; nativeClipContext = context;
                NativeDirectPadEnabled = true; //Fresh actual22ea60 owner, not each scene/script admission.
                context.SetNativeHorizontalReference(false);
                context.SetSpecialPhotographyProjection(false);
            }
        }

        //22dfc0 writes only already-existing CameraManager slots0/1. This
        //portrait renderer represents their actual ordinary scene camera;
        //neither the absent manager nor unrelated photography cameras are created.
        public Action<bool> CaptureNativeTableClipGate()
        {
            var context = nativeClipContext; var generation = nativeManagerGeneration;
            var camera = nativeManagerCamera; var root = nativeManagerRoot;
            return enabled =>
            {
                if (this == null || context == null || camera == null || root == null || generation != nativeManagerGeneration ||
                    !ReferenceEquals(context, nativeClipContext) || !ReferenceEquals(camera, nativeManagerCamera) ||
                    !ReferenceEquals(root, nativeManagerRoot)) return;
                context.SetNativeHorizontalReference(enabled);
            };
        }

        private void OnDestroy()
        {
            nativeManagerGeneration++;
            if (nativeClipContext != null)
            {
                nativeClipContext.SetNativeHorizontalReference(false);
                nativeClipContext.SetSpecialPhotographyProjection(false);
            }
            nativeClipContext = null; nativeManagerCamera = null; nativeManagerRoot = null;
        }
    }
}
