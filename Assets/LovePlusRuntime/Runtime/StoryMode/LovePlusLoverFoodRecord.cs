using System;

namespace LovePlus.Scenario
{
    // Native260e78 and26445c. All records remain in the caller's scenario clone.
    public static partial class LovePlusLoverFoodRecord
    {
        public static void Record(ScenarioGameState state, uint firstFood, uint secondFood,
            byte month, byte day, short background, uint progressDay)
            => Record(state, state, state, state.NextRandom, firstFood, secondFood,
                month, day, background, progressDay);

        //The original Process stores independent Bit/U8/TIME pointers. The
        //shared RNG belongs to the Process, not whichever flag bank is read.
        public static void Record(ScenarioGameState bits, ScenarioGameState bytes,
            ScenarioGameState time, Func<uint, uint> nextRandom, uint firstFood, uint secondFood,
            byte month, byte day, short background, uint progressDay)
        {
            if (bits == null || bytes == null || nextRandom == null) throw new ArgumentNullException();
            MarkEaten(bits, secondFood); MarkEaten(bits, firstFood);
            if (HasTag(secondFood, 24)) bits.WriteBitFlag(0x040000f9, 1);
            LearnRecipe(bits, bytes, secondFood, month, day); LearnRecipe(bits, bytes, firstFood, month, day);
            var recipe = Recipe(firstFood);
            if (recipe >= 1 && recipe <= 135) Add(bytes, 0x040000afu + (uint)recipe, 3);
            PushHistory(bytes, 0x0400014b, firstFood);
            PushHistory(bytes, 0x04000173, secondFood);
            PushHistory(bytes, 0x0400019b, (uint)(month | day << 8));
            PushHistory(bytes, 0x040001c3, unchecked((ushort)background));
            if (HasTag(secondFood, 11)) { Add(bytes, 0x04000204, 1); Add(bytes, 0x04000207, 1); }
            if (HasTag(secondFood, 16)) Add(bytes, 0x04000205, 1);
            if (HasTag(secondFood, 24))
            {
                Add(bytes, 0x04000205, 1); Add(bytes, 0x04000206, 1);
                LovePlusFriendTimeFlags.SetDeadline(time ?? throw new NotSupportedException("Meal tag24 requires the original TIME owner."), 0x04000012,
                    unchecked(progressDay + nextRandom(11) + 15), 5, 0);
            }
            if (HasTag(secondFood, 13)) Add(bytes, 0x04000209, 1);
            if (unchecked((int)secondFood) > 235)
            {
                var ordinary = unchecked((int)(secondFood - 1)) < 600;
                var monthFlag = unchecked(secondFood + (ordinary ? 0x04000248u : 0x040005f0u));
                if (bytes.ReadU8Flag(monthFlag) == 0)
                {
                    SetByte(bytes, monthFlag, month);
                    SetByte(bytes, unchecked(secondFood + (ordinary ? 0x040004a0u : 0x0400060eu)), day);
                    var visitedFlag = unchecked(secondFood + (ordinary ? 0x040003a5u : 0x04000409u));
                    //25c33c rejects indices beyond the real bank7abb64 count0x6a1.
                    if (visitedFlag >= 0x04000000 && visitedFlag < 0x040006a1) bits.WriteBitFlag(visitedFlag, 1);
                    bits.WriteBitFlag(0x04000699, 1);
                }
            }
        }

        // Original 262de0/262a5c resolve the food element's genre, then
        // 25c97c clamps signed skill increments to [0,128], not byte max255.
        public static void AddSkillByFood(ScenarioGameState state, uint food, int increment)
        {
            //25d980 maps an out-of-range foodset to row0 before262388.
            var genre = SkillGenres[food < SkillGenres.Length ? (int)food : 0];
            AddSkillByGenre(state, genre, increment);
        }

        public static void AddSkillByGenre(ScenarioGameState state, uint genre, int increment)
        {
            if (state == null) throw new ArgumentNullException(nameof(state));
            if (genre >= 5) return;
            var flag = 0x04000137u + genre;
            var value = unchecked((int)state.ReadU8Flag(flag) + increment);
            state.WriteU8Flag(flag, (uint)Math.Max(0, Math.Min(128, value)));
        }

