using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// Native 0x414234 / 0x41405c / 0x415968. Metadata is immutable;
    /// candidates and the ten item slots belong to one coordinate transaction.
    /// </summary>
    public sealed class LovePlusCoordinateAccessories
    {
        public sealed class Item
        {
            public int selector, owned, hair, category, attachment, rank, palette, subcategory, flags, hair_style;
        }

        public sealed class Body
        {
            public int selector, style, allow_attachment1, hair_style;
            public int[] items;
        }

        public sealed class Hair
        {
            public int family, style, selector, kind;
            public bool available;
        }

        private sealed class Girl
        {
            public int[] candidates;
            public Body[] bodies;
            public Hair[] hair;
        }

        private sealed class Data
        {
            public string schema, code_sha256;
            public Item[] items;
            public Girl[] girls;
            public int[][] background_hair_weights;
        }

        private sealed class Candidate
        {
            public Item Item;
            public int Flags;
        }

        private static Data data;
        private static Dictionary<int, Item> itemLookup;
        private readonly uint girl;
        private readonly int family;
        private readonly Body body;
        private readonly int bodyStyle;
        private readonly Func<uint, uint> random;
        private readonly List<Candidate> candidates = new List<Candidate>();
        private readonly int[] items = { -1, -1, -1, -1, -1, -1, -1 };
        private readonly int[] generated = { -1, -1, -1 };
        public int RequiredHair { get; private set; } = -1;

        public LovePlusCoordinateAccessories(uint girl, int bodySelector, int family, int bodyStyle,
            int month, int characterType, int runtimeKind, int score, Func<uint, uint> random)
        {
            Load();
            this.girl = girl;
            this.family = family;
            this.bodyStyle = bodyStyle;
            this.random = random ?? throw new ArgumentNullException(nameof(random));
            body = GetBody(girl, bodySelector);
            // 0x414234 still draws for the free/owned pool even when a Friend
            // has no collection. Omitting it changes every later script draw.
            var useFree = Draw(100) < (score < 128 ? 70 : 30);
            var restrictOwned = runtimeKind < 4 || (score < 64 && Draw(100) >= 50);
            var palette = characterType == 0 || characterType == 2 ? 1 : 0;
            var removeUnownedPartner = false;
            foreach (var selector in data.girls[girl].candidates)
            {
                var item = itemLookup[selector];
                // Exact exclusions in 0x41441c..0x414574.
                if ((selector >= 154 && selector <= 157) || (selector >= 88 && selector <= 90) ||
                    (selector >= 231 && selector <= 236)) continue;
                if (selector == 13)
                {
                    if (score < 128) removeUnownedPartner = Draw(100) < 60;
                    // 0x4147b4 removes it without an eligible owned category 1.
                    continue;
                }
                if (selector >= 318 && selector <= 320 && month >= 5 && month <= 10) continue;
                if (item.attachment == 8 || item.attachment == 9 || item.category == 5 || item.category == 10) continue;
                if (item.category == 9 && item.subcategory == 9) continue;
                if (item.owned >= 0) continue;
                if (!useFree && item.category != 3 && item.category != 4 && item.category != 6 && item.category != 7) continue;
                if (item.attachment == 1 && body?.allow_attachment1 != 1 && (selector < 270 || selector > 272)) continue;
                candidates.Add(new Candidate { Item = item, Flags = item.palette == palette ? 4 : 0 });
            }
            // 0x4147c8 decrements the candidate count when item 13's paired
            // owned category is absent, even when item 13 failed eligibility.
            // The subsequent compact copy exposes only that many rows. Preserve
            // this original edge case; otherwise the final default item differs.
            if (removeUnownedPartner && !useFree && candidates.Count > 0) candidates.RemoveAt(candidates.Count - 1);
        }

        public static Body GetBody(uint girl, int selector)
        {
            Load();
            return data.girls[girl].bodies.FirstOrDefault(value => value.selector == selector);
        }

        public static Item GetItem(int selector)
        {
            Load();
            return itemLookup.TryGetValue(selector, out var item) ? item : null;
        }

        public static Hair GetHair(uint girl, int family, int style)
        {
            Load();
            return data.girls[girl].hair.FirstOrDefault(value => value.family == family && value.style == style);
        }

        public static Hair GetHairBySelector(uint girl, int selector)
        {
            Load();
            return data.girls[girl].hair.FirstOrDefault(value => value.selector == selector);
        }

        public void Restore(LovePlusCoordinateAppearance source)
        {
            // 0x415384 restores slots directly, without re-running insertion.
            Array.Copy(source.Items, items, items.Length);
            Array.Copy(source.GeneratedItems, generated, generated.Length);
        }

        public void AddSeasonalDefaults(int month)
        {
            for (var slot = 0; slot < 4; slot++)
            {
                if (items[slot] != -1 || (slot < 2 && month > 2 && month != 12) ||
                    (slot == 2 && (uint)bodyStyle >= 5)) continue;
                var category = new[] { 3, 4, 6, 7 }[slot];
                var eligible = candidates.Where(value => value.Item.category == category &&
                    value.Item.selector != 6 && (value.Item.selector < 109 || value.Item.selector > 112)).Take(20).ToList();
                eligible = Rank(eligible);
                if (eligible.Count == 0) continue;
                var selected = eligible[eligible.Count == 1 ? 0 : Draw(eligible.Count)];
                if (Add(selected.Item.selector)) candidates.Remove(selected);
            }
        }

        private List<Candidate> Rank(List<Candidate> source)
        {
            // 0x413a04 returns immediately for a singleton, before any filter.
            if (source.Count <= 1) return source;
            var fresh = source.Where(value => (value.Flags & 2) != 0).ToList();
            if (fresh.Count != 0) source = fresh;
            Func<Candidate, int> priority = value => Math.Min(2, bodyStyle == 0 ? value.Item.rank % 10 :
                bodyStyle == 1 ? value.Item.rank % 100 / 10 : bodyStyle == 2 ? value.Item.rank * 41 >> 12 : 2);
            var best = source.Min(priority);
            source = source.Where(value => priority(value) == best).ToList();
            var palette = source.Where(value => (value.Flags & 4) != 0).ToList();
            return palette.Count != 0 ? palette : source;
        }

        public bool Add(int selector)
        {
            if (selector < 0 || items.Contains(selector) || !itemLookup.TryGetValue(selector, out var item)) return false;
            if (item.hair >= 0)
            {
                if (RequiredHair == -1)
                {
                    if (GetHairBySelector(girl, item.hair)?.family != family) return false;
                    RequiredHair = item.hair;
                }
                if (RequiredHair != item.hair) return false;
            }
            if (item.hair_style != -1)
            {
                var hair = GetHair(girl, family, item.hair_style)?.selector ?? -1;
                if (RequiredHair == -1) RequiredHair = hair;
                if (RequiredHair != hair) return false;
            }
            int slot;
            switch (item.category)
            {
                case 3: slot = 0; break;
                case 4: slot = 1; break;
                case 6: slot = 2; break;
                case 7: slot = 3; break;
                default:
                    if (items.Any(value => value != -1 && itemLookup.TryGetValue(value, out var other) &&
                        other.attachment == item.attachment)) return false;
                    for (var index = 0; index < generated.Length; index++)
                        if (itemLookup.TryGetValue(generated[index], out var other) && other.attachment == item.attachment)
                            generated[index] = -1;
                    slot = Array.FindIndex(items, 4, 3, value => value == -1);
                    if (slot < 0) return false;
                    break;
            }
            items[slot] = selector;
            return true;
        }

        public void AddClothItems()
        {
            foreach (var selector in body?.items ?? Array.Empty<int>()) Add(selector);
        }

        public void CopyTo(LovePlusCoordinateAppearance target)
        {
            Array.Copy(items, target.Items, items.Length);
            Array.Copy(generated, target.GeneratedItems, generated.Length);
        }

        public int SelectHair(int bodyStyle, int background, int runtimeKind)
        {
            // 0x413308's style classification, native MapParam weights and FSP
            // kind are independent from the visible hair/model cache.
            var classes = new[] { 2, 2, 1, 2, 0, 0, 0, 1, 1, 0, -1, -1, -1, -1, 1, 2, 0, 1, 2, 0, 1, -1, -1, -1 };
            var weights = background >= -1 && background < 512 ? data.background_hair_weights[background + 1] : new int[3];
            var shift = runtimeKind >= 1 && runtimeKind <= 4 ? new[] { 0, -5, -10, -15, -30 }[runtimeKind] : 0;
            var available = data.girls[girl].hair.Where(value => value.family == family && classes[value.style] >= 0)
                .Select(value => new { Hair = value, Score = Math.Max(0, weights[classes[value.style]] +
                    (classes[value.style] == bodyStyle ? 30 : 0) + (value.kind == 0 ? 30 : 0) + shift) }).ToArray();
            if (available.Length == 0) return -1;
            var best = available.Max(value => value.Score);
            var choices = available.Where(value => value.Score == best).ToArray();
            return choices[choices.Length == 1 ? 0 : Draw(choices.Length)].Hair.selector;
        }

        private int Draw(int count)
        {
            var value = random((uint)count);
            if (value >= count) throw new InvalidOperationException("Fashion RNG returned an invalid index.");
            return (int)value;
        }

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var source = JsonConvert.DeserializeObject<Data>(json);
            if (source?.schema != "loveplus-native-coordinate-metadata-v1" ||
                source.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                source.girls?.Length != 3 || source.items == null || source.background_hair_weights?.Length != 513)
                throw new InvalidDataException("Invalid native coordinate metadata.");
            itemLookup = source.items.ToDictionary(value => value.selector);
            data = source;
            return true;
        }

        private static void Load()
        {
            if (data != null) return;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeCoordinateMetadata");
            if (asset == null) throw new InvalidDataException("Missing native coordinate metadata.");
            PrepareResourceData(asset.text);
        }
    }
}
