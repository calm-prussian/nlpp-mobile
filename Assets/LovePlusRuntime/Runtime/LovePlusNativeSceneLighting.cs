using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusNativeSceneLighting
    {
        private sealed class Data
        {
            public string schema;
            public Dictionary<int, int[][]> backgrounds;
        }
        private static Data data;

        public static int ResolvePreset(int backgroundId, int clockSlot, int environmentState)
        {
            if (clockSlot < 0 || clockSlot > 3 || environmentState < 0 || environmentState > 3)
                throw new ArgumentOutOfRangeException("Invalid native scene light context.");
            if (data == null)
            {
                var source = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeSceneLighting");
                if (source == null) throw new InvalidDataException("Native scene lighting data is missing.");
                data = JsonConvert.DeserializeObject<Data>(source.text);
                if (data?.schema != "loveplus-native-scene-lighting-v1")
                    throw new InvalidDataException("Invalid native scene lighting schema.");
            }
            if (!data.backgrounds.TryGetValue(backgroundId, out var states))
                throw new InvalidDataException("Unverified background light selection: " + backgroundId);
            // Index order belongs to the ARM fixture schema, not a visual heuristic.
            return states[environmentState * 4 + clockSlot][0];
        }
    }
}
