using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using LovePlus.Content;
using LovePlus.Scenario;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    /// <summary>Actual external food assets, isolated state, rendered output and close-during-load.</summary>
    public static class LovePlusInventoryFoodPreviewSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static bool previousOptionsEnabled;
        private static EnterPlayModeOptions previousOptions;
        public static void RunFromCommandLine()
        {
            previousOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            previousOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            EditorApplication.playModeStateChanged += Entered;
            EditorApplication.isPlaying = true;
        }
        private static void Entered(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= Entered;
            Run();
        }
        private static async void Run()
        {
            var root = new GameObject("Inventory preview test", typeof(RectTransform), typeof(Canvas));
            var cameraRoot = new GameObject("Inventory preview UI camera", typeof(Camera));
            RenderTexture target = null;
            var exit = 1;
            try
            {
                var scan = await Task.Run(() => LovePlusExternalContentScanner.ScanFast(LovePlusExternalContentRoot.DefaultPath));
                var inventory = LovePlusLoverItemInventory.CreateNew();
                var before = Newtonsoft.Json.JsonConvert.SerializeObject(inventory);
                var rect = (RectTransform)root.transform; rect.sizeDelta = new Vector2(240, 426);
                var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.WorldSpace;
                var camera = cameraRoot.GetComponent<Camera>(); camera.orthographic = true; camera.orthographicSize = 213;
                camera.transform.position = new Vector3(0, 0, -10); camera.cullingMask = 1 << 30;
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.6f, .7f, .75f);
                target = new RenderTexture(720, 1278, 24); camera.targetTexture = target; canvas.worldCamera = camera;
                var font = LovePlusResources.Load<Font>("LovePlusDemo/Fonts/LovePlusMailSC-Regular");
                var panel = root.AddComponent<LovePlusInventoryPanelUi>();
                var output = Path.GetFullPath("Builds/Validation/inventory-food"); Directory.CreateDirectory(output);
                foreach (var food in new uint[] { 239, 236, 1 })
                {
                    var girl = food == 239 ? 0u : food == 236 ? 1u : 2u;
                    var catalog = LovePlusFriendMailTextCatalog.LoadFromResources();
                    panel.ShowDetail(font, catalog.Resolve(0x6300, (int)food), catalog.Resolve(0x6301, (int)food), "", null, null, true);
                    panel.ShowFoodPreview(inventory, girl, food, scan, new GLTFast.UninterruptedDeferAgent());
                    var preview = root.GetComponentInChildren<LovePlusInventoryFoodPreview>();
                    var deadline = DateTime.UtcNow.AddSeconds(90);
                    while (!(bool)typeof(LovePlusInventoryFoodPreview).GetField("ready", Private).GetValue(preview))
                    {
                        var status = preview.GetComponentInChildren<Text>();
                        Need(status == null || status.text != "料理图片暂不可用", "Food failed: " + food);
                        Need(DateTime.UtcNow < deadline, "Food timed out: " + food);
                        await Task.Delay(16);
                    }
                    var image = preview.GetComponent<RawImage>();
                    var render = (RenderTexture)image.texture;
                    var pixels = Read(render);
                    try
                    {
                        var visible = pixels.GetPixels32().Count(p => p.a > 20);
                        Need(visible > render.width * render.height / 100, "Food model rendered no usable picture: " + food);
                        File.WriteAllBytes(Path.Combine(output, "food-" + food + ".png"), pixels.EncodeToPNG());
                    }
                    finally { UnityEngine.Object.Destroy(pixels); }
                    Need(!root.GetComponentsInChildren<Text>(true).Single(t => t.name == "Detail").gameObject.activeSelf, "Food footer must be hidden.");
                    foreach (var child in root.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
                    Canvas.ForceUpdateCanvases(); camera.Render();
                    pixels = Read(target);
                    try { File.WriteAllBytes(Path.Combine(output, "detail-" + food + ".png"), pixels.EncodeToPNG()); }
                    finally { UnityEngine.Object.Destroy(pixels); }
                    panel.CloseDetail(); await Task.Yield();
                    Need(GameObject.Find("ItemHome food preview stage") == null, "Closing detail leaked the food stage.");
                }
                // Cancel while external data/model loading is still in flight; late results cannot recreate it.
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    panel.ShowDetail(font, "cancel", "", "", null, null, true);
                    panel.ShowFoodPreview(inventory, 0, 239, scan, new GLTFast.UninterruptedDeferAgent());
                    panel.CloseDetail();
                }
                await Task.Delay(500);
                Need(GameObject.Find("ItemHome food preview stage") == null, "Cancelled load republished the stage.");
                Need(before == Newtonsoft.Json.JsonConvert.SerializeObject(inventory), "Preview mutated inventory.");
                Debug.Log("LOVEPLUS_INVENTORY_FOOD_PREVIEW_OK: 3 original foodsets/3 girls, nonempty rendered textures, hidden footer, close/cancel cleanup and unchanged inventory. output=" + output);
                exit = 0;
            }
            catch (Exception error) { Debug.LogException(error); }
            finally
            {
                UnityEngine.Object.Destroy(root); UnityEngine.Object.Destroy(cameraRoot);
                if (target != null) { target.Release(); UnityEngine.Object.Destroy(target); }
                EditorSettings.enterPlayModeOptionsEnabled = previousOptionsEnabled;
                EditorSettings.enterPlayModeOptions = previousOptions;
                EditorApplication.Exit(exit);
            }
        }
        private static Texture2D Read(RenderTexture target)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = target;
                var pixels = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
                pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); pixels.Apply(); return pixels;
            }
            finally { RenderTexture.active = previous; }
        }
        private static void Need(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    }
}
