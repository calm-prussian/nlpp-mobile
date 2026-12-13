using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public static class LovePlusNativeFriendPrelude
    {
        private sealed class Plan
        {
            public int body;
            public int leg;
            public uint leg_variant;
            public uint hair;
            public uint[] color;
        }

        private sealed class Data
        {
            public string schema;
            public string code_sha256;
            public Plan[] plans;
            public int[] lookup;
        }

        public readonly struct Defaults
        {
            public readonly uint Body;
            public readonly int Leg;
            public readonly uint LegVariant;
            public readonly uint Hair;
            public readonly uint[] HairColor;

            internal Defaults(uint body, int leg, uint legVariant, uint hair, uint[] color)
            {
                Body = body;
                Leg = leg;
                LegVariant = legVariant;
                Hair = hair;
                HairColor = color;
            }
        }

        private static Data data;

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var parsed = JsonConvert.DeserializeObject<Data>(json);
            if (parsed?.schema != "loveplus-native-friend-prelude-v1" ||
                parsed.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                parsed.lookup?.Length != 3 * 256 * 3 || parsed.plans == null ||
                parsed.lookup.Any(index => index < 0 || index >= parsed.plans.Length) ||
                parsed.plans.Any(plan => plan == null || plan.body < 0 || plan.leg < -1 ||
                    plan.leg_variant > 255 || plan.color?.Length != 3 || plan.color.Any(value => value > 255)))
                throw new InvalidDataException("Invalid native Friend appearance prelude.");
            data = parsed;
            return true;
        }

        public static Defaults Resolve(uint girl, uint equip, int stage)
        {
            if (girl >= 3 || stage < 0 || stage > 2) throw new ArgumentOutOfRangeException();
            if (data == null)
            {
                var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeFriendPrelude");
                if (asset == null) throw new InvalidDataException("Native Friend appearance prelude is missing.");
                PrepareResourceData(asset.text);
            }
            var plan = data.plans[data.lookup[((int)girl * 256 + (int)(equip & 255)) * 3 + stage]];
            return new Defaults((uint)plan.body, plan.leg, plan.leg_variant, plan.hair, (uint[])plan.color.Clone());
        }
    }
}
