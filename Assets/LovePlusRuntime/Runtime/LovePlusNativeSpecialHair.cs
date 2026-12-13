using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>0x4132bc's literal resources outside the ordinary FSP table.</summary>
    public static class LovePlusNativeSpecialHair
    {
        private sealed class Data
        {
            public string schema, code_sha256;
            public LovePlusFashionResourceData[] resources;
        }

        private static Dictionary<int, LovePlusFashionResourceData> resources;

        public static bool TryResolve(int characterAxis, uint selector, out LovePlusFashionResolution resolution)
        {
            if (resources == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeSpecialHair");
                var source = asset == null ? null : JsonConvert.DeserializeObject<Data>(asset.text);
                if (source?.schema != "loveplus-native-special-hair-v1" ||
                    source.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                    source.resources?.Length != 3 || source.resources.Any(value =>
                        value.selector < 996 || value.resource_id == 0 || value.model_components?.Length != 1))
                    throw new InvalidDataException("Invalid native special hair resources.");
                resources = source.resources.ToDictionary(value => value.selector);
            }
            if (!resources.TryGetValue(unchecked((int)selector), out var resource))
            {
                resolution = null;
                return false;
            }
            resolution = new LovePlusFashionResolution(characterAxis, selector, 0,
                new LovePlusFashionRecordData { selector = (int)selector, family = "hair", linked_leg_selector = -1 },
                resource, null, null, null);
            return true;
        }
    }
}
