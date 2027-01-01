using System.Collections.Generic;
using LovePlus.Content;
using UnityEngine;

namespace LovePlus.Demo
{
    /// <summary>Approved artwork keeps the complete original canvas and UV geometry.</summary>
    internal static class LovePlusCommunicationIconArt
    {
        private static readonly Dictionary<Texture, LovePlusHighDefinitionUi.Entry> cache = new();

        internal static void ClearCache() => cache.Clear();

        internal static LovePlusHighDefinitionUi.Entry Resolve(Texture original)
        {
            if (cache.TryGetValue(original, out var result))
            {
                if (result == null || result.Texture != null) return result;
                cache.Remove(original);
            }
            var name = original.name switch
            {
                "mail_icon_jyusin_RGBA4" => "mail-inbox",
                "mail_icon_shinki_RGBA4" => "mail-compose",
                "mail_icon_chak_RGBA4" => "mail-ringtone",
                "Sel_Icon_te04" => "telephone-invite",
                "Sel_Icon_te08" => "telephone-travel",
                _ => null
            };
            var image = name == null ? null : LovePlusResources.Load<Texture2D>("LovePlusDemo/UI/CommunicationIcons/" + name);
            if (image != null)
                result = new LovePlusHighDefinitionUi.Entry
                {
                    Texture = image,
                    sourceBounds = new LovePlusHighDefinitionUi.UvBounds { width = 1, height = 1 },
                    targetBounds = new LovePlusHighDefinitionUi.UvBounds { width = 1, height = 1 }
                };
            cache[original] = result;
            return result;
        }
    }
}
