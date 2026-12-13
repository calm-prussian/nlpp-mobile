using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace LovePlus.Scenario
{
    public static class LovePlusNativeSpecialCoordinate
    {
        private sealed class Assignment { public int slot, selector; public uint variant; }
        private sealed class Candidate { public int selector, flags; public uint variant; public int[] scores; }
        private sealed class Variant { public uint variant; public int owned; }
        private sealed class Swim { public int selector; public Variant[] variants; }
        private sealed class Nightwear { public Candidate[] pool; public int[] fallback_leg; }
        private sealed class Girl
        {
            public int[][][] bath;
            public Assignment[][][][] looks;
            public Swim[] swims;
            public Nightwear[] nightwear;
            public Candidate[][][] events;
        }
        private sealed class Data
        {
            public string schema, code_sha256, branch;
            public Girl[] girls;
            public int[] hour_categories;
        }
        private static Data data;

        public static LovePlusFashionCoordinateResult ResolveFriend(uint girl, byte context,
            LovePlusOriginalCalendarDate date, int hour, int characterType, Func<uint, uint> random,
            LovePlusCoordinateHistory history, LovePlusFashionDocument database)
        {
            var source = Load().girls[girl];
            var state = history ?? new LovePlusCoordinateHistory();
            var assignments = new List<LovePlusFashionCoordinateAssignment>();
            uint? hair = null;
            switch (context)
            {
                case 4:
                    if (state.BathSelector == -1)
                    {
                        var pool = source.bath[characterType];
                        if (pool.Length == 0) return null;
                        var chosen = pool[Draw(random, pool.Length)];
                        state.BathSelector = chosen[0];
                        state.BathVariant = (uint)chosen[1];
                    }
                    assignments.Add(Assign(0, state.BathSelector, state.BathVariant));
                    break;
                case 6:
                    assignments.Add(ResolveSchoolSwimsuit(girl, new DateTime(date.Year, date.Month, date.Day, hour, 0, 0)));
                    hair = 1;
                    break;
                case 10:
                case 15:
                    var nightwear = source.nightwear[date.Month - 1];
                    if (nightwear.pool.Length == 0) return null;
                    var palette = characterType == 0 || characterType == 2 ? 0 : 1;
                    var score = nightwear.pool.Max(value => value.scores[palette]);
                    var preferred = nightwear.pool.Where(value => value.scores[palette] == score).ToArray();
                    var selected = preferred[Draw(random, preferred.Length)];
                    assignments.Add(Assign(0, selected.selector, selected.variant));
                    if (!database.TryResolveCloth(LovePlusCharacterAxes.PresentationAxisFromStoryGirl(girl),
                            (uint)selected.selector, selected.variant, out var record) || record.Record.linked_leg_selector < 0)
                        assignments.Add(Assign(2, nightwear.fallback_leg[0], (uint)nightwear.fallback_leg[1]));
                    break;
                case 12:
                case 13:
                case 14:
                    var eligible = source.events[date.Month - 1][context - 12];
                    var fresh = eligible.Where(value => !state.IsRecent(value.selector, value.variant)).ToArray();
                    var time = new[] { 512, 32, 32, 64, 128, 256, 512 }[data.hour_categories[hour]];
                    var matching = fresh.Where(value => (context == 12 || (time & ~value.flags) == 0) &&
                        (date.Month & 1) == ((value.flags & 8) >> 3) && (date.Day & 1) == ((value.flags & 16) >> 4)).ToArray();
                    var choices = matching.Length > 0 ? matching : fresh.Length > 0 ? fresh : eligible;
                    if (choices.Length == 0)
                    {
                        state.Remember(-1, 0);
                        return null;
                    }
                    var choice = choices[Draw(random, choices.Length)];
                    state.Remember(choice.selector, choice.variant);
                    assignments.Add(Assign(0, choice.selector, choice.variant));
                    break;
                case 16:
                case 17:
                case 18:
                    // 0x41b93c: with neither Lover nor owned clothing the
                    // native look kind is 3. Retain a previously chosen kind.
                    if (state.LookKind == -1) state.LookKind = 3;
                    assignments.AddRange(source.looks[context - 16][date.Month - 1][state.LookKind]
                        .Select(value => Assign(value.slot, value.selector, value.variant)));
                    break;
                case 25:
                    // 0x419d10..0x419db8, seven consecutive descriptors per girl.
                    var first = new[] { 1004, 1011, 1018 }[girl];
                    assignments.Add(Assign(0, first, 0));
                    assignments.Add(Assign(1, first + 1, 0));
                    assignments.Add(Assign(2, first + 2, 0));
                    assignments.Add(Assign(3, first - 1, 0));
                    break;
                default: return null;
            }
            return new LovePlusFashionCoordinateResult(context, false, true, "native-friend-special",
                assignments, hair, restoreFriendDefaults: true);
        }

        internal static LovePlusFashionCoordinateAssignment ResolveSchoolSwimsuit(uint girl, DateTime clock,
            Func<int, bool> owns = null)
        {
            var day = clock.DayOfYear - 1 + (int)new DateTime(clock.Year, 1, 1).DayOfWeek;
            if (clock.Hour <= 12 && day != 0) day--;
            //41cecc: the outfit and its FSP-ordered variants rotate on
            //different weeks. A collection can admit its owned extra variant.
            var weeks = (uint)(((ulong)(uint)day * 0x49249249UL + 0x49249249UL) >> 32);
            var swim = Load().girls[girl].swims[(weeks >> 1) & 1];
            var variants = swim.variants.Where(value => value.owned < 0 || owns?.Invoke(value.owned) == true).ToArray();
            var variant = variants.Length == 0 ? 0u : variants[(weeks >> 2) % variants.Length].variant;
            return Assign(0, swim.selector, variant);
        }

        private static LovePlusFashionCoordinateAssignment Assign(int slot, int selector, uint variant) =>
            new LovePlusFashionCoordinateAssignment(slot, unchecked((uint)selector), variant);

        private static int Draw(Func<uint, uint> random, int count)
        {
            var value = random((uint)count);
            if (value >= count) throw new InvalidOperationException("Fashion RNG returned an invalid index.");
            return (int)value;
        }

        public static bool PrepareResourceData(string json)
        {
            if (data != null) return true;
            var source = JsonConvert.DeserializeObject<Data>(json);
            if (source?.schema != "loveplus-native-special-coordinate-v1" || source.branch != "no-lover-no-collection" ||
                source.code_sha256 != "6f8aa532a6eae003a37807d22b0efbd3fdfaf3ae052166d24e94c7c76a317f4c" ||
                source.girls?.Length != 3 || source.hour_categories?.Length != 24)
                throw new InvalidDataException("Invalid original special coordinate rules.");
            data = source;
            return true;
        }

        private static Data Load()
        {
            if (data != null) return data;
            var asset = LovePlus.Content.LovePlusResources.Load<TextAsset>("LovePlusDemo/NativeSpecialCoordinate");
            if (asset == null) throw new InvalidDataException("Missing original special coordinate rules.");
            PrepareResourceData(asset.text);
            return data;
        }
    }
}