        public static bool HasTag(uint food, int tag) => food < TagMasks.Length &&
            tag >= 0 && tag < 31 && (TagMasks[food] & (1 << tag)) != 0;
        public static int Recipe(uint food) => Recipes[food < Recipes.Length ? food : 0];
        private static void MarkEaten(ScenarioGameState state, uint food)
        {
            if (food >= 1 && food <= 600) state.WriteBitFlag(food + 0x0400013c, 1);
            else if (food >= 601 && food <= 630) state.WriteBitFlag(food + 0x040003eb, 1);
        }
        private static void PushHistory(ScenarioGameState state, uint first, uint value)
        {
            for (var offset = 36u; ; offset -= 2)
            {
                SetByte(state, first + offset + 2, state.ReadU8Flag(first + offset));
                SetByte(state, first + offset + 3, state.ReadU8Flag(first + offset + 1));
                if (offset == 0) break;
            }
            SetByte(state, first, value); SetByte(state, first + 1, value >> 8);
        }
        private static void LearnRecipe(ScenarioGameState bits, ScenarioGameState bytes, uint food, byte month, byte day)
        {
            var recipe = Recipe(food);
            if (recipe <= 0) return;
            var genre = Genres[recipe];
            var rating = Rating(bytes, genre);
            var gain = rating == 0 ? 1 : rating == 5 ? 5 : 2;
            for (var i = 0; i < 15; i++)
                if (i % 5 == genre && bytes.ReadU8Flag(0x0400013cu + (uint)i) != 0)
                    gain += rating < 5 ? (i < 5 ? 2 : 1) : (i < 5 ? 4 : i < 10 ? 3 : 2);
            for (var i = 0; i < 15; i++)
            {
                var flag = 0x0400013cu + (uint)i;
                if (bytes.ReadU8Flag(flag) != 0) Add(bytes, flag, -1);
            }
            Add(bytes, 0x04000028u + (uint)recipe, gain);
            if (bytes.ReadU8Flag(0x04000028u + (uint)recipe) <= 9 ||
                bits.ReadBitFlag(0x0400004eu + (uint)recipe) != 0) return;
            bits.WriteBitFlag(0x0400004eu + (uint)recipe, 1);
            var count = 0;
            for (var flag = 0x0400004fu; flag < 0x040000b9u; flag++) if (bits.ReadBitFlag(flag) != 0) count++;
            if (count != 0 && count % 5 == 0) { bits.WriteBitFlag(0x040000fe, 1); bits.WriteBitFlag(0x040000fa, 1); }
            SetByte(bytes, 0x0400022d, (uint)recipe);
            SetByte(bytes, 0x0400022f, month); SetByte(bytes, 0x04000230, day);
        }
        // Native2616c8 mode1, normal game configuration (debug cooking override off).
        public static int Rating(ScenarioGameState state, int genre)
        {
            if (genre < 0 || genre >= 5) throw new InvalidOperationException("Unknown native food genre.");
            var values = new float[5]; var sum = 0f; var min = 255f; var max = 0f;
            for (var i = 0; i < 5; i++)
            {
                values[i] = state.ReadU8Flag(0x04000137u + (uint)i); sum += values[i];
                min = Math.Min(min, values[i]); max = Math.Max(max, values[i]);
            }
            var mean = sum * 0.2f; var variance = 0f;
            for (var i = 0; i < 5; i++) variance += (values[i] - mean) * (values[i] - mean);
            var deviation = (float)Math.Sqrt(variance * 0.2f);
            if (deviation < 0.0001f) deviation = 1f;
            var scale = (int)Math.Min(40f, max - min) / 4;
            var score = (values[genre] - mean) * scale / deviation + (40f + mean * 20f * (1f / 127f));
            return score < 46f ? 0 : score <= 55f ? 2 : 5;
        }
        private static void SetByte(ScenarioGameState state, uint flag, uint value)
        { if (LovePlusFriendByteFlagTable.Contains(flag)) state.WriteU8Flag(flag, value); }
        private static void Add(ScenarioGameState state, uint flag, int value)
        { SetByte(state, flag, (uint)Math.Max(0, Math.Min(255, unchecked((int)state.ReadU8Flag(flag) + value)))); }
    }
}
