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
        private static bool photographyMaskedProof;
        private static int photographyMaskedItem;
        private static LovePlusLoverSharedStock photographyMaskedStock;
        public static void RunPhotographyMaskedFromCommandLine()
        {
            photographyMaskedProof = true;
            Run(false, photography: true);
        }
        private static bool TickPhotographyMasked(LovePlusPersistentSession persistent)
        {
            if (stage < 121) return false;
            var panel = Get<GameObject>("loverPhotographyRoot");
            bool Click(string name)
            {
                Require(panel != null && panel.activeInHierarchy, "Masked photography panel is unavailable.");
                return TryClick(panel.GetComponentsInChildren<Button>().Single(button => button.name == name));
            }
            if (stage == 121)
            {
                if (!photographyOwner.IsReady || panel == null || !panel.activeInHierarchy) return true;
                if (!Click("Photography Finish")) return true;
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,
                    persistent.ScenarioState, persistent.Revision, storyMode: persistent.StoryMode));
                photographyState = restored.ScenarioState;
                photographyMaskedStock = new LovePlusLoverSharedStock(photographyState, restored.Progression.LoverMode.Inventory);
                foreach (var item in new[] { 2, 3, 4, 5 })
                    photographyMaskedStock.Acquire(0, item, new DateTime(2012, 7, 15));
                if (Environment.GetEnvironmentVariable("LOVEPLUS_PHOTO_MASK_ROOM") == "1")
                {
                    var background = Get<LovePlusBackgroundPresentationController>("backgroundPresentation");
                    background.BindPhotographyScriptClock(() => new DateTime(2012, 7, 15, 12, 0, 0));
                    background.ConfigureStateBytes(0, 0, 0); background.ConfigureNativeLightingEnvironment(0);
                    background.SetBackground(483, 0);
                }
                photographyMaskedItem = 2;
                BeginMaskedPhotography();
                return true;
            }
            if (stage == 150)
            {
                Require(photographyDriver.Runtime.Status != ScenarioRuntimeStatus.Faulted,
                    "Masked camera VM faulted: " + photographyDriver.Runtime.Error);
                if (!photographyOwner.IsReady || panel == null || !panel.activeInHierarchy) return true;
                Require(photographyOwner.RequiresSceneMask && photographyOwner.CaptureFilterItem == photographyMaskedItem,
                    "Original equipped filter did not select the real scene9 path.");
                if (!Click("Photography Shutter")) return true;
                Require(Get<Text>("loverPhotographyStatus").text == "照片已保存。",
                    "Actual masked photograph failed: " + Get<Text>("loverPhotographyStatus").text);
                var entries = new LovePlusPhotoAlbum(Path.Combine(photographyRoot, "photographs")).Read();
                Require(entries.Count == photographyMaskedItem - 1, "Masked shutter duplicated or lost an image.");
                var entry = entries.Single(value => value.Record.camera_filter_item == photographyMaskedItem);
                Require(entry.IsAvailable && photographyOwner.CompletedPhotographs == 1,
                    "Original masked effect did not commit an actual photograph.");
                var image = new Texture2D(2, 2);
                try
                {
                    Require(image.LoadImage(File.ReadAllBytes(entry.ImagePath)), "Masked PNG failed to decode.");
                    Require(image.GetPixels32().All(pixel => pixel.a == 255), "Filtered photo must be opaque.");
                    Require(image.width >= 16 && image.height >= 16 && image.width % 4 == 0 && image.height % 4 == 0,
                        "Native camera kernel received incomplete pixel blocks.");
                    Require(image.GetPixels32().Select(pixel => ((uint)pixel.r << 16) | ((uint)pixel.g << 8) | pixel.b)
                        .Distinct().Take(64).Count() == 64, "Actual masked scene is blank.");
                }
                finally { UnityEngine.Object.DestroyImmediate(image); }
                File.Copy(entry.ImagePath, Path.Combine(output, "photograph-filter-" + photographyMaskedItem + ".png"), true);
                Capture("photography-filter-" + photographyMaskedItem);
                stage = 151; return true;
            }
            if (stage == 151)
            {
                if (!Click("Photography Finish")) return true;
                Require(photographyDriver.Runtime.Status == ScenarioRuntimeStatus.Completed,
                    "Masked photography did not finish its original VM.");
                if (++photographyMaskedItem <= 5) { BeginMaskedPhotography(); return true; }
                var restored = LovePlusSaveCodec.Restore(LovePlusSaveCodec.Capture(persistent.Progression,
                    photographyState, persistent.Revision, storyMode: persistent.StoryMode));
                Require(new LovePlusCameraWork(restored.ScenarioState).ReadOriginalField(0x34) == 4,
                    "Four actual filtered photographs did not survive save restoration.");
                File.WriteAllText(Path.Combine(output, "photography-masked-proof.json"),
                    "{\"passed\":true,\"filters\":[2,3,4,5],\"photographs\":4,\"source\":\"actual sorted scene9 color/depth/stencil and original CPU filters\"}");
                Call("ShowLoverPhotoAlbum"); Capture("photography-masked-album"); Finish(); return true;
            }
            return true;
        }
        private static void BeginMaskedPhotography()
        {
            new LovePlusCameraWork(photographyState).ApplyOriginalSelection(2, photographyMaskedItem);
            photographyOwner = new LovePlusPhotographySession(photographyState, photographyMaskedStock);
            StartPhotographyVm(60); stage = 150;
        }
    }
}
