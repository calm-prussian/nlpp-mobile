using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>0x3ebb1c's Friend on-character policy after 0x41d7ac.</summary>
    public static class LovePlusScriptUmbrella
    {
        // Existing portable native-value key encoding, for command 601.
        public const uint TypeStateKey = unchecked(0xA5000000u + 601u * 65537u);
        private sealed class Data
        {
            public string schema, code_sha256, allowed_backgrounds;
            public int[] excluded_bodies, items, fallback;
        }
        private static Data data;
        private static byte[] allowedBackgrounds;

        public static LovePlusCoordinateAppearance Apply(uint girl, LovePlusCoordinateAppearance descriptor,
            int resolvedBackground, uint weather, uint umbrellaType, byte specialItemMask = 0,
            byte? datePending = null, bool lplusActive = false)
        {
            Load();
            var result = descriptor.Copy();
            var umbrellaSlot = Array.FindIndex(result.Items, item => data.items.Contains(item));
            // 0x3ebb1c -> 0x3ef050 -> 0x3ef740: gate umbrella appearance on L+ active,
            // DatePlay +0x4ed (datePending), weather, umbrellaType, specialItemMask,
            // resolved background and excluded body categories.
            var allowed = !lplusActive && weather != 0 && weather != 1 && umbrellaType == 1 &&
                datePending != 0 && (specialItemMask & 2) == 0 &&
                allowedBackgrounds[unchecked((short)resolvedBackground) + 32768] != 0 &&
                !data.excluded_bodies.Contains(result.Cloth[0]);
            if (!allowed)
            {
                if (umbrellaSlot >= 0) result.Items[umbrellaSlot] = -1;
            }
            else if (umbrellaSlot < 0)
            {
                var empty = Array.IndexOf(result.Items, -1);
                if (empty >= 0) result.Items[empty] = data.fallback[girl];
            }
            return result;
        }

        //3ef050/3ef740. The descriptor must already reflect41d7ac with
        //background filtering. Absent native presentation owners bypass only
        //their own restriction, not the weather/Date/process gates.
        //A null DatePlay bypasses only its +4ed restriction (3ef074..3ef088).
        public static bool IsAllowed(uint weather, uint umbrellaType, byte? datePending,
            bool lplusActive, int? resolvedBackground, int? visibleBody, byte specialItemMask)
        {
            if (lplusActive || weather == 0 || weather == 1 || umbrellaType != 1 ||
                datePending == 0 || (specialItemMask & 2) != 0) return false;
            Load();
            return (!resolvedBackground.HasValue || allowedBackgrounds[unchecked((short)resolvedBackground.Value) + 32768] != 0) &&
                (!visibleBody.HasValue || !data.excluded_bodies.Contains(visibleBody.Value));
        }

        // 3ef740 is only the presentation qualification. The other
        // umbrella checks are applied by 3ef050 and do not gate camera remaps.
        public static bool CameraRemapAllowed(uint weather, bool suppressed, int? background, int? body)
        {
            if (suppressed || weather == 0 || weather == 1) return false;
            if (!background.HasValue && !body.HasValue) return true;
            Load();
            return (!background.HasValue || allowedBackgrounds[unchecked((short)background.Value) + 32768] != 0) &&
                (!body.HasValue || !data.excluded_bodies.Contains(body.Value));
        }

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var source = JsonConvert.DeserializeObject<Data>(json);
            if (source?.schema != "loveplus-script-umbrella-v1" ||
                source.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                source.fallback?.Length != 3 || source.items?.Length != 12 || source.excluded_bodies == null)
                throw new InvalidDataException("Invalid original ScriptProcess umbrella rules.");
            var backgrounds = Convert.FromBase64String(source.allowed_backgrounds);
            if (backgrounds.Length != 65536) throw new InvalidDataException("Incomplete original umbrella background domain.");
            allowedBackgrounds = backgrounds;
            data = source;
            return true;
        }

        private static void Load()
        {
            if (data != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeUmbrella");
            if (asset == null) throw new InvalidDataException("Missing original ScriptProcess umbrella rules.");
            PrepareResourceData(asset.text);
        }
    }
}
