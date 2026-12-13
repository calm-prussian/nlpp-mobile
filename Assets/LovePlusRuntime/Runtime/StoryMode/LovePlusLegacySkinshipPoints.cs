using System;

namespace LovePlus.Scenario
{
    // Old interaction child+4/+6/+8/+a, not Renewal's touch gauge.
    // 55fa80 changes these values; 55ff10 clears a selected mode.
    public sealed class LovePlusLegacySkinshipPoints
    {
        public short First { get; private set; }
        public short Second { get; private set; }
        public sbyte Signed { get; private set; }
        public short Reserve { get; private set; }
        public float Scale { get; set; } = 1;
        public byte FirstGrade { get; private set; } = 1;
        public byte SecondGrade { get; private set; } = 1;
        public byte PreviousFirstGrade { get; private set; } = 1;
        public byte PreviousSecondGrade { get; private set; } = 1;

        public LovePlusLegacySkinshipPoints() { }

        // The original state is transient. This constructor supports an actual
        // captured old-owner state, including signed values, without save keys.
        public LovePlusLegacySkinshipPoints(short first, short second, sbyte signed,
            short reserve, float scale, byte firstGrade, byte secondGrade)
        {
            First = first; Second = second; Signed = signed; Reserve = reserve; Scale = scale;
            FirstGrade = firstGrade; SecondGrade = secondGrade;
        }

        public int Read(uint mode, bool dateSkill24) => LovePlusLoverSkinshipModePoints.Read(
            mode, First, Second, Signed, dateSkill24);

        public int KissCount(bool dateSkill24) => (Read(1, dateSkill24) + Read(2, dateSkill24) + Reserve) / 100;

        public uint Apply(uint mode, short rawDelta, bool dateSkill24) =>
            ApplyWithSkillQuery(mode, rawDelta, () => dateSkill24);

        public uint ApplyWithSkillQuery(uint mode, short rawDelta, Func<bool> dateSkill24)
        {
            var delta = (short)(int)((double)(rawDelta * Scale) + 0.99);
            delta = (short)Math.Max(-511, Math.Min(511, (int)delta));
            if (mode == 1 || mode == 2)
            {
                var current = mode == 1 ? First : Second;
                if (current > 127 && delta > 0)
                    delta = (short)Math.Max(1, Math.Min(511, (int)(delta * 0.5f)));
                var sum = Math.Max(-511, Math.Min(511, (int)unchecked((short)(current + delta))));
                var other = mode == 1 ? Second : First;
                var excess = 0;
                if (sum < 0)
                {
                    excess = -sum;
                    sum = 0;
                }
                if (mode == 1) First = (short)sum; else Second = (short)sum;
                if (excess == 0)
                {
                    //55fa80 reaches72fba0 only in nonnegative mode1/2
                    //branches. Signed/invalid modes never query Date skills.
                    var skill = dateSkill24();
                    excess = Math.Max(0, (int)unchecked((short)(Read(1, skill) + Read(2, skill) + Reserve - 511)));
                }
                if (excess > 0)
                {
                    if (excess < other) other = unchecked((short)(other - excess));
                    else
                    {
                        Reserve = (short)Math.Max(0, Math.Min(511, (int)unchecked((short)(Reserve - (excess - other)))));
                        other = 0;
                    }
                }
                if (mode == 1)
                {
                    Second = other; PreviousFirstGrade = FirstGrade;
                    FirstGrade = (byte)Math.Max(1, Math.Min(5, (int)(byte)(First / 100 + 1)));
                }
                else
                {
                    First = other; PreviousSecondGrade = SecondGrade;
                    SecondGrade = (byte)Math.Max(1, Math.Min(5, (int)(byte)(Second / 100 + 1)));
                }
            }
            else if (mode == 3 || mode == 4)
            {
                if (mode == 4) delta = unchecked((short)-delta);
                Signed = (sbyte)Math.Max(-127, Math.Min(127, (int)unchecked((short)(delta + Signed))));
            }
            return 1;
        }

        public void ApplyReserve(int rawDelta, bool dateSkill24, bool boosted)
        {
            if (boosted) rawDelta = unchecked(rawDelta * 150) / 100;
            var delta = Math.Max(-511, Math.Min(511, (int)unchecked((short)(int)((double)(rawDelta * Scale) + .99))));
            if (Reserve > 255 && delta > 0) delta = Math.Max(1, Math.Min(511, (int)(delta * .5f)));
            var sum = Math.Max(-511, Math.Min(511, (int)unchecked((short)(Reserve + delta))));
            var excess = 0;
            if (sum < 0) { excess = -sum; Reserve = 0; }
            else
            {
                Reserve = (short)sum;
                excess = Math.Max(0, (int)unchecked((short)(Read(1, dateSkill24) + Read(2, dateSkill24) + Reserve - 511)));
            }
            if (excess <= 0) return;
            if (Second < First)
            {
                if (excess < Second) Second -= (short)excess;
                else { First = (short)Math.Max(0, Math.Min(511, (int)unchecked((short)(First - (excess - Second))))); Second = 0; }
            }
            else if (First <= excess)
            { Second = (short)Math.Max(0, Math.Min(511, (int)unchecked((short)(Second - (excess - First))))); First = 0; }
            else First -= (short)excess;
        }

        public void SetReserve(short value, bool dateSkill24 = false)
        {
            var target = Math.Max(-511, Math.Min(511, (int)unchecked((short)(int)((double)(value * Scale) + .99))));
            ApplyReserve(target - Reserve, dateSkill24, false);
        }

        public void ResetAfterKiss()
        {
            First = Second = Reserve = 0; Signed = 0;
            PreviousFirstGrade = FirstGrade; PreviousSecondGrade = SecondGrade;
            FirstGrade = SecondGrade = 1;
        }

        public void Clear(uint mode)
        {
            if (mode == 1) First = 0;
            else if (mode == 2) Second = 0;
            else if (mode == 3 && Signed > 0 || mode == 4 && Signed < 0) Signed = 0;
        }
    }
}
