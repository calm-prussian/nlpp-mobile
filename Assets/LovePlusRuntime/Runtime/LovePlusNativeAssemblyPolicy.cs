using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusNativeAssemblyPolicy
    {
        private sealed class Replacement
        {
            public uint resource_id;
            public string model;
        }

        private sealed class Document
        {
            public string schema;
            public string code_sha256;
            public Replacement[] replacing_hands;
            public uint[] item_filter_triggers;
            public uint[] item_filter_exclusions;
        }

        private static HashSet<uint> replacementResources;
        private static HashSet<string> replacementModels;
        private static HashSet<uint> filterTriggers;
        private static HashSet<uint> filterExclusions;

        private static void EnsureLoaded()
        {
            if (replacementResources != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeAssemblyPolicy");
            var data = asset == null ? null : JsonConvert.DeserializeObject<Document>(asset.text);
            if (data?.schema != "loveplus-native-assembly-policy-v1" ||
                data.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                data.replacing_hands == null || data.item_filter_triggers == null || data.item_filter_exclusions == null ||
                data.replacing_hands.Any(value => value == null || string.IsNullOrEmpty(value.model)))
                throw new InvalidDataException("Missing or unverified original assembly predicates.");
            replacementModels = new HashSet<string>(data.replacing_hands.Select(value => value.model), StringComparer.Ordinal);
            filterTriggers = new HashSet<uint>(data.item_filter_triggers);
            filterExclusions = new HashSet<uint>(data.item_filter_exclusions);
            replacementResources = new HashSet<uint>(data.replacing_hands.Select(value => value.resource_id));
        }

        public static bool ReplacesHands(uint resource)
        {
            EnsureLoaded();
            return replacementResources.Contains(resource);
        }

        // Export validation proves model identity is one-to-one with the
        // resource IDs used by the original item lookup, before slot capacity.
        public static bool ModelReplacesHands(string model)
        {
            EnsureLoaded();
            return model != null && replacementModels.Contains(model);
        }

        public static uint[] FilterItems(IEnumerable<uint> selectors)
        {
            EnsureLoaded();
            var items = selectors.ToArray();
            return items.Any(filterTriggers.Contains)
                ? items.Where(value => !filterExclusions.Contains(value)).ToArray() : items;
        }
    }
}
