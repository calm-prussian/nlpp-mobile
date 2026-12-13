using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    // Native 0x41ab50 routes; 0x35deec/0x3624cc normalize script backgrounds.
    // Generated from ARM and verified BGParam, never inferred from scene names.
    public static class LovePlusNativeLocationCoordinate
    {
        private sealed class Assignment
        {
            public int slot;
            public int selector;
            public uint variant;
        }

        private sealed class Plan
        {
            [JsonProperty("delegate")] public int target;
            public Assignment[] assignments;
            public uint? hair_field02;
        }

        private sealed class Data
        {
            public string schema;
            public string code_sha256;
            public string input_order;
            public int[] hours;
            public int[] lookup;
            public Plan[] plans;
            public Dictionary<int, int> normalization;
        }

        public readonly struct Route
        {
            public readonly int DelegateContext;
            public readonly uint? HairField02;
            public readonly LovePlusFashionCoordinateAssignment[] Assignments;

            internal Route(int target, uint? hair, LovePlusFashionCoordinateAssignment[] assignments)
            {
                DelegateContext = target;
                HairField02 = hair;
                Assignments = assignments;
            }
        }

        private static Data data;

        public static Route Resolve(uint girl, int rawBackground, bool winter, int hour)
        {
            if (girl >= 3 || hour < 0 || hour >= 24) throw new ArgumentOutOfRangeException();
            var source = Load();
            var background = NormalizeBackground(rawBackground);
            // Outside the recovered logical background range 0x35f030 returns
            // a non-school category; the native -1 route is the same casual path.
            if (background < -1 || background >= 512) background = -1;
            var index = (((int)girl * 513 + background + 1) * 2 + (winter ? 1 : 0)) * 2 + source.hours[hour];
            var plan = source.plans[source.lookup[index]];
            return new Route(plan.target, plan.hair_field02, plan.assignments.Select(value =>
                new LovePlusFashionCoordinateAssignment(value.slot, unchecked((uint)value.selector), value.variant)).ToArray());
        }

        public static int NormalizeBackground(int rawBackground)
        {
            var background = (int)unchecked((short)rawBackground);
            return Load().normalization.TryGetValue(background, out var normalized) ? normalized : background;
        }

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var parsed = JsonConvert.DeserializeObject<Data>(json);
            if (parsed?.schema != "loveplus-native-friend-location-v1" ||
                parsed.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                parsed.input_order != "girl/background+1/winter/hour-category>=4" ||
                parsed.lookup?.Length != 3 * 513 * 2 * 2 || parsed.hours?.Length != 24 ||
                parsed.hours.Any(value => value < 0 || value > 1) || parsed.plans == null || parsed.normalization == null ||
                parsed.lookup.Any(index => index < 0 || index >= parsed.plans.Length) ||
                parsed.plans.Any(plan => plan == null || plan.target < 0 || plan.target > 2 ||
                    plan.hair_field02 > 255 || plan.assignments == null ||
                    plan.assignments.Any(value => value.slot < 0 || value.slot >= 4 || value.selector < -1 || value.variant > 255)))
                throw new InvalidDataException("Invalid native Friend location routes.");
            data = parsed;
            return true;
        }

        private static Data Load()
        {
            if (data != null) return data;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeFriendLocation");
            if (asset == null) throw new InvalidDataException("Native Friend location routes are missing.");
            PrepareResourceData(asset.text);
            return data;
        }
    }
}
