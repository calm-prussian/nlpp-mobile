using System;
using System.Linq;

namespace LovePlus.Scenario
{
    /// <summary>Task74's419320 context0/1, using its isolated Lover/Fashion owners.</summary>
    public static partial class LovePlusLoverMeetingCoordinate
    {
        private sealed class Setter
        {
            public readonly int Girl, Selector, Style;
            public readonly int[] Effects, Seen;
            public Setter(int girl, int selector, int style, int[] effects, int[] seen)
            { Girl = girl; Selector = selector; Style = style; Effects = effects; Seen = seen; }
        }
        public sealed class Prepared
        {
            public LovePlusCoordinateAppearance Visible, Casual;
            public int BodyStyle, Context;
            public LovePlusLoverDateCoordinate.Result Coordinate;
        }
        public static Prepared Prepare(uint girl, int context, DateTime clock, int background,
            int personality, int feeling, LovePlusLoverAppearanceState owner,
            LovePlusLoverFashionRelationship relationship, Func<int, bool> owns,
            Func<int, bool> ownsSpecial, Func<uint, uint> random, byte equipment, int charm,
            ScenarioGameState state, bool schoolHoliday = false, LovePlusCoordinateAppearance previousCasual = null, bool specialEvent = false,
            byte activityMode = 0, sbyte suntanOverride = -1, byte overrideStrength = 0, LovePlusCoordinateAppearance temporary = null)
        {
            if (girl >= 3 || (context != 0 && context != 1)) throw new ArgumentOutOfRangeException();
            if (owner == null || relationship == null || state == null) throw new ArgumentNullException();
            owner.EnsureInitializedForFashion(girl, (uint)personality);
            var ordinary = LovePlusLoverOrdinaryAppearance.Rebuild(girl, owner, relationship, equipment,suntanOverride,overrideStrength);
            var selected = ordinary.Appearance;
            //419320 constructs+44 even when its saved descriptor is empty;
            //41ec18 prefers actual+40 clothes/hair/color over+44 when active.
            var entryCasual = previousCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance();
            if (temporary != null)
            {
                Array.Copy(temporary.Cloth, selected.Cloth, 4); Array.Copy(temporary.Variants, selected.Variants, 4);
                selected.Hair = temporary.Hair;
                selected.Color = (uint[])temporary.Color.Clone();
                selected.ColorKind = temporary.ColorKind;
            }
            else
            {
                Array.Copy(entryCasual.Cloth, selected.Cloth, 4); Array.Copy(entryCasual.Variants, selected.Variants, 4);
            }
            var initialHair = selected.Hair;
            var school = context == 1; var direct = -1;
            if (context == 0)
            {
                var route = LovePlusNativeLocationCoordinate.Resolve(girl, background,
                    clock.Month == 12 || clock.Month <= 2, clock.Hour);
                school = route.DelegateContext == 1 && (!schoolHoliday || AlwaysSchool.Contains(LovePlusNativeLocationCoordinate.NormalizeBackground(background)));
                if (route.DelegateContext == 0)
                {
                    direct = unchecked((short)route.Assignments.First(value => value.Slot == 0).Selector);
                    if (girl == 0 && direct == 106 && state.ReadBitFlag(0x94001ddb) != 0 &&
                        ((owner.flags_20c & 0x40) == 0 || LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling) == 4)) direct = 487;
                    if (girl == 2 && direct == 252 && state.ReadU8Flag(0x03000016) != 0) direct = 617;
                    if (route.HairField02.HasValue)
                        selected.Hair = LovePlusLoverDateHair.Selector((int)girl, owner.hair_210, (int)route.HairField02.Value);
                    school = direct != 398 && direct != 163 && direct != 429;
                }
            }
            var bodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style ?? -1;
            if (direct >= 0) bodyStyle = SetBody(girl, direct, selected, owner);
            else if (school)
            {
                var kind = clock.Month >= 6 && clock.Month <= 9 ? 0 : clock.Month >= 4 && clock.Month <= 10 ? 1 : 2;
                // 0x4209e8: activityMode == 1 (Capsule/Youth) forces plain winter uniform (kind 1),
                // matching (owner.flags_20c & 2) != 0.
                if (kind == 2 && ((owner.flags_20c & 2) != 0 || activityMode == 1)) kind = 1;
                var selector = SchoolBody(girl, kind, equipment, personality);
                bodyStyle = SetBody(girl, selector, selected, owner);
                if (clock.Month <= 2 || clock.Month == 12) SetBody(girl, new[]{81,166,246}[girl], selected, owner);
                else { selected.Cloth[3] = -1; selected.Variants[3] = 0;
                    if (selected.Cloth[0] == -1) selected.Cloth[0] = selected.Cloth[1] == -1 ? new[]{77,160,242}[girl] : new[]{116,197,282}[girl]; }
                SelectDisplay(owner, owns, state.ReadU8Flag(0x0400083b) != 0);
            }
            else
            {
                var cached = previousCasual ?? owner.casual_descriptor_0c;
                if (cached != null && cached.Cloth[0] >= 0)
                {
                    Array.Copy(cached.Cloth, selected.Cloth, 4); Array.Copy(cached.Variants, selected.Variants, 4);
                    bodyStyle = LovePlusLoverDateAccessories.GetBody(girl, selected.Cloth[0])?.style ?? -1;
                }
                else
                {
                    var clothes = LovePlusLoverDateClothing.ResolveCasual((int)girl, clock.Month, personality,
                        owner, owns, random, () => ResolveSchoolFallback(girl, clock.Month, personality, equipment, owner));
                    Array.Copy(clothes.Selectors, selected.Cloth, 4); Array.Copy(clothes.Variants, selected.Variants, 4);
                    bodyStyle = clothes.BodyStyle;
                }
            }
            var result = LovePlusLoverDateCoordinate.Complete(girl, context, selected, initialHair, bodyStyle,
                clock.Month, personality, LovePlusFriendModeNativeRules.GirlFeelingFiveLevel(personality, feeling),
                charm, activityMode, background, owner, owns, ownsSpecial, random, temporary ?? previousCasual, school, specialEvent: specialEvent);
            //Context0/1 do not overwrite the casual clothing descriptor. Only
            //an ordinary (non-school) branch without active+40 replaces its accessory snapshot.
            var casual = (previousCasual ?? owner.casual_descriptor_0c ?? new LovePlusCoordinateAppearance()).Copy();
            if (temporary == null)
            {
                if (!school)
                {
                    if (direct < 0) { Array.Copy(selected.Cloth, casual.Cloth, 4); Array.Copy(selected.Variants, casual.Variants, 4); }
                    casual.CopyItemsFrom(result.SnapshotItems);
                }
                owner.casual_descriptor_0c = casual.Copy();
            }
            else if (!school && direct < 0)
            {
                Array.Copy(selected.Cloth, casual.Cloth, 4); Array.Copy(selected.Variants, casual.Variants, 4);
            }
            result.Temporary = temporary?.Copy();
            return new Prepared { Visible = result.Appearance, Casual = casual, BodyStyle = bodyStyle, Context = context, Coordinate = result };
        }
        // Shared 41d0f4 branch, before 419320's context-specific common tail.
        internal static int SelectTitleSchool(uint girl, DateTime clock, int personality, byte equipment,
            LovePlusCoordinateAppearance selected, LovePlusLoverAppearanceState owner,
            Func<int, bool> owns, bool suppressed)
        {
            var kind = clock.Month >= 6 && clock.Month <= 9 ? 0 : clock.Month >= 4 && clock.Month <= 10 ? 1 : 2;
            if (kind == 2 && (owner.flags_20c & 2) != 0) kind = 1;
            var style = SetBody(girl, SchoolBody(girl, kind, equipment, personality), selected, owner);
            if (clock.Month <= 2 || clock.Month == 12) SetBody(girl, new[] {81,166,246}[girl], selected, owner);
            else
            {
                selected.Cloth[3] = -1; selected.Variants[3] = 0;
                if (selected.Cloth[0] == -1) selected.Cloth[0] = selected.Cloth[1] == -1 ? new[]{77,160,242}[girl] : new[]{116,197,282}[girl];
            }
            SelectDisplay(owner, owns, suppressed);
            return style;
        }

