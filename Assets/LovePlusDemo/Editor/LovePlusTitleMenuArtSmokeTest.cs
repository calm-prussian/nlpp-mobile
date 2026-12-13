using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using LovePlus.Content;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo.Editor
{
    public sealed class LovePlusTitleMenuArtSmokeTest /* decoupled: external ROM/extra/other assets mount at runtime */
    {
        public int callbackOrder => 15;
        public void OnPreprocessBuild(BuildReport report) => Validate();

        public static void RunFromCommandLine()
        {
            try
            {
                Validate();
                ValidateMenuBindings();
                LovePlusTitleNativeUiSmokeTest.Run();
                LovePlusTitleVisibleFashionSmokeTest.RunFromCommandLine();
                Debug.Log("LOVEPLUS_TITLE_MENU_ART_OK: 17 approved layers, 6 Romantic Round labels, all original menu acts and TitleGirl visible owner");
                EditorApplication.Exit(0);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                EditorApplication.Exit(1);
            }
        }

        public static void Validate()
        {
            const string root = "unity-assets/bootstrap/LovePlusDemo/UI/TitleMenuRedraw/";
            var catalog = JObject.Parse(File.ReadAllText(root + "catalog.json"));
            if ((string)catalog["schema"] != "loveplus-title-menu-redraw-v1" || (int)catalog["scale"] != 8 ||
                ((JArray)catalog["sources"]).Count != 17 || (float)catalog["font"]["size"] != 13.5f ||
                (string)catalog["font"]["sha256"] != "948a0b04dc9c965ff6d54aac2616ca9621bffc5af5693e8caeb47b57a2e14974" ||
                (float)catalog["textPosition"][0] != LovePlusTitleMenuArt.TextPosition.x ||
                (float)catalog["textPosition"][1] != LovePlusTitleMenuArt.TextPosition.y)
                throw new BuildFailedException("Restore the approved Romantic Round 13.5 Title menu with tools.LovePlusTitleMenuArtBuild.");
            using var hash = SHA256.Create();
            string Digest(string file) => BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
            var previous = LovePlusHighDefinitionUi.Enabled;
            try
            {
                foreach (var item in catalog["sources"])
                {
                    var logical = (string)item["resource"];
                    var file = (string)item["drawing"] + ".png";
                    var texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/LovePlusDemo/UI/TitleMenuRedraw/" + file);
                    var sourcePath = LovePlusBuildPreflightAudit.ResolveUnityAssetPath((string)item["source"]);
                    if (Digest(root+file) != (string)item["sha256"] || Digest(sourcePath) != (string)item["sourceSha256"] ||
                        texture == null || !LovePlusBuildPreflightAudit.MatchesApprovedDimensions(texture, (int)item["width"]*8, (int)item["height"]*8, 1024) ||
                        !LovePlusBuildPreflightAudit.IsApprovedUiTextureFormat(texture.format) || texture.filterMode != FilterMode.Bilinear || texture.wrapMode != TextureWrapMode.Clamp)
                        throw new BuildFailedException("Title menu approved pixels/import changed: " + logical);
                    var sprite = LovePlusResources.Load<Sprite>(logical);
                    LovePlusTitleMenuArt.Register(sprite, logical);
                    LovePlusHighDefinitionUi.SetEnabled(true);
                    var replacement = LovePlusHighDefinitionUi.Resolve(sprite?.texture);
                    if (sprite == null || replacement?.Texture != texture || sprite.rect.width != (int)item["width"] ||
                        sprite.rect.height != (int)item["height"] || LovePlusHighDefinitionUi.MapUv(Vector2.zero,replacement) != Vector2.zero ||
                        LovePlusHighDefinitionUi.MapUv(Vector2.one,replacement) != Vector2.one)
                        throw new BuildFailedException("Title menu uses old art or changed original sprite geometry: " + logical);
                    LovePlusHighDefinitionUi.SetEnabled(false);
                    if (LovePlusHighDefinitionUi.Resolve(sprite.texture) != null)
                        throw new BuildFailedException("Title menu native-art fallback changed: " + logical);
                }
            }
            finally { LovePlusHighDefinitionUi.SetEnabled(previous); }
        }

        private static void ValidateMenuBindings()
        {
            var pack = JsonConvert.DeserializeObject<LovePlusTitlePresentationPack>(File.ReadAllText(
                "unity-assets/content/LovePlusDemo/Runtime/title_presentation_pack_v1.json"));
            var holder = new GameObject("Approved Title menu integration fixture", typeof(RectTransform));
            holder.SetActive(false);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            try
            {
                var host = holder.AddComponent<LovePlusDemoBootstrap>();
                typeof(LovePlusDemoBootstrap).GetField("titlePresentationPack",flags).SetValue(host,pack);
                var create = typeof(LovePlusDemoBootstrap).GetMethod("CreateTitleAnimatedMenuButton",flags);
                var players = (LovePlusBclanPanePlayer[])typeof(LovePlusDemoBootstrap).GetField("titleMenuAnimationPlayers",flags).GetValue(host);
                for (var index=0; index<6; index++)
                {
                    var rect = (RectTransform)create.Invoke(host,new object[] {holder.transform,index,Vector2.zero,(Action)(()=>{}),null});
                    var text = rect.GetComponentsInChildren<Image>(true).Single(image=>image.name=="Pic_btn_text");
                    var icon = rect.GetComponentsInChildren<Image>(true).Single(image=>image.name=="Pic_btn_icon");
                    var binding = pack.menu.buttons[index];
                    var expectedText = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/TitleMenuRedraw/"+Path.GetFileNameWithoutExtension(binding.text));
                    var expectedIcon = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/TitleMenuRedraw/"+Path.GetFileNameWithoutExtension(binding.icon));
                    foreach (var act in pack.menu.button.acts.Values)
                    {
                        players[index].Play(act,true);
                        for (var tick=0; tick<22; tick++)
                        {
                            players[index].Advance(1f/60f);
                            if (text.rectTransform.anchoredPosition != LovePlusTitleMenuArt.TextPosition ||
                                text.rectTransform.sizeDelta != new Vector2(100,20) ||
                                LovePlusHighDefinitionUi.Resolve(text.sprite.texture)?.Texture != expectedText ||
                                LovePlusHighDefinitionUi.Resolve(icon.sprite.texture)?.Texture != expectedIcon)
                                throw new UnityException("An original menu act replaced approved labels/icons or moved their centre.");
                        }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(holder); }
        }
    }
}
