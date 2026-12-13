using System;
using System.IO;
using UnityEngine;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private void OnSpecialGalleryCgRequested(uint selector, uint girl, uint season, int personality)
        {
            // Scene/debug/gallery replay use isolated story context. Displaying their
            // images must not grant normal gameplay CG unlocks.
            if (profilePreviewOnly || eventGalleryReplay || IsTravelGalleryPlaying || IsDreamGalleryPlaying ||
                loverTravelSession?.IsReplay == true || capsulePlayback != null || persistentSession == null ||
                activePlayMode is DemoPlayMode.SceneReplay or DemoPlayMode.ScriptBankReplay or DemoPlayMode.LoverArchiveReplay)
                return;
            try
            {
                EnsureEventGalleryProgress();
                if (specialGalleryProgress.ObserveCg(selector, season, girl, personality))
                    specialGalleryProgress.Save();
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException ||
                exception is FormatException || exception is InvalidOperationException)
            {
                Debug.LogWarning("LOVEPLUS_SPECIAL_GALLERY_SAVE_FAILED: " + exception.Message);
            }
        }
    }
}