        // Original 41aef0 / 41efcc fallback to school uniform when no private/date
        // clothing candidate survives filtering.
        internal static LovePlusLoverDateClothing.Result ResolveSchoolFallback(
            uint girl, int month, int personality, byte equipment, LovePlusLoverAppearanceState owner)
        {
            var selected = new LovePlusCoordinateAppearance();
            var kind = month >= 6 && month <= 9 ? 0 : month >= 4 && month <= 10 ? 1 : 2;
            if (kind == 2 && (owner.flags_20c & 2) != 0) kind = 1;
            var style = SetBody(girl, SchoolBody(girl, kind, equipment, personality), selected, owner);
            if (month <= 2 || month == 12) SetBody(girl, new[] { 81, 166, 246 }[girl], selected, owner);
            else
            {
                selected.Cloth[3] = -1; selected.Variants[3] = 0;
                if (selected.Cloth[0] == -1)
                    selected.Cloth[0] = selected.Cloth[1] == -1 ? new[] { 77, 160, 242 }[girl] : new[] { 116, 197, 282 }[girl];
            }
            var fallback = new LovePlusLoverDateClothing.Result
            {
                BodyStyle = style,
                UsedSchoolFallback = true
            };
            for (var i = 0; i < 4; i++)
            {
                fallback.Selectors[i] = selected.Cloth[i];
                fallback.Variants[i] = unchecked((byte)selected.Variants[i]);
            }
            return fallback;
        }

