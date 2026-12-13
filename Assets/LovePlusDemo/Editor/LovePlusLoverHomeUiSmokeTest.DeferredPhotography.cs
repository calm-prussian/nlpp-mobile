using System;
using System.IO;
using System.Linq;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static partial class LovePlusLoverHomeUiSmokeTest
    {
        private static bool deferredPhotographyRequired;
        private static int deferredPhotographs;
        private static string deferredPhotograph;
        private static object DeferredPhotographyReport => new { required = deferredPhotographyRequired, deferredPhotographs, deferredPhotograph };

        private static bool DriveDeferredPhotography(ScenarioRuntime runtime)
        {
            var root = Get<GameObject>("loverPhotographyRoot");
            if (root?.activeInHierarchy != true) return false;
            var activity = Get<LovePlusLoverDeferredEventSession>("loverDeferred");
            var scene = Get<LovePlusLoverScheduledSkinshipSession>("scheduledInteraction");
            var photography = Get<LovePlusPhotographySession>("loverPhotography");
            Require(activity != null && photography != null && ReferenceEquals(photography, scene.Photography) &&
                runtime?.PendingTicket?.Payload == 950 && photography.IsReady, "Deferred camera lost its scene/task owner.");
            if (deferredPhotographs == 0)
            {
                var count = new LovePlusCameraWork(activity.State).ReadOriginalField(0x34);
                var album = new LovePlusPhotoAlbum(Path.Combine(Get<string>("gallerySaveRoot"), "photographs"));
                var before = album.Read().Select(p => p.Record.id).ToArray();
                Capture("deferred-photography-ready");
                if (!TryClick(root.GetComponentsInChildren<Button>().Single(b => b.name == "Photography Shutter"))) return true;
                var entry = album.Read().Single(p => !before.Contains(p.Record.id));
                Require(entry.IsAvailable && File.Exists(entry.ImagePath) && photography.CompletedPhotographs == 1 &&
                    new LovePlusCameraWork(activity.State).ReadOriginalField(0x34) == count + 1 &&
                    entry.Record.girl == deferredGirl && DateTime.Parse(entry.Record.taken_at) == deferredClock,
                    "Deferred shutter did not publish its actual frame/private camera result.");
                deferredPhotograph = entry.ImagePath; deferredPhotographs++;
            }
            if (TryClick(root.GetComponentsInChildren<Button>().Single(b => b.name == "Photography Finish")))
                deferredReady = EditorApplication.timeSinceStartup + .25;
            return true;
        }

        private static void VerifyDeferredPhotography(LovePlusPersistentSession live, LovePlusLoadedSave source)
        {
            if (!deferredPhotographyRequired) return;
            Require(deferredPhotographs == 1 && File.Exists(deferredPhotograph) &&
                new LovePlusCameraWork(live.ScenarioState).ReadOriginalField(0x34) ==
                new LovePlusCameraWork(source.ScenarioState).ReadOriginalField(0x34) + 1,
                "Deferred camera result was lost or duplicated by storage retry.");
        }
    }
}
