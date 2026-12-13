using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Models
{
    public static class LovePlusNativeAutoUpperPolicy
    {
        private sealed class Item { public uint selector; public int mount; public uint[] resources; }
        private sealed class Policy { public uint group; public int descriptor, accessory; public int[] hand; }
        private sealed class Hand { public int selector; public string animation; }
        private sealed class Exclusion { public uint resource; public uint[] bodies; }
        private sealed class Document
        {
            public string schema;
            public Item[] items;
            public Policy[] policies;
            public Exclusion[] excluded;
            public int[] states;
            public int[][] combine;
            public float internal_blend_milliseconds;
            public Hand[] hand;
        }
        private static Document data;
        private static Dictionary<uint, Item> items;
        private static Dictionary<uint, Policy> policies;
        private static Dictionary<uint, HashSet<uint>> excluded;
        private static readonly Unity.Profiling.ProfilerMarker LoadMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.AutoUpperPolicyLoad");
        private static readonly Unity.Profiling.ProfilerMarker ParseMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.AutoUpperPolicyParse");
        private static readonly Unity.Profiling.ProfilerMarker RequestMarker =
            new Unity.Profiling.ProfilerMarker("LovePlus.Appearance.AutoUpperRequest");
        private static Task preparation;

        private sealed class Prepared
        {
            public Document Data;
            public Dictionary<uint, Item> Items;
            public Dictionary<uint, Policy> Policies;
            public Dictionary<uint, HashSet<uint>> Excluded;
        }

        // Call on Unity's owner thread, alongside the other presentation
        // catalogs. Only immutable JSON and pure indexes cross to the worker;
        // no Unity API or character/motion state is touched there.
        public static async Task PrepareAsync()
        {
            if (data != null) return;
            var pending = preparation ?? (preparation = PrepareCoreAsync());
            try { await pending; }
            finally
            {
                if (ReferenceEquals(preparation, pending)) preparation = null;
            }
        }

        private static async Task PrepareCoreAsync()
        {
            var timing = LovePlusModelLoadTiming.Start();
            LovePlus.Content.LovePlusResourceRequest request;
            using (RequestMarker.Auto())
                request = LovePlus.Content.LovePlusResources.LoadAsync<TextAsset>("LovePlusDemo/NativeAutoUpper");
            while (!request.isDone) await Task.Yield();
            var asset = request.asset as TextAsset;
            // This small table is copied into an owned string before awaiting;
            // a later TextAsset unload cannot invalidate the worker input.
            var json = asset == null ? null : asset.text;
            LovePlusModelLoadTiming.Mark(timing, "native-auto-upper/read-table");
            var parsed = await Task.Run(() => Parse(json));
            Publish(parsed);
            LovePlusModelLoadTiming.Mark(timing, "native-auto-upper/parse-table-worker");
        }

        private static Prepared Parse(string json)
        {
            using var profile = ParseMarker.Auto();
            var parsed = json == null ? null : JsonConvert.DeserializeObject<Document>(json);
            if (parsed?.schema != "loveplus-native-auto-upper-v1")
                throw new InvalidDataException("Original automatic clothing overlay contract is missing.");
            return new Prepared
            {
                Data = parsed,
                Items = parsed.items.ToDictionary(row => row.selector),
                Policies = parsed.policies.ToDictionary(row => row.group),
                Excluded = parsed.excluded.ToDictionary(row => row.resource, row => new HashSet<uint>(row.bodies))
            };
        }

        private static void Publish(Prepared prepared)
        {
            // A synchronous embedded/editor caller may have won the race. Keep
            // its complete table; never expose data before all indexes exist.
            if (data != null) return;
            items = prepared.Items;
            policies = prepared.Policies;
            excluded = prepared.Excluded;
            data = prepared.Data;
        }

        private static void Load()
        {
            if (data != null) return;
            using var profile = LoadMarker.Auto();
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeAutoUpper");
            Publish(Parse(asset == null ? null : asset.text));
        }

        public static bool Excludes(string automatic, string body)
        {
            Load();
            return excluded.TryGetValue(LovePlusNativeSkirtState.ResourceId(automatic), out var values) &&
                values.Contains(LovePlusNativeSkirtState.ResourceId(body));
        }

        public static float InternalBlendMilliseconds { get { Load(); return data.internal_blend_milliseconds; } }

        public static int SelectSlots(IEnumerable<uint> descriptors, IEnumerable<uint> accessories)
        {
            Load();
            var selected = 0;
            void Add(uint resource, bool separate)
            {
                if (!policies.TryGetValue(resource & 0xffff0000u, out var policy)) return;
                selected = data.combine[Array.IndexOf(data.states, selected)]
                    [Array.IndexOf(data.states, separate ? policy.descriptor : policy.accessory)];
            }
            foreach (var resource in descriptors.Take(5)) Add(resource, true);
            foreach (var resource in accessories.Take(4))
            {
                if (resource == 0) break;
                Add(resource, false);
            }
            return selected;
        }

        public static int SelectItems(int storyGirlAxis, IEnumerable<uint> orderedItems)
        {
            var slots = ItemSlots(storyGirlAxis, orderedItems);
            return SelectSlots(slots.Descriptors, slots.Accessories);
        }

        public static string SelectHandSlots(IEnumerable<uint> descriptors)
        {
            Load();
            string selected = null;
            // 0x5bea10..0x5beca8: only independent descriptors write R5/R6;
            // each matching slot replaces the earlier request. No match skips
            // 0x221050 entirely, retaining the owner's current static hand MOT.
            foreach (var resource in descriptors.Take(5))
                if (policies.TryGetValue(resource & 0xffff0000u, out var policy) && policy.hand != null)
                    selected = data.hand.Single(row => row.selector == policy.hand[0]).animation;
            return selected;
        }

        public static (int Upper, string Hand) SelectLayers(int storyGirlAxis, IEnumerable<uint> orderedItems)
        {
            var slots = ItemSlots(storyGirlAxis, orderedItems);
            return (SelectSlots(slots.Descriptors, slots.Accessories), SelectHandSlots(slots.Descriptors));
        }

        private static (IEnumerable<uint> Descriptors, IEnumerable<uint> Accessories) ItemSlots(
            int storyGirlAxis, IEnumerable<uint> orderedItems)
        {
            Load();
            if (storyGirlAxis < 0 || storyGirlAxis >= 3) throw new ArgumentOutOfRangeException(nameof(storyGirlAxis));
            var descriptors = new List<(uint Resource, int Mount)>();
            var accessories = new List<uint>();
            foreach (var selector in orderedItems)
            {
                if (!items.TryGetValue(selector, out var item)) continue;
                var resource = item.resources[storyGirlAxis];
                if (resource == 0) continue;
                // 0x5bb7f4: deduplicate by resource+mount for separate models,
                // resource only for merged slots, retaining original order.
                if (item.mount > 0)
                {
                    var value = (resource, item.mount);
                    if (descriptors.Count < 5 && !descriptors.Contains(value)) descriptors.Add(value);
                }
                else if (accessories.Count < 4 && !accessories.Contains(resource)) accessories.Add(resource);
            }
            return (descriptors.Select(value => value.Resource), accessories);
        }
    }
}