        private static int SchoolBody(uint girl, int kind, byte equipment, int personality)
        {
            if (kind < 2)
            {
                if (girl == 0) return kind == 0 ? 78 : 77;
                if (girl == 2) return kind == 0 ? 243 : 242;
                return (equipment == 0 || equipment == 1 ? 164 : 160) + (kind == 0 ? 1 : 0);
            }
            if (girl == 0) return personality == 0 ? 488 : personality == 2 ? 489 : personality == 3 ? 486 : -1;
            if (girl == 1) return personality == 0 ? 552 : personality == 1 ? 553 : personality == 3 ? 550 : -1;
            return personality == 0 ? 618 : personality == 1 ? 619 : personality == 2 ? 616 : -1;
        }
        private static int SetBody(uint girl, int selector, LovePlusCoordinateAppearance selected, LovePlusLoverAppearanceState owner, Setter[] setters = null)
        {
            if (selector < 0) { selected.Cloth[0] = -1; selected.Variants[0] = 0; return -1; }
            var setter = (setters ?? Setters).Single(value => value.Girl == girl && value.Selector == selector);
            for (var i = 0; i < setter.Effects.Length; i += 3)
            { var slot = setter.Effects[i]; selected.Cloth[slot] = setter.Effects[i+1]; selected.Variants[slot] = (uint)setter.Effects[i+2]; }
            if (selector == 81 || selector == 166 || selector == 246)
                if (selected.Cloth[0] == -1) selected.Cloth[0] = selected.Cloth[1] == -1 ? new[]{77,160,242}[girl] : new[]{116,197,282}[girl];
            foreach (var index in setter.Seen) owner.clothing_seen_298[index / 32] |= 1u << (index % 32);
            return setter.Style;
        }
        private static void SelectDisplay(LovePlusLoverAppearanceState owner, Func<int, bool> owns, bool suppressed)
        {
            if (suppressed || owner.display_accessory_330 != -1) return;
            if (!owner.display_accessory_seen_32c.HasValue || !owner.previous_display_accessory_332.HasValue)
                throw new NotSupportedException("Original school display owner is unavailable.");
            var selected = -1; var first = -1;
            for (var i = 0; i < Display.Length; i += 3)
            {
                var selector = Display[i]; var index = Display[i+1]; var item = Display[i+2];
                var seen = index >= 0 && (owner.display_accessory_seen_32c.Value & (1u << (index % 32))) != 0;
                //Both special membership and used check call72d07c in the ROM.
                if (selector == 421 || selector == 436 || selector == 451) { if (!seen) continue; }
                else if (item == 513 || !owns(item)) continue;
                if (!seen) { selected = selector; break; }
                if (first == -1) first = selector;
                if (selected == -1 && owner.previous_display_accessory_332 < selector) selected = selector;
            }
            owner.display_accessory_330 = (short)(selected == -1 ? first : selected);
        }
    }
}
