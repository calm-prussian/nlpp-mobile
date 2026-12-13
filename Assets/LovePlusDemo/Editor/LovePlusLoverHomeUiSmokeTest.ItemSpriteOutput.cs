using System.Collections.Generic;
using LovePlus.Scenario;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static readonly HashSet<string> itemSpriteOutputSeen = new HashSet<string>();
        private static readonly List<object> itemSpriteOutputSamples = new List<object>();
        private static object ItemSpriteOutputReport => new
        {
            visiblePresentations = itemSpriteOutputSamples.Count, samples = itemSpriteOutputSamples,
            scope = "Passive original ItemSprite view observations only. No artificial readiness/visibility, extra wait, request, gift or touch. A native349 before resource completion may legitimately yield zero visible samples. Existing full save/state checks own reward and replay isolation."
        };
        private static void ResetItemSpriteOutputChecks()
        { itemSpriteOutputSeen.Clear(); itemSpriteOutputSamples.Clear(); }
        private static void ObserveVisibleItemSpriteOutput(string source)
        {
            var view = Get<LovePlusItemSpritePresenter>("itemSpritePresenter");
            if (view == null || view.IsRetired || !view.HasVisibleArtwork || view.Process.Alpha <= .02f) return;
            var key = view.GetInstanceID() + ":" + view.Process.ResourceGeneration + ":" + view.PresentedItems;
            if (itemSpriteOutputSeen.Contains(key)) return;
            var observation = ItemSpriteOutputSmokeTest.InspectVisibleOutput(view);
            itemSpriteOutputSamples.Add(new { source, observation }); itemSpriteOutputSeen.Add(key);
            Capture(source + "-item-sprite-" + itemSpriteOutputSamples.Count);
        }
    }
}
