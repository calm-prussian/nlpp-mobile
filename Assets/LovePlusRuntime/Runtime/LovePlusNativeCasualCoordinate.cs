using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    /// <summary>
    /// No-Lover branch of 0x41c9c8 (also 0x41aef0's Friend fallback).
    /// Eligibility pools come from native 0x4166c8 and the original FSP files;
    /// selection remains live, including the native order of random draws.
    /// </summary>
    public static class LovePlusNativeCasualCoordinate
    {
        private sealed class Candidate
        {
            public int selector;
            public uint variant;
            public int style;
            public int[] scores;
            public int body_type;
            public int body_style;
            public int leg_type;
            public int linked_selector;
            public uint linked_variant;
        }

        private sealed class Data
        {
            public string schema;
            public string code_sha256;
            public string branch;
            public string input_order;
            public Candidate[][] pools;
            public int[] lookup;
        }

        private static Data data;

        public static LovePlusFashionCoordinateAssignment[] Resolve(
            LovePlusFashionDocument database, uint girl, int month, int season,
            int characterType, Func<uint, uint> nextRandom, uint equip, int stage)
        {
            if (girl >= 3 || month < 1 || month > 12 || season < 0 || season > 3 || nextRandom == null)
                throw new ArgumentOutOfRangeException();
            var source = Load();
            // 0x41c79c -> 0x424784 reads the relationship's +0x30, not its
            // saved hair family or the currently displayed costume.
            var preference = characterType == 0 || characterType == 2 ? 1 : 2;
            var result = new List<LovePlusFashionCoordinateAssignment>();
            var style = 0;
            var bodyType = -1;
            var legType = -1;
            var linkedLeg = -1;
            uint linkedVariant = 0;
            var hasLinkedLeg = false;
            for (var slot = 0; slot < 4; slot++)
            {
                // 0x41cb20 / 0x41cb58. Explicit clears are essential when
                // reusing an owner that previously wore a coat or outer layer.
                if ((slot == 1 && bodyType == 0) || (slot == 3 && month > 2 && month != 12))
                {
                    result.Add(new LovePlusFashionCoordinateAssignment(slot, uint.MaxValue, 0));
                    continue;
                }
                Candidate selected;
                if (slot == 2 && hasLinkedLeg)
                    selected = new Candidate { selector = linkedLeg, variant = linkedVariant };
                else
                {
                    if (legType < -1 || legType > 3)
                        throw new InvalidDataException("Native clothing leg category is outside the recovered domain.");
                    var index = (((int)girl * 4 + season) * 4 + slot) * 5 + legType + 1;
                    var pool = source.pools[source.lookup[index]];
                    // 0x416c08(3,5) excludes recent Lover history. With no
                    // Lover snapshot it accepts the entire eligibility pool.
                    selected = Select(pool, preference, nextRandom);
                    var matchingStyle = pool.Where(value => value.style == (style & 255)).ToArray();
                    if (matchingStyle.Length > 0) selected = Select(matchingStyle, preference, nextRandom);
                    if (selected == null)
                    {
                        // 0x415d0c restores all flags before filters (1,3),(1,4).
                        selected = Select(pool.Where(value => value.style != 3 && value.style != 4).ToArray(),
                            preference, nextRandom);
                    }
                    if (selected == null)
                    {
                        result.AddRange(LovePlusNativeFriendCoordinate.Resolve(girl, month, equip, stage));
                        return result.ToArray();
                    }
                }
                result.Add(new LovePlusFashionCoordinateAssignment(slot, (uint)selected.selector, selected.variant));
                if (slot != 0 && slot != 1) continue;
                if (slot == 0)
                {
                    bodyType = selected.body_type;
                    style = selected.body_style;
                }
                hasLinkedLeg = selected.linked_selector >= 0;
                if (hasLinkedLeg)
                {
                    linkedLeg = selected.linked_selector;
                    linkedVariant = selected.linked_variant;
                }
                // 0x41cd94 reads the normalized variant-zero record. Raw FSP
                // sections have different lengths; +0x10 is not a raw offset.
                if (selected.body_type != 1) legType = selected.leg_type;
            }
            return result.ToArray();
        }

        private static Candidate Select(Candidate[] pool, int preference, Func<uint, uint> nextRandom)
        {
            if (pool.Length == 0) return null;
            // 0x416cc8 first picks an eligible row uniformly; then 0x417194
            // reselects the best palette among that selector's eligible rows.
            var selected = pool[pool.Length == 1 ? 0 : Draw(nextRandom, pool.Length)];
            var palettes = pool.Where(value => value.selector == selected.selector)
                .GroupBy(value => value.variant).Select(group => group.First()).ToArray();
            var score = palettes.Max(value => value.scores[preference - 1]);
            var preferred = palettes.Where(value => value.scores[preference - 1] == score).ToArray();
            // The palette routine consumes a draw even with one candidate.
            return preferred[Draw(nextRandom, preferred.Length)];
        }

        private static int Draw(Func<uint, uint> nextRandom, int count)
        {
            var result = nextRandom((uint)count);
            if (result >= count) throw new InvalidOperationException("Fashion RNG returned an out-of-range index.");
            return (int)result;
        }

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var parsed = JsonConvert.DeserializeObject<Data>(json);
            if (parsed?.schema != "loveplus-native-friend-casual-v1" ||
                parsed.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                parsed.branch != "no-lover-no-collection" || parsed.input_order != "girl/season/slot/leg-type+1" ||
                parsed.lookup?.Length != 3 * 4 * 4 * 5 || parsed.pools == null ||
                parsed.lookup.Any(index => index < 0 || index >= parsed.pools.Length) ||
                parsed.pools.Any(pool => pool == null || pool.Any(row => row.selector < 0 || row.variant > 255 ||
                    row.scores?.Length != 2 || row.scores.Any(score => score < 0 || score > 3))))
                throw new InvalidDataException("Invalid native Friend clothing pools.");
            data = parsed;
            return true;
        }

        private static Data Load()
        {
            if (data != null) return data;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeFriendCasual");
            if (asset == null) throw new InvalidDataException("Native Friend clothing pools are missing.");
            PrepareResourceData(asset.text);
            return data;
        }
    }
}
