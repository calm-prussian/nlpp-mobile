using System;

namespace LovePlus.Scenario
{
    /// <summary>ScriptProcess+17c, native747/748/849. One transient mode1
    /// history is shared by nested scripts; it never consumes the game RNG.</summary>
    public sealed class ScenarioUniqueRandom
    {
        private static readonly uint[] Steps = { 1, 3, 7, 11, 13, 17 };
        private uint[] history;
        private int count;
        private uint step, offset;

        public readonly struct Seed
        {
            public readonly DateTime Clock;
            public readonly int BirthMonth, BirthDay;
            public Seed(DateTime clock, int birthMonth, int birthDay)
            {
                if (birthMonth < 1 || birthMonth > 12 || birthDay < 1 ||
                    birthDay > DateTime.DaysInMonth(2000, birthMonth))
                    throw new ArgumentOutOfRangeException(nameof(birthMonth));
                Clock = clock; BirthMonth = birthMonth; BirthDay = birthDay;
            }
        }

        public void Initialize(byte capacity, Seed seed)
        {
            //3a730c: birthday is represented in native year2000. Ordered
            //float additions retain the original conversion before table lookup.
            float value = 20;
            value += seed.BirthMonth; value += seed.BirthDay;
            value += seed.Clock.Year; value += seed.Clock.Day;
            value += seed.Clock.Hour; value += seed.Clock.Minute; value += seed.Clock.Second;
            step = Steps[(uint)value % 10 % 6];
            offset = (uint)(seed.BirthMonth + seed.BirthDay + seed.Clock.Year + seed.Clock.Day + seed.Clock.Hour);
            history = new uint[capacity]; count = 0;
        }

        public uint Next(byte upperBound)
        {
            //4006d0 leaves zero when the ScriptProcess has no shuffle owner.
            if (history == null) return 0;
            if (history.Length == 0)
                throw new NotSupportedException("Original unique-random history has zero capacity.");
            uint limit = upperBound == 0 ? 1u : upperBound;
            //3a718c increments once, not until the two numbers are coprime.
            if (limit == step || limit % step == 0 && limit / step < history.Length) step++;
            var cursor = (byte)(step * count);
            var retries = 0;
            uint result;
            while (true)
            {
                result = unchecked(offset + cursor) % limit;
                var duplicate = false;
                for (var index = 0; index < count; index++)
                    if (history[index] == result) { duplicate = true; break; }
                if (!duplicate || ++retries >= count) break;
                cursor = unchecked((byte)(cursor + 1));
            }
            //The original retains the prefix and overwrites the final entry;
            //it is not a queue that removes the oldest draw.
            if (count >= history.Length) count = history.Length - 1;
            history[count++] = result;
            return result;
        }

        public bool HasOwner => history != null;

        //Publish a fully validated synchronous command's transient owner. This
        //does not merge histories: native3f2608 replaces the old object.
        internal void ReplaceFrom(ScenarioUniqueRandom value)
        {
            history = value.history == null ? null : (uint[])value.history.Clone();
            count = value.count; step = value.step; offset = value.offset;
        }

        public void Clear()
        {
            history = null; count = 0; step = 0; offset = 0;
        }
    }
}
