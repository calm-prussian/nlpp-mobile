using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>TitleGirl 3c7518 -> 419320(context8) -> 41c01c.</summary>
    public static partial class LovePlusTitleLoverCoordinate
    {
        private sealed class Setter
        {
            public readonly int Girl, Selector, Variant;
            public readonly int? Style;
            public readonly int[] Effects, Seen;
            public Setter(int girl, int selector, int variant, int? style, int[] effects, int[] seen)
            { Girl = girl; Selector = selector; Variant = variant; Style = style; Effects = effects; Seen = seen; }
        }
        private sealed class Morning
        {
            public readonly int Girl, Selector;
            public readonly int[] Variants;
            public Morning(int girl, int selector, int[] variants) { Girl = girl; Selector = selector; Variants = variants; }
        }
        public sealed class Prepared
        {
            public LovePlusLoverAppearanceState Owner;
            public LovePlusLoverFashionRelationship Relationship;
            public LovePlusLoverMeetingCoordinate.Prepared Outfit;
            public string Branch;
        }

        public static Prepared Prepare(uint girl, DateTime clock, LovePlusPlayerProfile profile,
            DateTime? anniversary, LovePlusLoverModeState lover, ScenarioGameState state,
            byte equipment, int charm, LovePlusTitleSystemState system = null)
        {
            if (girl >= 3 || lover == null || lover.GirlId != girl || !lover.CharacterType.HasValue || !lover.Feeling.HasValue)
                throw new InvalidOperationException("Title requires the selected save's native Lover owner.");
            bool Owns(int item) => lover.Inventory.TryReadSecondaryOwned(item, out var owned) ? owned :
                throw new NotSupportedException("Title clothing inventory is unavailable.");
            return Prepare(girl, clock, profile, anniversary, lover.CharacterType.Value, lover.Feeling.Value,
                lover.Appearance, lover.FashionRelationship, Owns, lover.Inventory.ReadDateAccessoryOwnership,
                state.NextRandom, state, equipment, charm, system?.SpecialClothesAvailable((int)girl) ?? false);
        }

        public static Prepared Prepare(uint girl, DateTime clock, LovePlusPlayerProfile profile, DateTime? anniversary,
            int personality, int feeling, LovePlusLoverAppearanceState source, LovePlusLoverFashionRelationship sourceRelationship,
            Func<int, bool> owns, Func<int, bool> ownsSpecial, Func<uint, uint> random, ScenarioGameState state, byte equipment, int charm, bool rareAvailable = false)
        {
            var owner = source.Copy(); var relationship = sourceRelationship.Copy();
            owner.EnsureInitializedForFashion(girl, (uint)personality);
            bool Owns(int item) => owns(item);
            var calendar = new LovePlusLoverCalendar(profile, anniversary, (int)girl);
            bool Day(int query)
            {
                if (query == 193)
                {
                    var day = LovePlusTitleNativeDocument.Load().Date(clock.Year, 30).days[0];
                    var end = new DateTime(clock.Year, day / 100, day % 100);
                    return clock.Date >= end.AddDays(-6) && clock.Date <= end;
                }
                return calendar.TryIsDay(clock, query, out var yes) && yes;
            }
            var selected = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment).Appearance;
            var initialHair = selected.Hair;
            var saved = owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance();
            Array.Copy(saved.Cloth, selected.Cloth, 4); Array.Copy(saved.Variants, selected.Variants, 4);
            var style = LovePlusLoverDateAccessories.GetBody(girl, saved.Cloth[0])?.style ?? -1; var school = false; var morning = false;
            var context = 8;
            var rare = rareAvailable && Draw(random, 100) < 10;
            var trip = state.ReadU8Flag(0x0400083b) != 0 && state.ReadU8Flag(0x0400083c) != 0;
            string branch;
            var body = -1;
            if (rare)
            {
                branch = "system-special"; context = 25;
                body = new[] {1004,1011,1018}[girl];
                //41d3ec preserves Fashion+56 when no ordinary FSP body record
                //exists. The recursive call inherited this style from41ec18.
                style = Apply(girl, body, 0, selected, owner, style);
                Apply(girl, body + 1, 0, selected, owner);
                Apply(girl, body - 1, 0, selected, owner);
                Apply(girl, body + 2, 0, selected, owner);
            }
            else if (trip)
            {
                branch = "active-trip";
                style = SelectTrip(girl, clock, state, selected, owner);
            }
            else body = SelectSpecial((int)girl, clock, Day, random, out branch);
            if (rare || trip) { }
            else if (body >= 0) style = Apply(girl, body, 0, selected, owner);
            else if (branch == "swimsuit")
            {
                var cache = new LovePlusLoverSwimsuit.Cache();
                LovePlusLoverSwimsuit.Resolve((int)girl, personality,
                    LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                    relationship.flags_84[15] != 0, owner, cache, Owns, random,
                    0, (byte)state.ReadU8Flag(0x04000886), state.ReadBitFlag(0x0400069e) != 0);
                style = LovePlusLoverSwimsuit.Apply(girl, cache, selected, owner);
            }
            else if (clock.Hour < 8)
            {
                branch = "morning"; morning = true;
                var day = clock.DayOfYear - 1 + (int)new DateTime(clock.Year, 1, 1).DayOfWeek;
                if (day != 0) day--;
                var divided = (uint)(((ulong)(uint)day * 0x49249249UL + 0x49249249UL) >> 32);
                var choice = Mornings.Where(value => value.Girl == girl).ToArray()[(divided >> 1) & 1];
                var variants = Enumerable.Range(0, choice.Variants.Length / 2)
                    .Where(index => choice.Variants[index * 2 + 1] < 0 || Owns(choice.Variants[index * 2 + 1]))
                    .Select(index => choice.Variants[index * 2]).ToArray();
                var variant = variants.Length == 0 ? 0 : variants[(divided >> 2) % variants.Length];
                style = Apply(girl, choice.Selector, variant, selected, owner);
                selected.Hair = LovePlusLoverDateHair.Selector((int)girl, owner.hair_210, 1);
            }
            else if (clock.Hour >= 21)
            {
                branch = "nightwear";
                LovePlusLplusNightwear.InitializePortableCache(owner);
                style = LovePlusLplusNightwear.ApplyClothing(selected, (int)girl, 8, clock.Month,
                    personality, owner, Owns, random);
            }
            else if (calendar.IsSchoolHoliday(clock) || clock.Hour >= 15 || clock.DayOfWeek == DayOfWeek.Saturday && clock.Hour >= 12)
            {
                branch = "casual";
                if (saved.Cloth[0] >= 0) style = LovePlusLoverDateAccessories.GetBody(girl, saved.Cloth[0])?.style ?? -1;
                else
                {
                    var clothes = LovePlusLoverDateClothing.ResolveCasual((int)girl, clock.Month, personality, owner, Owns,
                        random, () => throw new NotSupportedException("Title casual school fallback is unavailable."));
                    Array.Copy(clothes.Selectors, selected.Cloth, 4); Array.Copy(clothes.Variants, selected.Variants, 4);
                    style = clothes.BodyStyle;
                }
            }
            else
            {
                branch = "school"; school = true;
                style = LovePlusLoverMeetingCoordinate.SelectTitleSchool(girl, clock, personality, equipment, selected, owner, Owns, false);
            }
            // Query47's second random branch selects the tennis/work uniform and
            // sets the same school-accessory guard as 41d0f4.
            if (branch == "work-uniform") school = true;
            //419320 retains the saved accessory descriptor during an active
            //trip; regenerating it consumes an extra random draw and can change
            //accessories on every return to Title. 41bb48 also requests the
            //Atami event hair before body-specific hair is resolved.
            //The outer context8 allocates Fashion+44 before recursively entering
            //context25 (419320 case8). The recursive call therefore also restores
            //that descriptor instead of generating ordinary accessories.
            var atamiHair = !rare && trip && state.ReadU8Flag(0x0400083b) == 1 &&
                (state.ReadU8Flag(0x04000886) == 0 || state.ReadBitFlag(0x0400069e) != 0);
            var result = LovePlusLoverDateCoordinate.Complete(girl, context, selected, initialHair, style, clock.Month,
                personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, 0, -1, owner, Owns, ownsSpecial, random, temporary: trip || rare ? saved : null,
                school: school, swimEventHair: atamiHair, specialEvent: state.ReadU8Flag(0x0400083b) != 0);
            var casual = saved.Copy();
            if (branch == "casual")
            {
                Array.Copy(selected.Cloth, casual.Cloth, 4);
                Array.Copy(selected.Variants, casual.Variants, 4);
            }
            if (!school && !morning) casual.CopyItemsFrom(result.SnapshotItems);
            owner.casual_descriptor_0c = casual.Copy();
            return new Prepared { Owner = owner, Relationship = relationship, Branch = branch,
                Outfit = new LovePlusLoverMeetingCoordinate.Prepared { Visible = result.Appearance, Casual = casual,
                    BodyStyle = style, Context = context, Coordinate = result } };
        }

        private static int SelectTrip(uint girl, DateTime clock, ScenarioGameState state,
            LovePlusCoordinateAppearance selected, LovePlusLoverAppearanceState owner)
        {
            var kind = (int)state.ReadU8Flag(0x0400083b);
            var day = state.ReadU8Flag(0x0400083c) == 1 ? 0 : 1;
            var month = clock.Month;
            var variant = (int)(state.ReadU8Flag((uint)(0x04000885 + kind)) & 1);
            int selector;
            if (kind == 1)
            {
                if (month < 3 || month == 12)
                { selector = new[] {389,405,420}[girl] + day; Apply(girl, new[] {391,407,422}[girl], 0, selected, owner); }
                else if (month < 6) selector = new[] {945,962,979}[girl] + day;
                else if (month < 9) { selector = new[] {385,401,416}[girl] + day; variant = 0; }
                else selector = new[] {387,403,418}[girl] + day;
            }
            else if (kind == 2) selector = (month >= 5 && month <= 8 ? new[] {947,964,981} : new[] {953,970,987})[girl] + day;
            else if (kind == 3) selector = (month >= 6 && month <= 9 ? new[] {949,966,983} : new[] {955,972,989})[girl] + day;
            else throw new InvalidOperationException("Original Title trip kind is outside1..3.");
            //70d47c hour categories0/1/5/6 = before8 and from18. Title's
            //fourth argument1 enables hotel nightwear (departure uses0).
            if (clock.Hour < 8 || clock.Hour >= 18)
            {
                selector = (month >= 6 && month <= 9 ?
                    kind == 1 ? new[] {397,413,428} : kind == 2 ? new[] {957,974,991} : new[] {958,975,992} :
                    kind == 1 ? new[] {959,976,993} : kind == 2 ? new[] {960,977,994} : new[] {961,978,995})[girl];
                variant = 0;
            }
            return Apply(girl, selector, variant, selected, owner);
        }

        // Query precedence is the instruction order in41c01c, not a holiday
        // name/date heuristic. Tables are extracted from the verified binary.
        internal static int SelectSpecial(int girl, DateTime clock, Func<int, bool> day, Func<uint, uint> random, out string branch)
        {
            branch = "special";
            if (day(74)) return Birthdays[girl][Draw(random, 2)];
            if (day(75)) return Tables[11][girl];
            if (day(girl)) return Tables[4][girl];
            if (day(112)) return Tables[Draw(random, 2)][girl];
            if (day(34) || day(12)) return Tables[0][girl];
            if (day(43)) return Tables[Draw(random, 2) == 0 ? 0 : 2][girl];
            if (day(47))
            {
                if (Draw(random, 2) == 0) return Tables[6][girl];
                branch = "work-uniform";
                return (clock.Month == 12 || clock.Month <= 2 ? new[]{115,196,281} : new[]{107,188,273})[girl];
            }
            if (day(122) || day(137) || day(138) || day(26) || day(23)) return Tables[3][girl];
            if (day(40) || day(41)) return Tables[5][girl];
            if (day(50)) { branch = "swimsuit"; return -1; }
            if (day(57)) return Tables[2][girl];
            if (day(60)) return Tables[7][girl];
            if (day(193)) return Tables[Draw(random, 2) == 0 ? 8 : 9][girl];
            if (day(10))
            {
                var choice = -1;
                for (var attempt = 0; attempt < 30 && choice < 0; attempt++) choice = Valentines[girl][Draw(random, 8)];
                return choice < 0 ? Valentines[girl][0] : choice;
            }
            if (day(13)) return Tables[10][girl];
            branch = "ordinary"; return -1;
        }
        private static int Apply(uint girl, int selector, int variant, LovePlusCoordinateAppearance selected, LovePlusLoverAppearanceState owner, int priorStyle = -1)
        {
            var setter = Setters.Single(value => value.Girl == girl && value.Selector == selector && value.Variant == variant);
            for (var index = 0; index < setter.Effects.Length; index += 3)
            { var slot = setter.Effects[index]; selected.Cloth[slot] = setter.Effects[index + 1]; selected.Variants[slot] = (uint)setter.Effects[index + 2]; }
            foreach (var index in setter.Seen) owner.clothing_seen_298[index / 32] |= 1u << (index % 32);
            return setter.Style ?? priorStyle;
        }
        private static int Draw(Func<uint, uint> random, uint count)
        {
            var result = random(count);
            if (result >= count) throw new InvalidOperationException("Title RNG returned an invalid index.");
            return (int)result;
        }
    }
}
