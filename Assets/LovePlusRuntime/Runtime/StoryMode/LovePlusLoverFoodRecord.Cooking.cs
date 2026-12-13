using System;

namespace LovePlus.Scenario
{
    public static partial class LovePlusLoverFoodRecord
    {
        internal static uint FoodGenre(uint food) => SkillGenres[food < SkillGenres.Length ? (int)food : 0];
        internal static uint ElementGenre(uint element) => CookingElementGenres[element < CookingElementGenres.Length ? (int)element : 0];

        public static uint SelectBreakfast(ScenarioGameState state, uint genre, int month, Func<uint, uint> nextRandom = null)
        {
            var foods = (uint[])BreakfastPools[LovePlusLoverShopCatalog.Season(month)].Clone();
            for (var i = 0; i < foods.Length; i++)
            {
                var other = (int)(nextRandom ?? state.NextRandom)((uint)foods.Length);
                var value = foods[i]; foods[i] = foods[other]; foods[other] = value;
            }
            if (genre == uint.MaxValue)
            {
                if (foods.Length == 0) throw new InvalidOperationException("Original breakfast table has no first row.");
                return foods[0];
            }
            foreach (var food in foods) if (FoodGenre(food) > 1 || FoodGenre(food) == genre) return food;
            return 213;
        }

        //262934: explicit recipe award uses the same recipe count notification
        //as meal learning, without incrementing the learning experience.
        public static void AwardRecipe(ScenarioGameState state, uint recipe, byte month, byte day)
            => AwardRecipe(state, state, recipe, month, day);

        public static void AwardRecipe(ScenarioGameState bits, ScenarioGameState bytes, uint recipe, byte month, byte day)
        {
            //262934 returns without reading or writing if either original
            //Process+78 Bit or+7c U8 pointer is NULL.
            if (bits == null || bytes == null) return;
            var flag = unchecked(recipe + 0x0400004e);
            var valid = LovePlusSharedFlagCommands.ContainsBitFlag(flag);
            if (valid && bits.ReadBitFlag(flag) != 0) return;
            if (valid) bits.WriteBitFlag(flag, 1);
            var count = 0;
            for (var f = 0x0400004fu; f < 0x040000b9; f++) if (bits.ReadBitFlag(f) != 0) count++;
            if (count != 0 && count % 5 == 0)
            { bits.WriteBitFlag(0x040000fe, 1); bits.WriteBitFlag(0x040000fa, 1); }
            //An out-of-bank target still follows the original count/date path;
            //do not turn the setter's no-op into a whole-command early return.
            SetByte(bytes, 0x0400022d, recipe); SetByte(bytes, 0x0400022f, month); SetByte(bytes, 0x04000230, day);
        }
        public static void RecordFeeding(ScenarioGameState state, bool success, bool fromHer)
            => RecordFeeding(state, state, success, fromHer);
        public static void RecordFeeding(ScenarioGameState bits, ScenarioGameState bytes, bool success, bool fromHer)
        {
            bits.WriteBitFlag(0x040000ef, success ? 1u : 0u);
            for (var flag = 0x04000136u; flag > 0x04000123u; flag -= 2)
                bits.WriteBitFlag(flag + 1, bits.ReadBitFlag(flag));
            bits.WriteBitFlag(0x04000124, success ? 1u : 0u);
            if (success) Add(bytes, fromHer ? 0x04000028u : 0x04000027u, 1);
        }
        public static void RecordObento(ScenarioGameState state, uint packed, uint progressDay)
            => RecordObento(state, state, state, packed, progressDay);
        public static void RecordObento(ScenarioGameState bits, ScenarioGameState bytes,
            ScenarioGameState time, uint packed, uint progressDay)
        {
            var first = packed & 0x7f; var second = (packed & 0x3fff) >> 7; var main = (packed & 0xfffff) >> 14;
            //Keep the native seven-bit comparison, even though0xf7 cannot occur.
            if (first == 0xf7 || second == 0xf7) bits.WriteBitFlag(0x04000138, 1);
            if (main + 180 > 185)
            {
                LovePlusFriendTimeFlags.SetDeadline(time ?? throw new NotSupportedException("Advanced obento requires the original TIME owner."), 0x04000007, unchecked(progressDay + 10), 5, 0);
                LovePlusFriendTimeFlags.SetDeadline(time ?? throw new NotSupportedException("Advanced obento requires the original TIME owner."), 0x04000008, unchecked(progressDay + 3), 5, 0);
                if (main >= 6 && main <= 18) Add(bytes, main + 0x040001ee, 1);
            }
            SetByte(bytes, 0x04000201, main); SetByte(bytes, 0x04000202, second); SetByte(bytes, 0x04000203, first);
            Add(bytes, 0x04000208, 1);
            foreach (var element in new[] { main + 180, second + 199, first + 199 })
                Add(bytes, unchecked(0x0400020au + ElementGenre(element)), 1);
        }
        public static void RecordHomeCooking(ScenarioGameState state, uint food, uint result, byte rating, byte month, byte day)
            => RecordHomeCooking(state, state, food, result, rating, month, day);
        public static void RecordHomeCooking(ScenarioGameState bits, ScenarioGameState bytes,
            uint food, uint result, byte rating, byte month, byte day)
        {
            var recipe = (int)LovePlusLoverFoodElementQueries.Query(1084, 1, food, 0, true);
            if (recipe <= 0 || recipe >= 135) return;
            if (unchecked((int)result) > 1) SetByte(bytes, 0x0400022c, (uint)recipe);
            if (unchecked((int)food) < 601)
            {
                if (bytes.ReadU8Flag(unchecked(food + 0x04000248)) == 0)
                {
                    SetByte(bytes, unchecked(food + 0x04000248), month); SetByte(bytes, unchecked(food + 0x040004a0), day);
                    bits.WriteBitFlag(unchecked(food + 0x040003a5), 1); bits.WriteBitFlag(0x04000699, 1);
                    SetByte(bytes, unchecked(food + 0x040006f9), result);
                }
            }
            else if (food < 631 && bytes.ReadU8Flag(food + 0x040005f0) == 0)
            {
                SetByte(bytes, food + 0x040005f0, month); SetByte(bytes, food + 0x0400060e, day);
                bits.WriteBitFlag(food + 0x04000409, 1); bits.WriteBitFlag(0x04000699, 1);
            }
            for (var flag = 0x040007f7u; flag > 0x040007e4; flag--) SetByte(bytes, flag + 1, bytes.ReadU8Flag(flag));
            SetByte(bytes, 0x040007e5, (uint)recipe);
            for (var flag = 0x0400080bu; flag > 0x040007f8; flag--) SetByte(bytes, flag + 1, bytes.ReadU8Flag(flag));
            SetByte(bytes, 0x040007f9, rating);
            Add(bytes, unchecked(FoodGenre(food) + 0x0400020a), 1);
            SetByte(bytes, 0x0400022e, (uint)recipe); SetByte(bytes, 0x040006f9, rating);
            for (var genre = 0; genre < 5; genre++)
                if (Rating(bytes, genre) == 5)
                    for (var flag = 0x040007f9u; flag < 0x0400080d; flag++)
                        if (bytes.ReadU8Flag(flag) > 4) SetByte(bytes, 0x0400022b, bytes.ReadU8Flag(flag - 20));
        }
    }
}
