using System;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSpecialGalleryObservationSmokeTest
    {
        [MenuItem("LovePlus/Verify Special Gallery CG Observation")]
        public static void RunFromCommandLine()
        {
            var catalog = LovePlusSpecialGalleryCatalog.LoadResource();
            var progress = new LovePlusSpecialGalleryProgress(catalog);
            var root = new GameObject("Special Gallery Observation Smoke", typeof(RectTransform));
            try
            {
                var presentation = root.AddComponent<LovePlusEventSpritePresentationController>();
                presentation.Initialize((RectTransform)root.transform, new LovePlusEventSpriteDocument());
                presentation.ConfigureLookup(2, -1);
                var observed = 0;
                presentation.EventSpriteRequested += (selector, girl, season, personality) =>
                {
                    if (selector != 0 || girl != 0 || season != 2 || personality != -1)
                        throw new InvalidOperationException("CG observation dropped native lookup context.");
                    observed++;
                    progress.ObserveCg(selector, season, girl, personality);
                };
                // Native progress follows the CG command even when presentation is
                // disabled or an extracted image cannot be loaded on this machine.
                presentation.StartEventSprite(0, 0, false);
                var first = catalog.RequireEntry("special:0:0");
                if (observed != 1 || !progress.IsUnlocked(first) || !progress.IsNew(first))
                    throw new InvalidOperationException("CG presentation request did not grant its native gallery row.");
                progress.MarkRead(first);
                presentation.StartEventSprite(0, 0, true);
                if (observed != 2 || progress.IsNew(first))
                    throw new InvalidOperationException("Repeated CG observation restored NEW.");
                presentation.EndEventSprite();
                if (observed != 2)
                    throw new InvalidOperationException("Clearing the CG incorrectly observed another unlock.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("LOVEPLUS_SPECIAL_GALLERY_OBSERVATION_OK");
        }
    }
}
