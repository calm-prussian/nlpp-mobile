using System;
using System.IO;
using System.Reflection;
using LovePlus.Content;
using LovePlus.Scenario;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusSaveSelectPortraitSmokeTest
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        public static void RunFromCommandLine()
        {
            GameObject host = null;
            GameObject surface = null;
            var temporary = Path.Combine(Path.GetTempPath(), "loveplus-file-select-" + Guid.NewGuid().ToString("N"));
            try
            {
                typeof(LovePlusDemoBuilder).GetMethod("EnsureFileSelectAssets", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { Directory.GetCurrentDirectory() });
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                host = new GameObject("File Select Smoke Host");
                host.SetActive(false);
                var bootstrap = host.AddComponent<LovePlusDemoBootstrap>();
                surface = new GameObject("File Select Smoke Canvas", typeof(RectTransform), typeof(Canvas));
                var canvas = surface.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                surface.GetComponent<RectTransform>().sizeDelta = new Vector2(240, 530);
                Set(bootstrap, "canvas", canvas);
                Set(bootstrap, "safeAreaRoot", surface.GetComponent<RectTransform>());
                Set(bootstrap, "uiFont", LovePlusResources.Load<Font>("LovePlusDemo/Fonts/NotoSansCJKjp-Regular"));
                Set(bootstrap, "titlePresentationPack", JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(
                    LovePlusResources.Load<TextAsset>("LovePlusDemo/Runtime/title_presentation_pack_v1").text));
                Call(bootstrap, "CreateSaveSelectScreen");
                var cards = Get<RectTransform[]>(bootstrap, "saveSlotCards");
                var docs = Get<LovePlusSaveDocument[]>(bootstrap, "saveSlotDocuments");
                var now = new DateTime(2026, 10, 26, 10, 0, 0);
                for (var girl = 0; girl < 3; girl++)
                {
                    var session = new LovePlusPersistentSession(new LovePlusJsonSaveStore(temporary), "girl" + girl, () => now);
                    session.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 1, 1), now);
                    session.Progression.FriendMode.Complete(girl);
                    session.Progression.LoverMode.CompleteConfession(girl, session.Progression.Relationship((uint)girl), session.Progression.Calendar.OriginalDate);
                    docs[girl] = LovePlusSaveCodec.Capture(session.Progression, session.ScenarioState, 1, now, session.StoryMode);
                }
                Call(bootstrap, "RefreshSaveSelect");
                for (var girl = 0; girl < 3; girl++)
                {
                    Require(Image(cards[girl], "Lover Portrait").gameObject.activeSelf, "Lover portrait hidden");
                    Sprite(cards[girl], "Lover Portrait", $"D_Select_Chr{girl * 2:00}");
                    Sprite(cards[girl], "Original Card", "D_Select_face_plate00");
                    Sprite(cards[girl], "Rotating DATA Orbit/Original DATA Label", $"D_Select_face_name{girl:00}");
                    Sprite(cards[girl], "Rotating DATA Orbit/Original Mode Label", "D_Select_face_txt00");
                }
                Capture(bootstrap, canvas);
                // Slot six is a real card and retains its distinct save identity during wraparound.
                docs[5] = docs[2];
                Call(bootstrap, "RefreshSaveSelect");
                Set(bootstrap, "saveSlotTransition", 1f);
                Call(bootstrap, "ChangeSaveSlot", -1);
                Require(cards[5].GetComponent<CanvasGroup>().alpha == 1, "Slot six did not enter on wraparound");
                Sprite(cards[5], "Lover Portrait", "D_Select_Chr04");
                // Refresh after replacing a lover slot with Friend data or deleting it.
                var friend = new LovePlusPersistentSession(new LovePlusJsonSaveStore(temporary), "friend", () => now);
                friend.StartNewGame(new LovePlusPlayerProfile("相川", "太郎", "あいかわ", "たろう", 1, 1), now);
                docs[0] = LovePlusSaveCodec.Capture(friend.Progression, friend.ScenarioState, 1, now, friend.StoryMode);
                docs[1] = null;
                Set(bootstrap, "selectedSaveSlot", 1);
                Set(bootstrap, "previousSaveSlot", 1);
                Set(bootstrap, "saveSlotTransition", 1f);
                Call(bootstrap, "RefreshSaveSelect");
                for (var slot = 0; slot < 2; slot++)
                {
                    Require(!Image(cards[slot], "Lover Portrait").gameObject.activeSelf, "Stale lover portrait");
                    Require(!Image(cards[slot], "Rotating DATA Orbit/Original Mode Label").gameObject.activeSelf, "Stale mode label");
                    Sprite(cards[slot], "Original Card", $"D_Select_big_data0{slot + 1}");
                }
                Require(Get<Text>(bootstrap, "saveSlotInformationText").text == "NO DATA", "Deleted slot retained profile");
                Debug.Log("LOVEPLUS_SAVE_SELECT_PORTRAITS_PASS: three girls, wraparound, friend, empty, external sprite imports");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
                return;
            }
            finally
            {
                if (host != null) UnityEngine.Object.DestroyImmediate(host);
                if (surface != null) UnityEngine.Object.DestroyImmediate(surface);
                if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            }
            EditorApplication.Exit(0);
        }

        private static void Capture(LovePlusDemoBootstrap bootstrap, Canvas canvas)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var target = new RenderTexture(720, 1590, 24);
            var pixels = new Texture2D(720, 1590, TextureFormat.RGBA32, false);
            var root = new GameObject("File Select Capture", typeof(Camera));
            var camera = root.GetComponent<Camera>();
            var old = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.targetTexture = target;
                camera.transform.position = new Vector3(0, 0, -10);
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                var scaler = canvas.gameObject.AddComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(240, 530);
                typeof(CanvasScaler).GetMethod("Handle", Private).Invoke(scaler, null);
                Get<GameObject>(bootstrap, "saveSelectRoot").SetActive(true);
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 720, 1590), 0, 0);
                pixels.Apply();
                Directory.CreateDirectory("build/save-select-portraits");
                File.WriteAllBytes("build/save-select-portraits/three-girls.png", pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = old;
                camera.targetTexture = null;
                canvas.worldCamera = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static Image Image(Transform card, string path) => card.Find(path).GetComponent<Image>();
        private static void Sprite(Transform card, string path, string name) =>
            Require(Image(card, path).sprite != null && Image(card, path).sprite.name == name, "Wrong/missing sprite: " + path + " / " + name);
        private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        private static void Set(object owner, string name, object value) => owner.GetType().GetField(name, Private).SetValue(owner, value);
        private static T Get<T>(object owner, string name) => (T)owner.GetType().GetField(name, Private).GetValue(owner);
        private static void Call(object owner, string name, params object[] args) => owner.GetType().GetMethod(name, Private).Invoke(owner, args);
    }
}
