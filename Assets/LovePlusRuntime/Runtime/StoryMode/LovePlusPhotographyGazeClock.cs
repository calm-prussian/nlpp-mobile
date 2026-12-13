using System;
using System.Runtime.CompilerServices;

namespace LovePlus.Scenario
{
    // Clock/counter portion of1866d8's head/eye target state machines. The
    // corresponding geometric target commands remain owned by presentation.
    public static class LovePlusPhotographyGazeClock
    {
        public static void Advance(ref int headState, ref float headTimer, ref int eyeState,
            ref float eyeTimer, ref uint counter, float seconds)
        {
            if (seconds < 0 || float.IsNaN(seconds) || float.IsInfinity(seconds))
                throw new ArgumentOutOfRangeException(nameof(seconds));
            AdvanceOne(ref headState, ref headTimer, ref counter, seconds, false);
            AdvanceOne(ref eyeState, ref eyeTimer, ref counter, seconds, true);
        }

        private static void AdvanceOne(ref int state, ref float timer, ref uint counter, float seconds, bool eyes)
        {
            switch (state)
            {
                case 0: state = 10; break;
                case 10: state = 19; break;
                case 20: state = 29; break;
                case 30: state = 39; break;
                case 40:
                    if (!eyes) counter = unchecked(counter + 1);
                    timer = 1; state = 41; break;
                case 41:
                    timer = F(timer - seconds);
                    if (timer < 0) { timer = 1; state = 42; }
                    break;
                case 42:
                    timer = F(timer - seconds);
                    if (timer < 0) state = 49;
                    break;
                case 50: state = 59; break;
                case 60: state = 69; break;
                case 70:
                    if (eyes) state = 79;
                    else { timer = 2; state = 71; }
                    break;
                case 71:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) { timer = NextWait(ref counter); state = 72; }
                    }
                    break;
                case 72:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) state = 70;
                    }
                    break;
                case 80: state = 89; break;
                case 90: timer = 2; state = 91; break;
                case 91:
                    timer = F(timer - seconds);
                    if (timer < 0) { timer = NextWait(ref counter); state = 92; }
                    break;
                case 92:
                    timer = F(timer - seconds);
                    if (timer < 0) state = 90;
                    break;
                case 100:
                    if (!eyes) { timer = .5f; state = 101; }
                    break;
                case 101:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) state = 109;
                    }
                    break;
                case 110:
                    if (!eyes) state = 119;
                    break;
                case 120:
                    if (!eyes) { timer = 2; state = 121; }
                    break;
                case 121:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) { timer = NextWait(ref counter); state = 122; }
                    }
                    break;
                case 122:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) state = 120;
                    }
                    break;
                case 130:
                    if (!eyes) { timer = 2; state = 131; }
                    break;
                case 131:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) { timer = NextWait(ref counter); state = 132; }
                    }
                    break;
                case 132:
                    if (!eyes)
                    {
                        timer = F(timer - seconds);
                        if (timer < 0) state = 130;
                    }
                    break;
            }
        }
        private static float NextWait(ref uint counter)
        {
            var result = counter % 6 + 3;
            counter = unchecked(counter + 1);
            return result;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float F(float value) => BitConverter.Int32BitsToSingle(BitConverter.SingleToInt32Bits(value));
    }
}
