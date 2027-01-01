using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    public static class LovePlusTitleGridArt
    {
        private static readonly HashSet<string> Sources = new HashSet<string>
        {
            "LovePlusDemo/UI/Title/Backgrounds/BG00/C_com_bg_00_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG02/C_com_bg_07_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG05/C_com_bg_07_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG07/C_com_bg_07_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG09/C_com_bg_07_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG10/C_com_bg_07_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG11/C_com_bg_11_01",
            "LovePlusDemo/UI/Title/Backgrounds/BG12/C_com_bg_07_01"
        };
        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();

        internal static void ClearCache() => Textures.Clear();

        public static void Register(Sprite original, string logicalResource)
        {
            if (original == null || !Sources.Contains(logicalResource)) return;
            var drawing = logicalResource.Contains("/BG00/") ? "Grid00" : "Grid";
            if (!Textures.TryGetValue(drawing, out var texture) || texture == null)
            {
                texture = LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/TitleGridRedraw/" + drawing);
                Textures[drawing] = texture;
            }
            if (texture != null)
                LovePlusHighDefinitionUi.RegisterEmbeddedReplacement(original.texture, texture);
        }
    }
}
