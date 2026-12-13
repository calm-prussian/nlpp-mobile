using System;

namespace LovePlus.Scenario
{
    // Actual1ce0bc baseline timer branch. The returned motion is dispatched by
    // the caller with blend1000 and loop0 before publishing this transient owner.
    public static class LovePlusPhotographyBaseline
    {
        public static int? Select(int pose, byte awareness, int reaction,
            bool clearDelay, ref short previousMotion, ref float delay, ref uint counter)
        {
            if (pose < 0 || pose > 9) throw new ArgumentOutOfRangeException(nameof(pose));
            if (clearDelay) delay = 0;
            if (Math.Abs(delay) > (Math.Abs(delay) + 1) * 1.1920929e-7f) return null;
            short first, alternate;
            if (pose == 6 || pose == 7)
                first = alternate = (short)(awareness == 2 ? 1357 : 1356);
            else
            {
                first = 530; alternate = 692;
                switch (reaction)
                {
                    case 0: first = 533; alternate = 545; break;
                    case 2: alternate = 563; break;
                    case 3: case 4: first = 542; alternate = 548; break;
                }
            }
            var selected = previousMotion == first ? alternate : first;
            previousMotion = selected;
            delay = counter % 3 + 3;
            counter = unchecked(counter + 1);
            return selected;
        }
    }
}
