using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using LovePlus.Content;
using LovePlus.UiAnimation;
using UnityEngine;
using UnityEngine.UI;

namespace LovePlus.Demo
{
    public sealed partial class LovePlusDemoBootstrap
    {
        private static LovePlusBclanPanePlayer CreateTitleLayoutPanes(
            LovePlusUiLayoutDocument layout, RectTransform root, string resourcePrefix,
            params LovePlusBclanDocument[] acts)
        {
            var player = new LovePlusBclanPanePlayer
            {
                UseAuthoredPaneChannels = true,
                UseParentPaneAlpha = true
            };
            var transforms = new Dictionary<string, RectTransform>(StringComparer.Ordinal);
            foreach (var pane in layout.panes)
            {
                var owner = transforms.TryGetValue(pane.parent ?? string.Empty, out var found) ? found : root;
                var rect = (RectTransform)CreateRectObject(pane.name, owner).transform;
                SetRect(rect, new Vector2(pane.x, pane.y), new Vector2(pane.width, pane.height));
                if (resourcePrefix == "LovePlusDemo/UI/Title/" && pane.name == "Pic_btn_text")
                    rect.anchoredPosition = LovePlusTitleMenuArt.TextPosition;
                // A child's transform is relative to its parent's origin, while
                // its own base position locates its quad around that transform.
                rect.anchorMin = rect.anchorMax = owner.pivot;
                rect.pivot = new Vector2(TitleOriginX(pane.origin_x), TitleOriginY(pane.origin_y));
                rect.localEulerAngles = new Vector3(0, 0, pane.rotation_z);
                rect.localScale = new Vector3(pane.scale_x, pane.scale_y, 1);
                rect.gameObject.SetActive(pane.visible);
                transforms.Add(pane.name, rect);
                if (pane.type == "pic1")
                {
                    if (resourcePrefix == "LovePlusDemo/UI/Title/" && TryCreateTitleLiveText(pane.name, rect))
                    {
                        // Keep the original pane's transform, visibility and
                        // animated alpha for the live caption and its outline.
                        var parentAlpha = player.UseParentPaneAlpha;
                        player.UseParentPaneAlpha = true;
                        player.RegisterAuthoredPane(pane.name, rect, null, pane.alpha / 255f, Color.white);
                        player.UseParentPaneAlpha = parentAlpha;
                        continue;
                    }
                    var image = rect.gameObject.AddComponent<LovePlusVertexColorImage>();
                    image.raycastTarget = false;
                    image.preserveAspect = false;
                    if (!string.IsNullOrEmpty(pane.default_texture))
                    {
                        image.sprite = LoadTitleTextureSprite(resourcePrefix + Path.GetFileNameWithoutExtension(pane.default_texture));
                        if(resourcePrefix=="LovePlusDemo/UI/Title/" && Path.GetFileNameWithoutExtension(pane.default_texture)=="Com_btn_base")
                            AddTitleMenuBorder(image);
                    }
                    player.RegisterAuthoredVertexPane(pane.name, rect, image, pane.alpha / 255f,
                        new Color32((byte)pane.color_r, (byte)pane.color_g, (byte)pane.color_b, (byte)pane.color_a),
                        new Color32((byte)pane.color_tr_r, (byte)pane.color_tr_g, (byte)pane.color_tr_b, (byte)pane.color_tr_a),
                        new Color32((byte)pane.color_bl_r, (byte)pane.color_bl_g, (byte)pane.color_bl_b, (byte)pane.color_bl_a),
                        new Color32((byte)pane.color_br_r, (byte)pane.color_br_g, (byte)pane.color_br_b, (byte)pane.color_br_a));
                }
                else
                {
                    player.UseParentPaneAlpha = pane.inherit_alpha;
                    player.RegisterAuthoredPane(pane.name, rect, null, pane.alpha / 255f, Color.white);
                }
            }
            // Texture-pattern acts contain frames absent from the layout's
            // initial texture table (BG02's flower sequence, for example).
            foreach (var texture in layout.textures.Concat(acts.Where(act => act?.sections?.pai1 != null)
                         .SelectMany(act => act.sections.pai1.textures ?? Array.Empty<string>())).Distinct(StringComparer.Ordinal))
                player.RegisterTexture(texture, LoadTitleTextureSprite(resourcePrefix + Path.GetFileNameWithoutExtension(texture)));
            return player;
        }

        private static bool TryCreateTitleLiveText(string paneName, RectTransform parent)
        {
            if (paneName == "Pic_btn01_text")
            {
                AddTitleCaption("Touch Start Text", parent, "Touch Start", 14,
                    Vector2.zero, new Vector2(128, 24));
                return true;
            }
            if (paneName != "Pic_Copyright") return false;
            AddTitleCaption("Application Version", parent, "V" + Application.version, 11,
                new Vector2(0, 17), new Vector2(218, 17), 7);
            AddTitleCaption("Copyright Text", parent, "©2014 Konami Digital Entertainment", 11,
                new Vector2(0, -4), new Vector2(236, 16), 7);
            return true;
        }

        private static Text AddTitleCaption(string name, Transform parent, string value, int size,
            Vector2 position, Vector2 dimensions, float outlinePixels = 2)
        {
            var rect = (RectTransform)CreateRectObject(name, parent).transform;
            SetRect(rect, position, dimensions);
            var text = rect.gameObject.AddComponent<Text>();
            LovePlusFonts.Bind(text);
            text.text = value;
            text.fontSize = size;
            text.color = new Color32(50, 50, 50, 255);
            text.alignment = TextAnchor.MiddleCenter;
            text.raycastTarget = false;
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = rect.gameObject.AddComponent<LovePlusTitleCaptionOutline>();
            outline.PixelWidth = outlinePixels;
            outline.effectColor = Color.white;
            outline.useGraphicAlpha = true;
            outline.RefreshPixelWidth();
            return text;
        }

        private static Sprite LoadTitleTextureSprite(string resource)
        {
            var sprite = LovePlusResources.Load<Sprite>(resource);
            LovePlusTitleGridArt.Register(sprite, resource);
            LovePlusTitleOrnamentArt.Register(sprite, resource);
            LovePlusTitleMenuArt.Register(sprite, resource);
            return sprite;
        }

        private static float TitleOriginX(string value) => value == "Left" ? 0 : value == "Right" ? 1 : .5f;
        private static float TitleOriginY(string value) => value == "Up" || value == "Top" ? 1 :
            value == "Down" || value == "Bottom" ? 0 : .5f;
    }
}
